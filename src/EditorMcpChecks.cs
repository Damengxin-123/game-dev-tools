using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
namespace GameDevTools;
/// <summary>在临时项目通过真实 HTTP 验证新增分类的读写与冲突边界。</summary>
public static class EditorMcpChecks
{
    /// <summary>调用并检查标准工具结果。</summary>
    private static async Task<JsonElement> Call(HttpClient client, string url, string name, object args, bool success = true)
    {
        using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 31, method = "tools/call", @params = new { name, arguments = args } }), Encoding.UTF8, "application/json"));
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = data.RootElement.GetProperty("result");
        if (result.GetProperty("isError").GetBoolean() == success) throw new InvalidOperationException(name + " 验证失败：" + result);
        return success ? result.GetProperty("structuredContent").Clone() : result.Clone();
    }
    /// <summary>覆盖所有新分类、过期修订号、失败原子性、撤销及回收站。</summary>
    public static async Task Run(HttpClient client, string url, string parent)
    {
        var app = await Call(client, url, "app.get_document", new { });
        await Call(client, url, "app.configure", new { expectedRevision = app.GetProperty("revision").GetString(), fontSize = 99 }, false);
        await Call(client, url, "app.configure", new { expectedRevision = app.GetProperty("revision").GetString(), fontSize = app.GetProperty("document").GetProperty("fontSize").GetInt32() });
        foreach (string group in new[] { "graph", "timeline", "ui" })
        {
            var state = await Call(client, url, group + ".get_document", new { });
            if (group == "graph") state = await Call(client, url, group + ".manage", new { expectedRevision = state.GetProperty("revision").GetString(), action = "create", title = "接口验证" });
            string before = state.GetProperty("revision").GetString()!;
            object patch = group switch { "graph" => new { nodes = state.GetProperty("example").GetProperty("nodes"), edges = state.GetProperty("example").GetProperty("edges") }, "timeline" => (object)new { zeroYear = 25.0 }, _ => state.GetProperty("example") };
            state = await Call(client, url, group + ".apply", new { expectedRevision = before, patch });
            string after = state.GetProperty("revision").GetString()!;
            if (group == "graph")
            {
                var doc = state.GetProperty("document");
                var sourceNode = doc.GetProperty("nodes")[0];
                var targetNode = doc.GetProperty("nodes")[1];
                var edge = doc.GetProperty("edges")[0];
                if (sourceNode.GetProperty("outputs")[1].GetString() != "拒绝" || targetNode.GetProperty("color").GetString() != "#457B6A" || edge.GetProperty("output").GetInt32() != 1) throw new InvalidOperationException("节点图引脚、颜色或连线未正确保存。");
                await Call(client, url, "graph.apply", new { expectedRevision = after, patch = new { edges = new[] { edge, edge } } }, false);
            }
            if (group == "ui" && Godot.DisplayServer.GetName() != "headless")
            {
                string destination = Path.Combine(parent, "接口界面.png");
                await Call(client, url, "ui.export_png", new { expectedRevision = after, screenId = state.GetProperty("document").GetProperty("screens")[0].GetProperty("id").GetString(), destination });
                if (!File.Exists(destination) || new FileInfo(destination).Length == 0) throw new InvalidOperationException("UI 导出未生成图片。");
            }
            if (before == after || state.GetProperty("dirty").GetBoolean()) throw new InvalidOperationException("编辑应立即保存并更新版本。");
            await Call(client, url, group + ".apply", new { expectedRevision = before, patch }, false);
            await Call(client, url, group + ".apply", new { expectedRevision = after, patch = new { version = 999 } }, false);
            var unchanged = await Call(client, url, group + ".get_document", new { });
            if (unchanged.GetProperty("revision").GetString() != after) throw new InvalidOperationException("失败修改污染了原文档。");
            state = await Call(client, url, group + ".history", new { expectedRevision = after, action = "undo" });
            if (state.GetProperty("revision").GetString() != before) throw new InvalidOperationException("撤销未恢复保存前状态。");
            // 外部修改导致保存失败时，必须保持内存、历史和文件原样。
            string path = state.GetProperty("path").GetString()!, saved = File.ReadAllText(path); File.WriteAllText(path, saved + " ");
            await Call(client, url, group + ".apply", new { expectedRevision = before, patch }, false);
            state = await Call(client, url, group + ".get_document", new { });
            if (state.GetProperty("revision").GetString() != before || state.GetProperty("dirty").GetBoolean()) throw new InvalidOperationException("保存失败未恢复会话。");
            File.WriteAllText(path, saved);
        }
        var resources = await Call(client, url, "resources.get_document", new { });
        string source = Path.Combine(parent, "导入验证.txt"); File.WriteAllText(source, "资源验证");
        resources = await Call(client, url, "resources.manage", new { expectedRevision = resources.GetProperty("revision").GetString(), action = "import", paths = new[] { source } });
        string id = resources.GetProperty("document").GetProperty("entries")[0].GetProperty("id").GetString()!;
        resources = await Call(client, url, "resources.manage", new { expectedRevision = resources.GetProperty("revision").GetString(), action = "update", id, description = "新说明" });
        resources = await Call(client, url, "resources.manage", new { expectedRevision = resources.GetProperty("revision").GetString(), action = "trash", id });
        if (!resources.GetProperty("document").GetProperty("entries")[0].GetProperty("deleted").GetBoolean()) throw new InvalidOperationException("未移入回收站。");
        await Call(client, url, "resources.manage", new { expectedRevision = resources.GetProperty("revision").GetString(), action = "restore", id });
    }
}
