using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>人物设计和背景设定各自独立的资料查询、分类管理与条目编辑接口。</summary>
public sealed class LoreMcpTools
{
    /// <summary>复用当前项目已绑定的设定页面，不持有跨项目的旧会话。</summary>
    private readonly LorePage _page;
    /// <summary>绑定功能页面。</summary>
    public LoreMcpTools(LorePage page) => _page = page;
    /// <summary>返回指定功能的全部工具名称。</summary>
    public static HashSet<string> Names(string kind) => new[] { "get_document", "list_entries", "get_entry", "save_entry", "delete_entry", "duplicate_entry", "edit_category" }.Select(s => kind + "." + s).ToHashSet();
    /// <summary>生成中文参数声明。</summary>
    private static object P(string type, string description) => new { type, description };
    /// <summary>生成两个独立分类的工具目录，项目列表中的目录通过分类接口管理。</summary>
    public static object[] Catalog(string kind)
    {
        string label = LoreDocument.Label(kind);
        // 将当前功能名称与读写约束写入实际工具声明。
        object Tool(string suffix, string title, Dictionary<string, object> properties, string[] required, bool write = false) => new {
            name = kind + "." + suffix, title = label + "／" + title,
            description = title + (write ? "。需要 get_document 返回的最新 expectedRevision；有人工未保存修改时拒绝操作；成功立即原子保存并刷新页面，保留撤销历史。" : "。读取当前游戏项目的" + label + "，不要求打开关卡；包含人工未保存内容及 dirty 状态。"),
            inputSchema = new { type = "object", properties, required, additionalProperties = false },
            annotations = new { readOnlyHint = !write, destructiveHint = write, openWorldHint = false }
        };
        var revision = P("string", "当前功能最新 revision，包含目标资料库路径；不能混用其他项目或功能的版本");
        var id = P("string", "从当前功能读取的条目稳定标识");
        var category = P("string", "分类稳定标识，空字符串为根目录；不是分类名称或路径");
        var fields = new Dictionary<string, object> { ["id"] = id, ["name"] = P("string", "条目名称，新建必填"), ["category"] = category, ["role"] = P("string", "人物类型，如 NPC、怪物；背景设定也保留此字段"), ["summary"] = P("string", "简介，允许空文本"), ["description"] = P("string", "完整正文，保留空格和换行，允许空文本") };
        if (kind == "characters") fields["gender"] = P("string", "手动填写的人物性别，可自定义或留空");
        return [
            Tool("get_document", "读取项目资料库与多级分类", new() { ["includeEntries"] = P("boolean", "是否返回全部条目，默认 false") }, []),
            Tool("list_entries", "全文搜索并分页查询条目", new() { ["search"] = P("string", "名称、人物类型、性别、简介、正文或分类路径关键词"), ["category"] = category, ["offset"] = P("integer", "偏移量，默认 0"), ["limit"] = P("integer", "每页 1 至 200 条，默认 50") }, []),
            Tool("get_entry", "读取条目完整信息", new() { ["id"] = id }, ["id"]),
            Tool("save_entry", "新建或修改条目信息及所属分类", new() { ["entry"] = new { type = "object", properties = fields, additionalProperties = false, description = "省略 id 新建；提供真实 id 更新，仅覆盖提供的字段；category 可移动条目" }, ["expectedRevision"] = revision }, ["entry", "expectedRevision"], true),
            Tool("delete_entry", "删除指定条目", new() { ["id"] = id, ["expectedRevision"] = revision }, ["id", "expectedRevision"], true),
            Tool("duplicate_entry", "复制条目并生成独立标识", new() { ["id"] = id, ["name"] = P("string", "可选副本名称，省略自动加副本序号"), ["category"] = category, ["expectedRevision"] = revision }, ["id", "expectedRevision"], true),
            Tool("edit_category", "新建、重命名、移动或删除空分类", new() { ["action"] = new { type = "string", @enum = new[] { "add", "update", "delete" } }, ["id"] = P("string", "update、delete 必填的分类标识"), ["name"] = P("string", "add 必填，update 可选的新分类名称"), ["parent"] = P("string", "父分类标识，空字符串为根目录；add 省略为根目录，update 省略保持不变"), ["expectedRevision"] = revision }, ["action", "expectedRevision"], true)
        ];
    }

