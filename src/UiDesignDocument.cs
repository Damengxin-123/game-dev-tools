using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>UI 控件的独立设计数据；坐标相对于父控件，以双精度米制保存。</summary>
public sealed class UiDesignNode
{
    /// <summary>稳定控件标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>层级树中的中文名称。</summary>
    public string Name { get; set; } = "图像";
    /// <summary>控件类型：矩形、椭圆、图像、文字、按钮、线、多边形或组合。</summary>
    public string Kind { get; set; } = "image";
    /// <summary>父控件标识，空值表示画布根级。</summary>
    public string ParentId { get; set; } = "";
    /// <summary>相对父控件的米制横坐标。</summary>
    public double X { get; set; }
    /// <summary>相对父控件的米制纵坐标。</summary>
    public double Y { get; set; }
    /// <summary>米制宽度。</summary>
    public double Width { get; set; } = 3.20;
    /// <summary>米制高度。</summary>
    public double Height { get; set; } = 1.20;
    /// <summary>绕控件左上角旋转的角度。</summary>
    public double Rotation { get; set; }
    /// <summary>填充或图像调制颜色，使用 RGBA。</summary>
    public string Fill { get; set; } = "#dbeaffff";
    /// <summary>描边颜色，使用 RGBA。</summary>
    public string Stroke { get; set; } = "#6399dfff";
    /// <summary>米制描边宽度。</summary>
    public double StrokeWidth { get; set; } = .02;
    /// <summary>整体不透明度，子控件继承。</summary>
    public double Opacity { get; set; } = 1;
    /// <summary>控件及子控件的显示开关。</summary>
    public bool Visible { get; set; } = true;
    /// <summary>锁定后禁止画布选择与拖动，仍可通过层级树编辑。</summary>
    public bool Locked { get; set; }
    /// <summary>项目内图片相对路径。</summary>
    public string Image { get; set; } = "";
    /// <summary>图片填充方式：适应、裁切或拉伸。</summary>
    public string ImageFit { get; set; } = "contain";
    /// <summary>文字或按钮标题，支持换行。</summary>
    public string Text { get; set; } = "文字";
    /// <summary>文字颜色，使用 RGBA。</summary>
    public string TextColor { get; set; } = "#23364dff";
    /// <summary>项目内字体相对路径，空值继承画布字体。</summary>
    public string Font { get; set; } = "";
    /// <summary>字体大小，以设计分辨率中的像素计。</summary>
    public int FontSize { get; set; } = 28;
    /// <summary>字体描边颜色。</summary>
    public string OutlineColor { get; set; } = "#ffffffff";
    /// <summary>字体描边的像素宽度。</summary>
    public int OutlineSize { get; set; }
    /// <summary>文字对齐：左、中、右。</summary>
    public int Alignment { get; set; } = 1;
    /// <summary>多边形归一化顶点；调整宽高时保持形状比例。</summary>
    public List<double[]> Points { get; set; } = new();
    /// <summary>生成独立副本。</summary>
    public UiDesignNode Clone() => JsonSerializer.Deserialize<UiDesignNode>(JsonSerializer.Serialize(this, LevelDocument.Options), LevelDocument.Options)!;
}

/// <summary>一份 UI 界面的画布和控件层级。</summary>
public sealed class UiDesignScreen
{
    /// <summary>稳定界面标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>界面名称。</summary>
    public string Name { get; set; } = "新界面";
    /// <summary>米制画布宽度；预览按每米一百像素换算。</summary>
    public double Width { get; set; } = 19.20;
    /// <summary>米制画布高度。</summary>
    public double Height { get; set; } = 10.80;
    /// <summary>画布背景颜色，使用 RGBA。</summary>
    public string BackgroundColor { get; set; } = "#f5f9ffff";
    /// <summary>项目内背景图片相对路径。</summary>
    public string BackgroundImage { get; set; } = "";
    /// <summary>背景图适应方式。</summary>
    public string BackgroundFit { get; set; } = "cover";
    /// <summary>默认字体相对路径。</summary>
    public string Font { get; set; } = "";
    /// <summary>按同级由底到顶保存的全部控件。</summary>
    public List<UiDesignNode> Nodes { get; set; } = new();
}

