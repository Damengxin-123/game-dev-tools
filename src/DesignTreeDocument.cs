using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameDevTools;

/// <summary>通用节点，名称、颜色和两侧引脚均由用户设置。</summary>
public sealed class DesignTreeNode
{
    /// <summary>移动或重命名后保持不变的节点标识。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>节点标题。</summary>
    [JsonRequired] public string Title { get; set; } = "新节点";
    /// <summary>画布横向像素位置。</summary>
    [JsonRequired] public double X { get; set; }
    /// <summary>画布纵向像素位置。</summary>
    [JsonRequired] public double Y { get; set; }
    /// <summary>用户设置的 RGB 颜色，写为 #RRGGBB。</summary>
    [JsonRequired] public string Color { get; set; } = "#447BD5";
    /// <summary>从上到下的输入引脚名称，索引对应左侧端口。</summary>
    [JsonRequired] public List<string> Inputs { get; set; } = ["输入 1"];
    /// <summary>从上到下的输出引脚名称，索引对应右侧端口。</summary>
    [JsonRequired] public List<string> Outputs { get; set; } = ["输出 1"];
    /// <summary>保留导入的旧配置和未识别字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extensions { get; set; }
}

/// <summary>有向连线，以节点标识和引脚索引定位，重命名任意一端都不影响连接。</summary>
/// <param name="From">起点节点标识。</param>
/// <param name="Output">从零开始的输出引脚序号。</param>
/// <param name="To">终点节点标识。</param>
/// <param name="Input">从零开始的输入引脚序号。</param>
public sealed record DesignTreeEdge([property: JsonRequired] string From, [property: JsonRequired] int Output,
    [property: JsonRequired] string To, [property: JsonRequired] int Input);

/// <summary>通用节点图，保存设计结构与布局，不包含运行时逻辑。</summary>
public sealed class DesignTreeDocument
{
    /// <summary>独立文件格式。</summary>
    [JsonRequired] public string Format { get; set; } = "GameDevTools.NodeGraph";
    /// <summary>当前格式版本。</summary>
    [JsonRequired] public int Version { get; set; } = 1;
    /// <summary>节点图所属功能。</summary>
    [JsonRequired] public string Kind { get; set; } = "graph";
    /// <summary>分类和重命名不会改变的图标识。</summary>
    [JsonRequired] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>节点图名称。</summary>
    [JsonRequired] public string Title { get; set; } = "新节点图";
    /// <summary>设计用途和补充说明。</summary>
    public string Description { get; set; } = "";
    /// <summary>图内全部可编辑节点。</summary>
    [JsonRequired] public List<DesignTreeNode> Nodes { get; set; } = new();
    /// <summary>图内全部有向连线。</summary>
    [JsonRequired] public List<DesignTreeEdge> Edges { get; set; } = new();
    /// <summary>保留导入的旧配置和未识别字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extensions { get; set; }

    /// <summary>生成保存或撤销使用的完整快照。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);

    /// <summary>检查结构和连线完整性，允许空图、分支、汇合与环路。</summary>
    public static DesignTreeDocument Parse(string json, string kind)
    {
        var doc = JsonSerializer.Deserialize<DesignTreeDocument>(json, LevelDocument.Options) ?? throw new InvalidDataException("节点图内容为空。");
        if (doc.Kind != kind) throw new InvalidDataException("文件类型与节点图不匹配。");
        var errors = DesignTreeRules.Validate(doc);
        if (errors.Count > 0) throw new InvalidDataException(errors[0]);
        return doc;
    }

    /// <summary>新图只放置一个普通节点，允许用户移除。</summary>
    public static DesignTreeDocument Create(string kind, string title)
    {
        if (kind != "graph") throw new ArgumentException("无效的节点图类型。");
        var doc = new DesignTreeDocument { Title = title };
        doc.Add(40, 80);
        return doc;
    }

    /// <summary>在指定的画布位置添加普通节点。</summary>
    public DesignTreeNode Add(double x, double y)
    {
        if (Nodes.Count >= DesignTreeRules.MaxNodes) throw new InvalidOperationException("节点数量已达上限。");
        var node = new DesignTreeNode { X = x, Y = y };
        Nodes.Add(node);
        return node;
    }

    /// <summary>在两个引脚之间建立连线，同一引脚可承载多条不同的连线。</summary>
    public void Connect(string from, int output, string to, int input)
    {
        string reason = DesignTreeRules.ConnectionError(this, from, output, to, input);
        if (reason != "") throw new InvalidOperationException(reason);
        Edges.Add(new DesignTreeEdge(from, output, to, input));
    }

    /// <summary>从末尾增减指定侧的引脚，仅移除与删掉的引脚相连的边。</summary>
    public void ResizePins(string id, bool input, int count)
    {
        if (count is < 0 or > DesignTreeRules.MaxPins) throw new ArgumentOutOfRangeException(nameof(count), "引脚数量超出范围。");
        var node = Nodes.Single(n => n.Id == id);
        var pins = input ? node.Inputs : node.Outputs;
        while (pins.Count < count) pins.Add((input ? "输入 " : "输出 ") + (pins.Count + 1));
        if (pins.Count == count) return;
        pins.RemoveRange(count, pins.Count - count);
        Edges.RemoveAll(e => input ? e.To == id && e.Input >= count : e.From == id && e.Output >= count);
    }

    /// <summary>删除选中节点和相连的全部边。</summary>
    public void Delete(IEnumerable<string> ids)
    {
        var remove = ids.ToHashSet();
        Nodes.RemoveAll(n => remove.Contains(n.Id));
        Edges.RemoveAll(e => remove.Contains(e.From) || remove.Contains(e.To));
    }

    /// <summary>在当前图中复制选中节点及内部连线。</summary>
    public List<DesignTreeNode> Duplicate(IEnumerable<string> ids, double dx = 40, double dy = 40) => Paste(this, ids, dx, dy);

    /// <summary>复制选中子图，生成新标识并映射内部连线，支持跨图粘贴。</summary>
    public List<DesignTreeNode> Paste(DesignTreeDocument source, IEnumerable<string> ids, double dx = 40, double dy = 40)
    {
        var selected = ids.ToHashSet();
        var copies = new List<DesignTreeNode>();
        var mapping = new Dictionary<string, string>();
        foreach (var node in source.Nodes.Where(n => selected.Contains(n.Id)))
        {
            var copy = new DesignTreeNode
            {
                Title = node.Title, X = node.X + dx, Y = node.Y + dy, Color = node.Color,
                Inputs = new(node.Inputs), Outputs = new(node.Outputs),
                Extensions = node.Extensions == null ? null : new(node.Extensions)
            };
            copies.Add(copy);
            mapping.Add(node.Id, copy.Id);
        }
        if (Nodes.Count + copies.Count > DesignTreeRules.MaxNodes) throw new InvalidOperationException("粘贴后的节点数量超过上限。");
        var edges = source.Edges.Where(e => mapping.ContainsKey(e.From) && mapping.ContainsKey(e.To))
            .Select(e => e with { From = mapping[e.From], To = mapping[e.To] }).ToList();
        Nodes.AddRange(copies);
        Edges.AddRange(edges);
        return copies;
    }
}