    /// <summary>生成标准 MCP 工具结果。</summary>
    private static object Result(object data) => new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(data, McpServer.Json) } }, structuredContent = data, isError = false };
    /// <summary>严格读取文本参数，正文保留原始空格与换行。</summary>
    private static string Text(JsonElement args, string key, bool required = false)
    {
        if (!args.TryGetProperty(key, out var value)) { if (required) throw new ArgumentException("缺少参数：" + key); return ""; }
        if (value.ValueKind != JsonValueKind.String) throw new ArgumentException(key + " 必须是字符串。");
        string text = value.GetString()!;
        if (required && string.IsNullOrWhiteSpace(text)) throw new ArgumentException(key + " 不能为空。");
        return text;
    }
    /// <summary>验证对象字段，拒绝拼错字段或未公开的扩展字段写入。</summary>
    private static void Fields(JsonElement args, IEnumerable<string> fields)
    {
        var allowed = fields.ToHashSet();
        if (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Any(p => !allowed.Contains(p.Name))) throw new ArgumentException("参数必须为对象，且不能包含说明之外的字段。");
    }
    /// <summary>严格读取分页整数。</summary>
    private static int Number(JsonElement args, string key, int fallback)
    {
        if (!args.TryGetProperty(key, out var value)) return fallback;
        if (!value.TryGetInt32(out int result)) throw new ArgumentException(key + " 必须为整数。");
        return result;
    }
    /// <summary>读取资料库状态，返回真实路径、修订号、分类路径和可选的完整条目。</summary>
    private object Snapshot(bool includeEntries) => new {
        kind = _page.Kind, project = new { name = _page.ProjectName, path = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(_page.Session.Path)) }, path = _page.Session.Path,
        format = _page.Session.Document!.Format, version = _page.Session.Document.Version,
        revision = _page.Session.Revision, dirty = _page.Dirty, entryCount = _page.Session.Document!.Entries.Count,
        categories = _page.Session.Document.Categories.Select(c => new { c.Id, c.Name, c.Parent, path = _page.Session.Document.CategoryPath(c.Id) }),
        entries = includeEntries ? _page.Session.Document.Entries : null
    };
    /// <summary>在引擎主线程执行查询或候选文档事务，失败不改变界面、历史和正式数据。</summary>
    public object Execute(string name, JsonElement args)
    {
        var schema = Catalog(_page.Kind).Select(t => JsonSerializer.SerializeToElement(t, McpServer.Json)).SingleOrDefault(t => t.GetProperty("name").GetString() == name);
        if (schema.ValueKind == JsonValueKind.Undefined) throw new ArgumentException("未知的设定资料接口。");
        Fields(args, schema.GetProperty("inputSchema").GetProperty("properties").EnumerateObject().Select(p => p.Name));
        foreach (var required in schema.GetProperty("inputSchema").GetProperty("required").EnumerateArray())
            if (!args.TryGetProperty(required.GetString()!, out _)) throw new ArgumentException("缺少参数：" + required.GetString());
        var session = _page.Session; var doc = session.Document ?? throw new InvalidOperationException("请先打开游戏项目，无需打开关卡。");
        string operation = name[(_page.Kind.Length + 1)..];
        if (operation == "get_document")
        {
            bool include = false;
            if (args.TryGetProperty("includeEntries", out var value)) { if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new ArgumentException("includeEntries 必须为布尔值。"); include = value.GetBoolean(); }
            return Result(Snapshot(include));
        }
        if (operation == "get_entry") return Result(new { revision = session.Revision, dirty = _page.Dirty, entry = doc.Entries.SingleOrDefault(e => e.Id == Text(args, "id", true)) ?? throw new ArgumentException("条目不存在。") });
        if (operation == "list_entries")
        {
            string search = Text(args, "search"), category = Text(args, "category"); int offset = Number(args, "offset", 0), limit = Number(args, "limit", 50);
            if (offset < 0 || limit is < 1 or > 200) throw new ArgumentException("分页范围无效。");
            if (category != "" && !doc.Categories.Any(c => c.Id == category)) throw new ArgumentException("分类不存在。");
            // 条目归属分类位于目标自身或后代时，不能再将目标分类迁入该处；根目录涵盖全部条目。
            var rows = doc.Entries.Where(e => (category == "" || !doc.CanParent(category, e.Category)) &&
                (e.Name + " " + e.Role + " " + e.Gender + " " + e.Summary + " " + e.Description + " " + doc.CategoryPath(e.Category)).Contains(search, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Name).ToArray();
            return Result(new { revision = session.Revision, dirty = _page.Dirty, total = rows.Length, offset, nextOffset = offset < rows.Length && limit < rows.Length - offset ? (int?)(offset + limit) : null, entries = rows.Skip(offset).Take(limit).ToArray() });
        }
        if (_page.Dirty) throw new InvalidOperationException("存在尚未保存的" + LoreDocument.Label(_page.Kind) + "人工修改，请先由用户保存或处理。");
        if (_page.GetChildren().OfType<Window>().Any(w => w.Visible && w.Exclusive)) throw new InvalidOperationException("用户正在处理设定资料弹窗，请完成后重试。");
        if (Text(args, "expectedRevision", true) != session.Revision) throw new InvalidOperationException("项目或资料版本已变化，请重新读取当前功能 get_document。");
        var candidate = LoreDocument.Parse(doc.Json(), _page.Kind); string changedId = "";
        if (operation == "save_entry")
        {
            var patch = args.GetProperty("entry"); Fields(patch, schema.GetProperty("inputSchema").GetProperty("properties").GetProperty("entry").GetProperty("properties").EnumerateObject().Select(p => p.Name));
            string id = Text(patch, "id");
            var entry = patch.TryGetProperty("id", out _) ? candidate.Entries.SingleOrDefault(e => e.Id == id) ?? throw new ArgumentException("更新条目不存在；新建请省略 id。") : new LoreEntry { Name = Text(patch, "name", true), Role = _page.Kind == "characters" ? "NPC" : "" };
            if (!patch.TryGetProperty("id", out _)) candidate.Entries.Add(entry);
            if (patch.TryGetProperty("name", out _)) entry.Name = GameProject.ValidName(Text(patch, "name", true));
            if (patch.TryGetProperty("category", out _)) entry.Category = Text(patch, "category");
            if (patch.TryGetProperty("role", out _)) entry.Role = Text(patch, "role");
            if (patch.TryGetProperty("gender", out _)) entry.Gender = Text(patch, "gender");
            if (patch.TryGetProperty("summary", out _)) entry.Summary = Text(patch, "summary");
            if (patch.TryGetProperty("description", out _)) entry.Description = Text(patch, "description");
            changedId = entry.Id;
        }
        else if (operation is "delete_entry" or "duplicate_entry")
        {
            var entry = candidate.Entries.SingleOrDefault(e => e.Id == Text(args, "id", true)) ?? throw new ArgumentException("条目不存在。");
            if (operation == "delete_entry") { candidate.Entries.Remove(entry); changedId = entry.Category; }
            else
            {
                var copy = JsonSerializer.Deserialize<LoreEntry>(JsonSerializer.Serialize(entry, LevelDocument.Options), LevelDocument.Options)!;
                copy.Id = Guid.NewGuid().ToString("N"); if (args.TryGetProperty("category", out _)) copy.Category = Text(args, "category");
                string stem = entry.Name + " 副本", title = stem; int i = 2;
                while (candidate.Entries.Any(e => e.Category == copy.Category && e.Name == title)) title = stem + " " + i++;
                copy.Name = args.TryGetProperty("name", out _) ? GameProject.ValidName(Text(args, "name", true)) : title;
                candidate.Entries.Add(copy); changedId = copy.Id;
            }
        }
        else if (operation == "edit_category")
        {
            string action = Text(args, "action", true);
            if (action == "add")
            {
                if (args.TryGetProperty("id", out _)) throw new ArgumentException("新建分类请省略 id。");
                var category = new LoreCategory { Name = GameProject.ValidName(Text(args, "name", true)), Parent = Text(args, "parent") }; candidate.Categories.Add(category); changedId = category.Id;
            }
            else if (action is "update" or "delete")
            {
                var category = candidate.Categories.SingleOrDefault(c => c.Id == Text(args, "id", true)) ?? throw new ArgumentException("分类不存在。");
                if (action == "delete")
                {
                    if (args.TryGetProperty("name", out _) || args.TryGetProperty("parent", out _)) throw new ArgumentException("删除分类不接受 name 或 parent。");
                    if (candidate.Categories.Any(c => c.Parent == category.Id) || candidate.Entries.Any(e => e.Category == category.Id)) throw new ArgumentException("只能删除空分类，请先移动或删除内容。");
                    candidate.Categories.Remove(category); changedId = category.Parent;
                }
                else
                {
                    if (args.TryGetProperty("name", out _)) category.Name = GameProject.ValidName(Text(args, "name", true));
                    if (args.TryGetProperty("parent", out _)) category.Parent = Text(args, "parent");
                    changedId = category.Id;
                }
            }
            else throw new ArgumentException("action 必须为 add、update 或 delete。");
        }
        else throw new ArgumentException("未知的设定资料操作。");
        session.ApplySaved(candidate); _page.ReloadMcpSelection(changedId);
        return Result(new { revision = session.Revision, path = session.Path, id = changedId, saved = true, dirty = _page.Dirty });
    }
}
