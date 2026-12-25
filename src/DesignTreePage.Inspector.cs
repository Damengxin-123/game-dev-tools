using Godot;
using System;
using System.Linq;

namespace GameDevTools;

/// <summary>原生节点的外观与贴靠画布右侧的属性面板。</summary>
public partial class DesignTreePage
{
    /// <summary>按行显示输入和输出，槽位序号与同侧引脚索引一致。</summary>
    private void UpdateNode(DesignTreeNode node)
    {
        var visual = _visuals[node.Id];
        int rows = Math.Max(node.Inputs.Count, node.Outputs.Count);
        while (visual.GetChildCount() > rows)
        {
            int last = visual.GetChildCount() - 1;
            visual.ClearSlot(last);
            var row = visual.GetChild(last); visual.RemoveChild(row); row.QueueFree();
        }
        while (visual.GetChildCount() < rows)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 26) };
            row.AddThemeConstantOverride("separation", 12);
            foreach (var side in new[] { HorizontalAlignment.Left, HorizontalAlignment.Right })
            {
                var label = Text("", 13);
                label.HorizontalAlignment = side; label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                row.AddChild(label);
            }
            visual.AddChild(row);
        }
        var red = new Color("ef343f");
        for (int i = 0; i < rows; i++)
        {
            bool left = i < node.Inputs.Count, right = i < node.Outputs.Count;
            var row = visual.GetChild<HBoxContainer>(i);
            row.GetChild<Label>(0).Visible = left; row.GetChild<Label>(1).Visible = right;
            visual.SetSlot(i, left, 0, red, right, 0, red, null, null, false);
        }
        UpdateLabels(node);
        PaintNode(node);
        visual.ResetSize();
    }

    /// <summary>原地修改标题、引脚文字和长名称提示，不触碰端口或连线。</summary>
    private void UpdateLabels(DesignTreeNode node)
    {
        var visual = _visuals[node.Id];
        visual.Title = node.Title.Length == 0 ? "未命名节点" : node.Title;
        visual.GetTitlebarHBox().GetChild<Label>(0).TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        visual.TooltipText = string.Join("\n", new[] { visual.Title, string.Join(" · ", node.Inputs), string.Join(" · ", node.Outputs) }.Where(s => s.Length > 0));
        for (int i = 0; i < node.Inputs.Count; i++) visual.GetChild(i).GetChild<Label>(0).Text = node.Inputs[i];
        for (int i = 0; i < node.Outputs.Count; i++) visual.GetChild(i).GetChild<Label>(1).Text = node.Outputs[i];
    }

    /// <summary>标题栏使用用户指定的颜色，自动选择对比度更高的文字；选中时保留原色。</summary>
    private void PaintNode(DesignTreeNode node)
    {
        var visual = _visuals[node.Id];
        if (!visual.HasThemeStyleboxOverride("titlebar"))
        {
            foreach (bool selected in new[] { false, true })
            {
                var panel = Box("ffffff", selected ? "ed3544" : "b9cce4");
                panel.CornerRadiusTopLeft = panel.CornerRadiusTopRight = 0;
                panel.BorderWidthTop = 0; panel.BorderWidthBottom = panel.BorderWidthLeft = panel.BorderWidthRight = selected ? 2 : 1;
                panel.ContentMarginLeft = panel.ContentMarginRight = 18;
                visual.AddThemeStyleboxOverride(selected ? "panel_selected" : "panel", panel);
                var bar = new StyleBoxFlat
                {
                    CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, ContentMarginLeft = 14, ContentMarginRight = 14,
                    ContentMarginTop = 7, ContentMarginBottom = 7, BorderColor = new Color("ed3544"),
                    BorderWidthTop = selected ? 2 : 0, BorderWidthLeft = selected ? 2 : 0, BorderWidthRight = selected ? 2 : 0
                };
                visual.AddThemeStyleboxOverride(selected ? "titlebar_selected" : "titlebar", bar);
            }
        }
        var color = new Color(node.Color);
        ((StyleBoxFlat)visual.GetThemeStylebox("titlebar")).BgColor = color;
        ((StyleBoxFlat)visual.GetThemeStylebox("titlebar_selected")).BgColor = color;
        var ink = color.SrgbToLinear().Luminance > .179f ? Colors.Black : Colors.White;
        visual.GetTitlebarHBox().GetChild<Label>(0).AddThemeColorOverride("font_color", ink);
    }

    /// <summary>连续输入和选色只预览，回车、失焦、保存或切换目标时合并为一次历史。</summary>
    private void PreviewEdit()
    {
        if (_editing) return;
        _editing = true; RefreshState();
    }

    /// <summary>提交当前字段的编辑并同步连线名称。</summary>
    private void FinishEdit()
    {
        if (!_editing) return;
        Edited(false); RefreshConnections();
    }

    /// <summary>创建实时更新画布名称的单行编辑框。</summary>
    private LineEdit NameField(DesignTreeNode node, string initial, string hint, Action<string> assign)
    {
        var edit = new LineEdit { Text = initial, PlaceholderText = hint, TooltipText = hint, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        edit.TextChanged += value => { assign(value); UpdateLabels(node); PreviewEdit(); };
        edit.FocusExited += FinishEdit;
        edit.TextSubmitted += _ => FinishEdit();
        return edit;
    }

    /// <summary>选择改变时更新右侧面板，取消选择后返回图说明。</summary>
    private void RenderInspector()
    {
        if (_fields == null) return;
        _connections = null; _editing = false;
        Clear(_fields); _details.ScrollVertical = 0;
        var doc = Session.Document;
        if (doc == null) return;
        var node = doc.Nodes.FirstOrDefault(n => n.Id == _selected);
        if (node == null)
        {
            _selected = "";
            _fields.AddChild(Text("图说明", 16));
            var description = new TextEdit { Text = doc.Description, PlaceholderText = "记录这个流程的用途…", CustomMinimumSize = new Vector2(0, 112), WrapMode = TextEdit.LineWrappingMode.Boundary };
            _fields.AddChild(description);
            description.TextChanged += () => { doc.Description = description.Text; PreviewEdit(); };
            description.FocusExited += FinishEdit;
            var hint = Text("选中节点，在这里编辑节点名称、颜色和引脚。", 13);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart; _fields.AddChild(hint);
            return;
        }
        _fields.AddChild(Text("节点属性", 16));
        _fields.AddChild(Text("节点名称", 13));
        _fields.AddChild(NameField(node, node.Title, "节点名称", value => node.Title = value));

        var row = new HBoxContainer(); _fields.AddChild(row);
        var caption = Text("节点颜色", 13); caption.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(caption);
        var picker = new ColorPickerButton { Color = new Color(node.Color), EditAlpha = false, CustomMinimumSize = new Vector2(90, 28), TooltipText = "更改节点标题栏颜色" };
        picker.PickerCreated += () => UiLocalization.ConfigureColorPicker(picker);
        row.AddChild(picker);
        picker.ColorChanged += color => { node.Color = "#" + color.ToHtml(false).ToUpperInvariant(); PaintNode(node); PreviewEdit(); };
        picker.PopupClosed += FinishEdit;
        AddPins(node, true); AddPins(node, false);
        _connections = new VBoxContainer(); _fields.AddChild(_connections); RefreshConnections();
    }

    /// <summary>引脚数量支持直接输入或微调；仅调整同侧末尾的行，不重建正在编辑的数量框。</summary>
    private void AddPins(DesignTreeNode node, bool input)
    {
        var pins = input ? node.Inputs : node.Outputs;
        string side = input ? "输入" : "输出";
        _fields.AddChild(new HSeparator());
        var header = new HBoxContainer(); _fields.AddChild(header);
        var title = Text(side + "引脚", 14); title.SizeFlagsHorizontal = SizeFlags.ExpandFill; header.AddChild(title);
        var count = new SpinBox { MinValue = 0, MaxValue = DesignTreeRules.MaxPins, Step = 1, Value = pins.Count, CustomMinimumSize = new Vector2(90, 0), UpdateOnTextChanged = false };
        header.AddChild(count);
        count.TooltipText = count.GetLineEdit().TooltipText = "减少数量会移除末尾引脚及其连线，可撤销";
        var list = new VBoxContainer(); _fields.AddChild(list);
        // 每一行使用稳定的零基索引，同时向用户显示从一开始的编号。
        void SyncRows()
        {
            while (list.GetChildCount() > pins.Count)
            {
                var row = list.GetChild(list.GetChildCount() - 1); list.RemoveChild(row); row.QueueFree();
            }
            while (list.GetChildCount() < pins.Count)
            {
                int i = list.GetChildCount();
                var row = new HBoxContainer(); list.AddChild(row);
                var number = Text((i + 1).ToString("D2"), 12); number.CustomMinimumSize = new Vector2(24, 0); row.AddChild(number);
                row.AddChild(NameField(node, pins[i], $"{side}引脚 {i + 1} 名称", name => pins[i] = name));
            }
        }
        SyncRows();
        count.ValueChanged += v =>
        {
            var doc = Session.Document;
            if (doc == null || !doc.Nodes.Contains(node) || pins.Count == (int)v) return;
            FinishEdit();
            var removed = doc.Edges.Where(e => input ? e.To == node.Id && e.Input >= v : e.From == node.Id && e.Output >= v).ToArray();
            foreach (var edge in removed)
                _graph.DisconnectNode(_visuals[edge.From].Name, edge.Output, _visuals[edge.To].Name, edge.Input);
            doc.ResizePins(node.Id, input, (int)v);
            UpdateNode(node); SyncRows(); Edited(false); RefreshConnections();
            if (removed.Length > 0) Report($"已断开 {removed.Length} 条连线。撤销可恢复引脚和连线。");
        };
    }

    /// <summary>显示每条连线的两端，支持定位节点和单独断线。</summary>
    private void RefreshConnections()
    {
        var doc = Session.Document;
        if (_connections == null || doc == null) return;
        Clear(_connections);
        var edges = doc.Edges.Where(e => e.From == _selected || e.To == _selected).ToArray();
        if (edges.Length == 0) return;
        var nodes = doc.Nodes.ToDictionary(n => n.Id);
        _connections.AddChild(new HSeparator()); _connections.AddChild(Text($"连线  ·  {edges.Length}", 14));
        foreach (var edge in edges)
        {
            var a = nodes[edge.From]; var b = nodes[edge.To]; bool outgoing = edge.From == _selected;
            var other = outgoing ? b : a;
            string label = outgoing ? $"{a.Outputs[edge.Output]} → {b.Title}" : $"{a.Title} → {b.Inputs[edge.Input]}";
            string endpoints = $"{a.Title} · 输出 {edge.Output + 1} {a.Outputs[edge.Output]} → {b.Title} · 输入 {edge.Input + 1} {b.Inputs[edge.Input]}";
            var row = new HBoxContainer(); _connections.AddChild(row);
            var locate = Button(label, () =>
            {
                SelectNode(other.Id);
                var visual = _visuals[other.Id];
                _graph.ScrollOffset = (visual.PositionOffset + visual.Size * .5f) * _graph.Zoom - _graph.Size * .5f;
            });
            locate.ClipText = true; locate.SizeFlagsHorizontal = SizeFlags.ExpandFill; locate.TooltipText = endpoints; row.AddChild(locate);
            var disconnect = Button("断开", () => ConnectVisual(_visuals[a.Id].Name, edge.Output, _visuals[b.Id].Name, edge.Input, true));
            disconnect.TooltipText = endpoints; row.AddChild(disconnect);
        }
    }
}
