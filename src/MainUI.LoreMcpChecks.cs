using Godot;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GameDevTools;

/// <summary>通过真实 HTTP 验证两个设定功能的资料事务和页面同步，仅使用临时项目。</summary>
public partial class MainUI
{
    /// <summary>验证分类、条目、冲突、历史、界面刷新及跨项目隔离。</summary>
    internal async Task CheckLoreMcp(HttpClient client, string url)
    {
        // 保留具体业务错误，并统一解析真实 MCP 返回。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("设定 MCP 验证失败：" + message); }
        // 使用与客户端相同的工具调用链路，包括HTTP 请求及主线程调度。
        async Task<JsonElement> Call(string name, object arguments, bool success = true)
        {
            using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } }), Encoding.UTF8, "application/json"));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var result = json.RootElement.GetProperty("result");
            Require(result.GetProperty("isError").GetBoolean() != success, name + "：" + result.GetRawText());
            return success ? result.GetProperty("structuredContent").Clone() : result.Clone();
        }
        var original = await Call("project.get_workspace", new { });
        string originalProject = original.GetProperty("project").GetProperty("path").GetString()!, originalLevel = original.GetProperty("currentLevel").GetProperty("path").GetString()!;
        string parent = Path.Combine(Path.GetTempPath(), "Lore-mcp-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        var workspace = await Call("project.create", new { name = "设定接口验证", parent, expectedWorkspaceRevision = original.GetProperty("workspaceRevision").GetString() });
        string first = workspace.GetProperty("project").GetProperty("path").GetString()!;
        Require(workspace.GetProperty("currentLevel").ValueKind == JsonValueKind.Null, "设定操作不要求打开关卡");
        string firstRevision = "", firstEntry = "";
        foreach (var (kind, page) in new[] { ("characters", _characterStudio), ("background", _backgroundStudio) })
        {
            var help = await Call("help.query", new { query = kind + ".save_entry" }); Require(help.GetProperty("matches").GetArrayLength() == 1, "接口说明可精确查询");
            var state = await Call(kind + ".get_document", new { includeEntries = true }); string revision = state.GetProperty("revision").GetString()!;
            Require(state.GetProperty("entries").GetArrayLength() == 0, "新项目空白资料库");
            var root = await Call(kind + ".edit_category", new { action = "add", name = "海港", expectedRevision = revision }); string rootId = root.GetProperty("id").GetString()!;
            await Call(kind + ".edit_category", new { action = "add", name = "过期请求", expectedRevision = revision }, false);
            var child = await Call(kind + ".edit_category", new { action = "add", name = "居民", parent = rootId, expectedRevision = root.GetProperty("revision").GetString() }); string childId = child.GetProperty("id").GetString()!;
            string body = "  保留前导空格\n港口灯塔与潮汐魔法\n末尾空格  ";
            var created = await Call(kind + ".save_entry", new { entry = new { name = "向导", category = childId, role = "NPC", summary = "海风日常", description = body }, expectedRevision = child.GetProperty("revision").GetString() });
            string id = created.GetProperty("id").GetString()!, next = created.GetProperty("revision").GetString()!;
            Require(created.GetProperty("saved").GetBoolean() && !page.Dirty && page.Session.Document!.Entries.Single().Description == body, "中文正文原样保存");
            Require(page.FindChildren("*", "TextEdit", true, false).OfType<TextEdit>().Single(c => c.Name == "资料正文").Text == body, "写入后同步页面正文");
            var rows = await Call(kind + ".list_entries", new { search = "潮汐", category = rootId, offset = 0, limit = 1 }); Require(rows.GetProperty("total").GetInt32() == 1 && rows.GetProperty("entries")[0].GetProperty("id").GetString() == id, "全文搜索包含后代分类");
            await Call(kind + ".save_entry", new { entry = new { id, unknown = "错误字段" }, expectedRevision = next }, false);
            await Call(kind + ".save_entry", new { entry = new { id, category = "不存在" }, expectedRevision = next }, false);
            await Call(kind + ".edit_category", new { action = "update", id = rootId, parent = childId, expectedRevision = next }, false);
            await Call(kind + ".edit_category", new { action = "delete", id = childId, expectedRevision = next }, false);
            await Call(kind + ".edit_category", new { action = "add", name = "居民", parent = rootId, expectedRevision = next }, false);
            Require(page.Session.Revision == next && page.Session.Document!.Entries.Single().Description == body, "非法操作不改变资料与版本");
            var updated = await Call(kind + ".save_entry", new { entry = new { id, summary = "更新简介" }, expectedRevision = next }); next = updated.GetProperty("revision").GetString()!;
            var detail = await Call(kind + ".get_entry", new { id }); Require(detail.GetProperty("entry").GetProperty("description").GetString() == body && detail.GetProperty("entry").GetProperty("summary").GetString() == "更新简介", "局部更新保留完整正文");
            var copy = await Call(kind + ".duplicate_entry", new { id, category = "", expectedRevision = next }); string copyId = copy.GetProperty("id").GetString()!; next = copy.GetProperty("revision").GetString()!;
            Require(copyId != id && page.Session.Document!.Entries.Single(e => e.Id == copyId).Description == body, "复制条目使用独立标识");
            var moved = await Call(kind + ".edit_category", new { action = "update", id = childId, name = "港口居民", parent = "", expectedRevision = next }); next = moved.GetProperty("revision").GetString()!;
            Require(page.Session.Document!.Entries.Single(e => e.Id == id).Category == childId, "移动及重命名分类保留条目引用");
            var removed = await Call(kind + ".delete_entry", new { id = copyId, expectedRevision = next }); next = removed.GetProperty("revision").GetString()!;
            page.History(false); Require(page.Dirty && page.Session.Document!.Entries.Any(e => e.Id == copyId), "接口修改可通过页面撤销"); page.History(true); Require(!page.Dirty, "重做恢复已保存状态");
            var name = page.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single(c => c.Name == "资料名称"); page.Select(id); name.Text = "人工草稿"; name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text);
            await Call(kind + ".save_entry", new { entry = new { id, name = "不应覆盖" }, expectedRevision = page.Session.Revision }, false);
            Require(page.Session.Document!.Entries.Single().Name == "人工草稿", "不覆盖人工未保存文本"); page.Session.Discard(); page.Select(id);
            File.AppendAllText(page.Session.Path, "\n");
            await Call(kind + ".save_entry", new { entry = new { id, summary = "不应写入" }, expectedRevision = next }, false);
            Require(page.Session.Revision == next && !page.Dirty && page.Session.Document!.Entries.Single().Summary == "更新简介", "外部冲突不改变内存和历史"); page.Session.Discard(); page.Select(id);
            var emptyDeleted = await Call(kind + ".edit_category", new { action = "delete", id = rootId, expectedRevision = next });
            if (kind == "characters") { firstRevision = emptyDeleted.GetProperty("revision").GetString()!; firstEntry = id; }
            var persisted = LoreDocument.Parse(File.ReadAllText(page.Session.Path), kind); Require(persisted.Entries.Single().Description == body && File.Exists(page.Session.Path + ".lock"), "保存结果可重开且保留独占锁");
            if (kind == "characters") _mcp!.CharactersEnabled = false; else _mcp!.BackgroundEnabled = false;
            var disabledHelp = await Call("help.query", new { query = kind }); Require(!disabledHelp.GetProperty("matches")[0].GetProperty("enabled").GetBoolean(), "独立分类关闭后仍可查询说明");
            if (kind == "characters") _mcp!.CharactersEnabled = true; else _mcp!.BackgroundEnabled = true;
        }
        workspace = await Call("project.get_workspace", new { });
        workspace = await Call("project.create", new { name = "隔离资料", parent, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        var second = await Call("characters.get_document", new { includeEntries = true }); Require(second.GetProperty("entries").GetArrayLength() == 0, "跨项目内容隔离");
        await Call("characters.save_entry", new { entry = new { name = "不应跨项目写入" }, expectedRevision = firstRevision }, false);
        workspace = await Call("project.open", new { path = first, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        var reopened = await Call("characters.get_entry", new { id = firstEntry }); Require(reopened.GetProperty("entry").GetProperty("summary").GetString() == "更新简介", "重开项目恢复接口保存的数据");
        workspace = await Call("project.open", new { path = originalProject, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        await Call("level.open", new { path = originalLevel, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        GD.Print("PASS 设定 MCP：双功能真实 HTTP / 分类与条目增改移删 / 全文分页 / 复制 / 页面同步 / 历史 / 人工草稿保护 / 外部冲突回滚 / 原子保存 / 重开与项目隔离。临时目录：" + parent);
    }
}
