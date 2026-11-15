using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>行为树和交互树的独立原生编辑页，共用画布与文件操作，各自采用独立业务规则。</summary>
public partial class DesignTreePage : VBoxContainer
{
    /// <summary>页面承载的树类型。</summary>
    public string Kind { get; set; } = "behavior";
    /// <summary>当前项目的物品库查询入口。</summary>
    public Func<ItemStore?>? Items { get; set; }
    /// <summary>当前页面的本地文件会话。</summary>
    public DesignTreeSession Session { get; } = new();
    /// <summary>当前项目的树目录。</summary>
    public DesignTreeLibrary? Library { get; private set; }
    /// <summary>是否有待保护的修改。</summary>
    public bool Dirty => Session.Dirty;
    /// <summary>原生节点画布。</summary>
    private GraphEdit _graph = null!;
    /// <summary>图节点复用缓存。</summary>
    private readonly Dictionary<string, GraphNode> _visuals = new();
    /// <summary>图节点的安全名称到文档标识的映射。</summary>
    private readonly Dictionary<string, string> _graphIds = new();
    /// <summary>节点内容摘要缓存。</summary>
    private readonly Dictionary<string, Label> _summaries = new();
    /// <summary>当前属性节点标识；空值表示整树配置。</summary>
    private string _selected = "";
    /// <summary>刷新画布时阻止选择事件回写。</summary>
    private bool _syncing;
    /// <summary>树标题与游戏项目说明。</summary>
    private Label _heading = null!;
    /// <summary>保存结果及操作反馈。</summary>
    private Label _status = null!;
    /// <summary>编辑区容器，未打开树时隐藏。</summary>
    private VBoxContainer _editor = null!;
    /// <summary>没有树文件时的引导。</summary>
    private Label _empty = null!;
    /// <summary>节点创建类型菜单。</summary>
    private OptionButton _nodeTypes = null!;
    /// <summary>当前选项对应的类型。</summary>
    private string[] _typeIds = Array.Empty<string>();
    /// <summary>详情属性布局。</summary>
    private VBoxContainer _fields = null!;
    /// <summary>可点击定位的诊断列表。</summary>
    private ItemList _diagnostics = null!;
    /// <summary>保存和历史操作按钮。</summary>
    private Button _saveButton = null!, _undoButton = null!, _redoButton = null!;
    /// <summary>待执行的未保存确认操作。</summary>
    private Action? _guarded;
    /// <summary>统一未保存确认窗口。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>当前多选节点的复制缓冲。</summary>
    private List<DesignTreeNode> _clipboard = new();
    /// <summary>由画布生成的递增安全节点名。</summary>
    private int _visualIndex;

