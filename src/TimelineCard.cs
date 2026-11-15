using Godot;
using System;

namespace GameDevTools;

/// <summary>可复用的时间内容卡片，标题拖动布局，正文和日期直接原生编辑。</summary>
public partial class TimelineCard : PanelContainer
{
    /// <summary>所属时间画布。</summary>
    public TimelineCanvas Canvas { get; set; } = null!;
    /// <summary>稳定条目标识，历史恢复后重新查找文档对象。</summary>
    public string EntryId { get; set; } = "";
    /// <summary>标题拖动区域。</summary>
    private Label _header = null!;
    /// <summary>归档名称输入。</summary>
    private LineEdit _name = null!;
    /// <summary>起止年份输入。</summary>
    private SpinBox _start = null!, _end = null!;
    /// <summary>时间范围结束输入所在行。</summary>
    private HBoxContainer _endRow = null!;
    /// <summary>时代纪年文本。</summary>
    private Label _era = null!;
    /// <summary>背景设定说明输入。</summary>
    private TextEdit _description = null!;
    /// <summary>时代颜色输入。</summary>
    private ColorPickerButton _color = null!;
    /// <summary>未选中时显示的归档名称。</summary>
    private Label _title = null!;
    /// <summary>未选中时显示的设定摘要。</summary>
    private Label _preview = null!;
    /// <summary>展开当前卡片的编辑按钮。</summary>
    private Button _edit = null!;
    /// <summary>展开状态变化时才重新计算卡片最小尺寸。</summary>
    private bool _expanded;
    /// <summary>未选中时复用的边框样式。</summary>
    private StyleBoxFlat _normalFrame = null!;
    /// <summary>选中时复用的红色边框样式。</summary>
    private StyleBoxFlat _selectedFrame = null!;
    /// <summary>刷新过程中禁止信号回写。</summary>
    private bool _syncing;

