using Godot;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GameDevTools;

/// <summary>使用临时文档库验证真实 MCP HTTP 链路，不打开用户文档。</summary>
public partial class MainUI
{
    /// <summary>检查文档分类发现、读写、版本冲突、分类管理和界面同步。</summary>
    private async Task CheckDocumentMcp()
    {
        // 失败保留具体业务步骤。
        void Require(bool valid, string detail) { if (!valid) throw new InvalidOperationException("文档 MCP 验证失败：" + detail); }
        string parent = Path.Combine(Path.GetTempPath(), "DocumentMcp-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string projectA = GameProject.Create(parent, "文档项目甲"), projectB = GameProject.Create(parent, "文档项目乙");
        Directory.Delete(Path.Combine(projectB, "文档")); // 模拟已有项目尚未建立文档目录。
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        _mcpDocuments.SetPressedNoSignal(true); StartMcp(port, false);
        using var client = new HttpClient(); client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        // 走实际 HTTP、工具列表与引擎线程分发。
        async Task<JsonElement> Rpc(string method, object arguments)
        {
            using var response = await client.PostAsync(_mcp!.Url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = arguments }), Encoding.UTF8, "application/json"));
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); return document.RootElement.Clone();
        }
        // 解析标准工具结果并检查预期成功或失败。
        async Task<JsonElement> Call(string name, object arguments, bool success = true)
        {
            var root = await Rpc("tools/call", new { name, arguments }); var result = root.GetProperty("result");
            Require(result.GetProperty("isError").GetBoolean() != success, name + "：" + result.GetRawText());
            return success ? result.GetProperty("structuredContent") : result;
        }
        try
        {
            var tools = await Rpc("tools/list", new { }); Require(tools.GetProperty("result").GetProperty("tools").EnumerateArray().Count(x => x.GetProperty("name").GetString()!.StartsWith("documents.")) == 7, "分类目录");
            var help = await Call("help.query", new { query = "documents.save_document" }); Require(help.GetProperty("matches").GetArrayLength() == 1, "精确说明查询");
            await Call("documents.get_library", new { }, false);
            Require(!_documentsStudio.HasProject, "未打开项目时拒绝文档访问");
            OpenGame(projectA, false);
            var library = await Call("documents.get_library", new { });
            Require(library.GetProperty("path").GetString() == _game!.DocumentsPath && library.GetProperty("projectPath").GetString() == projectA, "文档库绑定当前项目目录");
            string revision = library.GetProperty("revision").GetString()!;
            var category = await Call("documents.edit_category", new { action = "add", name = "策划", expectedRevision = revision }); string categoryId = category.GetProperty("id").GetString()!; revision = category.GetProperty("revision").GetString()!;
            var saved = await Call("documents.save_document", new { document = new { title = "港口文档", html = "<h1>海滨新城</h1><p>正文与表格</p><table><tr><td>港口</td></tr></table>", categoryId, styles = new[] { new { name = "正文" } } }, expectedRevision = revision });
            string id = saved.GetProperty("id").GetString()!, old = revision; revision = saved.GetProperty("revision").GetString()!;
            await Call("documents.save_document", new { document = new { id, title = "不应保存" }, expectedRevision = old }, false);
            await Call("documents.save_document", new { document = new { id, password = "不接受" }, expectedRevision = revision }, false);
            await Call("documents.save_document", new { document = new { id, html = "<img src='file:///C:/secret.png'>" }, expectedRevision = revision }, false);
            await Call("documents.edit_category", new { action = "delete", id = categoryId, expectedRevision = revision }, false);
            var updated = await Call("documents.save_document", new { document = new { id, title = "海滨文档" }, expectedRevision = revision }); revision = updated.GetProperty("revision").GetString()!;
            var detail = await Call("documents.get_document", new { id }); Require(detail.GetProperty("document").GetProperty("html").GetString()!.Contains("海滨新城") && detail.GetProperty("document").GetProperty("styles")[0].GetProperty("name").GetString() == "正文", "局部更新保留 HTML 与预设");
            var rows = await Call("documents.list_documents", new { search = "海滨", categoryId, limit = 1 }); Require(rows.GetProperty("total").GetInt32() == 1, "分类中文分页查询");
            Require(_documentsStudio.FindChildren("*", "Tree", true, false).OfType<Tree>().Single().GetRoot().GetFirstChild().GetNext().GetFirstChild().GetText(0) == "海滨文档", "页面列表同步");
            await _documentsStudio.CheckMcpEditorGuard(id, async () => {
                await Call("documents.save_document", new { document = new { id, title = "不覆盖编辑窗口" }, expectedRevision = revision }, false);
                var visible = await Call("documents.get_library", new { }); Require(visible.GetProperty("editorOpen").GetBoolean(), "打开编辑器时只读状态可见");
            });
            var moved = await Call("documents.move_document", new { id, categoryId = "default", expectedRevision = revision }); revision = moved.GetProperty("revision").GetString()!;
            var deleted = await Call("documents.delete_document", new { id, expectedRevision = revision }); revision = deleted.GetProperty("revision").GetString()!;
            await Call("documents.edit_category", new { action = "delete", id = categoryId, expectedRevision = revision });
            await CheckDocumentProjectIsolation(projectA, projectB, (name, args, success) => Call(name, args, success));
            _mcp!.DocumentsEnabled = false;
            var disabled = await Rpc("tools/list", new { }); Require(!disabled.GetProperty("result").GetProperty("tools").EnumerateArray().Any(x => x.GetProperty("name").GetString()!.StartsWith("documents.")), "关闭分类后隐藏目录");
            var denied = await Rpc("tools/call", new { name = "documents.get_library", arguments = new { } }); Require(denied.TryGetProperty("error", out _), "关闭分类拒绝调用");
            help = await Call("help.query", new { query = "documents" }); Require(!help.GetProperty("matches")[0].GetProperty("enabled").GetBoolean(), "关闭后帮助仍可查询");
            GD.Print("PASS 文档 MCP：HTTP 直连链路 / 工具与帮助发现 / 项目绑定与隔离 / 分类 / 分页 / 局部更新与页面同步 / 旧版本和非法输入拒绝 / 删除 / 分类开关");
        }
        finally { StopMcp(); }
    }
}
