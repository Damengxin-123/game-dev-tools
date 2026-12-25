using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>可交互单位的独立 MCP 接口，复用项目集合、图片与原子保存。</summary>
public sealed class InteractableMcpTools
{
    /// <summary>本分类全部公开接口名。</summary>
    public static readonly HashSet<string> Names = Catalog().Select(t => JsonSerializer.SerializeToElement(t).GetProperty("name").GetString()!).ToHashSet();
    /// <summary>持有共享仓库及完整草稿检查的物品页面。</summary>
    private readonly ItemStudioPage _page;
    /// <summary>复用已有写入校验和页面同步的事务接口。</summary>
    private readonly ItemMcpTools _items;
    /// <summary>绑定当前项目共用的配置仓库。</summary>
    public InteractableMcpTools(ItemStudioPage page) { _page = page; _items = new ItemMcpTools(page); }
    /// <summary>创建带中文解释的参数。</summary>
    private static object P(string type, string description) => new { type, description };
    /// <summary>生成单位分类的工具声明。</summary>
    private static object Tool(string operation, string title, Dictionary<string, object> properties, string[] required, bool write = false) => new {
        name = "interactables." + operation, title = "可交互单位／" + title,
        description = title + (write ? "。需最新整数 expectedRevision，写入立即保存；共享配置库存在人工草稿时拒绝。" : "。读取当前项目已保存数据，不要求打开关卡。"),
        inputSchema = new { type = "object", properties, required, additionalProperties = false },
        annotations = new { readOnlyHint = !write, destructiveHint = write, openWorldHint = false }
    };
    /// <summary>公开集合管理、五个属性的读写及效果图接口。</summary>
    public static object[] Catalog()
    {
        var revision = P("integer", "从当前项目 get_document 或上次写入读取的最新 revision；与物品及图标共享版本");
        var id = P("string", "读取到的实际稳定标识");
        var unit = new { type = "object", additionalProperties = false, properties = new Dictionary<string, object> {
            ["id"] = P("string", "更新时必填，新增时省略"), ["collectionId"] = P("string", "单位集合标识；新增必填，更新可用于移动"),
            ["name"] = P("string", "单位名称；新增必填"), ["function"] = P("string", "功能的多行文字描述"), ["description"] = P("string", "设定的多行文字描述"),
            ["destructible"] = P("boolean", "是否可破坏，新增默认 false"), ["iconId"] = P("string", "效果图资源 ID，空字符串移除；由 import_image 或 get_document 的 images 获取") } };
        return [
            Tool("get_document", "读取集合、单位、图片与版本", new(), []),
            Tool("list_units", "按集合分页搜索单位", new() { ["collectionId"] = id, ["search"] = P("string", "名称、功能或设定关键词"), ["offset"] = P("integer", "偏移量，默认 0"), ["limit"] = P("integer", "每页数量 1 至 200，默认 50") }, []),
            Tool("get_unit", "读取完整单位", new() { ["id"] = id }, ["id"]),
            Tool("save_unit", "新增、局部修改或移动单位", new() { ["unit"] = unit, ["expectedRevision"] = revision }, ["unit", "expectedRevision"], true),
            Tool("duplicate_unit", "复制单位到指定集合", new() { ["id"] = id, ["collectionId"] = id, ["expectedRevision"] = revision }, ["id", "expectedRevision"], true),
            Tool("delete_unit", "删除单位", new() { ["id"] = id, ["expectedRevision"] = revision }, ["id", "expectedRevision"], true),
            Tool("edit_collection", "新建、重命名、复制或删除单位集合", new() { ["action"] = new { type = "string", @enum = new[] { "add", "rename", "duplicate", "delete" } }, ["id"] = id, ["name"] = P("string", "新增或重命名时必填"), ["expectedRevision"] = revision }, ["action", "expectedRevision"], true),
            Tool("import_image", "导入效果图并返回图片标识", new() { ["path"] = P("string", "本机图片绝对路径，支持 PNG/JPG/WebP/BMP，最大 20 MiB、3200 万像素"), ["expectedRevision"] = revision }, ["path", "expectedRevision"], true),
            Tool("get_image", "读取效果图预览", new() { ["id"] = P("string", "效果图资源 ID，即单位的 iconId") }, ["id"])
        ];
    }
    /// <summary>按实际声明递归校验字段、类型和枚举，拒绝误拼参数。</summary>
    private static void Validate(JsonElement value, JsonElement schema)
    {
        string type = schema.GetProperty("type").GetString()!;
        bool valid = type switch { "object" => value.ValueKind == JsonValueKind.Object, "string" => value.ValueKind == JsonValueKind.String,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _), "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False, _ => false };
        if (!valid) throw new ArgumentException("参数类型错误，应为 " + type + "。");
        if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(c => c.GetRawText() == value.GetRawText())) throw new ArgumentException("参数不在有效选项中。");
        if (type != "object") return;
        if (schema.TryGetProperty("required", out var required)) foreach (var field in required.EnumerateArray()) if (!value.TryGetProperty(field.GetString()!, out _)) throw new ArgumentException("缺少参数：" + field.GetString());
        var fields = schema.GetProperty("properties");
        foreach (var field in value.EnumerateObject()) { if (!fields.TryGetProperty(field.Name, out var spec)) throw new ArgumentException("未知参数：" + field.Name); Validate(field.Value, spec); }
    }
    /// <summary>确认操作目标为可交互单位集合，禁止误修改其他类型。</summary>
    private static void RequireCollection(ItemStore store, string id)
    { if (id.Length == 0 || store.FindCollection(id) is not { } collection || ItemStore.Text(collection, "kind") != "interactables") throw new ArgumentException("可交互单位集合不存在。"); }
    /// <summary>在主线程执行读取及复用的配置事务，保留未提供字段。</summary>
    public object Execute(string name, JsonElement arguments)
    {
        if (!Names.Contains(name)) throw new ArgumentException("未知的可交互单位接口。");
        Validate(arguments, JsonSerializer.SerializeToElement(Catalog().Single(t => JsonSerializer.SerializeToElement(t).GetProperty("name").GetString() == name)).GetProperty("inputSchema"));
        var store = _page.Store ?? throw new InvalidOperationException("请先创建或打开游戏项目。");
        var args = JsonNode.Parse(arguments.GetRawText())!.AsObject(); string operation = name.Split('.')[1], id = ItemStore.Text(args, "id");
        if (operation == "get_document") return EditorMcpTools.Result(new { path = store.DirectoryPath, revision = store.Revision, hasDraft = _page.Dirty || _page.WorkspaceHasDrafts?.Invoke() == true,
            collections = store.CollectionsOf("interactables").ToArray(), units = store.Rows("interactables").ToArray(), images = store.Rows("assets").ToArray() });
        if (operation == "list_units")
        {
            if (args.ContainsKey("collectionId")) RequireCollection(store, ItemStore.Text(args, "collectionId"));
            int offset = args["offset"]?.GetValue<int>() ?? 0, limit = args["limit"]?.GetValue<int>() ?? 50;
            if (offset < 0 || limit is < 1 or > 200) throw new ArgumentException("分页范围无效。");
            string search = ItemStore.Text(args, "search");
            var rows = store.Rows("interactables").Where(r => (!args.ContainsKey("collectionId") || ItemStore.Text(r, "collectionId") == ItemStore.Text(args, "collectionId")) &&
                (ItemStore.Text(r, "name") + "\n" + ItemStore.Text(r, "function") + "\n" + ItemStore.Text(r, "description")).Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
            return EditorMcpTools.Result(new { revision = store.Revision, total = rows.Length, offset, units = rows.Skip(offset).Take(limit).ToArray() });
        }
        if (operation == "get_image") return _items.Execute("item.get_image", arguments);
        if (operation == "get_unit") return EditorMcpTools.Result(new { revision = store.Revision, unit = store.Find("interactables", id) ?? throw new ArgumentException("单位不存在。") });
        // 在任何文件读取、导入或业务写入之前校验人工草稿及版本。
        if (_page.Dirty || _page.WorkspaceHasDrafts?.Invoke() == true) throw new InvalidOperationException("共享配置库存在人工草稿，请先保存或放弃。");
        if (args["expectedRevision"]!.GetValue<int>() != store.Revision) throw new InvalidOperationException("配置版本已变化，请重新读取 revision。");
        var mapped = new JsonObject { ["kind"] = "interactables", ["expectedRevision"] = store.Revision };
        string target;
        if (operation == "save_unit")
        {
            var unit = args["unit"]!.AsObject();
            if (ItemStore.Text(unit, "id") == "" && (string.IsNullOrWhiteSpace(ItemStore.Text(unit, "name")) || !unit.ContainsKey("collectionId"))) throw new ArgumentException("新增单位须提供名称和集合标识。");
            if (unit.ContainsKey("collectionId")) RequireCollection(store, ItemStore.Text(unit, "collectionId"));
            mapped["record"] = unit.DeepClone(); target = "item.save_record";
        }
        else if (operation == "duplicate_unit")
        {
            var unit = (JsonObject)(store.Find("interactables", id) ?? throw new ArgumentException("单位不存在。")).DeepClone();
            string collection = ItemStore.Text(args, "collectionId", ItemStore.Text(unit, "collectionId")); RequireCollection(store, collection);
            string stem = ItemStore.Text(unit, "name") + " 副本", title = stem; int suffix = 2;
            while (store.CollectionItems(collection).Any(r => ItemStore.Text(r, "name") == title)) title = stem + " " + suffix++;
            unit["id"] = Guid.NewGuid().ToString(); unit["name"] = title; unit["collectionId"] = collection;
            store.Save("interactables", unit); _page.ReloadSavedSelection(); return EditorMcpTools.Result(new { revision = store.Revision, id = ItemStore.Text(unit, "id") });
        }
        else if (operation == "edit_collection")
        {
            string action = ItemStore.Text(args, "action"); if (action != "add") RequireCollection(store, id);
            if (action is "add" or "rename" && string.IsNullOrWhiteSpace(ItemStore.Text(args, "name"))) throw new ArgumentException("请提供集合名称。");
            mapped["action"] = action; mapped["id"] = id; mapped["name"] = ItemStore.Text(args, "name"); target = "item.edit_collection";
        }
        else if (operation == "import_image")
        {
            string path = ItemStore.Text(args, "path");
            if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) throw new ArgumentException("请提供已有的本机图片绝对路径。");
            string imageId = store.ImportImages([path], "通用").Single();
            _page.ReloadSavedSelection();
            return EditorMcpTools.Result(new { revision = store.Revision, id = imageId, image = store.Find("assets", imageId) });
        }
        else { mapped["id"] = id; target = "item.delete_record"; }
        return _items.Execute(target, JsonSerializer.SerializeToElement(mapped));
    }
}
