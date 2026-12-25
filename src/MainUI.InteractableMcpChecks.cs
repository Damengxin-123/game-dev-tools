using Godot;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GameDevTools;

/// <summary>仅在临时项目中通过真实 HTTP 检查可交互单位 MCP。</summary>
public partial class MainUI
{
    /// <summary>验证工具发现、分类开关、业务往返与写入冲突。</summary>
    private async Task CheckInteractableMcp(string directory, string expectedIconId)
    {
        // 报告实际失败业务步骤。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("单位 MCP 验证失败：" + message); }
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); int port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        _mcpInteractables.SetPressedNoSignal(true); StartMcp(port, false);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");
        // 使用与外部客户端相同的协议和主线程队列。
        async Task<JsonElement> Rpc(string method, object parameters)
        {
            using var response = await client.PostAsync(_mcp!.Url, new System.Net.Http.StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters }), Encoding.UTF8, "application/json"));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); return json.RootElement.Clone();
        }
        // 保留标准工具结果，以便同时验证文字与图片响应。
        async Task<JsonElement> Call(string operation, object args, bool success = true)
        {
            var root = await Rpc("tools/call", new { name = "interactables." + operation, arguments = args });
            Require(root.TryGetProperty("result", out var result) && result.GetProperty("isError").GetBoolean() != success, operation + " " + root);
            return result.TryGetProperty("structuredContent", out var content) ? content.Clone() : result.Clone();
        }
        try
        {
            await Rpc("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "unit-check", version = "1" } });
            var catalog = await Rpc("tools/list", new { });
            Require(catalog.GetProperty("result").GetProperty("tools").EnumerateArray().Count(t => t.GetProperty("name").GetString()!.StartsWith("interactables.")) == InteractableMcpTools.Names.Count, "工具发现");
            _mcp!.InteractablesEnabled = false;
            var disabled = await Rpc("tools/call", new { name = "interactables.get_document", arguments = new { } }); Require(disabled.TryGetProperty("error", out _), "停用后拒绝执行");
            var help = await Rpc("tools/call", new { name = "help.query", arguments = new { query = "interactables.save_unit" } });
            Require(!help.GetProperty("result").GetProperty("structuredContent").GetProperty("matches")[0].GetProperty("enabled").GetBoolean(), "停用仍可读取真实帮助");
            _mcp.InteractablesEnabled = true; _mcp.ItemEnabled = false;
            var doc = await Call("get_document", new { }); int revision = doc.GetProperty("revision").GetInt32();
            var collection = await Call("edit_collection", new { action = "add", name = "MCP机关", expectedRevision = revision });
            string collectionId = collection.GetProperty("id").GetString()!; revision = collection.GetProperty("revision").GetInt32();
            var saved = await Call("save_unit", new { unit = new { collectionId, name = "闸门", function = "开关通道", description = "港口水闸", destructible = true }, expectedRevision = revision });
            string id = saved.GetProperty("id").GetString()!; int oldRevision = revision; revision = saved.GetProperty("revision").GetInt32();
            await Call("save_unit", new { unit = new { id, name = "旧版本" }, expectedRevision = oldRevision }, false);
            await Call("save_unit", new { unit = new { id, destructible = "true" }, expectedRevision = revision }, false);
            string other = ItemStore.Text(_itemStudio.Store!.CollectionsOf("assets").First(), "id");
            await Call("edit_collection", new { action = "delete", id = other, expectedRevision = revision }, false);
            await Call("save_unit", new { unit = new { id, collectionId = other }, expectedRevision = revision }, false);
            saved = await Call("save_unit", new { unit = new { id, name = "大型闸门" }, expectedRevision = revision }); revision = saved.GetProperty("revision").GetInt32();
            var detail = await Call("get_unit", new { id }); var unit = detail.GetProperty("unit");
            Require(unit.GetProperty("function").GetString() == "开关通道" && unit.GetProperty("destructible").GetBoolean(), "局部更新保留其他属性");
            var search = await Call("list_units", new { collectionId, search = "水闸" }); Require(search.GetProperty("total").GetInt32() == 1, "设定全文搜索");
            var imported = await Call("import_image", new { path = Path.Combine(directory, "效果图.png"), expectedRevision = revision }); revision = imported.GetProperty("revision").GetInt32(); string iconId = imported.GetProperty("id").GetString()!;
            Require(iconId == expectedIconId, "重复导入复用通用集合中已有的效果图标识");
            saved = await Call("save_unit", new { unit = new { id, iconId }, expectedRevision = revision }); revision = saved.GetProperty("revision").GetInt32();
            var preview = await Call("get_image", new { id = iconId }); Require(preview.GetProperty("content")[0].GetProperty("type").GetString() == "image", "PNG预览");
            _interactableStudio.OpenCollection(collectionId); _interactableStudio.EditWorkspaceFixture("人工草稿");
            await Call("delete_unit", new { id, expectedRevision = revision }, false);
            Require(_interactableStudio.WorkspaceFixtureName == "人工草稿", "人工草稿不被覆盖"); _interactableStudio.DiscardWorkspace();
            var copied = await Call("duplicate_unit", new { id, expectedRevision = revision }); revision = copied.GetProperty("revision").GetInt32();
            saved = await Call("delete_unit", new { id = copied.GetProperty("id").GetString(), expectedRevision = revision }); revision = saved.GetProperty("revision").GetInt32();
            saved = await Call("edit_collection", new { action = "duplicate", id = collectionId, expectedRevision = revision }); revision = saved.GetProperty("revision").GetInt32();
            saved = await Call("edit_collection", new { action = "delete", id = saved.GetProperty("id").GetString(), expectedRevision = revision }); revision = saved.GetProperty("revision").GetInt32();
            string file = Path.Combine(_itemStudio.Store.DirectoryPath, "配置.json"); string original = File.ReadAllText(file); File.AppendAllText(file, "\n");
            await Call("save_unit", new { unit = new { id, name = "外部冲突" }, expectedRevision = revision }, false);
            Require(_itemStudio.Store.Revision == revision && ItemStore.Text(_itemStudio.Store.Find("interactables", id), "name") == "大型闸门", "磁盘冲突保持内存不变");
            File.WriteAllText(file, original, new UTF8Encoding(false));
            GD.Print("PASS 可交互单位 MCP：HTTP发现 / 独立开关 / 关闭物品分类仍可用 / 帮助 / 集合与单位读写 / 局部更新 / 搜索 / 图片 / 复制删除 / 草稿与版本及磁盘冲突保护");
        }
        finally { StopMcp(); }
    }
}
