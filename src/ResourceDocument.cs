using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GameDevTools;

/// <summary>项目资源的多级分类。</summary>
public sealed class ResourceCategory
{
    /// <summary>稳定分类标识。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>中文分类名称。</summary>
    [JsonRequired] public string Name { get; set; } = "新分类";
    /// <summary>父分类标识，空值代表根目录。</summary>
    [JsonRequired] public string Parent { get; set; } = "";
    /// <summary>保留未知扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>保留原始文件的项目资源记录。</summary>
public sealed class ResourceEntry
{
    /// <summary>资源稳定标识，不随名称和分类改变。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>资源显示名称。</summary>
    [JsonRequired] public string Name { get; set; } = "";
    /// <summary>所属分类标识，空值代表未分类。</summary>
    [JsonRequired] public string Category { get; set; } = "";
    /// <summary>资源用途与备注。</summary>
    public string Description { get; set; } = "";
    /// <summary>资源关键词，以自由文本保存。</summary>
    public string Tags { get; set; } = "";
    /// <summary>导入时的原始文件名，便于识别来源。</summary>
    [JsonRequired] public string OriginalName { get; set; } = "";
    /// <summary>项目内原始文件的相对路径。</summary>
    [JsonRequired] public string File { get; set; } = "";
    /// <summary>缩略图相对路径，非图像资源为空。</summary>
    public string Thumbnail { get; set; } = "";
    /// <summary>文件内容的 SHA256，用于去重。</summary>
    [JsonRequired] public string Hash { get; set; } = "";
    /// <summary>原始文件字节数。</summary>
    [JsonRequired] public long Bytes { get; set; }
    /// <summary>图像像素宽度，非图像为零。</summary>
    public int Width { get; set; }
    /// <summary>图像像素高度，非图像为零。</summary>
    public int Height { get; set; }
    /// <summary>资源是否已移入回收站。</summary>
    public bool Deleted { get; set; }
    /// <summary>保留未知扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>独立的项目资源库索引，原始文件与显示名称分开保存。</summary>
public sealed class ResourceDocument
{
    /// <summary>资源库格式标识。</summary>
    [JsonRequired] public string Format { get; set; } = "GameDevTools.Resources";
    /// <summary>资源库格式版本。</summary>
    [JsonRequired] public int Version { get; set; } = 1;
    /// <summary>全部多级分类。</summary>
    [JsonRequired] public List<ResourceCategory> Categories { get; set; } = new();
    /// <summary>包含回收站的全部资源记录。</summary>
    [JsonRequired] public List<ResourceEntry> Entries { get; set; } = new();
    /// <summary>保留未知扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    /// <summary>序列化为中文可读的 JSON。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);
    /// <summary>验证格式、标识、分类和相对文件路径后读取资源库。</summary>
    public static ResourceDocument Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<ResourceDocument>(json.TrimStart('\uFEFF'), LevelDocument.Options) ?? throw new InvalidDataException("资源库为空。");
        if (doc.Format != "GameDevTools.Resources" || doc.Version != 1 || doc.Categories == null || doc.Entries == null) throw new InvalidDataException("不是受支持的项目资源库。");
        var ids = new HashSet<string>();
        foreach (var folder in doc.Categories)
            if (folder == null || folder.Id == null || !Regex.IsMatch(folder.Id, "^[a-f0-9]{32}$") || !ids.Add(folder.Id) || string.IsNullOrWhiteSpace(folder.Name) || folder.Parent == null) throw new InvalidDataException("资源分类的名称或标识无效。");
        var folders = doc.Categories.ToDictionary(c => c.Id);
        foreach (var folder in doc.Categories)
        {
            var visited = new HashSet<string>(); string id = folder.Id;
            while (id != "") { if (!visited.Add(id) || !folders.TryGetValue(id, out var current)) throw new InvalidDataException("资源分类存在循环或父分类缺失。"); id = current.Parent; }
        }
        if (doc.Categories.GroupBy(c => (c.Parent, c.Name.ToUpperInvariant())).Any(g => g.Count() > 1)) throw new InvalidDataException("同级资源分类重名。");
        foreach (var entry in doc.Entries)
        {
            if (entry == null || entry.Id == null || !Regex.IsMatch(entry.Id, "^[a-f0-9]{32}$") || !ids.Add(entry.Id) || string.IsNullOrWhiteSpace(entry.Name) || entry.Category == null || entry.Category != "" && !folders.ContainsKey(entry.Category) || entry.Description == null || entry.Tags == null || string.IsNullOrWhiteSpace(entry.OriginalName)) throw new InvalidDataException("资源记录的名称、分类或标识无效。");
            if (!Regex.IsMatch(entry.Hash ?? "", "^[a-f0-9]{64}$") || !Regex.IsMatch(entry.File ?? "", "^文件/" + entry.Hash + "\\.[a-z0-9]{1,12}$") || entry.Thumbnail == null || entry.Thumbnail != "" && entry.Thumbnail != "缩略图/" + entry.Hash + ".png" || entry.Bytes is < 0 or > 268435456 || entry.Width is < 0 or > 16384 || entry.Height is < 0 or > 16384 || (long)entry.Width * entry.Height > 32000000) throw new InvalidDataException("资源路径、大小或图像尺寸无效。");
        }
        return doc;
    }
    /// <summary>获取分类完整路径，根目录显示未分类。</summary>
    public string CategoryPath(string id)
    {
        var parts = new List<string>(); var visited = new HashSet<string>();
        while (id != "" && visited.Add(id)) { var folder = Categories.FirstOrDefault(c => c.Id == id); if (folder == null) break; parts.Add(folder.Name); id = folder.Parent; }
        parts.Reverse(); return parts.Count == 0 ? "未分类（根目录）" : string.Join(" / ", parts);
    }
    /// <summary>判断分类是否属于指定祖先，空祖先代表全部资源。</summary>
    public bool Within(string category, string ancestor)
    {
        if (ancestor == "") return true; var visited = new HashSet<string>();
        while (category != "" && visited.Add(category)) { if (category == ancestor) return true; category = Categories.FirstOrDefault(c => c.Id == category)?.Parent ?? ""; }
        return false;
    }
}
