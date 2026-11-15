using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameDevTools;

/// <summary>人物或背景设定的多级分类，使用稳定标识关联父分类。</summary>
public sealed class LoreCategory
{
    /// <summary>分类稳定标识。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>分类名称。</summary>
    [JsonRequired] public string Name { get; set; } = "新分类";
    /// <summary>父分类标识，空字符串代表根目录。</summary>
    [JsonRequired] public string Parent { get; set; } = "";
    /// <summary>保留后续版本的扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>人物设计或背景设定的一条独立文本记录。</summary>
public sealed class LoreEntry
{
    /// <summary>记录稳定标识。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>人物或设定名称。</summary>
    [JsonRequired] public string Name { get; set; } = "新设定";
    /// <summary>所属分类标识，空字符串代表未分类。</summary>
    [JsonRequired] public string Category { get; set; } = "";
    /// <summary>人物类型，例如 NPC、怪物、首领或其他自定义类型。</summary>
    public string Role { get; set; } = "";
    /// <summary>手动填写的人物性别，未填写或旧资料默认为空。</summary>
    public string Gender { get; set; } = "";
    /// <summary>用于快速浏览的简短介绍。</summary>
    public string Summary { get; set; } = "";
    /// <summary>详细设定正文，保留换行。</summary>
    public string Description { get; set; } = "";
    /// <summary>保留后续版本的扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>人物设计和背景设定共用的文本资料格式，两个功能独立持久化。</summary>
public sealed class LoreDocument
{
    /// <summary>文件格式标识。</summary>
    [JsonRequired] public string Format { get; set; } = "GameDevTools.Lore";
    /// <summary>当前格式版本。</summary>
    [JsonRequired] public int Version { get; set; } = 1;
    /// <summary>资料类型，人物为 characters，背景为 background。</summary>
    [JsonRequired] public string Kind { get; set; } = "characters";
    /// <summary>全部分类。</summary>
    [JsonRequired] public List<LoreCategory> Categories { get; set; } = new();
    /// <summary>全部文本记录。</summary>
    [JsonRequired] public List<LoreEntry> Entries { get; set; } = new();
    /// <summary>保留根对象中的扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>获取功能的中文名称，同时拒绝未知功能。</summary>
    public static string Label(string kind) => kind switch { "characters" => "人物设计", "background" => "背景设定", _ => throw new InvalidDataException("未知的设定功能。") };
    /// <summary>序列化为保留中文与换行的 JSON。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);
    /// <summary>解析并验证分类关系及稳定标识，拒绝损坏文件而不覆盖原文。</summary>
    public static LoreDocument Parse(string json, string kind, bool allowDraft = false)
    {
        var doc = JsonSerializer.Deserialize<LoreDocument>(json.TrimStart('\uFEFF'), LevelDocument.Options) ?? throw new InvalidDataException("设定文件为空。");
        if (doc.Format != "GameDevTools.Lore" || doc.Version != 1 || doc.Kind != kind || doc.Categories == null || doc.Entries == null) throw new InvalidDataException("不是受支持的" + Label(kind) + "文件。");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in doc.Categories)
            if (category == null || string.IsNullOrWhiteSpace(category.Id) || !ids.Add(category.Id) || string.IsNullOrWhiteSpace(category.Name) || category.Parent == null) throw new InvalidDataException("设定分类的标识或名称无效。");
        var categories = doc.Categories.ToDictionary(c => c.Id);
        foreach (var category in doc.Categories)
        {
            var ancestors = new HashSet<string>(); string current = category.Id;
            while (current != "")
            {
                if (!ancestors.Add(current) || !categories.TryGetValue(current, out var parent)) throw new InvalidDataException("设定分类存在循环或父分类缺失。");
                current = parent.Parent;
            }
        }
        if (doc.Categories.GroupBy(c => (c.Parent, c.Name)).Any(g => g.Count() > 1)) throw new InvalidDataException("同一分类内存在同名子分类。");
        foreach (var entry in doc.Entries)
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id) || entry.Name == null || !allowDraft && string.IsNullOrWhiteSpace(entry.Name) || entry.Category == null || entry.Category != "" && !categories.ContainsKey(entry.Category) || entry.Role == null || entry.Gender == null || entry.Summary == null || entry.Description == null) throw new InvalidDataException("设定记录的名称、标识、分类或文本无效，请为所有条目填写名称。");
        return doc;
    }

    /// <summary>生成供分类选择器使用的完整中文路径。</summary>
    public string CategoryPath(string id)
    {
        var names = new List<string>(); var visited = new HashSet<string>();
        while (id != "" && visited.Add(id)) { var item = Categories.FirstOrDefault(c => c.Id == id); if (item == null) break; names.Add(item.Name); id = item.Parent; }
        names.Reverse(); return names.Count == 0 ? "未分类（根目录）" : string.Join(" / ", names);
    }
    /// <summary>检查分类能否迁入目标，禁止分类嵌套到自身或后代。</summary>
    public bool CanParent(string category, string parent)
    {
        var visited = new HashSet<string>();
        while (parent != "") { if (parent == category || !visited.Add(parent)) return false; var item = Categories.FirstOrDefault(c => c.Id == parent); if (item == null) return false; parent = item.Parent; }
        return true;
    }
}