/// <summary>可插入任意 UI 的组合控件快照，实例拥有独立标识。</summary>
public sealed class UiDesignPreset
{
    /// <summary>预设稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>预设中文名称。</summary>
    public string Name { get; set; } = "组合控件";
    /// <summary>包含根控件和全部后代的完整快照。</summary>
    public List<UiDesignNode> Nodes { get; set; } = new();
}

/// <summary>项目独立 UI 资料库，同时保存多个界面和共享预设。</summary>
public sealed class UiDesignDocument
{
    /// <summary>独立格式标识，不改变关卡文件。</summary>
    public string Format { get; set; } = "GameDevTools.UiDesign";
    /// <summary>格式版本。</summary>
    public int Version { get; set; } = 1;
    /// <summary>项目中的全部 UI 界面。</summary>
    public List<UiDesignScreen> Screens { get; set; } = new();
    /// <summary>项目共享的自定义组合控件。</summary>
    public List<UiDesignPreset> Presets { get; set; } = new();
    /// <summary>序列化为可阅读的 UTF-8 JSON。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);
    /// <summary>解析并验证文档，拒绝循环层级、非法属性及缺失父级。</summary>
    public static UiDesignDocument Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<UiDesignDocument>(json, LevelDocument.Options) ?? throw new InvalidDataException("UI 文档为空。");
        if (doc.Format != "GameDevTools.UiDesign" || doc.Version != 1 || doc.Screens == null || doc.Presets == null) throw new InvalidDataException("不支持的 UI 文档格式。");
        if (doc.Screens.Any(s => s == null) || doc.Presets.Any(p => p == null) || doc.Screens.Select(s => s.Id).Distinct().Count() != doc.Screens.Count || doc.Presets.Select(p => p.Id).Distinct().Count() != doc.Presets.Count) throw new InvalidDataException("界面或预设标识重复。");
        foreach (var s in doc.Screens)
        {
            if (string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Name) || !Dimension(s.Width) || !Dimension(s.Height)) throw new InvalidDataException("界面名称或尺寸无效。");
            CheckColor(s.BackgroundColor); CheckAsset(s.BackgroundImage); CheckAsset(s.Font); CheckFit(s.BackgroundFit); CheckNodes(s.Nodes);
        }
        foreach (var p in doc.Presets)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Name) || p.Nodes == null || p.Nodes.Count(n => n.ParentId == "") != 1) throw new InvalidDataException("预设必须包含一个根控件。");
            CheckNodes(p.Nodes);
        }
        return doc;
    }
    /// <summary>检查有限且合理的米制尺寸。</summary>
    private static bool Dimension(double v) => double.IsFinite(v) && v >= .01 && v <= 10000;
    /// <summary>检查 RGBA 颜色文本。</summary>
    private static void CheckColor(string value) { if (value == null || value.Length != 9 || value[0] != '#' || !value[1..].All(Uri.IsHexDigit)) throw new InvalidDataException("UI 颜色须为 #RRGGBBAA。"); }
    /// <summary>检查项目相对素材路径，防止迁移后引用项目外文件。</summary>
    private static void CheckAsset(string value) { if (value == null || Path.IsPathRooted(value) || value.Split('/', '\\').Any(p => p == "..")) throw new InvalidDataException("UI 素材必须使用项目内相对路径。"); }
    /// <summary>检查图像适应模式。</summary>
    private static void CheckFit(string value) { if (value is not ("contain" or "cover" or "stretch")) throw new InvalidDataException("未知图片填充方式。"); }
    /// <summary>检查控件数据和层级深度。</summary>
    private static void CheckNodes(List<UiDesignNode> nodes)
    {
        if (nodes == null || nodes.Any(n => n == null || string.IsNullOrWhiteSpace(n.Id)) || nodes.Select(n => n.Id).Distinct().Count() != nodes.Count) throw new InvalidDataException("控件标识缺失或重复。");
        var map = nodes.ToDictionary(n => n.Id);
        foreach (var n in nodes)
        {
            if (n.Kind is not ("rect" or "ellipse" or "image" or "text" or "button" or "line" or "polygon" or "group") || string.IsNullOrWhiteSpace(n.Name) || !Dimension(n.Width) || !Dimension(n.Height) || !double.IsFinite(n.X) || !double.IsFinite(n.Y) || Math.Abs(n.X) > 1e7 || Math.Abs(n.Y) > 1e7 || !double.IsFinite(n.Rotation) || Math.Abs(n.Rotation) > 36000 || !double.IsFinite(n.Opacity) || n.Opacity < 0 || n.Opacity > 1 || !double.IsFinite(n.StrokeWidth) || n.StrokeWidth < 0 || n.StrokeWidth > 100 || n.FontSize is < 1 or > 512 || n.OutlineSize is < 0 or > 32 || n.Alignment is < 0 or > 2 || n.Text == null) throw new InvalidDataException("UI 控件属性无效：" + n.Name);
            CheckColor(n.Fill); CheckColor(n.Stroke); CheckColor(n.TextColor); CheckColor(n.OutlineColor); CheckAsset(n.Image); CheckAsset(n.Font); CheckFit(n.ImageFit);
            if (n.Points == null || n.Points.Any(p => p == null || p.Length != 2 || p.Any(v => !double.IsFinite(v) || v < 0 || v > 1)) || (n.Kind == "polygon" && n.Points.Count < 3)) throw new InvalidDataException("多边形顶点无效。");
            var seen = new HashSet<string> { n.Id }; string parent = n.ParentId;
            while (parent != "")
            {
                if (parent == null || !map.TryGetValue(parent, out var ancestor) || !seen.Add(parent) || seen.Count > 64) throw new InvalidDataException("控件层级循环、过深或父控件不存在。");
                parent = ancestor.ParentId;
            }
        }
    }
}

