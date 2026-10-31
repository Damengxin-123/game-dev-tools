using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GameDevTools;

/// <summary>与游戏引擎无关的设计树节点，标识和配置独立于画布布局。</summary>
public sealed class DesignTreeNode
{
    /// <summary>跨保存和移动保持不变的节点标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>由设计工具定义的节点类型。</summary>
    public string Type { get; set; } = "dialogue";
    /// <summary>用户填写的中文名称。</summary>
    public string Title { get; set; } = "新节点";
    /// <summary>图编辑器中的横向像素位置，不是世界长度。</summary>
    public double X { get; set; }
    /// <summary>图编辑器中的纵向像素位置，不是世界长度。</summary>
    public double Y { get; set; }
    /// <summary>显示或执行的同级排列序号，较小的值优先。</summary>
    public int Order { get; set; }
    /// <summary>稳定子节点引用，实际执行顺序由排列序号和标识确定。</summary>
    public List<string> Children { get; set; } = new();
    /// <summary>当前类型的业务参数，保留扩展字段。</summary>
    public JsonObject Parameters { get; set; } = new();
    /// <summary>保留未来版本添加的节点字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extensions { get; set; }
}

/// <summary>本地优先的行为树和交互树文档，不引用任何引擎资产。</summary>
public sealed class DesignTreeDocument
{
    /// <summary>独立格式标识。</summary>
    public string Format { get; set; } = "GameDevTools.DesignTree";
    /// <summary>当前可读取的格式版本。</summary>
    public int Version { get; set; } = 1;
    /// <summary>行为树为 behavior，交互树为 interaction。</summary>
    public string Kind { get; set; } = "behavior";
    /// <summary>树的持久标识，分类和重命名不改变此值。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>树的中文名称。</summary>
    public string Title { get; set; } = "新行为树";
    /// <summary>设计用途和补充说明。</summary>
    public string Description { get; set; } = "";
    /// <summary>整棵树的共享配置。</summary>
    public JsonObject Settings { get; set; } = new();
    /// <summary>节点和连线的唯一真源。</summary>
    public List<DesignTreeNode> Nodes { get; set; } = new();
    /// <summary>保留未来适配器添加的扩展信息。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extensions { get; set; }
    /// <summary>使用现有项目的 UTF-8 JSON 约定。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);
    /// <summary>读取并检查文档结构；允许业务配置未完成的设计草稿。</summary>
    public static DesignTreeDocument Parse(string json, string kind)
    {
        using var parsed = JsonDocument.Parse(json); var root = parsed.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out _) || !root.TryGetProperty("version", out _) || !root.TryGetProperty("kind", out _) || !root.TryGetProperty("id", out _) || !root.TryGetProperty("nodes", out _)) throw new InvalidDataException("不是完整的本地设计树文件。");
        var doc = JsonSerializer.Deserialize<DesignTreeDocument>(json, LevelDocument.Options) ?? throw new InvalidDataException("树文件为空。");
        if (doc.Format != "GameDevTools.DesignTree" || doc.Version != 1 || doc.Kind != kind || kind is not ("behavior" or "interaction")) throw new InvalidDataException("树文件的格式、版本或功能类型不匹配。");
        if (string.IsNullOrWhiteSpace(doc.Id) || string.IsNullOrWhiteSpace(doc.Title) || doc.Nodes == null || doc.Settings == null || doc.Nodes.Count > 10000) throw new InvalidDataException("树文件缺少标识、名称或配置，或节点数量超过 10000。");
        var ids = new HashSet<string>();
        foreach (var n in doc.Nodes)
            if (n == null || string.IsNullOrEmpty(n.Id) || !ids.Add(n.Id) || n.Parameters == null || n.Children == null || n.Title == null || !double.IsFinite(n.X) || !double.IsFinite(n.Y) || Math.Abs(n.X) > 10000000 || Math.Abs(n.Y) > 10000000 || !DesignTreeRules.Types(kind).Contains(n.Type)) throw new InvalidDataException("树文件存在无效节点、重复标识、未知类型或非法布局。");
        foreach (var n in doc.Nodes)
            if (n.Children.Distinct().Count() != n.Children.Count || n.Children.Any(id => !ids.Contains(id))) throw new InvalidDataException("树文件包含重复或悬空连接。");
        return doc;
    }
    /// <summary>创建只包含固定入口的行为树或可直接浏览的基础交互树。</summary>
    public static DesignTreeDocument Create(string kind, string title)
    {
        var doc = new DesignTreeDocument { Kind = kind, Title = title };
        DesignTreeRules.FillDefaults(doc.Settings, DesignTreeRules.Settings(kind));
        if (kind == "behavior")
        {
            int y = 0; foreach (string type in DesignTreeRules.Entries) { doc.Add(type, 40, y); y += 180; }
        }
        else
        {
            var start = doc.Add("start", 40, 80); var entrance = doc.Add("entrance", 360, 80); var exit = doc.Add("exit", 680, 80);
            start.Children.Add(entrance.Id); entrance.Children.Add(exit.Id);
        }
        return doc;
    }
    /// <summary>按类型创建节点并填入本工具的默认配置。</summary>
    public DesignTreeNode Add(string type, double x, double y)
    {
        if (!DesignTreeRules.Types(Kind).Contains(type)) throw new InvalidOperationException("当前树不支持此节点类型。");
        if (DesignTreeRules.Fixed(type) && Nodes.Any(n => n.Type == type)) throw new InvalidOperationException("固定入口不能重复创建。");
        var node = new DesignTreeNode { Type = type, Title = DesignTreeRules.Label(type), X = x, Y = y, Order = Nodes.Count * 10 };
        DesignTreeRules.FillDefaults(node.Parameters, DesignTreeRules.Fields(type)); Nodes.Add(node); return node;
    }
    /// <summary>校验后添加连接，不改变已有边或排序。</summary>
    public void Connect(string parent, string child)
    {
        string reason = DesignTreeRules.ConnectionError(this, parent, child);
        if (reason != "") throw new InvalidOperationException(reason);
        Nodes.Single(n => n.Id == parent).Children.Add(child);
    }
    /// <summary>删除普通节点并移除引用；固定入口保留。</summary>
    public void Delete(IEnumerable<string> ids)
    {
        var remove = ids.ToHashSet(); remove.RemoveWhere(id => Nodes.Any(n => n.Id == id && DesignTreeRules.Fixed(n.Type)));
        Nodes.RemoveAll(n => remove.Contains(n.Id)); foreach (var n in Nodes) n.Children.RemoveAll(remove.Contains);
    }
}
