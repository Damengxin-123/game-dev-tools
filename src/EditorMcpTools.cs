using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace GameDevTools;
/// <summary>独立编辑器的 MCP 参数目录与通用文档补丁。</summary>
public static class EditorMcpTools
{
    /// <summary>新增分类的稳定标识和中文名称。</summary>
    public static readonly IReadOnlyDictionary<string, string> Groups = new Dictionary<string, string>() { ["graph"] = "节点图", ["timeline"] = "时间线", ["ui"] = "UI设计", ["resources"] = "资源管理", ["app"] = "软件设置" };
    /// <summary>按工具名缓存实际注册的参数模式，避免每次查询和校验都序列化整个目录。</summary>
    private static readonly FrozenDictionary<string, JsonElement> Schemas = Catalog()
        .Select(tool => JsonSerializer.SerializeToElement(tool))
        .ToFrozenDictionary(tool => tool.GetProperty("name").GetString()!, tool => tool.GetProperty("inputSchema"), StringComparer.Ordinal);
    /// <summary>与参数模式一致的工具名称，供服务分发与说明查询使用。</summary>
    public static IReadOnlySet<string> Names { get; } = Schemas.Keys.ToFrozenSet(StringComparer.Ordinal);
    /// <summary>生成字段说明。</summary>
    private static object P(string type, string description) => new { type, description };
    /// <summary>生成严格的工具声明。</summary>
    private static object Tool(string name, string title, Dictionary<string, object> properties, string[] required, bool write = false) => new { name, title, description = title + "。先读取对应 get_document，写入必须带最新 expectedRevision；人工未保存、交互或文件冲突时拒绝；成功立即保存。", inputSchema = new { type = "object", properties, required, additionalProperties = false }, annotations = new { readOnlyHint = !write, destructiveHint = write, openWorldHint = false } };
    /// <summary>按分类生成可发现的接口及参数模式。</summary>
    public static object[] Catalog(string? group = null)
    {
        var tools = new List<object>();
        foreach (var (id, title) in Groups.Where(p => group == null || p.Key == group))
        {
            var revision = P("string", "从同分类 get_document 读取的最新 revision");
            tools.Add(Tool(id + ".get_document", title + "／读取完整文档、版本与模板", new(), []));
            if (id == "app")
            {
                tools.Add(Tool("app.configure", "软件设置／主题、字体与空闲降耗", new() { ["expectedRevision"] = revision, ["theme"] = new { type = "string", @enum = new[] { "champagne", "midnight" } }, ["fontSize"] = new { type = "integer", minimum = 12, maximum = 20 }, ["lowProcessor"] = P("boolean", "空闲时降低 CPU 占用") }, ["expectedRevision"], true));
                continue;
            }
            if (id != "resources")
            {
                tools.Add(Tool(id + ".apply", title + (id == "graph" ? "／编辑节点名称、颜色、引脚和连线" : "／合并文档补丁"), new() { ["expectedRevision"] = revision, ["patch"] = P("object", "递归合并对象，保留未提供字段；数组整段替换，需保留未涉及成员和稳定 ID。使用 get_document 返回的 document 与 example；不能修改 format/version/kind/id。") }, ["expectedRevision", "patch"], true));
                tools.Add(Tool(id + ".history", title + "／撤销或重做并保存", new() { ["expectedRevision"] = revision, ["action"] = new { type = "string", @enum = new[] { "undo", "redo" } } }, ["expectedRevision", "action"], true));
            }
            if (id == "graph")
            {
                tools.Add(Tool(id + ".manage", title + "／创建、打开、复制、移动或删除节点图与分类", new() { ["expectedRevision"] = revision, ["action"] = new { type = "string", @enum = new[] { "create", "open", "copy", "move", "delete", "add_category", "move_category", "delete_category" } }, ["path"] = P("string", "目录返回的源文件或分类绝对路径"), ["parent"] = P("string", "目标分类绝对路径，省略为根目录"), ["title"] = P("string", "节点图或分类名称") }, ["expectedRevision", "action"], true));
            }
            if (id == "ui") tools.Add(Tool("ui.export_png", "UI设计／导出指定界面为 PNG", new() { ["expectedRevision"] = revision, ["screenId"] = P("string", "实际界面 ID"), ["destination"] = P("string", "尚不存在的绝对 PNG 路径") }, ["expectedRevision", "screenId", "destination"], true));
            if (id == "ui") tools.Add(Tool("ui.import_asset", "UI设计／导入图片或字体", new() { ["expectedRevision"] = revision, ["path"] = P("string", "本机素材绝对路径"), ["font"] = P("boolean", "是否为字体，默认 false") }, ["expectedRevision", "path"], true));
            if (id == "resources") tools.Add(Tool("resources.manage", "资源管理／导入导出、编辑资料、分类与回收站", new() { ["expectedRevision"] = revision, ["action"] = new { type = "string", @enum = new[] { "import", "export", "update", "trash", "restore", "save_category", "delete_category" } }, ["id"] = P("string", "实际资源或分类 ID"), ["name"] = P("string", "显示名称"), ["category"] = P("string", "资源分类 ID"), ["parent"] = P("string", "父分类 ID"), ["tags"] = P("string", "标签"), ["description"] = P("string", "说明"), ["paths"] = new { type = "array", items = P("string", "本机绝对文件路径"), minItems = 1, maxItems = 200 }, ["destination"] = P("string", "导出绝对文件路径，拒绝覆盖已有文件") }, ["expectedRevision", "action"], true));
        }
        return tools.ToArray();
    }
    /// <summary>说明节点图引脚、连线和补丁的填写方法。</summary>
    public static string GraphUsage => $"节点 title 为名称，color 为 #RRGGBB，x/y 为画布像素。inputs 和 outputs 分别为输入、输出引脚名称数组，各有 0 至 {DesignTreeRules.MaxPins} 项。edges 中 from 和 to 为源、目标节点 ID，output、input 为各自引脚从 0 起算的下标。删除节点、删减或调整引脚顺序时，同步修改 edges，避免连错引脚。重复连线和悬空引用会被拒绝。";
    /// <summary>构造含分支引脚和连线的示例，使用与画布相同的模型。</summary>
    internal static DesignTreeDocument GraphExample()
    {
        var doc = DesignTreeDocument.Create("graph", "接取任务");
        var choice = doc.Nodes[0];
        choice.Title = "是否接取任务"; choice.Outputs = ["接受", "拒绝"];
        var end = doc.Add(choice.X + 360, choice.Y);
        end.Title = "结束对话"; end.Color = "#457B6A"; end.Outputs.Clear();
        doc.Connect(choice.Id, 1, end.Id, 0);
        return doc;
    }
    /// <summary>将路径和内容绑定为版本，防止相同内容跨项目误用。</summary>
    public static string Revision(string path, string json) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path + "\n" + json)));
    /// <summary>标准 MCP 结构化响应。</summary>
    public static object Result(object data) => new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(data, LevelDocument.Options) } }, structuredContent = data, isError = false };
    /// <summary>校验参数名称、必填项和基本类型，避免拼写错误静默忽略。</summary>
    public static void Validate(string name, JsonElement args)
    {
        if (!Schemas.TryGetValue(name, out var schema)) throw new ArgumentException("未知编辑器工具：" + name);
        var fields = schema.GetProperty("properties");
        if (args.ValueKind != JsonValueKind.Object) throw new ArgumentException("参数必须为对象。");
        foreach (var required in schema.GetProperty("required").EnumerateArray()) if (!args.TryGetProperty(required.GetString()!, out _)) throw new ArgumentException("缺少参数：" + required.GetString());
        foreach (var field in args.EnumerateObject())
        {
            if (!fields.TryGetProperty(field.Name, out var spec)) throw new ArgumentException("未知参数：" + field.Name);
            string type = spec.GetProperty("type").GetString()!;
            if (!(type switch { "string" => field.Value.ValueKind == JsonValueKind.String, "boolean" => field.Value.ValueKind is JsonValueKind.True or JsonValueKind.False, "object" => field.Value.ValueKind == JsonValueKind.Object, "array" => field.Value.ValueKind == JsonValueKind.Array, "integer" => field.Value.TryGetInt32(out _), _ => false })) throw new ArgumentException("参数类型无效：" + field.Name);
            if (spec.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(v => v.GetString() == field.Value.GetString())) throw new ArgumentException("参数值无效：" + field.Name);
        }
    }
    /// <summary>保留省略字段并合并补丁；固定身份不允许变化。</summary>
    public static string Merge(string json, JsonElement patch)
    {
        var current = JsonNode.Parse(json)!.AsObject(); var changes = JsonNode.Parse(patch.GetRawText())!.AsObject();
        foreach (string key in new[] { "format", "version", "kind", "id" }) if (changes.ContainsKey(key) && !JsonNode.DeepEquals(changes[key], current[key])) throw new ArgumentException("不可修改文档身份：" + key);
        MergeObject(current, changes); return current.ToJsonString();
    }
    /// <summary>递归合并对象；数组与标量仅按显式字段替换。</summary>
    private static void MergeObject(JsonObject target, JsonObject patch)
    {
        foreach (var pair in patch) { if (target[pair.Key] is JsonObject child && pair.Value is JsonObject nested) MergeObject(child, nested); else target[pair.Key] = pair.Value?.DeepClone(); }
    }
}
