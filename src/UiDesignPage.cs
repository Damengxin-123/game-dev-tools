using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>UI 设计独立页面：界面目录、控件层级、绘制画布、属性和组合预设。</summary>
public partial class UiDesignPage : VBoxContainer
{
    /// <summary>当前项目的 UI 设计会话。</summary>
    public UiDesignSession Session { get; private set; } = new();
    /// <summary>独立 UI 绘制画布。</summary>
    public UiDesignCanvas Canvas { get; private set; } = null!;
    /// <summary>未保存修改或未完成图形。</summary>
    public bool Dirty => Session.Dirty || (Canvas?.Interacting ?? false) || HasPendingFields;
    /// <summary>尚未失焦提交的文字也参与切页和项目保护。</summary>
    private bool HasPendingFields => _name != null && ((InspectedNode() is { } n && ((_textFields.Visible && n.Text != _text.Text) || (n.Name != _name.Text.Trim() && _name.Text.Trim() != ""))) || (Canvas.Screen is { } s && _screenName != null && s.Name != _screenName.Text.Trim() && _screenName.Text.Trim() != ""));
    /// <summary>保护项目切换时尚未完成的画布操作和文件弹窗。</summary>
    public bool HasModalInteraction => Canvas.Interacting || _afterGuard != null || GetChildren().OfType<Window>().Any(w => w.Visible && w.Exclusive);
    /// <summary>当前项目名称。</summary>
    private string _project = "";
    /// <summary>刷新控件期间屏蔽回写。</summary>
    private bool _syncing;
    /// <summary>页面标题及状态。</summary>
    private Label _heading = null!, _status = null!, _selectionTitle = null!, _resolution = null!;
    /// <summary>界面和预设目录。</summary>
    private ItemList _screens = null!, _presets = null!;
    /// <summary>控件层级树。</summary>
    private Tree _tree = null!;
    /// <summary>稳定标识到树项的映射。</summary>
    private readonly Dictionary<string, TreeItem> _treeItems = new();
    /// <summary>绘制工具按钮。</summary>
    private readonly Dictionary<string, Button> _tools = new();
    /// <summary>属性编辑对应的控件标识。</summary>
    private string _inspected = "";
    /// <summary>名称和文字编辑。</summary>
    private LineEdit _name = null!;
    /// <summary>支持换行的文字内容。</summary>
    private TextEdit _text = null!;
    /// <summary>控件数值属性。</summary>
    private readonly Dictionary<string, SpinBox> _numbers = new();
    /// <summary>控件颜色属性。</summary>
    private readonly Dictionary<string, ColorPickerButton> _colors = new();
    /// <summary>控件父级、图像适应和文字对齐。</summary>
    private OptionButton _parent = null!, _imageFit = null!, _alignment = null!;
    /// <summary>父级下拉条目对应的标识。</summary>
    private readonly List<string> _parentIds = new();
    /// <summary>显示和锁定开关。</summary>
    private CheckBox _visible = null!, _locked = null!;
    /// <summary>按控件类型显示的属性区域。</summary>
    private VBoxContainer _nodeFields = null!, _imageFields = null!, _textFields = null!, _pointFields = null!;
    /// <summary>当前图片和字体的可读信息。</summary>
    private Label _imagePath = null!, _fontPath = null!;
    /// <summary>画布名称、尺寸和背景属性。</summary>
    private LineEdit _screenName = null!;
    /// <summary>画布宽高输入。</summary>
    private SpinBox _screenWidth = null!, _screenHeight = null!;
    /// <summary>背景颜色及背景适应方式。</summary>
    private ColorPickerButton _backgroundColor = null!;
    /// <summary>背景图片适应方式。</summary>
    private OptionButton _backgroundFit = null!;
    /// <summary>背景图片及默认字体信息。</summary>
    private Label _backgroundPath = null!, _screenFontPath = null!;
    /// <summary>未保存保护对话框。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>保护完成后的待执行操作。</summary>
    private Action? _afterGuard;
    /// <summary>图片、字体和导出选择器。</summary>
    private FileDialog _imageDialog = null!, _fontDialog = null!, _exportDialog = null!;
    /// <summary>文件选择完成后使用的固定目标，避免切换选择造成误写。</summary>
    private Action<string>? _assetChosen;