    /// <summary>构建卡片一次，后续编辑、平移和缩放均复用控件。</summary>
    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(270, 0); Size = new Vector2(270, 0);
        _normalFrame = Frame("b9cfe5"); _selectedFrame = Frame("ef343f");
        var column = new VBoxContainer(); AddChild(column);
        _header = new Label { Text = "拖动卡片", MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.Drag, CustomMinimumSize = new Vector2(0, 24) }; UiTheme.SetColor(_header, "font_color", new Color("315ee7")); column.AddChild(_header);
        _header.GuiInput += input => { if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) { Canvas.BeginCardDrag(EntryId); _header.AcceptEvent(); } };
        _title = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(250, 0), MaxLinesVisible = 2 }; _title.AddThemeFontSizeOverride("font_size", 16); column.AddChild(_title);
        _name = new LineEdit { PlaceholderText = "时间点归档名称" }; column.AddChild(_name);
        _name.TextChanged += value => { if (!_syncing && Canvas.Entry(EntryId) is { } e) { e.Name = value; Canvas.NotifyDraft(); } };
        _name.FocusExited += () => { if (Canvas.Entry(EntryId) is { } e && string.IsNullOrWhiteSpace(e.Name)) e.Name = "未命名"; Canvas.CommitEdit(); };
        _start = DateField(column, "年份"); _end = DateField(column, "结束", true);
        _start.ValueChanged += value => ChangeDate(value, false); _end.ValueChanged += value => ChangeDate(value, true);
        _era = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(250, 0) }; _era.AddThemeFontSizeOverride("font_size", 12); UiTheme.SetColor(_era, "font_color", new Color("426786")); column.AddChild(_era);
        _description = new TextEdit { PlaceholderText = "设定描述：这一年／这段时间发生了什么？", CustomMinimumSize = new Vector2(250, 70), WrapMode = TextEdit.LineWrappingMode.Boundary }; column.AddChild(_description);
        _description.TextChanged += () => { if (!_syncing && Canvas.Entry(EntryId) is { } e) { e.Description = _description.Text; Canvas.NotifyDraft(); } }; _description.FocusExited += Canvas.CommitEdit;
        _preview = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(250, 0), MaxLinesVisible = 3, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }; _preview.AddThemeFontSizeOverride("font_size", 12); column.AddChild(_preview);
        _color = new ColorPickerButton { Text = "时代轴颜色", CustomMinimumSize = new Vector2(0, 30), EditAlpha = false }; column.AddChild(_color); UiLocalization.ConfigureColorPicker(_color);
        _color.ColorChanged += value => { if (!_syncing && Canvas.Entry(EntryId) is { } e) { e.Color = value.ToHtml(false); Canvas.RefreshVisuals(); Canvas.NotifyDraft(); } }; _color.PopupClosed += Canvas.CommitEdit;
        _edit = new Button { Text = "编辑卡片" }; column.AddChild(_edit); _edit.Pressed += () => { Canvas.Flush(); Canvas.Select(EntryId, true); };
        Sync();
    }

    /// <summary>添加中文标签及双精度故事年份输入。</summary>
    private SpinBox DateField(VBoxContainer parent, string label, bool ending = false)
    {
        var row = new HBoxContainer(); parent.AddChild(row); if (ending) _endRow = row;
        row.AddChild(new Label { Text = label + "（年）", CustomMinimumSize = new Vector2(65, 0) });
        var spin = new DecimalSpinBox { MinValue = -2 * TimelineDocument.Limit, MaxValue = 2 * TimelineDocument.Limit, Step = .01, SizeFlagsHorizontal = SizeFlags.ExpandFill, UpdateOnTextChanged = false }; row.AddChild(spin); spin.GetLineEdit().FocusExited += Canvas.CommitEdit; return spin;
    }

    /// <summary>直接修改卡片年份，非法区间保持原日期并给出提示。</summary>
    private void ChangeDate(double value, bool ending)
    {
        if (_syncing || Canvas.Entry(EntryId) is not { } e || Canvas.Document is not { } doc) return;
        try { doc.SetDates(e, ending ? e.Start : value + doc.ZeroYear, ending ? value + doc.ZeroYear : e.End); Canvas.CommitEdit(); }
        catch (Exception error) { Canvas.ShowMessage(error.Message); Sync(); }
    }

    /// <summary>提交数值框中尚未失焦的输入，保存前确保使用用户刚输入的值。</summary>
    public void Flush() { if (_start.GetLineEdit().HasFocus()) _start.Apply(); if (_end.GetLineEdit().HasFocus()) _end.Apply(); }

    /// <summary>仅同步变化的卡片内容，正在输入的文本保留光标。</summary>
    public void Sync()
    {
        if (_edit == null || Canvas.Entry(EntryId) is not { } e || Canvas.Document is not { } doc) return;
        _syncing = true;
        try
        {
            _header.Text = (e.Kind == "era" ? "时代" : e.Kind == "period" ? "时间段" : "时间点") + " · 拖动此处移动卡片";
            if (!_name.HasFocus()) _name.Text = e.Name;
            if (!_description.HasFocus()) _description.Text = e.Description;
            if (!_start.GetLineEdit().HasFocus()) _start.Value = e.Start - doc.ZeroYear;
            if (!_end.GetLineEdit().HasFocus()) _end.Value = e.End - doc.ZeroYear;
            bool expanded = Canvas.Selected == EntryId;
            _title.Text = e.Name; _preview.Text = e.Description.Length == 0 ? "暂无设定描述" : e.Description;
            _title.Visible = !expanded; _preview.Visible = !expanded; _edit.Visible = !expanded;
            _name.Visible = expanded; _description.Visible = expanded; _start.GetParent<Control>().Visible = expanded;
            _endRow.Visible = expanded && e.Kind != "point"; _color.Visible = expanded && e.Kind == "era";
            if (_color.Color != new Color(e.Color)) _color.Color = new Color(e.Color);
            _era.Text = doc.Dates(e); TooltipText = e.Name + "\n" + doc.Dates(e) + "\n" + e.Description;
            AddThemeStyleboxOverride("panel", expanded ? _selectedFrame : _normalFrame);
            if (_expanded != expanded) { _expanded = expanded; ResetSize(); }
        }
        finally { _syncing = false; }
    }

    /// <summary>初始化可复用边框，不在鼠标移动时重新分配样式资源。</summary>
    private static StyleBoxFlat Frame(string border) => UiTheme.Track(new StyleBoxFlat { BgColor = Colors.White, BorderColor = new Color(border), BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 8 });
}