    /// <summary>创建目录、画布、参数表和本地保存入口。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        var header = new HBoxContainer(); AddChild(header); _heading = Text(Title + " · 请先打开游戏设计项目", 20); _heading.SizeFlagsHorizontal = SizeFlags.ExpandFill; _heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; header.AddChild(_heading);
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body); BuildBrowser(body);
        var area = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(area);
        _empty = Text("在左侧新建或选择" + Title + "。\n每个游戏项目可保存多棵树，并用分类文件夹管理。", 17); _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart; area.AddChild(_empty);
        _editor = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false }; area.AddChild(_editor);
        var toolbar = new HFlowContainer(); _editor.AddChild(toolbar);
        _typeIds = DesignTreeRules.Types(Kind).Where(t => !DesignTreeRules.Fixed(t)).ToArray(); _nodeTypes = new OptionButton { CustomMinimumSize = new Vector2(175, 32) }; foreach (string type in _typeIds) _nodeTypes.AddItem(DesignTreeRules.Label(type)); toolbar.AddChild(_nodeTypes);
        toolbar.AddChild(Button("添加节点", AddSelectedType)); toolbar.AddChild(Button("复制节点", CopyNodes)); toolbar.AddChild(Button("粘贴节点", PasteNodes)); toolbar.AddChild(Button("删除节点", DeleteSelected));
        _undoButton = Button("撤销", () => History(false)); toolbar.AddChild(_undoButton); _redoButton = Button("重做", () => History(true)); toolbar.AddChild(_redoButton);
        _saveButton = Button("保存", () => Save()); toolbar.AddChild(_saveButton); toolbar.AddChild(Button("另存副本", SaveCopy));
        toolbar.AddChild(Button("整树配置", () => SelectNode(""))); toolbar.AddChild(Button("检查配置", RefreshState));
        toolbar.AddChild(Button("自动排布", Arrange)); toolbar.AddChild(Button("查看全部", Fit)); toolbar.AddChild(Button("放大", () => _graph.Zoom = Math.Min(_graph.ZoomMax, _graph.Zoom * 1.2f))); toolbar.AddChild(Button("缩小", () => _graph.Zoom = Math.Max(_graph.ZoomMin, _graph.Zoom / 1.2f)));
        var split = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; _editor.AddChild(split);
        _graph = new GraphEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(270, 260), ShowMenu = false, MinimapEnabled = false, RightDisconnects = true, SnappingDistance = 20, ZoomMin = .25f, ZoomMax = 2f, ConnectionLinesAntialiased = true }; split.AddChild(_graph);
        _graph.AddThemeStyleboxOverride("panel", Box("f7faff", "d8e3f0")); UiTheme.SetColor(_graph, "grid_minor", new Color("e6edf6")); UiTheme.SetColor(_graph, "grid_major", new Color("ccd9ea"));
        _graph.ConnectionRequest += (from, _, to, _) => ConnectVisual(from, to, false);
        _graph.DisconnectionRequest += (from, _, to, _) => ConnectVisual(from, to, true);
        _graph.NodeSelected += node => { if (!_syncing && _graphIds.TryGetValue(node.Name, out var id)) { _selected = id; RenderInspector(); } };
        _graph.EndNodeMove += CommitMove;
        _graph.DeleteNodesRequest += _ => DeleteSelected(); _graph.DuplicateNodesRequest += () => { CopyNodes(); PasteNodes(); }; _graph.CopyNodesRequest += CopyNodes; _graph.PasteNodesRequest += PasteNodes;
        var inspector = new VBoxContainer { CustomMinimumSize = new Vector2(265, 0) }; split.AddChild(inspector);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill }; inspector.AddChild(scroll); _fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(245, 0) }; scroll.AddChild(_fields);
        inspector.AddChild(Text("配置检查 · 双击定位节点", 13)); _diagnostics = new ItemList { CustomMinimumSize = new Vector2(240, 110) }; inspector.AddChild(_diagnostics);
        _diagnostics.ItemActivated += i => { string message = _diagnostics.GetItemText((int)i); var node = Session.Document?.Nodes.FirstOrDefault(n => message.StartsWith(n.Title + "：", StringComparison.Ordinal)); if (node != null) { SelectNode(node.Id); _graph.ScrollOffset = new Vector2((float)node.X, (float)node.Y) * _graph.Zoom - new Vector2(50, 70); } };
        _status = Text("本地保存 · 米 / 秒 · 节点布局不改变执行顺序", 12); _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; AddChild(_status);
        AddChild(Text("拖动红色端口连线 · 从输入端口拖出可断线 · 拖动节点标题移动 · 中键平移 · Ctrl+滚轮缩放", 11));
        _unsaved = new ConfirmationDialog { Title = "保存" + Title + "修改？", DialogText = "当前树有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) { var next = _guarded; _guarded = null; next?.Invoke(); } };
        _unsaved.CustomAction += _ => Try(() => { try { Session.Discard(); } catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { Session.Reset(); } SyncGraph(); RenderInspector(); RefreshState(); var next = _guarded; _guarded = null; next?.Invoke(); });
        _unsaved.Canceled += () => { _guarded = null; RefreshBrowser(); };
        RefreshBrowser();
    }
    /// <summary>页面中文功能名称。</summary>
    private string Title => Kind == "behavior" ? "行为树" : "交互树";
    /// <summary>构造统一的中文文本。</summary>
    private static Label Text(string value, int size = 14) { var l = new Label { Text = value }; l.AddThemeFontSizeOverride("font_size", size); return l; }
    /// <summary>构造执行时自动报告异常的原生按钮。</summary>
    private Button Button(string title, Action action) { var b = new Button { Text = title }; b.Pressed += () => Try(action); return b; }
    /// <summary>构造浅色卡片及选中边框。</summary>
    private static StyleBoxFlat Box(string fill, string border) => UiTheme.Track(new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border), BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8 });
    /// <summary>清除原生布局中的旧子控件。</summary>
    private static void Clear(Node parent) { foreach (Node child in parent.GetChildren()) { parent.RemoveChild(child); child.QueueFree(); } }
    /// <summary>报告当前页内的可恢复错误。</summary>
    private void Try(Action action) { try { action(); } catch (Exception e) { Report(e.Message, true); } }
    /// <summary>显示状态并为失败操作保留可读弹窗。</summary>
    private void Report(string message, bool error = false)
    {
        _status.Text = message; _status.TooltipText = message;
        if (!error) return; var dialog = new AcceptDialog { Title = Title + " · 操作未完成", DialogText = message, OkButtonText = "知道了" }; AddChild(dialog); dialog.Confirmed += dialog.QueueFree; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(new Vector2I(570, 200));
    }
    /// <summary>切换项目时同时释放旧文件锁、选择、复制缓冲和图节点。</summary>
    public void Bind(DesignTreeLibrary library)
    {
        Session.Reset(); Library = library; _selected = ""; _clipboard.Clear(); _search.Text = ""; _context = ""; SyncGraph(); RenderInspector(); RefreshBrowser(); RefreshState();
    }
    /// <summary>跨树、跨项目、切页和退出时保护未保存修改。</summary>
    public void Guard(Action next) { CommitMove(); if (!Dirty) { next(); return; } _guarded = next; _unsaved.PopupCentered(new Vector2I(490, 180)); }
    /// <summary>打开树文件，失败时保留原有文档与画布。</summary>
    public void Open(string path)
    {
        Try(() => { if (Library == null || !Library.Contains(path) || !path.EndsWith(Library.Extension, StringComparison.OrdinalIgnoreCase)) throw new IOException("树文件不属于当前项目和功能。"); Session.Open(path, Kind); _selected = ""; SyncGraph(); RenderInspector(); RefreshBrowser(); RefreshState(); CallDeferred(nameof(Fit)); });
    }
    /// <summary>保存本地文件；允许配置尚未完成的草稿。</summary>
    public bool Save()
    {
        try { CommitMove(); Session.Save(); RefreshState(); Report("已保存到本地：" + Session.Path + (_diagnostics.ItemCount > 0 ? "（仍有配置待完善）" : "")); return true; }
        catch (Exception e) { Report(e.Message, true); return false; }
    }
    /// <summary>将属性或结构编辑提交为一次撤销操作。</summary>
    private void Edited(bool graph = true) { Session.Commit(); if (graph) SyncGraph(); RefreshState(); }
    /// <summary>撤销或重做后恢复参数与节点，保持文件保存点。</summary>
    public void History(bool redo) { CommitMove(); Session.History(redo); SyncGraph(); RenderInspector(); RefreshState(); }
    /// <summary>仅在移动完成时读取位置并提交历史，鼠标移动不重建节点。</summary>
    private void CommitMove()
    {
        if (_syncing || Session.Document == null) return; bool changed = false;
        foreach (var n in Session.Document.Nodes) if (_visuals.TryGetValue(n.Id, out var visual) && (Math.Abs(n.X - visual.PositionOffset.X) > .01 || Math.Abs(n.Y - visual.PositionOffset.Y) > .01)) { n.X = visual.PositionOffset.X; n.Y = visual.PositionOffset.Y; changed = true; }
        if (changed) { Session.Commit(); RefreshState(); }
    }
    /// <summary>创建选定类型的节点并将其显示在当前视口附近。</summary>
    public void AddSelectedType()
    {
        if (Session.Document == null || _nodeTypes.Selected < 0) return; string type = _typeIds[_nodeTypes.Selected];
        if (Kind == "interaction" && DesignTreeRules.Features.Contains(type))
        {
            if (!DesignTreeRules.Enabled(Session.Document.Settings, "enable_" + type)) throw new InvalidOperationException("请先在整树配置中启用“" + DesignTreeRules.Label(type) + "”功能。");
            if (!DesignTreeRules.Enabled(Session.Document.Settings, "multiple_" + type) && Session.Document.Nodes.Any(n => n.Type == type)) throw new InvalidOperationException("该功能已存在节点；可在整树配置中允许多个节点。");
        }
        var pos = (_graph.ScrollOffset + _graph.Size * .35f) / _graph.Zoom; var node = Session.Document.Add(type, pos.X, pos.Y);
        if (type.StartsWith("phase.") && Session.Document.Nodes.FirstOrDefault(n => n.Id == _selected && n.Type == "state." + type[6..]) is { } state)
        { node.Parameters["healthMin"] = state.Parameters["healthMin"]?.DeepClone(); node.Parameters["healthMax"] = state.Parameters["healthMax"]?.DeepClone(); }
        if (_selected != "" && DesignTreeRules.ConnectionError(Session.Document, _selected, node.Id) == "") Session.Document.Connect(_selected, node.Id);
        _selected = node.Id; Edited(); RenderInspector();
    }
    /// <summary>处理原生画布连线和断线请求。</summary>
    private void ConnectVisual(StringName from, StringName to, bool remove)
    {
        Try(() => { if (Session.Document == null || !_graphIds.TryGetValue(from, out var a) || !_graphIds.TryGetValue(to, out var b)) return; if (remove) Session.Document.Nodes.Single(n => n.Id == a).Children.Remove(b); else Session.Document.Connect(a, b); Edited(); RenderInspector(); });
    }
    /// <summary>删除画布多选节点，固定入口自动受到保护。</summary>
    public void DeleteSelected()
    { if (Session.Document == null) return; var ids = _visuals.Where(p => p.Value.Selected).Select(p => p.Key).ToArray(); Session.Document.Delete(ids); if (ids.Contains(_selected)) _selected = ""; Edited(); RenderInspector(); }
    /// <summary>复制所选普通节点及其内部连接。</summary>
    public void CopyNodes()
    { if (Session.Document == null) return; _clipboard = Session.Document.Nodes.Where(n => _visuals[n.Id].Selected && !DesignTreeRules.Fixed(n.Type)).Select(n => System.Text.Json.JsonSerializer.Deserialize<DesignTreeNode>(System.Text.Json.JsonSerializer.Serialize(n, LevelDocument.Options), LevelDocument.Options)!).ToList(); Report("已复制 " + _clipboard.Count + " 个节点。"); }
    /// <summary>粘贴时重新分配标识并校验交互功能数量，不复制外部边。</summary>
    public void PasteNodes()
    {
        var doc = Session.Document; if (doc == null || _clipboard.Count == 0) return;
        foreach (string type in DesignTreeRules.Features) if (Kind == "interaction" && _clipboard.Any(n => n.Type == type) && (!DesignTreeRules.Enabled(doc.Settings, "enable_" + type) || !DesignTreeRules.Enabled(doc.Settings, "multiple_" + type) && doc.Nodes.Concat(_clipboard).Count(n => n.Type == type) > 1)) throw new InvalidOperationException("粘贴会超出“" + DesignTreeRules.Label(type) + "”功能数量限制。");
        var ids = _clipboard.ToDictionary(n => n.Id, _ => Guid.NewGuid().ToString("N"));
        foreach (var n in _clipboard) { var copy = System.Text.Json.JsonSerializer.Deserialize<DesignTreeNode>(System.Text.Json.JsonSerializer.Serialize(n, LevelDocument.Options), LevelDocument.Options)!; copy.Id = ids[n.Id]; copy.X += 60; copy.Y += 60; copy.Children = n.Children.Where(ids.ContainsKey).Select(id => ids[id]).ToList(); doc.Nodes.Add(copy); }
        _selected = ids[_clipboard[0].Id]; Edited(); RenderInspector();
    }
    /// <summary>同步受影响节点内容，平移、缩放及拖动复用 Godot 原生节点。</summary>
    private void SyncGraph()
    {
        if (_graph == null) return; _syncing = true;
        try
        {
            var nodes = Session.Document?.Nodes ?? new(); var ids = nodes.Select(n => n.Id).ToHashSet(); _graph.ClearConnections();
            foreach (string id in _visuals.Keys.Where(id => !ids.Contains(id)).ToArray()) { var node = _visuals[id]; _graphIds.Remove(node.Name); _graph.RemoveChild(node); node.QueueFree(); _visuals.Remove(id); _summaries.Remove(id); }
            foreach (var n in nodes)
            {
                if (!_visuals.TryGetValue(n.Id, out var visual))
                {
                    visual = new GraphNode { Name = "node_" + ++_visualIndex, CustomMinimumSize = new Vector2(215, 0) }; _graph.AddChild(visual); _visuals[n.Id] = visual; _graphIds[visual.Name] = n.Id;
                    var summary = Text("", 12); summary.CustomMinimumSize = new Vector2(190, 48); visual.AddChild(summary); _summaries[n.Id] = summary;
                    visual.SetSlot(0, !DesignTreeRules.Fixed(n.Type), 0, new Color("ef343f"), n.Type != "exit" && !n.Type.StartsWith("action."), 0, new Color("ef343f"));
                    visual.AddThemeStyleboxOverride("panel", Box("ffffff", "b9cce4")); visual.AddThemeStyleboxOverride("panel_selected", Box("f2f6ff", "ed3544")); visual.AddThemeStyleboxOverride("titlebar", Box(n.Type.StartsWith("entry.") || n.Type == "start" ? "dce9ff" : n.Type.StartsWith("state.") ? "e1f2ea" : n.Type.StartsWith("phase.") ? "f1eafa" : "eaf1fa", "c8d7eb")); visual.AddThemeStyleboxOverride("titlebar_selected", Box("dce9ff", "ed3544")); UiTheme.SetColor(visual, "title_color", new Color("203650"));
                }
                visual.Title = n.Title; visual.PositionOffset = new Vector2((float)n.X, (float)n.Y); visual.Selected = n.Id == _selected;
                string extra = n.Parameters.ContainsKey("prompt") ? DesignTreeRules.Text(n.Parameters, "prompt") : n.Type.StartsWith("entry.") ? "优先级：" + DesignTreeRules.Value(n.Parameters, "priority") : "排列序号：" + n.Order;
                if (extra.Length > 25) extra = extra[..25] + "…"; _summaries[n.Id].Text = DesignTreeRules.Label(n.Type) + "\n" + extra; visual.TooltipText = n.Title + "\n" + n.Id;
            }
            foreach (var n in nodes) foreach (string child in n.Children) if (_visuals.TryGetValue(child, out var target)) _graph.ConnectNode(_visuals[n.Id].Name, 0, target.Name, 0);
        }
        finally { _syncing = false; }
    }
    /// <summary>选择节点或显示整树配置。</summary>
    public void SelectNode(string id) { _selected = id; _syncing = true; foreach (var pair in _visuals) pair.Value.Selected = pair.Key == id; _syncing = false; RenderInspector(); }
    /// <summary>将全部节点缩放到可见区域，不修改文档布局。</summary>
    public void Fit()
    {
        if (_visuals.Count == 0) return;
        var min = new Vector2(_visuals.Values.Min(n => n.PositionOffset.X), _visuals.Values.Min(n => n.PositionOffset.Y));
        var max = new Vector2(_visuals.Values.Max(n => n.PositionOffset.X + Math.Max(n.Size.X, 215)), _visuals.Values.Max(n => n.PositionOffset.Y + Math.Max(n.Size.Y, 100)));
        Vector2 available = _graph.Size - new Vector2(70, 90), extent = max - min; _graph.Zoom = Math.Clamp(Math.Min(available.X / extent.X, available.Y / extent.Y), .25f, 1f); _graph.ScrollOffset = min * _graph.Zoom - new Vector2(30, 40);
    }
    /// <summary>按层级和排列序号排布节点，仅改变编辑布局并提交一次历史。</summary>
    public void Arrange()
    {
        var doc = Session.Document; if (doc == null) return;
        var depths = new Dictionary<string, int>(); var lookup = doc.Nodes.ToDictionary(n => n.Id); var queue = new Queue<string>();
        foreach (var n in doc.Nodes.Where(n => DesignTreeRules.Fixed(n.Type))) { depths[n.Id] = 0; queue.Enqueue(n.Id); }
        // 首次访问确定深度；即使读入含错误环的草稿也能终止。
        while (queue.TryDequeue(out string? id)) foreach (string child in lookup[id].Children) if (lookup.ContainsKey(child) && depths.TryAdd(child, depths[id] + 1)) queue.Enqueue(child);
        foreach (var group in doc.Nodes.GroupBy(n => depths.GetValueOrDefault(n.Id, 1)))
        { int row = 0; foreach (var n in group.OrderBy(n => n.Order).ThenBy(n => n.Id, StringComparer.Ordinal)) { n.X = 40 + group.Key * 320; n.Y = 40 + row++ * 150; } }
        Edited(); Fit();
    }
    /// <summary>更新保存状态和中文诊断，不扫描项目目录。</summary>
    private void RefreshState()
    {
        var doc = Session.Document; _editor.Visible = doc != null; _empty.Visible = doc == null;
        _heading.Text = (Library == null ? "请先打开游戏设计项目 · " : Path.GetFileName(Path.GetDirectoryName(Library.Root)) + " · ") + Title + (doc == null ? "" : " · " + doc.Title + (Dirty ? " •" : ""));
        _saveButton.Disabled = doc == null || !Dirty; _undoButton.Disabled = !Session.CanUndo; _redoButton.Disabled = !Session.CanRedo; _diagnostics.Clear();
        if (doc != null) { foreach (string message in DesignTreeRules.Validate(doc)) { _diagnostics.AddItem(message); _diagnostics.SetItemTooltip(_diagnostics.ItemCount - 1, message); } Report(_diagnostics.ItemCount == 0 ? "配置检查通过 · 本地文件：" + Session.Path : "有 " + _diagnostics.ItemCount + " 项配置待完善，可先保存草稿。"); }
        UpdateBrowserTitle();
    }
    /// <summary>由主窗口路由功能快捷键，避免触发关卡操作。</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!(key.CtrlPressed || key.MetaPressed)) return false;
        if (key.Keycode == Key.S) { if (key.ShiftPressed) SaveCopy(); else Save(); }
        else if (key.Keycode == Key.N) NewTree(); else if (key.Keycode == Key.Z) History(key.ShiftPressed); else if (key.Keycode == Key.Y) History(true); else return false; return true;
    }
    /// <summary>离开场景时释放当前树的文件锁。</summary>
    public override void _ExitTree() => Session.Dispose();
}
