using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>UI 控件图像、文字、层级和画布属性编辑。</summary>
public partial class UiDesignPage
{
    /// <summary>多边形当前顶点选择。</summary>
    private OptionButton _pointIndex = null!;
    /// <summary>多边形米制局部顶点坐标。</summary>
    private SpinBox _pointX = null!, _pointY = null!;
    /// <summary>添加绑定控件数值的属性框。</summary>
    private void NodeNumber(VBoxContainer fields, string key, string title, double min, double max, Action<UiDesignNode, double> write, string suffix = " m", double step = .01)
    {
        var number = Number(min, max, suffix); number.Step = step; _numbers[key] = number; Field(fields, title, number);
        number.ValueChanged += value => { if (!_syncing && InspectedNode() is { } node) Change(() => write(node, value)); };
    }
    /// <summary>添加绑定控件颜色的属性框。</summary>
    private void NodeColor(VBoxContainer fields, string key, string title, Action<UiDesignNode, string> write)
    {
        var color = ColorField(fields, title); _colors[key] = color;
        color.PopupClosed += () => { if (!_syncing && InspectedNode() is { } node) Change(() => write(node, "#" + color.Color.ToHtml())); };
    }
    /// <summary>建立本地化的颜色输入。</summary>
    private static ColorPickerButton ColorField(VBoxContainer fields, string title)
    {
        var color = new ColorPickerButton { EditAlpha = true, CustomMinimumSize = new Vector2(80, 30) }; Field(fields, title, color); UiLocalization.ConfigureColorPicker(color); return color;
    }
    /// <summary>创建图片适应模式选择。</summary>
    private static OptionButton FitOptions() { var options = new OptionButton(); options.AddItem("等比适应"); options.AddItem("等比裁切"); options.AddItem("拉伸填满"); return options; }
    /// <summary>图片模式映射到下拉索引。</summary>
    private static int FitIndex(string fit) => fit == "cover" ? 1 : fit == "stretch" ? 2 : 0;
    /// <summary>下拉索引映射到图片模式。</summary>
    private static string FitValue(int index) => index == 1 ? "cover" : index == 2 ? "stretch" : "contain";
    /// <summary>建立完整的单控件属性页。</summary>
    private void BuildNodeInspector(VBoxContainer fields)
    {
        _selectionTitle = Label("选择一个控件编辑属性", 15); _selectionTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart; fields.AddChild(_selectionTitle);
        _nodeFields = new VBoxContainer(); fields.AddChild(_nodeFields);
        _name = new LineEdit(); Field(_nodeFields, "控件名称", _name);
        void ApplyName() { if (!_syncing && InspectedNode() is { } n && _name.Text.Trim() is { Length: > 0 } name && n.Name != name) Change(() => n.Name = name); }
        _name.TextSubmitted += _ => ApplyName(); _name.FocusExited += ApplyName;
        _parent = new OptionButton(); Field(_nodeFields, "归属于控件（保持画布位置）", _parent);
        _parent.ItemSelected += i => { if (!_syncing && Canvas.Screen is { } screen && InspectedNode() is { } n && i >= 0 && i < _parentIds.Count) Try(() => Change(() => UiDesignEditing.Reparent(screen.Nodes, n, _parentIds[(int)i]))); };
        _visible = new CheckBox { Text = "显示控件与子控件" }; _nodeFields.AddChild(_visible); _visible.Toggled += v => { if (!_syncing && InspectedNode() is { } n) Change(() => n.Visible = v); };
        _locked = new CheckBox { Text = "锁定画布操作" }; _nodeFields.AddChild(_locked); _locked.Toggled += v => { if (!_syncing && InspectedNode() is { } n) Change(() => n.Locked = v); };
        NodeNumber(_nodeFields, "x", "相对 X", -100000, 100000, (n, v) => n.X = v);
        NodeNumber(_nodeFields, "y", "相对 Y", -100000, 100000, (n, v) => n.Y = v);
        NodeNumber(_nodeFields, "w", "宽度", .01, 10000, (n, v) => n.Width = v);
        NodeNumber(_nodeFields, "h", "高度", .01, 10000, (n, v) => n.Height = v);
        NodeNumber(_nodeFields, "rotation", "旋转（绕左上角）", -36000, 36000, (n, v) => n.Rotation = v, " °");
        NodeNumber(_nodeFields, "opacity", "不透明度（子控件继承）", 0, 1, (n, v) => n.Opacity = v, "");
        NodeColor(_nodeFields, "fill", "填充 / 图像调色", (n, v) => n.Fill = v);
        NodeColor(_nodeFields, "stroke", "描边颜色", (n, v) => n.Stroke = v);
        NodeNumber(_nodeFields, "strokeWidth", "描边宽度", 0, 100, (n, v) => n.StrokeWidth = v);
        _imageFields = new VBoxContainer(); _nodeFields.AddChild(_imageFields); _imageFields.AddChild(new HSeparator());
        _imagePath = Label("未设置图片", 12); _imageFields.AddChild(_imagePath);
        var imageActions = new HFlowContainer(); _imageFields.AddChild(imageActions);
        imageActions.AddChild(Button("选择图片", () => { if (InspectedNode() is { } node) ChooseAsset(false, relative => Change(() => node.Image = relative)); }));
        imageActions.AddChild(Button("清除图片", () => { if (InspectedNode() is { } node) Change(() => node.Image = ""); }));
        imageActions.AddChild(Button("原图比例", () => { if (InspectedNode() is { } node && Canvas.Assets.Texture(node.Image) is { } texture) Change(() => node.Height = Math.Clamp(node.Width * texture.GetHeight() / texture.GetWidth(), .01, 10000)); }));
        _imageFit = FitOptions(); Field(_imageFields, "图像绘制方式", _imageFit); _imageFit.ItemSelected += i => { if (!_syncing && InspectedNode() is { } n) Change(() => n.ImageFit = FitValue((int)i)); };
        _textFields = new VBoxContainer(); _nodeFields.AddChild(_textFields); _textFields.AddChild(new HSeparator());
        _text = new TextEdit { CustomMinimumSize = new Vector2(0, 90), WrapMode = TextEdit.LineWrappingMode.Boundary }; Field(_textFields, "文字内容", _text);
        _text.FocusExited += () => { if (!_syncing && InspectedNode() is { } node && node.Text != _text.Text) Change(() => node.Text = _text.Text); };
        _fontPath = Label("继承画布字体", 12); _textFields.AddChild(_fontPath);
        var fonts = new HFlowContainer(); _textFields.AddChild(fonts);
        fonts.AddChild(Button("选择字体", () => { if (InspectedNode() is { } node) ChooseAsset(true, relative => Change(() => node.Font = relative)); }));
        fonts.AddChild(Button("继承画布字体", () => { if (InspectedNode() is { } node) Change(() => node.Font = ""); }));
        NodeNumber(_textFields, "fontSize", "字体大小", 1, 512, (n, v) => n.FontSize = (int)v, " px", 1);
        NodeColor(_textFields, "textColor", "文字颜色", (n, v) => n.TextColor = v);
        NodeNumber(_textFields, "outlineSize", "文字描边", 0, 32, (n, v) => n.OutlineSize = (int)v, " px", 1);
        NodeColor(_textFields, "outlineColor", "文字描边颜色", (n, v) => n.OutlineColor = v);
        _alignment = new OptionButton(); foreach (var title in new[] { "左对齐", "居中", "右对齐" }) _alignment.AddItem(title); Field(_textFields, "文字对齐", _alignment);
        _alignment.ItemSelected += i => { if (!_syncing && InspectedNode() is { } n) Change(() => n.Alignment = (int)i); };
        _pointFields = new VBoxContainer(); _nodeFields.AddChild(_pointFields); _pointFields.AddChild(new HSeparator());
        _pointIndex = new OptionButton(); Field(_pointFields, "多边形顶点", _pointIndex); _pointIndex.ItemSelected += _ => LoadPoint();
        _pointX = Number(0, 10000); _pointY = Number(0, 10000); Field(_pointFields, "顶点局部 X", _pointX); Field(_pointFields, "顶点局部 Y", _pointY);
        _pointX.ValueChanged += _ => ApplyPoint(); _pointY.ValueChanged += _ => ApplyPoint();
        _pointFields.AddChild(Button("插入下一顶点", () => { if (InspectedNode() is { } n && _pointIndex.Selected >= 0) Change(() => { int i = _pointIndex.Selected; var a = n.Points[i]; var b = n.Points[(i + 1) % n.Points.Count]; n.Points.Insert(i + 1, new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2 }); }); }));
        _pointFields.AddChild(Button("删除当前顶点", () => { if (InspectedNode() is { } n && n.Points.Count > 3 && _pointIndex.Selected >= 0) Change(() => n.Points.RemoveAt(_pointIndex.Selected)); }));
    }
    /// <summary>同步控件属性及可用父级，排除自身和全部后代。</summary>
    private void LoadNodeInspector(UiDesignNode n)
    {
        _name.Text = n.Name; _visible.ButtonPressed = n.Visible; _locked.ButtonPressed = n.Locked;
        var values = new Dictionary<string, double> { ["x"] = n.X, ["y"] = n.Y, ["w"] = n.Width, ["h"] = n.Height, ["rotation"] = n.Rotation, ["opacity"] = n.Opacity, ["strokeWidth"] = n.StrokeWidth, ["fontSize"] = n.FontSize, ["outlineSize"] = n.OutlineSize };
        foreach (var (key, value) in values) _numbers[key].Value = value;
        _colors["fill"].Color = new Color(n.Fill); _colors["stroke"].Color = new Color(n.Stroke); _colors["textColor"].Color = new Color(n.TextColor); _colors["outlineColor"].Color = new Color(n.OutlineColor);
        _parent.Clear(); _parentIds.Clear(); _parent.AddItem("画布根级"); _parentIds.Add("");
        if (Canvas.Screen is { } s)
        {
            var excluded = UiDesignEditing.Subtree(s.Nodes, n.Id).Select(node => node.Id).ToHashSet();
            foreach (var candidate in UiDesignCanvas.PaintOrder(s.Nodes).Where(node => !excluded.Contains(node.Id))) { _parent.AddItem(candidate.Name + "（" + UiDesignEditing.KindName(candidate.Kind) + "）"); _parentIds.Add(candidate.Id); }
        }
        _parent.Select(Math.Max(0, _parentIds.IndexOf(n.ParentId))); _imageFields.Visible = n.Kind == "image"; _textFields.Visible = n.Kind is "text" or "button"; _pointFields.Visible = n.Kind == "polygon";
        _imagePath.Text = n.Image == "" ? "未设置图片" : "已设置图片"; _imagePath.TooltipText = n.Image; _imageFit.Select(FitIndex(n.ImageFit));
        _text.Text = n.Text; _fontPath.Text = n.Font == "" ? "继承画布字体" : "已设置独立字体"; _fontPath.TooltipText = n.Font; _alignment.Select(n.Alignment);
        int point = Math.Max(0, _pointIndex.Selected); _pointIndex.Clear(); for (int i = 0; i < n.Points.Count; i++) _pointIndex.AddItem("顶点 " + (i + 1));
        if (n.Points.Count > 0) _pointIndex.Select(Math.Min(point, n.Points.Count - 1)); LoadPoint();
    }
    /// <summary>将当前顶点从归一化坐标转换为米制显示。</summary>
    private void LoadPoint()
    {
        if (InspectedNode() is not { } n || _pointIndex.Selected < 0 || _pointIndex.Selected >= n.Points.Count) return;
        bool syncing = _syncing; _syncing = true; var p = n.Points[_pointIndex.Selected]; _pointX.MaxValue = n.Width; _pointY.MaxValue = n.Height; _pointX.Value = p[0] * n.Width; _pointY.Value = p[1] * n.Height; _syncing = syncing;
    }
    /// <summary>修改当前顶点而不改变控件外框尺寸。</summary>
    private void ApplyPoint()
    {
        if (_syncing || InspectedNode() is not { } n || _pointIndex.Selected < 0 || _pointIndex.Selected >= n.Points.Count) return;
        Change(() => n.Points[_pointIndex.Selected] = new[] { _pointX.Value / n.Width, _pointY.Value / n.Height });
    }
    /// <summary>建立画布尺寸、背景图及全局字体设置。</summary>
    private void BuildScreenInspector(VBoxContainer fields)
    {
        fields.AddChild(Label("画布设置", 17)); _screenName = new LineEdit(); Field(fields, "UI 名称", _screenName);
        void ApplyName() { if (!_syncing && Canvas.Screen is { } s && _screenName.Text.Trim() is { Length: > 0 } name && name != s.Name) Change(() => s.Name = name); }
        _screenName.FocusExited += ApplyName; _screenName.TextSubmitted += _ => ApplyName();
        _screenWidth = Number(.01, 10000); _screenHeight = Number(.01, 10000); Field(fields, "画布宽度", _screenWidth); Field(fields, "画布高度", _screenHeight);
        _screenWidth.ValueChanged += v => { if (!_syncing && Canvas.Screen is { } s) Change(() => s.Width = v); };
        _screenHeight.ValueChanged += v => { if (!_syncing && Canvas.Screen is { } s) Change(() => s.Height = v); };
        fields.AddChild(Label("100 px/m；19.20 × 10.80 m 对应 1920 × 1080 px。", 12));
        _backgroundColor = ColorField(fields, "背景颜色（支持透明）"); _backgroundColor.PopupClosed += () => { if (!_syncing && Canvas.Screen is { } s) Change(() => s.BackgroundColor = "#" + _backgroundColor.Color.ToHtml()); };
        _backgroundPath = Label("无背景图片", 12); fields.AddChild(_backgroundPath);
        var background = new HFlowContainer(); fields.AddChild(background);
        background.AddChild(Button("选择背景图", () => { if (Canvas.Screen is { } s) ChooseAsset(false, relative => Change(() => s.BackgroundImage = relative)); }));
        background.AddChild(Button("移除背景图", () => { if (Canvas.Screen is { } s) Change(() => s.BackgroundImage = ""); }));
        _backgroundFit = FitOptions(); Field(fields, "背景图绘制方式", _backgroundFit); _backgroundFit.ItemSelected += i => { if (!_syncing && Canvas.Screen is { } s) Change(() => s.BackgroundFit = FitValue((int)i)); };
        fields.AddChild(new HSeparator()); _screenFontPath = Label("默认字体", 12); fields.AddChild(_screenFontPath);
        fields.AddChild(Button("设置画布字体", () => { if (Canvas.Screen is { } s) ChooseAsset(true, relative => Change(() => s.Font = relative)); }));
        fields.AddChild(Button("恢复默认字体", () => { if (Canvas.Screen is { } s) Change(() => s.Font = ""); }));
        fields.AddChild(Button("重新读取素材", () => { Canvas.Assets.Clear(); Canvas.Sync(); Report("已重新读取素材并刷新画布。"); }));
        var guide = Label("子控件随父控件一起移动、旋转、隐藏和调整透明度。父级宽高只改变自身外框，不拉伸子控件。\n\n预设为独立快照，插入后可继续编辑；修改实例不影响其他 UI。更新预设请以新名称保存。", 12); guide.AutowrapMode = TextServer.AutowrapMode.WordSmart; fields.AddChild(guide);
    }
}
