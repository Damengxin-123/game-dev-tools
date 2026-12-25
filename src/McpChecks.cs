using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Linq;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace GameDevTools;

/// <summary>通过真实 HTTP 协议验证 AI 到当前场景的完整编辑链路。</summary>
public static class McpChecks
{
    /// <summary>验证条件。</summary>
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException("MCP 验证失败：" + message); }
    /// <summary>发送并解析真实 JSON-RPC 请求。</summary>
    private static async Task<JsonElement> Rpc(HttpClient client, string url, string method, object parameters)
    {
        using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters }), Encoding.UTF8, "application/json"));
        Check(response.IsSuccessStatusCode, "HTTP " + response.StatusCode); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); var root = json.RootElement;
        Check(!root.TryGetProperty("error", out _), root.ToString()); return root.GetProperty("result").Clone();
    }
    /// <summary>调用关卡工具。</summary>
    private static Task<JsonElement> Tool(HttpClient client, string url, string name, object arguments) => Rpc(client, url, "tools/call", new { name, arguments });
    /// <summary>验证说明查询无需主线程、项目或启用业务分类，参数错误保持标准工具错误。</summary>
    private static async Task CheckIndependentHelp(int port)
    {
        using var server = new McpServer(port, (_, _, _) => throw new InvalidOperationException("说明查询不得进入业务调度。")) { LevelEnabled = false, ItemEnabled = false, CharactersEnabled = false, BackgroundEnabled = false, DocumentsEnabled = false, EditorsEnabled = false, InteractablesEnabled = false };
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        var list = await Rpc(client, server.Url, "tools/list", new { });
        Check(list.GetProperty("tools").GetArrayLength() == 1 && list.GetProperty("tools")[0].GetProperty("name").GetString() == McpHelpTools.Name, "所有业务分类关闭时仍公开说明入口");
        var index = (await Tool(client, server.Url, McpHelpTools.Name, new { })).GetProperty("structuredContent");
        Check(index.GetProperty("mode").GetString() == "index" && index.GetProperty("categories").GetArrayLength() == 8, "无项目查询功能索引");
        var help = (await Tool(client, server.Url, McpHelpTools.Name, new { query = "level.apply" })).GetProperty("structuredContent").GetProperty("matches");
        var actual = JsonSerializer.SerializeToElement(LevelMcpTools.Catalog(), McpServer.Json).EnumerateArray().First(t => t.GetProperty("name").GetString() == "level.apply");
        Check(help.GetArrayLength() == 1 && !help[0].GetProperty("enabled").GetBoolean() && help[0].GetProperty("tool").GetProperty("inputSchema").GetRawText() == actual.GetProperty("inputSchema").GetRawText(), "精确查询关闭分类并复用真实参数模式");
        var keyword = (await Tool(client, server.Url, McpHelpTools.Name, new { query = "词条" })).GetProperty("structuredContent");
        Check(keyword.GetProperty("matches").GetArrayLength() == ItemMcpTools.Names.Count, "中文功能关键词查询");
        var missing = (await Tool(client, server.Url, McpHelpTools.Name, new { query = "不存在的功能" })).GetProperty("structuredContent");
        Check(!missing.GetProperty("found").GetBoolean() && missing.GetProperty("mode").GetString() == "not_found", "未知功能返回索引与重查提示");
        foreach (var invalid in new object[] { new { query = 1 }, new[] { "关卡" }, new { unexpected = true } })
            Check((await Tool(client, server.Url, McpHelpTools.Name, invalid)).GetProperty("isError").GetBoolean(), "无效查询参数返回工具错误");
        using var denied = await client.PostAsync(server.Url, new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"level.get_document\",\"arguments\":{}}}", Encoding.UTF8, "application/json"));
        using var deniedJson = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
        Check(deniedJson.RootElement.GetProperty("error").GetProperty("code").GetInt32() == -32602, "查询说明不会绕过分类开关");
    }

    /// <summary>运行协议、事务、撤销、读取及图像检查。</summary>
    public static async Task Run(MainUI ui)
    {
        await ui.CheckMcpStartupControls();
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop(); await CheckIndependentHelp(port); ui.StartMcp(port, false);
        ui.StopMcp(); string prompt = ui.EnableAiFunctionHelp(false);
        Check(prompt.Contains("help.query") && prompt.Contains(ui.McpUrl()) && prompt.Contains("initialize"), "自动启动并生成自助查询提示词");
        string url = ui.McpUrl(); string codexConfig = ui.BuildCodexMcpConfig(); Check(codexConfig.Contains("[mcp_servers.game_dev_tools]") && codexConfig.Contains(url) && codexConfig.Contains("required = false") && !codexConfig.Contains("http_headers"), "Codex 原生 TOML 配置仅使用当前地址连接"); using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }; client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        try
        {
            // 带来源头的请求也按正常 MCP 协议处理。
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", Encoding.UTF8, "application/json") }; request.Headers.Add("Origin", "https://example.com"); using var response = await client.SendAsync(request); Check(response.IsSuccessStatusCode, "带来源头请求可直接连接");
            var init = await Rpc(client, url, "initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "test", version = "1" } }); Check(init.GetProperty("protocolVersion").GetString() == "2025-11-25", "协议协商");
            using var notification = await client.PostAsync(url, new StringContent("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", Encoding.UTF8, "application/json")); Check(notification.StatusCode == HttpStatusCode.Accepted, "通知响应");
            var list = await Rpc(client, url, "tools/list", new { }); Check(list.GetProperty("tools").GetArrayLength() == 1 + LevelMcpTools.Names.Count + ProjectMcpTools.Names.Count + ItemMcpTools.Names.Count + LoreMcpTools.Names("characters").Count + LoreMcpTools.Names("background").Count + DocumentMcpTools.Names.Count + EditorMcpTools.Names.Count + InteractableMcpTools.Names.Count, "分类工具发现");
            var graphHelp = (await Tool(client, url, McpHelpTools.Name, new { query = "节点图" })).GetProperty("structuredContent").GetProperty("matches");
            Check(graphHelp.GetArrayLength() == 4 && graphHelp.EnumerateArray().All(x => x.GetProperty("tool").GetProperty("name").GetString()!.StartsWith("graph.")), "节点图接口说明");
            var itemCatalog = await Tool(client, url, "item.get_catalog", new { }); Check(itemCatalog.GetProperty("structuredContent").GetProperty("attributes").GetArrayLength() >= 23, "物品 HTTP 属性目录");
            var itemRows = await Tool(client, url, "item.list_records", new { kind = "items", limit = 2 }); Check(itemRows.GetProperty("structuredContent").GetProperty("records").GetArrayLength() == 2, "物品 HTTP 分页");
            var category = ui.FindChildren("*", "CheckBox", true, false).OfType<CheckBox>().First(c => c.Text == "关卡设计");
            category.ButtonPressed = false;
            try { var disabled = await Rpc(client, url, "tools/list", new { }); Check(disabled.GetProperty("tools").GetArrayLength() == 1 + ItemMcpTools.Names.Count + LoreMcpTools.Names("characters").Count + LoreMcpTools.Names("background").Count + DocumentMcpTools.Names.Count + EditorMcpTools.Names.Count + InteractableMcpTools.Names.Count, "分类停用"); }
            finally { category.ButtonPressed = true; }
            var state = (await Tool(client, url, "level.get_document", new { })).GetProperty("structuredContent");
            await Tool(client, url, McpHelpTools.Name, new { query = "物品配置" });
            var afterHelp = (await Tool(client, url, "level.get_document", new { })).GetProperty("structuredContent");
            Check(state.GetProperty("revision").GetString() == afterHelp.GetProperty("revision").GetString(), "说明查询不修改当前文档"); string revision = state.GetProperty("revision").GetString()!;
            var configured = await Tool(client, url, "level.configure", new { expectedRevision = revision, settings = new { gridStep = 2.5 } });
            Check(!configured.GetProperty("isError").GetBoolean(), "关卡绘图设置接口");
            await Tool(client, url, "level.history", new { expectedRevision = configured.GetProperty("structuredContent").GetProperty("revision").GetString(), action = "undo" });
            int count = state.GetProperty("objectCount").GetInt32();
            var created = await Tool(client, url, "level.apply", new { expectedRevision = revision, operations = new[] { new { action = "create", @object = new { preset = "建筑", name = "MCP 测试建筑", points = new[] { new[] { 90d, 10d }, new[] { 100d, 10d }, new[] { 100d, 20d }, new[] { 90d, 20d } } } } } });
            Check(!created.GetProperty("isError").GetBoolean(), "创建图形"); var changed = created.GetProperty("structuredContent"); string id = changed.GetProperty("createdIds")[0].GetString()!; string next = changed.GetProperty("revision").GetString()!; Check(changed.GetProperty("objectCount").GetInt32() == count + 1, "当前会话实时更新");
            var details = await Tool(client, url, "level.get_objects", new { ids = new[] { id } }); Check(details.GetProperty("structuredContent").GetProperty("objects")[0].GetProperty("points").GetArrayLength() == 4, "读取完整节点");
            var stale = await Tool(client, url, "level.history", new { expectedRevision = revision, action = "undo" }); Check(stale.GetProperty("isError").GetBoolean(), "拒绝旧版本覆盖");
            var invalid = await Tool(client, url, "level.apply", new { expectedRevision = next, operations = new object[] { new { action = "update", @object = new { id, name = "不应提交" } }, new { action = "delete", @object = new { id = "missing" } } } }); Check(invalid.GetProperty("isError").GetBoolean(), "拒绝部分成功");
            var after = await Tool(client, url, "level.get_document", new { }); Check(after.GetProperty("structuredContent").GetProperty("revision").GetString() == next, "失败批次保持原文档");
            var undo = await Tool(client, url, "level.history", new { expectedRevision = next, action = "undo" }); Check(undo.GetProperty("structuredContent").GetProperty("objectCount").GetInt32() == count, "AI 批次一次撤销");
            var redo = await Tool(client, url, "level.history", new { expectedRevision = revision, action = "redo" }); Check(redo.GetProperty("structuredContent").GetProperty("objectCount").GetInt32() == count + 1, "重做");
            var updated = await Tool(client, url, "level.apply", new { expectedRevision = next, operations = new[] { new { action = "update", @object = new { id, name = "AI 修改后的建筑" } } } });
            string updatedRevision = updated.GetProperty("structuredContent").GetProperty("revision").GetString()!;
            var deleted = await Tool(client, url, "level.apply", new { expectedRevision = updatedRevision, operations = new[] { new { action = "delete", @object = new { id } } } });
            Check(deleted.GetProperty("structuredContent").GetProperty("objectCount").GetInt32() == count, "修改和删除对象");
            await Tool(client, url, "level.history", new { expectedRevision = deleted.GetProperty("structuredContent").GetProperty("revision").GetString(), action = "undo" });
            await Tool(client, url, "level.history", new { expectedRevision = updatedRevision, action = "undo" });
            if (DisplayServer.GetName() != "headless") { var imageResult = await Tool(client, url, "level.capture", new { width = 512 }); var bytes = Convert.FromBase64String(imageResult.GetProperty("content")[1].GetProperty("data").GetString()!); using var image = new Image(); Check(image.LoadPngFromBuffer(bytes) == Error.Ok && image.GetWidth() == 512, "AI 直接获取 PNG 内容"); }
            await Tool(client, url, "level.history", new { expectedRevision = next, action = "undo" });
            await McpProjectChecks.Run(client, url);
            await ui.CheckLoreMcp(client, url);
            if (DisplayServer.GetName() != "headless")
            {
                var drawnImage = await Tool(client, url, "level.capture", new { width = 900 });
                Check(!drawnImage.GetProperty("isError").GetBoolean(), "新建项目的绘图可获取预览");
                ui.ShowMcpCheckPage();
                await ui.ToSignal(ui.GetTree(), SceneTree.SignalName.ProcessFrame); await ui.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var preview = ui.GetViewport().GetTexture().GetImage(); preview.SavePng(ProjectSettings.GlobalizePath("user://MCP服务预览.png"));
            }
            ui.StopMcp();
            using (var released = new McpServer(port, (_, _, _) => Task.FromResult<object>(new { }))) await Rpc(client, released.Url, "ping", new { });
            GD.Print("PASS MCP：真实 HTTP / 无凭证直接连接 / initialize / 分类工具发现 / 独立功能说明查询与自助提示词 / Codex 配置 / 停止服务释放端口 / 创建项目与关卡 / 绘图保存和重新打开 / 切换保护 / 绘图与信息读取 / 版本竞争 / 批量原子性 / 撤销重做" + (DisplayServer.GetName() != "headless" ? " / PNG 图像内容" : ""));
        }
        finally { ui.StopMcp(); }
    }
}

/// <summary>验证时直接打开服务页，不依赖导航菜单的控件形态。</summary>
public partial class MainUI
{
    /// <summary>显示实际 MCP 设置以验证图形布局。</summary>
    internal void ShowMcpCheckPage() => ShowPage("mcp");
}