/// <summary>层级与组合操作，统一保持世界位置并为实例生成新标识。</summary>
public static class UiDesignEditing
{
    /// <summary>中文控件类型名称。</summary>
    public static string KindName(string kind) => kind switch { "rect" => "矩形", "ellipse" => "椭圆", "image" => "图像", "text" => "文字", "button" => "按钮", "line" => "直线", "polygon" => "多边形", "group" => "组合", _ => kind };
    /// <summary>获取控件的世界变换。</summary>
    public static Transform2D World(List<UiDesignNode> nodes, UiDesignNode node)
    {
        var local = new Transform2D(Mathf.DegToRad((float)node.Rotation), new Vector2((float)node.X, (float)node.Y));
        return nodes.FirstOrDefault(n => n.Id == node.ParentId) is { } parent ? World(nodes, parent) * local : local;
    }
    /// <summary>读取含自身的全部后代，维持原有绘制顺序。</summary>
    public static List<UiDesignNode> Subtree(List<UiDesignNode> nodes, string id)
    {
        var ids = new HashSet<string> { id }; bool added;
        do { added = false; foreach (var n in nodes) if (ids.Contains(n.ParentId)) added |= ids.Add(n.Id); } while (added);
        return nodes.Where(n => ids.Contains(n.Id)).ToList();
    }
    /// <summary>选择中移除已有祖先的后代，防止重复移动或复制。</summary>
    public static List<UiDesignNode> Roots(List<UiDesignNode> nodes, IEnumerable<string> selection)
    {
        var ids = selection.ToHashSet(); return nodes.Where(n => ids.Contains(n.Id) && !nodes.Any(a => ids.Contains(a.Id) && a.Id != n.Id && Subtree(nodes, a.Id).Any(d => d.Id == n.Id))).ToList();
    }
    /// <summary>更改父级并保持控件世界位置和角度，禁止形成循环。</summary>
    public static void Reparent(List<UiDesignNode> nodes, UiDesignNode node, string parentId)
    {
        if (parentId == node.ParentId) return;
        if (Subtree(nodes, node.Id).Any(n => n.Id == parentId)) throw new InvalidOperationException("不能将控件归属于自身或其子控件。");
        var parent = nodes.FirstOrDefault(n => n.Id == parentId);
        if (parentId != "" && parent == null) throw new InvalidOperationException("目标父控件不存在。");
        var world = World(nodes, node); var local = parent == null ? world : World(nodes, parent).AffineInverse() * world;
        node.ParentId = parentId; node.X = local.Origin.X; node.Y = local.Origin.Y; node.Rotation = Mathf.RadToDeg(local.Rotation);
    }
    /// <summary>把选中控件归入新组合，保留全体世界变换。</summary>
    public static UiDesignNode Group(List<UiDesignNode> nodes, IEnumerable<string> selection, string name)
    {
        var roots = Roots(nodes, selection); if (roots.Count == 0) throw new InvalidOperationException("请先选择需要组合的控件，可按 Shift 多选。");
        string parent = roots.All(n => n.ParentId == roots[0].ParentId) ? roots[0].ParentId : "";
        var bounds = roots.SelectMany(n => Subtree(nodes, n.Id)).SelectMany(n => Corners(nodes, n)).ToArray();
        var min = bounds.Aggregate(new Vector2(float.MaxValue, float.MaxValue), (a, b) => a.Min(b)); var max = bounds.Aggregate(new Vector2(float.MinValue, float.MinValue), (a, b) => a.Max(b));
        var group = new UiDesignNode { Name = name, Kind = "group", X = min.X, Y = min.Y, Width = Math.Max(.01, max.X - min.X), Height = Math.Max(.01, max.Y - min.Y), Fill = "#ffffff00", StrokeWidth = 0 };
        // 新组合先位于根级，再与控件一并归入目标父级。
        nodes.Add(group); foreach (var n in roots) Reparent(nodes, n, group.Id); Reparent(nodes, group, parent); return group;
    }
    /// <summary>获取旋转后的四角。</summary>
    public static Vector2[] Corners(List<UiDesignNode> nodes, UiDesignNode node)
    { var t = World(nodes, node); return new[] { t * Vector2.Zero, t * new Vector2((float)node.Width, 0), t * new Vector2((float)node.Width, (float)node.Height), t * new Vector2(0, (float)node.Height) }; }
    /// <summary>复制一个完整子树，所有标识重新生成。</summary>
    public static List<UiDesignNode> CloneTree(List<UiDesignNode> source, string rootId)
    {
        var copies = Subtree(source, rootId).Select(n => n.Clone()).ToList(); var ids = copies.ToDictionary(n => n.Id, _ => Guid.NewGuid().ToString("N"));
        foreach (var n in copies) { n.ParentId = ids.GetValueOrDefault(n.ParentId, ""); n.Id = ids[n.Id]; } return copies;
    }
    /// <summary>保存组合快照，固化继承字体，避免插入其他界面后样式变化。</summary>
    public static UiDesignPreset MakePreset(UiDesignScreen screen, UiDesignNode root, string name)
    {
        var nodes = CloneTree(screen.Nodes, root.Id); var copy = nodes.Single(n => n.ParentId == ""); copy.X = 0; copy.Y = 0; copy.Rotation = Mathf.RadToDeg(World(screen.Nodes, root).Rotation);
        foreach (var n in nodes) if (n.Font == "") n.Font = screen.Font;
        return new UiDesignPreset { Name = name, Nodes = nodes };
    }
    /// <summary>插入独立的预设实例，之后的修改不影响预设和其他实例。</summary>
    public static UiDesignNode Instantiate(UiDesignScreen screen, UiDesignPreset preset, Vector2 position)
    {
        var nodes = CloneTree(preset.Nodes, preset.Nodes.Single(n => n.ParentId == "").Id); var root = nodes.Single(n => n.ParentId == ""); root.X = position.X; root.Y = position.Y; root.Name = preset.Name; screen.Nodes.AddRange(nodes); return root;
    }
}
