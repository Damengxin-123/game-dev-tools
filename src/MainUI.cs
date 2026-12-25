using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>工具套件主窗口，负责原生界面、工作区切换和启动流程。</summary>
public partial class MainUI : Control
{
    /// <summary>物品配置独立页面。</summary>
    private ItemStudioPage _itemStudio = null!;
    /// <summary>当前关卡会话。</summary>
    private readonly DocumentSession _session = new();
    /// <summary>工作区中的矢量画布。</summary>
    private LevelCanvas _canvas = null!;
    /// <summary>所有功能页面。</summary>
    private readonly Dictionary<string, Control> _pages = new();
    /// <summary>当前页面标识。</summary>
    private string _page = "layout";
    /// <summary>当前工程标题。</summary>
    private Label _title = null!;
    /// <summary>对象列表。</summary>
    private ItemList _objects = null!;
    /// <summary>名称输入。</summary>
    private LineEdit _name = null!;
    /// <summary>预设下拉框。</summary>
    private OptionButton _preset = null!;
    /// <summary>节点下拉框。</summary>
    private OptionButton _vertices = null!;
    /// <summary>填充颜色输入。</summary>
    private ColorPickerButton _fill = null!;
    /// <summary>轮廓颜色输入。</summary>
    private ColorPickerButton _stroke = null!;
    /// <summary>线宽输入。</summary>
    private SpinBox _width = null!;
    /// <summary>点直径输入。</summary>
    private SpinBox _diameter = null!;
    /// <summary>节点横坐标。</summary>
    private SpinBox _x = null!;
    /// <summary>节点纵坐标。</summary>
    private SpinBox _y = null!;
    /// <summary>节点区域。</summary>
    private VBoxContainer _nodeFields = null!;
    /// <summary>属性标题。</summary>
    private Label _selectionTitle = null!;
    /// <summary>防止属性刷新回写。</summary>
    private bool _refreshing;
    /// <summary>绘图设置控件及文档读取函数。</summary>
    private readonly List<(CheckBox Check, Func<DrawingSettings, bool> Read)> _checks = new();
    /// <summary>网格尺寸控件。</summary>
    private SpinBox _gridStep = null!;
    /// <summary>角度步长控件。</summary>
    private SpinBox _angleStep = null!;
    /// <summary>绘图工具按钮。</summary>
    private readonly Dictionary<string, Button> _tools = new();
    /// <summary>打开项目选择器。</summary>
    private FileDialog _openDialog = null!;
    /// <summary>保存项目选择器。</summary>
    private FileDialog _saveDialog = null!;
    /// <summary>导出文件选择器。</summary>
    private FileDialog _exportDialog = null!;
    /// <summary>导出选项窗口。</summary>
    private ConfirmationDialog _exportOptions = null!;
    /// <summary>导出尺寸。</summary>
    private SpinBox _exportWidth = null!;
    /// <summary>是否输出图例。</summary>
    private CheckBox _legend = null!;
    /// <summary>是否使用预设语义命名。</summary>
    private CheckBox _semanticNames = null!;
    /// <summary>当前导出格式。</summary>
    private bool _svg;
    /// <summary>保存成功之后的待执行操作。</summary>
    private Action? _afterSave;
    /// <summary>未保存确认后的待执行操作。</summary>
    private Action? _afterGuard;
    /// <summary>未保存确认窗口。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>最近项目列表容器。</summary>
    private VBoxContainer _recentList = null!;
    /// <summary>工具套件本地设置。</summary>
    private readonly ConfigFile _preferences = new();
    /// <summary>功能页容器。</summary>
    private MarginContainer _workspace = null!;

