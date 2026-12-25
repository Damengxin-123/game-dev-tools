using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>通用节点图只检查数据和端口，不限制流程结构。</summary>
public static class DesignTreeRules
{
    /// <summary>单个节点每侧支持的引脚数量。</summary>
    public const int MaxPins = 64;
    /// <summary>单张图支持的节点数量。</summary>
    public const int MaxNodes = 10000;

    /// <summary>判断两端引脚是否存在，名称和节点类型不参与连接判断。</summary>
    private static bool HasPins(DesignTreeNode? from, int output, DesignTreeNode? to, int input) =>
        from != null && output >= 0 && output < from.Outputs.Count && to != null && input >= 0 && input < to.Inputs.Count;

    /// <summary>检查单条待添加的连线；空字符串表示可以连接。</summary>
    public static string ConnectionError(DesignTreeDocument doc, string from, int output, string to, int input)
    {
        if (!HasPins(doc.Nodes.Find(n => n.Id == from), output, doc.Nodes.Find(n => n.Id == to), input))
            return "连线的节点或引脚不存在。";
        return doc.Edges.Contains(new DesignTreeEdge(from, output, to, input)) ? "这两个引脚已连接。" : "";
    }

    /// <summary>检查一侧引脚的数量与名称，允许名称相同或留空。</summary>
    private static bool ValidPins(List<string>? pins) => pins != null && pins.Count <= MaxPins && pins.All(p => p != null);

    /// <summary>校验文件时只建立一次节点索引，返回首个结构错误。</summary>
    public static List<string> Validate(DesignTreeDocument doc)
    {
        if (doc.Format != "GameDevTools.NodeGraph" || doc.Version != 1 || doc.Kind != "graph")
            return ["不支持此节点图的格式、版本或类型。"];
        if (string.IsNullOrWhiteSpace(doc.Id) || string.IsNullOrWhiteSpace(doc.Title) || doc.Description == null || doc.Nodes == null || doc.Edges == null)
            return ["节点图缺少必要字段。"];
        if (doc.Nodes.Count > MaxNodes) return [$"节点数量不能超过 {MaxNodes}。"];

        var nodes = new Dictionary<string, DesignTreeNode>();
        foreach (var n in doc.Nodes)
        {
            if (n == null || string.IsNullOrWhiteSpace(n.Id) || !nodes.TryAdd(n.Id, n) || n.Title == null)
                return ["节点名称或标识无效，或标识重复。"];
            if (!double.IsFinite(n.X) || !double.IsFinite(n.Y) || Math.Abs(n.X) > 10000000 || Math.Abs(n.Y) > 10000000)
                return [$"节点“{n.Title}”的画布坐标无效。"];
            if (n.Color == null || n.Color.Length != 7 || n.Color[0] != '#' || !n.Color.Skip(1).All(char.IsAsciiHexDigit))
                return [$"节点“{n.Title}”的颜色应使用 #RRGGBB 格式。"];
            if (!ValidPins(n.Inputs) || !ValidPins(n.Outputs))
                return [$"节点“{n.Title}”的引脚名称无效或单侧数量超过 {MaxPins}。"];
        }

        var edges = new HashSet<DesignTreeEdge>();
        foreach (var e in doc.Edges)
        {
            if (e == null || e.From == null || e.To == null ||
                !HasPins(nodes.GetValueOrDefault(e.From), e.Output, nodes.GetValueOrDefault(e.To), e.Input))
                return ["连线指向不存在的节点或引脚。"];
            if (!edges.Add(e)) return ["同一对引脚之间有重复连线。"];
        }
        return [];
    }
}
