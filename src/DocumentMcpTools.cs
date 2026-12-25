using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>项目文档库的 MCP 工具声明与页面事务入口。</summary>
public static class DocumentMcpTools
{
    /// <summary>全部文档接口的稳定名称。</summary>
    public static readonly HashSet<string> Names = ["documents.get_library", "documents.list_documents", "documents.get_document", "documents.save_document", "documents.delete_document", "documents.move_document", "documents.edit_category"];
    /// <summary>创建带中文说明的参数。</summary>
    private static object P(string type, string description) => new { type, description };
    /// <summary>返回文档接口的实际参数模式。</summary>
    public static object[] Catalog()
    {
        // 所有写入统一说明版本及人工编辑保护。
        object Tool(string suffix, string title, Dictionary<string, object> properties, string[] required, bool write = false) => new {
            name = "documents." + suffix, title = "文档／" + title,
            description = title + "。当前项目专属文档库，需要先创建或打开游戏项目；读取仅包含已保存内容。" + (write ? "写入需要最新 expectedRevision，立即保存；富文本文档处于编辑状态时拒绝写入，请用户保存并关闭后重试。" : ""),
            inputSchema = new { type = "object", properties, required, additionalProperties = false },
            annotations = new { readOnlyHint = !write, destructiveHint = write, openWorldHint = false }
        };
        var id = P("string", "从文档列表读取的稳定标识"); var revision = P("string", "get_library 或上次写入返回的最新 revision");
        return [
            Tool("get_library", "读取文档库、分类和修订号", new(), []),
            Tool("list_documents", "按标题和分类分页查询文档", new() { ["search"] = P("string", "标题关键词"), ["categoryId"] = P("string", "分类标识，省略或空字符串查询全部"), ["offset"] = P("integer", "偏移量，默认 0"), ["limit"] = P("integer", "每页 1 至 200，默认 50") }, []),
            Tool("get_document", "读取已保存的 HTML 正文与样式预设", new() { ["id"] = id }, ["id"]),
            Tool("save_document", "新建或局部更新富文本文档", new() { ["document"] = new { type = "object", properties = new Dictionary<string, object> { ["id"] = id, ["title"] = P("string", "标题，新建必填，1 至 200 字符"), ["html"] = P("string", "HTML 正文，新建必填；更新时省略保留原文。图片仅支持内嵌 data URL，不接受磁盘路径"), ["categoryId"] = P("string", "分类标识，新建默认 default，更新省略保持不变"), ["styles"] = new { type = "array", items = new { type = "object" }, description = "样式预设数组，省略保留原有预设" } }, additionalProperties = false }, ["expectedRevision"] = revision }, ["document", "expectedRevision"], true),
            Tool("delete_document", "从文档库删除指定文档", new() { ["id"] = id, ["expectedRevision"] = revision }, ["id", "expectedRevision"], true),
            Tool("move_document", "移动文档并调整分类内排序", new() { ["id"] = id, ["categoryId"] = P("string", "目标分类标识"), ["beforeId"] = P("string", "目标分类内的文档标识，省略放到末尾"), ["expectedRevision"] = revision }, ["id", "categoryId", "expectedRevision"], true),
            Tool("edit_category", "新建、重命名或删除空分类", new() { ["action"] = new { type = "string", @enum = new[] { "add", "rename", "delete" } }, ["id"] = P("string", "rename、delete 必填；default 不可编辑"), ["name"] = P("string", "add、rename 必填的新名称"), ["expectedRevision"] = revision }, ["action", "expectedRevision"], true)
        ];
    }
    /// <summary>校验参数模式后在主线程页面中执行异步事务。</summary>
    internal static async Task<object> Execute(DocumentsPage page, string name, JsonElement args, CancellationToken cancel)
    {
        var schema = JsonSerializer.SerializeToElement(Catalog().Single(x => JsonSerializer.SerializeToElement(x).GetProperty("name").GetString() == name));
        Validate(args, schema.GetProperty("inputSchema"));
        if (name == "documents.save_document") Validate(args.GetProperty("document"), schema.GetProperty("inputSchema").GetProperty("properties").GetProperty("document"));
        var data = await page.ExecuteDocumentMcp(name, args, cancel);
        return new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(data, McpServer.Json) } }, structuredContent = data, isError = false };
    }
    /// <summary>拒绝未知字段、缺失参数和错误类型，避免局部更新误清空数据。</summary>
    private static void Validate(JsonElement args, JsonElement schema)
    {
        if (args.ValueKind != JsonValueKind.Object) throw new ArgumentException("参数必须为对象。");
        var properties = schema.GetProperty("properties");
        foreach (var field in args.EnumerateObject())
        {
            if (!properties.TryGetProperty(field.Name, out var definition)) throw new ArgumentException("未知字段：" + field.Name);
            bool valid = definition.GetProperty("type").GetString() switch { "string" => field.Value.ValueKind == JsonValueKind.String, "integer" => field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetInt32(out _), "object" => field.Value.ValueKind == JsonValueKind.Object, "array" => field.Value.ValueKind == JsonValueKind.Array && field.Value.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object), _ => false };
            if (!valid) throw new ArgumentException("参数类型错误：" + field.Name);
        }
        if (schema.TryGetProperty("required", out var required)) foreach (var field in required.EnumerateArray()) if (!args.TryGetProperty(field.GetString()!, out _)) throw new ArgumentException("缺少参数：" + field.GetString());
    }
}