    /// <summary>创建外壳、业务页面和对话框。</summary>
    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        _selectedCheck = SelectCheck(args);
        UiLocalization.Initialize(); GetTree().NodeAdded += PolishNativeDialog;
        GetTree().AutoAcceptQuit = false; GetWindow().MinSize = new Vector2I(1180, 760);
        _preferences.Load("user://settings.cfg");
        _themeId = NormalizeTheme(_preferences.GetValue("ui", "theme", "champagne").AsString());
        Theme = UiTheme.Load(_themeId, (int)_preferences.GetValue("ui", "font_size", 14));
        _session.Reset(new LevelDocument());
        _background = new ColorRect { Color = UiTheme.Color("background"), MouseFilter = MouseFilterEnum.Ignore }; AddChild(_background); _background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var root = new VBoxContainer(); AddChild(root); root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); root.AddThemeConstantOverride("separation", 0);
        BuildTopMenus(root);
        var shell = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; root.AddChild(shell);
        BuildExplorer(shell); var workbench = BuildWorkbench(shell); BuildWorkspaceTabs(workbench); _workspace = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; workbench.AddChild(_workspace);
        foreach (string edge in new[] { "left", "right", "top", "bottom" }) _workspace.AddThemeConstantOverride("margin_" + edge, 0);
        BuildLayout(); BuildUiDesign(); BuildItems(); BuildDesignTrees(); BuildTimeline(); BuildLore(); BuildResources(); BuildDocuments(); BuildProjects(); BuildHelp(); BuildSettings(); BuildDialogs(); BuildMcp(); Page("empty").AddChild(Text("双击左侧项目文件，在标签页中开始编辑。", 14, "7d8798")); BindExplorer(); ShowPage("layout"); Refresh();
        _canvas.CallDeferred(nameof(LevelCanvas.Fit));
        if (_checking) { _layoutEditor.Visible = true; CallDeferred(nameof(RunChecks)); }
        else
        {
            _layoutEditor.Visible = false; ShowPage("projects");
            string directory = _preferences.GetValue("games", "current", "").AsString();
            if (File.Exists(Path.Combine(directory, GameProject.Manifest))) OpenGame(directory);
            var path = args.FirstOrDefault(a => a.EndsWith(".level.json", StringComparison.OrdinalIgnoreCase));
            if (path != null && _game != null) OpenProject(path);
        }
    }
    /// <summary>创建统一文本控件。</summary>
    private static Label Text(string value, int size = 14, string color = "202938")
    { var label = new Label { Text = value, AutowrapMode = value.Length > 45 ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off }; label.AddThemeFontSizeOverride("font_size", size); UiTheme.SetColor(label, "font_color", new Color(color)); return label; }
    /// <summary>创建原生按钮及点击回调。</summary>
    private static Button Button(string text, Action action, bool primary = false)
    {
        var b = new Button { Text = text, MouseDefaultCursorShape = CursorShape.PointingHand }; b.Pressed += action;
        if (primary) b.ThemeTypeVariation = "PrimaryButton";
        return b;
    }
    /// <summary>创建内容卡片。</summary>
    private static PanelContainer Card(Control content) { var panel = new PanelContainer { SizeFlagsHorizontal = content.SizeFlagsHorizontal, SizeFlagsVertical = content.SizeFlagsVertical }; panel.AddChild(content); return panel; }
    /// <summary>创建可扩展空白。</summary>
    private static Control Spacer(bool vertical = false) => new() { SizeFlagsHorizontal = vertical ? SizeFlags.Fill : SizeFlags.ExpandFill, SizeFlagsVertical = vertical ? SizeFlags.ExpandFill : SizeFlags.Fill };
    /// <summary>创建两位小数的尺寸输入。</summary>
    private static SpinBox Number(double value, double min, double max, string suffix = " m") => new DecimalSpinBox() { MinValue = min, MaxValue = max, Step = .01, Value = value, Suffix = suffix, CustomMinimumSize = new Vector2(100, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, UpdateOnTextChanged = false };
    /// <summary>添加属性名称和控件。</summary>
    private static void Field(VBoxContainer parent, string name, Control input) { parent.AddChild(Text(name, 12, "7d8798")); parent.AddChild(input); }
    /// <summary>登记独立功能页。</summary>
    private VBoxContainer Page(string id) { var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; _workspace.AddChild(page); _pages[id] = page; return page; }
    /// <summary>切换功能时保留已有标签的会话，独立页面离开前先处理草稿。</summary>
    private void ShowPage(string id, bool documentsGuarded = false)
    {
        if (_workspaceTabSwitching || _workspaceDocuments.Count > 0)
        {
            DisplayWorkspacePage(id);
            return;
        }

        if (_page != id)
        {
            // 正文输入来自异步编辑器，即使尚未收到修改通知也要先捕获一次。
            if (_page == "documents" && !documentsGuarded)
            {
                _documentsStudio.Guard(() => ShowPage(id, documentsGuarded: true));
                return;
            }
            Action<Action>? guard = _page switch
            {
                "ui_design" when _uiDesignStudio.Dirty => _uiDesignStudio.Guard,
                "resources" when _resourceStudio.Dirty => _resourceStudio.Guard,
                "characters" when _characterStudio.Dirty => _characterStudio.Guard,
                "background" when _backgroundStudio.Dirty => _backgroundStudio.Guard,
                "timeline" when _timelineStudio.Dirty => _timelineStudio.Guard,
                "graph" when _graphStudio.Dirty => _graphStudio.Guard,
                "interactables" when _interactableStudio.Dirty => _interactableStudio.Guard,
                "items" when _itemStudio.Dirty => _itemStudio.Guard,
                _ => null
            };
            if (guard != null)
            {
                guard(() => ShowPage(id));
                return;
            }
        }

        DisplayWorkspacePage(id);
        if (id == "documents" && !_checking) _documentsStudio.EnsureExplorerLibrary();
    }
    /// <summary>创建对象列表、样式、层级和节点属性。</summary>
    private void BuildInspector(HBoxContainer body)
    {
        var split = new VSplitContainer { CustomMinimumSize = new Vector2(248, 0), SplitOffsets = [500] }; body.AddChild(split);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(240, 180), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; split.AddChild(Card(scroll)); var fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(fields);
        fields.AddChild(Text("对象细节", 17)); _selectionTitle = Text("新建图形样式", 13, "315ee7"); fields.AddChild(_selectionTitle);
        var list = new VBoxContainer { CustomMinimumSize = new Vector2(240, 150), SizeFlagsVertical = SizeFlags.ExpandFill }; split.AddChild(Card(list)); list.AddChild(Text("对象列表", 17));
        _objects = new ItemList { CustomMinimumSize = new Vector2(200, 70), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; list.AddChild(_objects); _objects.ItemSelected += i => { if (!_refreshing) _canvas.Select((int)i); };
        var layers = new HBoxContainer(); list.AddChild(layers); layers.AddChild(Button("↑", () => _canvas.Reorder(_canvas.Selected + 1))); layers.AddChild(Button("↓", () => _canvas.Reorder(_canvas.Selected - 1))); layers.AddChild(Button("置顶", () => _canvas.Reorder(_session.Document.Objects.Count - 1))); layers.AddChild(Button("置底", () => _canvas.Reorder(0)));
        var edit = new HBoxContainer(); list.AddChild(edit); edit.AddChild(Button("复制", () => _canvas.Duplicate())); edit.AddChild(Button("删除对象", () => _canvas.Delete(true)));
        _name = new LineEdit(); Field(fields, "对象名称", _name); _name.TextSubmitted += _ => ApplyInspector(); _name.FocusExited += ApplyInspector;
        _preset = new OptionButton(); _preset.AddItem("无预设"); foreach (var n in Presets.Names) _preset.AddItem(n); Field(fields, "预设语义", _preset); _preset.ItemSelected += _ => ApplyInspector();
        var colors = new HBoxContainer(); fields.AddChild(colors); var fillBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; var strokeBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; colors.AddChild(fillBox); colors.AddChild(strokeBox);
        _fill = new ColorPickerButton { CustomMinimumSize = new Vector2(90, 32), EditAlpha = true }; _stroke = new ColorPickerButton { CustomMinimumSize = new Vector2(90, 32), EditAlpha = true }; Field(fillBox, "填充", _fill); Field(strokeBox, "轮廓", _stroke); _fill.PopupClosed += ApplyInspector; _stroke.PopupClosed += ApplyInspector; UiLocalization.ConfigureColorPicker(_fill); UiLocalization.ConfigureColorPicker(_stroke);
        _width = Number(.2, .01, 1000); Field(fields, "线粗细 / 道路宽度", _width); _width.ValueChanged += _ => ApplyInspector();
        _diameter = Number(.8, .01, 1000); Field(fields, "点 / 标记尺寸", _diameter); _diameter.ValueChanged += _ => ApplyInspector();
        _nodeFields = new VBoxContainer(); fields.AddChild(_nodeFields); _nodeFields.AddChild(new HSeparator()); _vertices = new OptionButton(); Field(_nodeFields, "节点编辑", _vertices); _vertices.ItemSelected += i => { if (_refreshing) return; _canvas.Vertex = (int)i; RefreshCoordinates(); _canvas.RefreshSelected(); };
        _x = Number(0, -1e7, 1e7); _y = Number(0, -1e7, 1e7); Field(_nodeFields, "X 坐标", _x); Field(_nodeFields, "Y 坐标", _y); _x.ValueChanged += _ => ApplyCoordinates(); _y.ValueChanged += _ => ApplyCoordinates();
        _nodeFields.AddChild(Button("删除选中节点", () => _canvas.Delete()));
    }
    /// <summary>同步完整界面状态。</summary>
    private void Refresh()
    {
        if (_title == null || _objects == null) return; _refreshing = true;
        _title.Text = (_game != null && _session.Path == "" ? "关卡布局" : _session.Document.Title) + (_session.Dirty || _canvas.HasDraft ? "  •" : ""); GetWindow().Title = (_game == null ? "" : _game.Name + " · ") + _title.Text + " — 从零开始的游戏创造";
        _objects.Clear(); foreach (var o in _session.Document.Objects) _objects.AddItem(o.Name);
        if (_canvas.Selected >= 0 && _canvas.Selected < _objects.ItemCount) _objects.Select(_canvas.Selected);
        foreach (var (check, read) in _checks) check.ButtonPressed = read(_session.Document.Settings);
        _gridStep.Value = _session.Document.Settings.GridStep; _angleStep.Value = _session.Document.Settings.AngleStep;
        foreach (var (key, button) in _tools) button.ButtonPressed = key == _canvas.Tool;
        _refreshing = false; RefreshInspector(); UpdateLevelTreeTitle();
    }
    /// <summary>同步当前选择或默认样式。</summary>
    private void RefreshInspector()
    {
        if (_objects == null) return; _refreshing = true; bool selected = _canvas.Selected >= 0 && _canvas.Selected < _session.Document.Objects.Count;
        var o = selected ? _session.Document.Objects[_canvas.Selected] : _canvas.Style;
        _objects.DeselectAll(); if (selected) _objects.Select(_canvas.Selected);
        _selectionTitle.Text = selected ? $"对象属性 · {o.Points.Count} 个节点" : "新建图形样式"; _name.Text = o.Name; _preset.Select(Math.Max(0, Array.IndexOf(Presets.Names, o.Preset) + 1));
        _fill.Color = LevelObject.ColorOf(o.Fill); _stroke.Color = LevelObject.ColorOf(o.Stroke); _width.Value = o.Width; _diameter.Value = o.Diameter;
        _nodeFields.Visible = selected; _vertices.Clear(); if (selected) { for (int i = 0; i < o.Points.Count; i++) _vertices.AddItem($"节点 {i + 1}"); if (_canvas.Vertex >= 0) _vertices.Select(_canvas.Vertex); else _vertices.Select(-1); }
        _refreshing = false; RefreshCoordinates();
    }
    /// <summary>将属性面板变更提交为一次可撤销操作。</summary>
    private void ApplyInspector()
    {
        if (_refreshing || _name == null) return; bool selected = _canvas.Selected >= 0;
        var o = selected ? _session.Document.Objects[_canvas.Selected] : _canvas.Style.Clone();
        o.Name = _name.Text; o.Preset = _preset.Selected > 0 ? Presets.Names[_preset.Selected - 1] : ""; o.Fill = LevelObject.ColorText(_fill.Color); o.Stroke = LevelObject.ColorText(_stroke.Color); o.Width = _width.Value; o.Diameter = _diameter.Value;
        if (selected) _canvas.Commit(); else _canvas.UpdateStyle(o);
    }
    /// <summary>同步指定顶点的数值。</summary>
    private void RefreshCoordinates()
    {
        if (_x == null) return; _refreshing = true; bool valid = _canvas.Selected >= 0 && _canvas.Vertex >= 0;
        _x.Editable = valid; _y.Editable = valid;
        if (valid) { var p = _session.Document.Objects[_canvas.Selected].Points[_canvas.Vertex]; _x.Value = p[0]; _y.Value = p[1]; }
        _refreshing = false;
    }
    /// <summary>写入米制顶点坐标。</summary>
    private void ApplyCoordinates()
    { if (_refreshing || _canvas.Selected < 0 || _canvas.Vertex < 0) return; _session.Document.Objects[_canvas.Selected].Points[_canvas.Vertex] = new[] { _x.Value, _y.Value }; _canvas.Commit(); }
    /// <summary>将操作提示放入顶部标题的悬停说明，不占用底部工作区。</summary>
    private void Status(string text) { if (_activePageLabel != null) _activePageLabel.TooltipText = text; }
    /// <summary>显示可读错误对话框。</summary>
    private void Error(Exception error) { GD.PushError(error.Message); var dialog = new AcceptDialog { Title = "操作未完成", DialogText = error.Message }; AddChild(dialog); dialog.Confirmed += dialog.QueueFree; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(new Vector2I(560, 190)); }
    /// <summary>建立通用原生文件选择窗口。</summary>
    private FileDialog FilePicker(string title, FileDialog.FileModeEnum mode, string[] filters)
    { var d = new FileDialog { Title = title, FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, Filters = filters, UseNativeDialog = true }; d.Title = title; AddChild(d); return d; }
    /// <summary>创建文件和未保存保护对话框。</summary>
    private void BuildDialogs()
    {
        _openDialog = FilePicker("导入旧版关卡（复制到当前游戏项目）", FileDialog.FileModeEnum.OpenFile, new[] { "*.level.json ; 关卡工程" }); _openDialog.FileSelected += path => { string category = _levelImportCategory; _levelImportCategory = ""; Guard(() => OpenProject(path, true, category)); }; _openDialog.Canceled += () => _levelImportCategory = "";
        _saveDialog = FilePicker("保存关卡工程", FileDialog.FileModeEnum.SaveFile, new[] { "*.level.json ; 关卡工程" }); _saveDialog.FileSelected += path => SaveTo(path.EndsWith(".level.json", StringComparison.OrdinalIgnoreCase) ? path : path + ".level.json"); _saveDialog.Canceled += () => _afterSave = null;
        _exportDialog = FilePicker("导出", FileDialog.FileModeEnum.SaveFile, Array.Empty<string>()); _exportDialog.FileSelected += async path => await ExportTo(path);
        _unsaved = new ConfirmationDialog { Title = "保存当前修改？", DialogText = "当前项目或绘图草稿有未保存修改。", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(_unsaved);
        _unsaved.AddButton("不保存", false, "discard"); _unsaved.Confirmed += () => { _afterSave = _afterGuard; _afterGuard = null; Save(false); }; _unsaved.CustomAction += _ => { var next = _afterGuard; _afterGuard = null; _canvas.Cancel(); next?.Invoke(); }; _unsaved.Canceled += () => _afterGuard = null;
        _exportOptions = new ConfirmationDialog { Title = "导出选项", OkButtonText = "选择保存位置", CancelButtonText = "取消" }; AddChild(_exportOptions); var options = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0) }; _exportOptions.AddChild(options); _exportWidth = Number(2048, 256, 8192, " px"); _exportWidth.Step = 1; Field(options, "图片宽度", _exportWidth); _legend = new CheckBox { Text = "附加预设图例", ButtonPressed = true }; options.AddChild(_legend); _semanticNames = new CheckBox { Text = "SVG 分组使用预设语义命名" }; options.AddChild(_semanticNames);
        _exportOptions.Confirmed += () => { _exportDialog.Filters = new[] { _svg ? "*.svg ; SVG 矢量图" : "*.png ; PNG 图片" }; _exportDialog.CurrentFile = SafeName(_session.Document.Title) + (_svg ? ".svg" : ".png"); _exportDialog.PopupCenteredRatio(.72f); };
    }
    /// <summary>在可能丢失编辑内容的操作前进行保护。</summary>
    private void Guard(Action next)
    { if (!_session.Dirty && !_canvas.HasDraft) { next(); return; } _afterGuard = next; _unsaved.PopupCentered(new Vector2I(500, 180)); }
    /// <summary>在当前游戏的所选分类中创建空白关卡。</summary>
    private void NewProject()
    {
        if (!RequireGame()) return; string category = SelectedCategory();
        Guard(() => AskName("新增关卡布局", "新关卡", title => { string path = _game!.NewLevelPath(category, title); LevelDocument.AtomicWrite(path, new LevelDocument { Title = title }.Json()); OpenProject(path); }));
    }
    /// <summary>打开项目内关卡，外部旧关卡只读导入副本；MCP 调用可选择直接传播错误。</summary>
    private void OpenProject(string path, bool reportErrors = true, string importCategory = "")
    {
        if (!RequireGame()) return;
        try
        {
            if (!_game!.ContainsLevel(path))
            {
                var document = LevelDocument.Parse(File.ReadAllText(path));
                path = _game.NewLevelPath(importCategory.Length > 0 ? importCategory : SelectedCategory(), document.Title); LevelDocument.AtomicWrite(path, document.Json());
            }
            if (reportErrors && !_workspaceTabSwitching && _workspaceTabBar != null)
            {
                OpenWorkspaceResource("layout", new ExplorerEntry { Key = path, ResourceId = path, Title = Path.GetFileName(path)[..^11] });
                RefreshLevelTree(true); return;
            }
            _session.Open(path); _layoutEditor.Visible = true; ResetLevelCanvas(); ShowPage("layout"); RefreshLevelTree(true); Status("已打开：" + path);
        }
        catch (Exception e) { if (!reportErrors) throw; Error(e); }
    }
    /// <summary>所有关卡保存在当前游戏项目内，另存为默认定位当前分类。</summary>
    private void Save(bool saveAs)
    {
        if (!RequireGame()) { _afterSave = null; return; }
        ApplyInspector(); if (!_canvas.Finish()) { _afterSave = null; return; }
        if (saveAs || string.IsNullOrEmpty(_session.Path))
        { _saveDialog.CurrentDir = string.IsNullOrEmpty(_session.Path) ? SelectedCategory() : Path.GetDirectoryName(_session.Path)!; _saveDialog.CurrentFile = SafeName(_session.Document.Title) + ".level.json"; _saveDialog.PopupCenteredRatio(.72f); }
        else SaveTo(_session.Path);
    }
    /// <summary>校验项目边界并保存，成功后执行待处理的切换。</summary>
    private void SaveTo(string path)
    {
        try
        {
            if (_game == null || !_game.ContainsLevel(path)) throw new IOException("关卡必须保存在当前游戏项目的“关卡布局”目录下。");
            _session.Save(path); Refresh(); RefreshLevelTree(true); Status("已保存：" + path); var next = _afterSave; _afterSave = null; next?.Invoke();
        }
        catch (Exception e) { _afterSave = null; Error(e); }
    }
    /// <summary>处理项目名称中的非法文件字符。</summary>
    private static string SafeName(string name) { foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_'); return string.IsNullOrWhiteSpace(name) ? "关卡工程" : name; }
    /// <summary>重命名当前关卡文件及显示标题，禁止覆盖已有布局。</summary>
    private void RenameProject()
    {
        if (_game == null || _session.Path == "") return;
        AskName("重命名关卡", _session.Document.Title, title =>
        {
            string old = _session.Path, destination = Path.Combine(Path.GetDirectoryName(old)!, title + ".level.json");
            if (!SamePath(old, destination) && File.Exists(destination)) throw new IOException("同一分类中已有同名关卡。");
            _session.Document.Title = title; _canvas.Commit(); _session.Save(destination);
            if (!SamePath(old, destination)) File.Delete(old); Refresh(); RefreshLevelTree(true);
        });
    }
    /// <summary>进入导出流程，拒绝未完成的无效草稿。</summary>
    private void BeginExport(bool svg) { if (!_canvas.Finish()) return; _svg = svg; _semanticNames.Visible = svg; _exportOptions.Title = svg ? "导出 SVG 矢量图" : "导出 PNG 图片"; _exportOptions.ResetSize(); _exportOptions.PopupCentered(); }
    /// <summary>执行选择的导出。</summary>
    private async Task ExportTo(string path)
    {
        try
        {
            string ext = _svg ? ".svg" : ".png"; if (!path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) path += ext;
            if (_svg) LevelDocument.AtomicWrite(path, VectorExport.Svg(_session.Document, (int)_exportWidth.Value, _legend.ButtonPressed, _semanticNames.ButtonPressed));
            else await ExportPng(path, (int)_exportWidth.Value, _legend.ButtonPressed);
            Status("已导出：" + path);
        }
        catch (Exception e) { Error(e); }
    }
    /// <summary>通过独立视口导出完整关卡，不包含编辑手柄和网格。</summary>
    public async Task ExportPng(string path, int width, bool legend)
    {
        var doc = _session.Document; var bounds = LevelVisual.Bounds(doc); float scale = width / bounds.Size.X;
        var items = legend ? doc.Objects.Where(o => o.Preset.Length > 0).GroupBy(o => o.Preset).Select(g => g.First()).ToArray() : Array.Empty<LevelObject>();
        int drawingHeight = Math.Max(1, (int)Math.Ceiling(bounds.Size.Y * scale)); int height = drawingHeight + (items.Length > 0 ? 40 + items.Length * 28 : 0);
        if (height > 16384 || (long)width * height > 64000000) throw new InvalidOperationException("导出图片过大，请降低宽度或改用 SVG。");
        var viewport = new SubViewport { Size = new Vector2I(width, height), TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa2D = Viewport.Msaa.Msaa4X, Disable3D = true };
        AddChild(viewport); var bg = new ColorRect { Color = Colors.White, Size = new Vector2(width, height) }; viewport.AddChild(bg);
        var drawing = new Node2D { Scale = Vector2.One * scale, Position = -bounds.Position * scale }; viewport.AddChild(drawing);
        try
        {
            foreach (var o in doc.Objects) { var node = new LevelVisual(); drawing.AddChild(node); node.Configure(o, doc.Settings.ShowNames); }
            for (int i = 0; i < items.Length; i++)
            {
                var sample = items[i].Clone(); sample.Width = sample.Kind == "polyline" && sample.Preset == "道路" ? 5 : 1; sample.Diameter = 17;
                double y = drawingHeight + 28 + i * 28;
                sample.Points = sample.Kind == "points" ? new() { new[] { 26d, y } } : sample.Kind == "polyline" ? new() { new[] { 16d, y }, new[] { 36d, y } } : new() { new[] { 16d, y - 8 }, new[] { 36d, y - 8 }, new[] { 36d, y + 8 }, new[] { 16d, y + 8 } };
                var node = new LevelVisual(); viewport.AddChild(node); node.Configure(sample, false); var label = Text(items[i].Preset, 16); label.Position = new Vector2(48, (float)y - 12); viewport.AddChild(label);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = viewport.GetTexture().GetImage(); if (image == null || image.IsEmpty()) throw new InvalidOperationException("无法获取导出图像，请在图形模式下运行。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { if (image.SavePng(temp) != Godot.Error.Ok) throw new IOException("无法写入 PNG 文件。"); if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path); } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        finally { viewport.QueueFree(); }
    }
    /// <summary>创建使用指南，说明真实可用的操作。</summary>
    private void BuildHelp()
    {
        var page = Page("help"); page.AddChild(Text("使用指南", 29));
        var help = new RichTextLabel { BbcodeEnabled = true, SizeFlagsVertical = SizeFlags.ExpandFill };
        help.Text = "[b]工作台导航[/b]\n\n顶部工具菜单提供创建项目、打开项目、MCP 服务和设置。左侧统一项目资源树按功能列出分类和资源，支持搜索、展开折叠、右键管理和拖动调宽；视图菜单可以隐藏或恢复资源栏。父项和分类单击仅选中，双击展开或收起。所有具体文件单击只选中，双击才打开右侧编辑器。分类使用暖色文件夹图标，项目文件使用蓝色折角文件图标。\n\n[b]从绘图到工程[/b]\n\n选择顶部绘图工具栏的点集、折线、多边形或预设，在画布左键逐点绘制。Enter、右键或双击完成；Backspace 回退草稿节点；Esc 取消。NPC 和刷怪点每次点击生成一个独立对象。\n\n[b]编辑与导航[/b]\n\n选择 / 编辑工具：拖动图形移动对象，拖动红色手柄修改节点，双击边插入节点。右侧也可直接输入两位小数的米制坐标。Delete 删除节点（不能少于最小节点数时删除对象），Ctrl+D 复制对象。中键拖动画布，滚轮以鼠标为中心缩放。\n\n[b]项目与导出[/b]\n\nCtrl+S 保存，Ctrl+Shift+S 另存为，Ctrl+O 导入旧关卡，Ctrl+N 新建关卡。游戏项目在“项目管理”创建或打开；关卡在左侧项目树分类管理，右键关卡导出。Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做。工程为 .level.json；PNG 是预览图片；SVG 保留对象分组、名称、预设语义、图例和工程元数据。继续编辑请打开工程文件。\n\n[b]单位与辅助[/b]\n\n几何数据以米保存，界面统一显示两位小数。常用角吸附容差为 4.00°，最小角倍数优先。十字线、标尺、网格、名称可独立切换。网格随缩放分级显示。\n\n[b]文件保护[/b]\n\n保存使用同目录临时文件和原子替换；工程通过 .lock 侧车文件防止与旧版同时编辑。异常退出后，会自动回收已确认属于本机已退出进程且无活动句柄的遗留锁；其他电脑、仍在运行的进程或信息不明的锁继续保留，避免误开正在编辑的项目。\n\n[b]功能模块[/b]\n\n当前已集成 UI 设计、关卡布局、物品配置、资源管理、人物设计、背景设定、节点图和时间线。资源管理支持批量导入和拖入文件、多级分类、缩略图、图像预览、标签与说明、导出原文件和回收站恢复。图片可用作物品图标；导入保留原始文件，Ctrl+S 保存资源资料。人物设计管理 NPC、怪物等角色的名称、类型、简介和详细设定；背景设定管理多份世界观等文本。两个功能左侧均支持多级分类、全文搜索、重命名、移动、复制条目和删除空分类，右侧直接编辑文本；Ctrl+S 保存，Ctrl+Shift+S 另存整个资料库副本，Ctrl+N 新建条目，Ctrl+Z/Y 撤销重做。切页、切项目和退出时保护未保存修改。时间线用于设计游戏背景故事，左侧管理时间点、时间段和时代；右键画布创建，左键空白平移，滚轮缩放。拖动红色零点改变纪年基准，红色箭头和区间两端调整日期；点击编辑卡片直接修改名称、年份、设定及时代颜色。时代从起始年记为第 1.00 年，交界年归后一个时代。Ctrl+S 保存，Ctrl+Z/Y 撤销重做。\n\n[b]节点图[/b]\n\n右键左侧“节点图”或其分类，选择“新建节点图”。用工具栏的“添加节点”或右键画布新增节点。点击节点后，在右侧面板修改节点名称、颜色，以及输入和输出引脚的数量、名称。从输出引脚拖到输入引脚即可连线，可画出分支、汇合和循环。减少引脚会移除末尾引脚及其连线，可用 Ctrl+Z 撤销。Ctrl+S 保存，Ctrl+Shift+S 另存副本，Ctrl+N 新建节点图，Ctrl+Y 重做。右键分类选择“导入旧树…”可将旧版行为树或交互树转换为新文件，保留原文件。\n\n[b]物品与界面设计[/b]\n\n物品配置包含物品、词条、物品图标；支持分类、图标、配方和业务参数编辑，Ctrl+S 保存。物品数据位于当前游戏项目目录内的 物品配置，保存时自动保留 .bak 备份。项目管理、设置和导航由工具套件统一提供，UI 设计提供多界面画布、图像与基础图形绘制、文字和按钮。左键拖画矩形、椭圆、图像、文字、按钮或直线；多边形逐点绘制，Enter 完成，Esc 取消。中键平移、滚轮缩放，红色手柄调整大小或顶点；Shift 多选，Ctrl+G 组合。右侧属性可调整父级、相对坐标、尺寸、旋转、透明度、图片适应和字体样式。画布页签设置背景图和默认字体。选择根控件保存为项目共享预设，在其他 UI 中双击插入独立实例。Ctrl+S 保存全部界面与预设，Ctrl+Z/Y 撤销重做；可导出不含辅助线的 PNG。素材复制到项目内，UI 数据位于 UI设计/界面.ui.json。后续模块可作为独立功能页接入。";
        page.AddChild(Card(help));
    }
    /// <summary>创建可保存的界面设置页。</summary>
    private void BuildSettings()
    {
        var page = Page("settings"); var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; page.AddChild(scroll); var fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(Card(fields)); BuildThemeSettings(fields); fields.AddChild(Text("界面", 18));
        var size = Number(Theme.DefaultFontSize, 12, 20, " px"); size.Name = "默认文字大小设置"; size.Step = 1; size.CustomMinimumSize = new Vector2(180, 0); size.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; Field(fields, "默认文字大小", size);
        size.ValueChanged += value => { Theme.DefaultFontSize = (int)value; RefreshDialogThemes(); _preferences.SetValue("ui", "font_size", (int)value); SavePreferences(); };
        var idle = new CheckBox { Name = "空闲降耗设置", Text = "空闲时降低 CPU 占用", ButtonPressed = (bool)_preferences.GetValue("ui", "low_processor", true) }; OS.LowProcessorUsageMode = idle.ButtonPressed; idle.Toggled += enabled => { OS.LowProcessorUsageMode = enabled; _preferences.SetValue("ui", "low_processor", enabled); SavePreferences(); }; fields.AddChild(idle);
        fields.AddChild(Button("打开设置目录", () => OS.ShellOpen(ProjectSettings.GlobalizePath("user://")))); fields.AddChild(new HSeparator()); fields.AddChild(Text("从零开始的游戏创造  0.1.0", 16)); fields.AddChild(Text("物品、关卡、资源、人物设计、背景设定、节点图和时间线保存在当前游戏项目目录内；最近项目列表和界面设置保存在本机。", 13, "7d8798"));
    }
    /// <summary>处理不会抢占文本编辑的全局快捷键。</summary>
    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey k || !k.Pressed || k.Echo || (!k.CtrlPressed && !k.MetaPressed)) return;
        if (_page is "characters" or "background" or "resources" or "documents") return;
        if (_page == "ui_design") { if (_uiDesignStudio.HandleKey(k)) GetViewport().SetInputAsHandled(); return; }
        if (_page == "timeline") { if (_timelineStudio.HandleKey(k)) GetViewport().SetInputAsHandled(); return; }
        if (_page == "graph") { if (_graphStudio.HandleKey(k)) GetViewport().SetInputAsHandled(); return; }
        if (_page == "interactables") { if (k.Keycode == Key.S) _interactableStudio.Save(); else if (k.Keycode == Key.N) _interactableStudio.NewRecord(); else return; GetViewport().SetInputAsHandled(); return; }
        if (_page == "items") { if (k.Keycode == Key.S) _itemStudio.Save(); else if (k.Keycode == Key.N) _itemStudio.NewRecord(); else return; GetViewport().SetInputAsHandled(); return; }
        if (k.Keycode == Key.S) Save(k.ShiftPressed);
        else if (k.Keycode == Key.O) { if (RequireGame()) _openDialog.PopupCenteredRatio(.72f); }
        else if (k.Keycode == Key.N) NewProject();
        else if (_page == "layout" && k.Keycode == Key.Z) _canvas.History(k.ShiftPressed);
        else if (_page == "layout" && k.Keycode == Key.Y) _canvas.History(true);
        else if (_page == "layout" && k.Keycode == Key.D) _canvas.Duplicate();
        else return; GetViewport().SetInputAsHandled();
    }
    /// <summary>关闭前检查草稿和修改。</summary>
    public override void _Notification(int what) { if (what == NotificationWMCloseRequest && _canvas != null) GuardGame(() => { StopMcp(); GetTree().Quit(); }); }
    /// <summary>退出时关闭 MCP 监听、取消排队请求并释放持久化锁。</summary>
    public override void _ExitTree() { GetTree().NodeAdded -= PolishNativeDialog; ClearWorkspaceTabs(true); StopMcp(); _timelineStudio?.Session.Dispose(); _graphStudio?.Session.Dispose(); _session.Dispose(); _game?.Dispose(); }
    /// <summary>启动时确定验证入口，页面创建完成后再执行。</summary>
    private Func<Task>? _selectedCheck;

    /// <summary>按启动参数选择一个验证流程，专项验证优先于通用 MCP 和图形检查。</summary>
    private Func<Task>? SelectCheck(string[] args)
    {
        bool visual = args.Contains("--visual-test");
        bool mcp = args.Contains("--mcp-test");
        if (args.Contains("--interactables-test")) return CheckInteractables;
        if (args.Contains("--blocks-test")) return CheckBlockEditor;
        if (args.Contains("--dialogs-test")) return () => CheckDialogLayout(visual);
        if (args.Contains("--tabs-test")) return () => CheckWorkspaceTabs(visual);
        if (args.Contains("--explorer-test")) return () => CheckExplorer(visual);
        if (args.Contains("--ui-design-test")) return () => CheckUiDesign(visual);
        if (args.Contains("--layout-test")) return () => CheckLevelInteractions(visual);
        if (args.Contains("--documents-test")) return () =>
        {
            ShowPage("documents");
            return mcp ? CheckDocumentMcp() : _documentsStudio.CheckDocuments(visual);
        };
        if (args.Contains("--themes-test")) return () => CheckThemes(visual);
        if (args.Contains("--resources-test")) return () => CheckResources(visual);
        if (args.Contains("--lore-test")) return () => CheckLore(visual);
        if (args.Contains("--timeline-test")) return () => CheckTimeline(visual);
        if (args.Contains("--trees-test")) return () => CheckDesignTrees(visual);
        if (args.Contains("--items-test")) return () => ItemStudioChecks.Run(this, _itemStudio);
        if (mcp) return () => McpChecks.Run(this);
        if (visual || args.Contains("--smoke")) return () => SmokeChecks.Run(this, _session, _canvas, visual);
        return null;
    }

    /// <summary>在真实引擎运行中执行选中的集成验证。</summary>
    public async void RunChecks()
    {
        if (_selectedCheck == null) return;
        try
        {
            await _selectedCheck();
            if (!OS.GetCmdlineUserArgs().Contains("--documents-preview")) GetTree().Quit(0);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}