    /// <summary>建立和关卡页面相似的三栏原生编辑界面。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        _heading = Label("UI 设计 · 请先打开游戏设计项目", 20); AddChild(_heading);
        var body = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body);
        var browser = new VBoxContainer { CustomMinimumSize = new Vector2(195, 0) }; body.AddChild(Panel(browser)); BuildBrowser(browser);
        var editor = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(editor);
        var tools = new HFlowContainer(); editor.AddChild(tools);
        foreach (string kind in new[] { "select", "image", "rect", "ellipse", "line", "polygon", "text", "button" })
        {
            string id = kind; var button = Button(kind == "select" ? "选择" : UiDesignEditing.KindName(kind), () => { Canvas.SetTool(id); RefreshTools(); }); button.ToggleMode = true; tools.AddChild(button); _tools[kind] = button;
        }
        var actions = new HFlowContainer(); editor.AddChild(actions);
        actions.AddChild(Button("保存", () => Save())); actions.AddChild(Button("撤销", () => History(false))); actions.AddChild(Button("重做", () => History(true)));
        actions.AddChild(Button("适配画布", () => Canvas.Fit())); actions.AddChild(Button("导出 PNG", () => { Flush(); if (Canvas.Screen != null) { _exportDialog.CurrentFile = GameProject.ValidName(Canvas.Screen.Name) + ".png"; _exportDialog.PopupCenteredRatio(.7f); } }));
        var grid = new CheckBox { Text = "网格", ButtonPressed = true }; actions.AddChild(grid); grid.Toggled += v => { Canvas.Grid = v; Canvas.Redraw(); };
        var snap = new CheckBox { Text = "吸附 0.10 m", ButtonPressed = true }; actions.AddChild(snap); snap.Toggled += v => Canvas.Snap = v;
        var preview = new CheckBox { Text = "预览" }; actions.AddChild(preview); preview.Toggled += v => { Canvas.Cancel(); Canvas.Preview = v; Canvas.Redraw(); };
        var work = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; editor.AddChild(work);
        Canvas = new UiDesignCanvas { Session = Session, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; work.AddChild(Canvas);
        Canvas.Changed += Refresh; Canvas.SelectionChanged += RefreshSelection; Canvas.Message += Report;
        var tabs = new TabContainer { CustomMinimumSize = new Vector2(255, 0) }; work.AddChild(tabs);
        BuildNodeInspector(InspectorTab(tabs, "控件")); BuildScreenInspector(InspectorTab(tabs, "画布"));
        _resolution = Label("尺寸以米保存，设计分辨率按 100 px/m 换算。", 12); AddChild(_resolution);
        _status = Label("左键拖画 · 多边形逐点绘制 / Enter 完成 · Shift 多选 · 中键平移 · 滚轮缩放 · 红色手柄编辑", 12); _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; AddChild(_status);
        BuildDialogs(); Refresh();
    }
    /// <summary>创建中文标签。</summary>
    private static Label Label(string value, int size = 14) { var label = new Label { Text = value }; label.AddThemeFontSizeOverride("font_size", size); return label; }
    /// <summary>创建捕获可恢复错误的操作按钮。</summary>
    private Button Button(string title, Action action) { var button = new Button { Text = title }; button.Pressed += () => Try(action); return button; }
    /// <summary>创建主题面板。</summary>
    private static PanelContainer Panel(Control child) { var panel = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; panel.AddChild(child); return panel; }
    /// <summary>创建允许纵向滚动的属性页。</summary>
    private static VBoxContainer InspectorTab(TabContainer tabs, string name)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; tabs.AddChild(scroll);
        var fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(225, 0) }; scroll.AddChild(fields); return fields;
    }
    /// <summary>增加有中文名称的属性输入。</summary>
    private static void Field(VBoxContainer box, string title, Control input) { box.AddChild(Label(title, 12)); box.AddChild(input); }
    /// <summary>创建两位小数的数值框。</summary>
    private static SpinBox Number(double min, double max, string suffix = " m") => new DecimalSpinBox { MinValue = min, MaxValue = max, Step = .01, Suffix = suffix, UpdateOnTextChanged = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    /// <summary>建立界面目录、可多选层级和预设列表。</summary>
    private void BuildBrowser(VBoxContainer browser)
    {
        browser.AddChild(Label("UI 界面", 17));
        var screens = new HFlowContainer(); browser.AddChild(screens); screens.AddChild(Button("新建", NewScreen)); screens.AddChild(Button("复制", DuplicateScreen)); screens.AddChild(Button("删除", DeleteScreen));
        _screens = new ItemList { CustomMinimumSize = new Vector2(180, 95) }; browser.AddChild(_screens);
        _screens.ItemSelected += index => { if (!_syncing && Session.Document is { } doc && index < doc.Screens.Count) { Flush(); Canvas.ScreenId = doc.Screens[(int)index].Id; Canvas.Select(Array.Empty<string>()); Refresh(); Canvas.Fit(); } };
        browser.AddChild(Label("控件层级 · 同级由底到顶", 15));
        _tree = new Tree { HideRoot = true, SelectMode = Tree.SelectModeEnum.Multi, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(180, 160) }; browser.AddChild(_tree);
        _tree.MultiSelected += (_, _, _) => { if (_syncing) return; var ids = new List<string>(); for (var item = _tree.GetNextSelected(null); item != null; item = _tree.GetNextSelected(item)) ids.Add(item.GetMetadata(0).AsString()); Canvas.Select(ids); };
        var hierarchy = new HFlowContainer(); browser.AddChild(hierarchy);
        hierarchy.AddChild(Button("组合", GroupSelection)); hierarchy.AddChild(Button("解除组合", Ungroup)); hierarchy.AddChild(Button("移出父级", Detach));
        hierarchy.AddChild(Button("上移", () => Reorder(1))); hierarchy.AddChild(Button("下移", () => Reorder(-1))); hierarchy.AddChild(Button("复制控件", DuplicateSelection)); hierarchy.AddChild(Button("删除控件", DeleteSelection));
        browser.AddChild(new HSeparator()); browser.AddChild(Label("预设控件 · 项目共享", 15));
        _presets = new ItemList { CustomMinimumSize = new Vector2(180, 90) }; browser.AddChild(_presets); _presets.ItemActivated += _ => InsertPreset();
        var presets = new HFlowContainer(); browser.AddChild(presets); presets.AddChild(Button("保存为预设", SavePreset)); presets.AddChild(Button("插入", InsertPreset)); presets.AddChild(Button("重命名", RenamePreset)); presets.AddChild(Button("删除", DeletePreset));
    }
    /// <summary>绑定候选项目会话，加载成功后才释放旧会话。</summary>
    public void Bind(UiDesignSession session, string project)
    {
        Canvas.Cancel(); Session.Dispose(); Session = session; Canvas.Session = session; Canvas.Assets.Session = session; Canvas.Assets.Clear(); _project = project;
        Canvas.ScreenId = session.Document?.Screens.FirstOrDefault()?.Id ?? ""; Canvas.Select(Array.Empty<string>()); Refresh(); Canvas.Fit();
    }
    /// <summary>读取当前单选控件。</summary>
    private UiDesignNode? SelectedNode() => Canvas.Selection.Count == 1 ? Canvas.Screen?.Nodes.FirstOrDefault(n => Canvas.Selection.Contains(n.Id)) : null;
    /// <summary>获取属性面板绑定的控件，避免刷新时写入其他选择。</summary>
    private UiDesignNode? InspectedNode() => Canvas.Screen?.Nodes.FirstOrDefault(n => n.Id == _inspected);
    /// <summary>显示当前页面状态。</summary>
    private void Report(string text) { if (_status != null) { _status.Text = text; _status.TooltipText = text; } }
    /// <summary>捕获错误并保留草稿。</summary>
    private void Try(Action action) { try { action(); } catch (Exception error) { Report(error.Message); } }
    /// <summary>提交一次完整属性或层级编辑。</summary>
    private void Change(Action action) { if (_syncing || Session.Document == null) return; Canvas.Cancel(); action(); Session.Commit(); Refresh(); }
    /// <summary>将焦点内尚未提交的文字和数值写回后完成拖动，未完成多边形要求用户完成或取消。</summary>
    private void Flush()
    {
        var owner = GetViewport().GuiGetFocusOwner();
        if (owner is LineEdit line && line.GetParent() is SpinBox number) number.Apply();
        if (owner != null && IsAncestorOf(owner)) owner.ReleaseFocus();
        Canvas.Finish();
        if (Canvas.Interacting) throw new InvalidOperationException("请先按 Enter 完成多边形，或按 Esc 取消绘制。");
    }
    /// <summary>刷新目录、当前画布和属性，保留层级树折叠状态。</summary>
    public void Refresh()
    {
        if (Canvas == null || _heading == null || _screenName == null) return; _syncing = true;
        _heading.Text = "UI 设计 · " + (_project == "" ? "请先打开游戏设计项目" : _project) + (Session.Dirty ? "  •" : "");
        var screens = Session.Document?.Screens ?? new();
        if (!screens.Any(s => s.Id == Canvas.ScreenId)) Canvas.ScreenId = screens.FirstOrDefault()?.Id ?? "";
        _screens.Clear(); foreach (var s in screens) { _screens.AddItem(s.Name); if (s.Id == Canvas.ScreenId) _screens.Select(_screens.ItemCount - 1); }
        int presetIndex = _presets.GetSelectedItems().FirstOrDefault(-1);
        string selectedPreset = presetIndex >= 0 && presetIndex < (Session.Document?.Presets.Count ?? 0) ? Session.Document!.Presets[presetIndex].Id : "";
        _presets.Clear(); foreach (var p in Session.Document?.Presets ?? new()) { _presets.AddItem(p.Name); if (p.Id == selectedPreset) _presets.Select(_presets.ItemCount - 1); }
        var collapsed = _treeItems.Where(p => GodotObject.IsInstanceValid(p.Value) && p.Value.Collapsed).Select(p => p.Key).ToHashSet(); _tree.Clear(); _treeItems.Clear(); var root = _tree.CreateItem();
        if (Canvas.Screen is { } screen)
        {
            foreach (var n in UiDesignCanvas.PaintOrder(screen.Nodes))
            {
                var item = _tree.CreateItem(_treeItems.GetValueOrDefault(n.ParentId, root)); _treeItems[n.Id] = item; item.SetMetadata(0, n.Id);
                item.SetText(0, (n.Visible ? "" : "[隐藏] ") + (n.Locked ? "[锁定] " : "") + n.Name); item.SetTooltipText(0, UiDesignEditing.KindName(n.Kind) + " · " + n.Name); item.Collapsed = collapsed.Contains(n.Id); if (Canvas.Selection.Contains(n.Id)) item.Select(0);
            }
            _screenName.Text = screen.Name; _screenWidth.Value = screen.Width; _screenHeight.Value = screen.Height; _backgroundColor.Color = new Color(screen.BackgroundColor); _backgroundFit.Select(FitIndex(screen.BackgroundFit));
            _backgroundPath.Text = screen.BackgroundImage == "" ? "无背景图片" : "已设置背景图片"; _backgroundPath.TooltipText = screen.BackgroundImage; _screenFontPath.Text = screen.Font == "" ? "默认字体" : "已设置画布字体"; _screenFontPath.TooltipText = screen.Font;
            _resolution.Text = $"画布 {screen.Width:F2} × {screen.Height:F2} m  ·  设计分辨率 {Math.Round(screen.Width * 100):F0} × {Math.Round(screen.Height * 100):F0} px  ·  子控件坐标相对于父控件";
        }
        else { _screenName.Text = ""; _resolution.Text = "新建 UI 界面后开始绘制。尺寸以米保存，100 px/m 换算设计分辨率。"; }
        _syncing = false; Canvas.Sync(); RefreshSelection(); RefreshTools();
    }
    /// <summary>只同步选择和属性，不重建目录或正式画布。</summary>
    private void RefreshSelection()
    {
        if (_nodeFields == null) return; _syncing = true; _tree.DeselectAll(); foreach (string id in Canvas.Selection) if (_treeItems.TryGetValue(id, out var item)) item.Select(0);
        var node = SelectedNode(); _inspected = node?.Id ?? ""; _nodeFields.Visible = node != null;
        _selectionTitle.Text = node == null ? Canvas.Selection.Count > 1 ? $"已选中 {Canvas.Selection.Count} 个控件，可组合或批量移动" : "选择一个控件编辑属性" : UiDesignEditing.KindName(node.Kind) + " · " + node.Name;
        if (node != null) LoadNodeInspector(node);
        _syncing = false;
    }
    /// <summary>同步绘图工具状态。</summary>
    private void RefreshTools() { foreach (var (id, button) in _tools) button.ButtonPressed = id == Canvas.Tool; }
    /// <summary>新建当前项目中的独立 UI 界面。</summary>
    private void NewScreen()
    {
        if (Session.Document == null) { Report("请先在项目管理中创建或打开游戏项目。"); return; }
        AskName("新建 UI 界面", "新界面", name => Change(() => { var screen = new UiDesignScreen { Name = name }; Session.Document.Screens.Add(screen); Canvas.ScreenId = screen.Id; Canvas.Selection.Clear(); }));
    }
    /// <summary>复制整个界面并生成独立控件标识。</summary>
    private void DuplicateScreen()
    {
        Flush(); if (Canvas.Screen is not { } source) return;
        AskName("复制 UI 界面", source.Name + "副本", name => Change(() =>
        {
            var copy = System.Text.Json.JsonSerializer.Deserialize<UiDesignScreen>(System.Text.Json.JsonSerializer.Serialize(source, LevelDocument.Options), LevelDocument.Options)!;
            copy.Id = Guid.NewGuid().ToString("N"); copy.Name = name; copy.Nodes = source.Nodes.Where(n => n.ParentId == "").SelectMany(n => UiDesignEditing.CloneTree(source.Nodes, n.Id)).ToList(); Session.Document!.Screens.Add(copy); Canvas.ScreenId = copy.Id; Canvas.Selection.Clear();
        }));
    }
    /// <summary>确认后删除界面，支持撤销。</summary>
    private void DeleteScreen()
    {
        if (Canvas.Screen is not { } screen) return; Confirm("删除 UI 界面“" + screen.Name + "”？可通过撤销恢复。", () => Change(() => { Session.Document!.Screens.Remove(screen); Canvas.ScreenId = ""; Canvas.Selection.Clear(); }));
    }
    /// <summary>创建一个保留世界位置的组合控件。</summary>
    public void GroupSelection() => Change(() => { if (Canvas.Screen is not { } s) return; var group = UiDesignEditing.Group(s.Nodes, Canvas.Selection, "组合控件"); Canvas.Selection.Clear(); Canvas.Selection.Add(group.Id); });
    /// <summary>解除组合并将子控件提升到原父级，保持绘制顺序和世界位置。</summary>
    private void Ungroup() => Change(() =>
    {
        if (Canvas.Screen is not { } s || SelectedNode() is not { Kind: "group" } group) { Report("请先选择一个组合控件。"); return; }
        var children = s.Nodes.Where(n => n.ParentId == group.Id).ToArray(); int index = s.Nodes.IndexOf(group);
        foreach (var child in children) { UiDesignEditing.Reparent(s.Nodes, child, group.ParentId); s.Nodes.Remove(child); }
        s.Nodes.Remove(group); s.Nodes.InsertRange(index, children); Canvas.Selection.Clear(); Canvas.Selection.UnionWith(children.Select(n => n.Id));
    });
    /// <summary>将选中控件移到根级，保留世界位置。</summary>
    private void Detach() => Change(() => { if (Canvas.Screen is { } s) foreach (var n in UiDesignEditing.Roots(s.Nodes, Canvas.Selection)) UiDesignEditing.Reparent(s.Nodes, n, ""); });
    /// <summary>调整同级前后叠放顺序。</summary>
    private void Reorder(int direction) => Change(() =>
    {
        if (Canvas.Screen is not { } s || SelectedNode() is not { } node) return;
        var siblings = s.Nodes.Where(n => n.ParentId == node.ParentId).ToList(); int target = siblings.IndexOf(node) + direction; if (target < 0 || target >= siblings.Count) return;
        int first = s.Nodes.IndexOf(node), second = s.Nodes.IndexOf(siblings[target]); (s.Nodes[first], s.Nodes[second]) = (s.Nodes[second], s.Nodes[first]);
    });
    /// <summary>复制选中控件及后代，并保持原父级。</summary>
    private void DuplicateSelection() => Change(() =>
    {
        if (Canvas.Screen is not { } s) return; var roots = UiDesignEditing.Roots(s.Nodes, Canvas.Selection); Canvas.Selection.Clear();
        foreach (var root in roots) { var copies = UiDesignEditing.CloneTree(s.Nodes, root.Id); var copy = copies.Single(n => n.ParentId == ""); copy.ParentId = root.ParentId; copy.X += .20; copy.Y += .20; copy.Name += "副本"; s.Nodes.AddRange(copies); Canvas.Selection.Add(copy.Id); }
    });
    /// <summary>删除选择及其完整子树，操作可撤销。</summary>
    private void DeleteSelection() => Change(() => { if (Canvas.Screen is not { } s) return; var ids = UiDesignEditing.Roots(s.Nodes, Canvas.Selection).SelectMany(n => UiDesignEditing.Subtree(s.Nodes, n.Id)).Select(n => n.Id).ToHashSet(); s.Nodes.RemoveAll(n => ids.Contains(n.Id)); Canvas.Selection.Clear(); });
    /// <summary>把所选根控件及后代登记为项目共享预设。</summary>
    private void SavePreset()
    {
        Flush(); if (Canvas.Screen is not { } screen || SelectedNode() is not { } node) { Report("请先选择一个根控件；多个控件请先组合。"); return; }
        AskName("保存为预设控件", node.Name, name => Change(() => { if (Session.Document!.Presets.Any(p => p.Name == name)) throw new InvalidOperationException("已有同名预设，请使用其他名称。"); Session.Document.Presets.Add(UiDesignEditing.MakePreset(screen, node, name)); Report("已保存组合预设，可在其他 UI 中插入；实例独立编辑。"); }));
    }
    /// <summary>读取目录中选中的预设。</summary>
    private UiDesignPreset? SelectedPreset() { int index = _presets.GetSelectedItems().FirstOrDefault(-1); return index >= 0 && index < (Session.Document?.Presets.Count ?? 0) ? Session.Document!.Presets[index] : null; }
    /// <summary>将预设以独立实例插入当前 UI 可视区域。</summary>
    private void InsertPreset() => Change(() =>
    {
        if (Canvas.Screen is not { } s || SelectedPreset() is not { } preset) { Report("请先选择界面和一个预设控件。"); return; }
        var root = preset.Nodes.Single(n => n.ParentId == ""); var at = Canvas.ToWorld(Canvas.Size / 2) - new Vector2((float)root.Width, (float)root.Height) / 2;
        var instance = UiDesignEditing.Instantiate(s, preset, at); Canvas.Selection.Clear(); Canvas.Selection.Add(instance.Id);
    });
    /// <summary>修改预设名称，不影响已插入实例。</summary>
    private void RenamePreset() { if (SelectedPreset() is { } preset) AskName("重命名预设", preset.Name, name => Change(() => { if (Session.Document!.Presets.Any(p => p.Id != preset.Id && p.Name == name)) throw new InvalidOperationException("已有同名预设。"); preset.Name = name; })); }
    /// <summary>确认删除预设，已插入实例保持独立。</summary>
    private void DeletePreset() { if (SelectedPreset() is { } preset) Confirm("删除预设“" + preset.Name + "”？已插入的实例仍保留。", () => Change(() => Session.Document!.Presets.Remove(preset))); }
    /// <summary>保存当前项目 UI 数据，失败不离开页面。</summary>
    public bool Save()
    {
        try { if (Session.Document == null) throw new InvalidOperationException("请先打开游戏设计项目。"); Flush(); Session.Save(); Refresh(); Report("已保存 UI 设计和共享预设。"); return true; } catch (Exception error) { Report(error.Message); return false; }
    }
    /// <summary>撤销重做并恢复当前界面和有效选择。</summary>
    internal void History(bool redo) { Canvas.Cancel(); Session.History(redo); Refresh(); }
    /// <summary>离开页面、切换项目或退出前保护 UI 草稿。</summary>
    public void Guard(Action next)
    {
        Try(() => { Flush(); if (!Session.Dirty) { next(); return; } _afterGuard = next; _unsaved.PopupCentered(new Vector2I(520, 190)); });
    }
    /// <summary>继续已确认的操作。</summary>
    private void ContinueGuard() { var next = _afterGuard; _afterGuard = null; next?.Invoke(); }
    /// <summary>处理当前页面的保存、复制、组合和历史快捷键。</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!(key.CtrlPressed || key.MetaPressed)) return false;
        if (key.Keycode == Key.S) Save(); else if (key.Keycode == Key.Z) History(key.ShiftPressed); else if (key.Keycode == Key.Y) History(true); else if (key.Keycode == Key.D) DuplicateSelection(); else if (key.Keycode == Key.G) GroupSelection(); else if (key.Keycode == Key.N) NewScreen(); else return false; return true;
    }
    /// <summary>删除键只在画布或层级树拥有焦点时生效。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (IsVisibleInTree() && input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Delete } && (Canvas.HasFocus() || _tree.HasFocus())) { Try(DeleteSelection); GetViewport().SetInputAsHandled(); }
    }
    /// <summary>退出时释放 UI 文件锁。</summary>
    public override void _ExitTree() => Session.Dispose();
}
