using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>以任意命名的输入和输出引脚连接节点的通用图编辑器。</summary>
public partial class DesignTreePage : VBoxContainer
{
    /// <summary>与项目目录和自动化接口一致的功能标识。</summary>
    public string Kind => "graph";
    /// <summary>当前页面的本地文件会话。</summary>
    public DesignTreeSession Session { get; } = new();
    /// <summary>当前项目的节点图目录。</summary>
    public DesignTreeLibrary? Library { get; private set; }
    /// <summary>是否有待保护的修改。</summary>
    public bool Dirty => Session.Dirty;
    /// <summary>原生节点画布。</summary>
    private GraphEdit _graph = null!;
    /// <summary>图节点复用缓存。</summary>
    private readonly Dictionary<string, GraphNode> _visuals = new();
    /// <summary>图节点的安全名称到文档标识的映射。</summary>
    private readonly Dictionary<string, string> _graphIds = new();
    /// <summary>右侧正在编辑的节点，空值表示显示图说明。</summary>
    private string _selected = "";
    /// <summary>刷新画布时阻止选择事件回写。</summary>
    private bool _syncing;
    /// <summary>图标题与游戏项目说明。</summary>
    private Label _heading = null!;
    /// <summary>保存结果及操作反馈。</summary>
    private Label _status = null!;
    /// <summary>编辑区容器，未打开图时隐藏。</summary>
    private VBoxContainer _editor = null!;
    /// <summary>没有节点图文件时的引导。</summary>
    private Label _empty = null!;
    /// <summary>贴靠画布右边的属性区。</summary>
    private VBoxContainer _fields = null!;
    /// <summary>属性区的独立滚动视口。</summary>
    private ScrollContainer _details = null!;
    /// <summary>当前节点的连线，用于准确断开多条线中的某一条。</summary>
    private VBoxContainer? _connections;
    /// <summary>正在输入文字或拖动取色器，完成后合并提交。</summary>
    private bool _editing;
    /// <summary>保存和历史操作按钮。</summary>
    private Button _saveButton = null!, _undoButton = null!, _redoButton = null!;
    /// <summary>待执行的未保存确认操作。</summary>
    private Action? _guarded;
    /// <summary>统一未保存确认窗口。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>当前多选节点的复制缓冲。</summary>
    private DesignTreeDocument? _clipboard;
    /// <summary>由画布生成的递增安全节点名。</summary>
    private int _visualIndex;

    /// <summary>创建目录、画布、参数表和本地保存入口。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        var header = new HBoxContainer(); AddChild(header); _heading = Text(Title + " · 请先打开游戏设计项目", 20); _heading.SizeFlagsHorizontal = SizeFlags.ExpandFill; _heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; header.AddChild(_heading);
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body); BuildBrowser(body);
        var area = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(area);
        _empty = Text("右键左侧“节点图”新建流程图，或导入旧树。双击文件即可编辑。", 15); _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart; area.AddChild(_empty);
        _editor = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false }; area.AddChild(_editor);
        var toolbar = new HFlowContainer(); _editor.AddChild(toolbar);
        toolbar.AddChild(Button("添加节点", AddNode)); toolbar.AddChild(Button("复制", CopyNodes)); toolbar.AddChild(Button("粘贴", PasteNodes)); toolbar.AddChild(Button("删除", DeleteSelected));
        _undoButton = Button("撤销", () => History(false)); toolbar.AddChild(_undoButton); _redoButton = Button("重做", () => History(true)); toolbar.AddChild(_redoButton);
        _saveButton = Button("保存", () => Save()); toolbar.AddChild(_saveButton); toolbar.AddChild(Button("另存副本", SaveCopy));
        toolbar.AddChild(Button("自动排布", Arrange)); toolbar.AddChild(Button("查看全部", Fit));
        var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; _editor.AddChild(split);
        split.AddThemeConstantOverride("separation", 0);
        _graph = new GraphEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(220, 220), ShowMenu = false, PanningScheme = GraphEdit.PanningSchemeEnum.Zooms, MinimapEnabled = false, RightDisconnects = true, SnappingDistance = 20, ZoomMin = .15f, ZoomMax = 2f, ConnectionLinesAntialiased = true }; split.AddChild(_graph);
        _graph.AddThemeStyleboxOverride("panel", Box("f7faff", "d8e3f0")); UiTheme.SetColor(_graph, "grid_minor", new Color("e6edf6")); UiTheme.SetColor(_graph, "grid_major", new Color("ccd9ea"));
        _graph.ConnectionRequest += (a, i, b, j) => ConnectVisual(a, (int)i, b, (int)j, false);
        _graph.DisconnectionRequest += (a, i, b, j) => ConnectVisual(a, (int)i, b, (int)j, true);
        _graph.PopupRequest += _ => ShowNodeMenu();
        _graph.NodeSelected += node => { if (!_syncing && _graphIds.TryGetValue(node.Name, out var id)) Inspect(id); };
        _graph.NodeDeselected += node =>
        {
            if (!_syncing && _graphIds.TryGetValue(node.Name, out var id) && _selected == id)
                Inspect(_visuals.FirstOrDefault(p => p.Key != id && p.Value.Selected).Key ?? "");
        };
        _graph.EndNodeMove += CommitMove;
        _graph.DeleteNodesRequest += _ => DeleteSelected(); _graph.DuplicateNodesRequest += () => { CopyNodes(); PasteNodes(); }; _graph.CopyNodesRequest += CopyNodes; _graph.PasteNodesRequest += PasteNodes;
        var inspector = new PanelContainer { CustomMinimumSize = new Vector2(272, 0) }; split.AddChild(inspector);
        inspector.AddThemeStyleboxOverride("panel", Box("ffffff", "d8e3f0"));
        _details = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true }; inspector.AddChild(_details);
        _fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _fields.AddThemeConstantOverride("separation", 8); _details.AddChild(_fields);
        _status = Text("", 12); _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; AddChild(_status);
        _unsaved = new ConfirmationDialog { Title = "保存" + Title + "修改？", DialogText = "当前节点图有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) { var next = _guarded; _guarded = null; next?.Invoke(); } };
        _unsaved.CustomAction += _ => Try(() => { try { Session.Discard(); } catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { Session.Reset(); } SyncGraph(); RenderInspector(); RefreshState(); var next = _guarded; _guarded = null; next?.Invoke(); });
        _unsaved.Canceled += () => { _guarded = null; RefreshBrowser(); };
        RefreshBrowser();
    }
    /// <summary>页面中文功能名称。</summary>
    private string Title => "节点图";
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
        Session.Reset(); Library = library; _selected = ""; _clipboard = null; _search.Text = ""; _context = ""; SyncGraph(); RenderInspector(); RefreshBrowser(); RefreshState();
    }
    /// <summary>跨图、跨项目、切页和退出时保护未保存修改。</summary>
    public void Guard(Action next) { CommitMove(); if (!Dirty) { next(); return; } _guarded = next; _unsaved.PopupCentered(new Vector2I(490, 180)); }
    /// <summary>打开节点图文件，失败时保留原有文档与画布。</summary>
    public void Open(string path)
    {
        Try(() => { if (Library == null || !Library.Contains(path) || !path.EndsWith(Library.Extension, StringComparison.OrdinalIgnoreCase)) throw new IOException("节点图文件不属于当前项目和功能。"); Session.Open(path, Kind); _selected = ""; SyncGraph(); RenderInspector(); RefreshBrowser(path); RefreshState(); CallDeferred(nameof(Fit)); });
    }
    /// <summary>保存本地文件；允许配置尚未完成的草稿。</summary>
    public bool Save()
    {
        try { CommitMove(); Session.Save(); RefreshState(); Report("已保存到本地：" + Session.Path); return true; }
        catch (Exception e) { Report(e.Message, true); return false; }
    }
    /// <summary>将属性或结构编辑提交为一次撤销操作。</summary>
    private void Edited(bool graph = true) { _editing = false; Session.Commit(); if (graph) SyncGraph(); RefreshState(); }
    /// <summary>撤销或重做后恢复参数与节点，保持文件保存点。</summary>
    public void History(bool redo) { CommitMove(); Session.History(redo); SyncGraph(); RenderInspector(); RefreshState(); }
    /// <summary>仅在移动完成时读取位置并提交历史，鼠标移动不重建节点。</summary>
    private void CommitMove()
    {
        if (_syncing || Session.Document == null) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit field && field.GetParent() is SpinBox count && _fields.IsAncestorOf(count)) count.Apply();
        FinishEdit(); bool changed = false;
        foreach (var n in Session.Document.Nodes) if (_visuals.TryGetValue(n.Id, out var visual) && (Math.Abs(n.X - visual.PositionOffset.X) > .01 || Math.Abs(n.Y - visual.PositionOffset.Y) > .01)) { n.X = visual.PositionOffset.X; n.Y = visual.PositionOffset.Y; changed = true; }
        if (changed) { Session.Commit(); RefreshState(); }
    }
    /// <summary>在视口中添加节点；连续添加时错开标题，便于拖动。</summary>
    private void AddNode()
    {
        var position = (_graph.ScrollOffset + _graph.Size * .5f) / _graph.Zoom - new Vector2(108, 38);
        while (_visuals.Values.Any(v => v.PositionOffset.DistanceTo(position) < 28)) position += new Vector2(40, 40);
        AddAt(position);
    }

    /// <summary>在画布指定位置创建普通节点，不猜测用户要连接的引脚。</summary>
    private void AddAt(Vector2 position)
    {
        if (Session.Document == null) return;
        CommitMove();
        var node = Session.Document.Add(position.X, position.Y);
        _selected = node.Id; Edited(); RenderInspector();
    }

    /// <summary>右键新建时使用鼠标指向的画布位置。</summary>
    private void ShowNodeMenu()
    {
        var local = _graph.GetLocalMousePosition();
        var position = (_graph.ScrollOffset + local) / _graph.Zoom;
        var menu = new PopupMenu(); AddChild(menu);
        menu.AddItem("在此添加节点", 0);
        menu.IdPressed += _ => Try(() => AddAt(position));
        menu.PopupHide += menu.QueueFree;
        var transform = GetViewport().GuiEmbedSubwindows ? _graph.GetGlobalTransformWithCanvas() : _graph.GetScreenTransform();
        menu.Popup(new Rect2I((Vector2I)(transform * local), Vector2I.Zero));
    }

    /// <summary>保留两端真实引脚索引，只更新发生变化的连线。</summary>
    private void ConnectVisual(StringName from, int output, StringName to, int input, bool remove)
    {
        Try(() =>
        {
            var doc = Session.Document;
            if (doc == null || !_graphIds.TryGetValue(from, out var a) || !_graphIds.TryGetValue(to, out var b)) return;
            FinishEdit();
            var edge = new DesignTreeEdge(a, output, b, input);
            if (remove)
            {
                if (!doc.Edges.Remove(edge)) return;
                _graph.DisconnectNode(from, output, to, input);
            }
            else
            {
                if (doc.Edges.Contains(edge)) return;
                doc.Connect(a, output, b, input);
                _graph.ConnectNode(from, output, to, input);
            }
            Edited(false); RefreshConnections();
        });
    }

    /// <summary>删除所选节点及其连线，一次撤销可整体恢复。</summary>
    public void DeleteSelected()
    {
        if (Session.Document == null) return;
        FinishEdit();
        var ids = _visuals.Where(p => p.Value.Selected).Select(p => p.Key).ToArray();
        Session.Document.Delete(ids); _selected = ""; Edited(); RenderInspector();
    }

    /// <summary>复制多选节点，只保留它们之间的连线。</summary>
    public void CopyNodes()
    {
        if (Session.Document == null) return;
        CommitMove();
        var ids = _visuals.Where(p => p.Value.Selected).Select(p => p.Key).ToArray();
        if (ids.Length == 0) return;
        _clipboard = new DesignTreeDocument();
        _clipboard.Paste(Session.Document, ids, 0, 0);
        Report("已复制 " + ids.Length + " 个节点。");
    }

    /// <summary>粘贴时分配独立标识，并选中新节点以便整体移动。</summary>
    public void PasteNodes()
    {
        if (Session.Document == null || _clipboard == null) return;
        CommitMove();
        var copies = Session.Document.Paste(_clipboard, _clipboard.Nodes.Select(n => n.Id));
        _selected = copies[0].Id; Edited();
        _syncing = true;
        foreach (var n in copies) _visuals[n.Id].Selected = true;
        _syncing = false; RenderInspector();
    }

    /// <summary>切图、历史回退和批量编辑后刷新画布，复用未删除的节点。</summary>
    private void SyncGraph()
    {
        if (_graph == null) return;
        _syncing = true;
        try
        {
            var nodes = Session.Document?.Nodes ?? new(); var ids = nodes.Select(n => n.Id).ToHashSet();
            _graph.ClearConnections();
            foreach (string id in _visuals.Keys.Where(id => !ids.Contains(id)).ToArray())
            {
                var visual = _visuals[id]; _graphIds.Remove(visual.Name); _visuals.Remove(id);
                _graph.RemoveChild(visual); visual.QueueFree();
            }
            foreach (var n in nodes)
            {
                if (!_visuals.TryGetValue(n.Id, out var visual))
                {
                    visual = new GraphNode { Name = "node_" + ++_visualIndex, CustomMinimumSize = new Vector2(216, 0), AutoTranslateMode = AutoTranslateModeEnum.Disabled };
                    _graph.AddChild(visual); _visuals[n.Id] = visual; _graphIds[visual.Name] = n.Id;
                }
                visual.PositionOffset = new Vector2((float)n.X, (float)n.Y); visual.Selected = n.Id == _selected;
                UpdateNode(n);
            }
            if (Session.Document != null)
                foreach (var edge in Session.Document.Edges)
                    _graph.ConnectNode(_visuals[edge.From].Name, edge.Output, _visuals[edge.To].Name, edge.Input);
        }
        finally { _syncing = false; }
    }

    /// <summary>只在当前属性目标变化时切换右侧面板。</summary>
    private void Inspect(string id)
    {
        if (_selected == id) return;
        FinishEdit(); _selected = id; RenderInspector();
    }

    /// <summary>从右侧连线列表定位另一端。</summary>
    public void SelectNode(string id)
    {
        _syncing = true;
        foreach (var pair in _visuals) pair.Value.Selected = pair.Key == id;
        _syncing = false;
        Inspect(id);
    }

    /// <summary>将全部节点缩放到可见区域，不修改文档布局。</summary>
    public void Fit()
    {
        if (_visuals.Count == 0) return;
        var min = new Vector2(_visuals.Values.Min(n => n.PositionOffset.X), _visuals.Values.Min(n => n.PositionOffset.Y));
        var max = new Vector2(_visuals.Values.Max(n => n.PositionOffset.X + Math.Max(n.Size.X, 215)), _visuals.Values.Max(n => n.PositionOffset.Y + Math.Max(n.Size.Y, 100)));
        Vector2 available = _graph.Size - new Vector2(70, 90), extent = max - min; _graph.Zoom = Math.Clamp(Math.Min(available.X / extent.X, available.Y / extent.Y), _graph.ZoomMin, 1f); _graph.ScrollOffset = (max + min) * .5f * _graph.Zoom - _graph.Size * .5f;
    }
    /// <summary>沿连线从左向右排布分支和汇合，按实际节点尺寸留白，循环部分任选起点。</summary>
    public void Arrange()
    {
        var doc = Session.Document; if (doc == null) return;
        CommitMove();
        var incoming = doc.Edges.ToLookup(e => e.To);
        var outgoing = doc.Edges.ToLookup(e => e.From);
        var remaining = doc.Nodes.ToDictionary(n => n.Id, n => incoming[n.Id].Count());
        var depths = doc.Nodes.ToDictionary(n => n.Id, _ => 0);
        var queue = new Queue<string>(remaining.Where(p => p.Value == 0).Select(p => p.Key));
        int next = 0;
        while (remaining.Count > 0)
        {
            if (queue.Count == 0)
            {
                while (!remaining.ContainsKey(doc.Nodes[next].Id)) next++;
                queue.Enqueue(doc.Nodes[next].Id);
            }
            string id = queue.Dequeue();
            remaining.Remove(id);
            foreach (var edge in outgoing[id].Where(e => remaining.ContainsKey(e.To)))
            {
                depths[edge.To] = Math.Max(depths[edge.To], depths[id] + 1);
                if (--remaining[edge.To] == 0) queue.Enqueue(edge.To);
            }
        }
        double x = 40;
        foreach (var group in doc.Nodes.GroupBy(n => depths[n.Id]).OrderBy(g => g.Key))
        {
            double y = 40;
            foreach (var n in group)
            {
                n.X = x; n.Y = y;
                y += _visuals[n.Id].GetCombinedMinimumSize().Y + 48;
            }
            x += group.Max(n => _visuals[n.Id].GetCombinedMinimumSize().X) + 100;
        }
        Edited(); Fit();
    }

    /// <summary>更新保存点和操作提示，不扫描磁盘。</summary>
    private void RefreshState()
    {
        var doc = Session.Document; _editor.Visible = doc != null; _empty.Visible = doc == null;
        bool dirty = Dirty;
        _heading.Text = Title + (doc == null ? "" : "  /  " + doc.Title + (dirty ? " •" : ""));
        _saveButton.Disabled = !dirty; _undoButton.Disabled = !Session.CanUndo && !_editing; _redoButton.Disabled = !Session.CanRedo || _editing;
        Report(doc == null ? "" : $"{doc.Nodes.Count} 个节点 · {doc.Edges.Count} 条连线    拖动红色引脚连线 · 拖出输入端断线 · 右键添加 · 中键平移 · 滚轮缩放");
        UpdateBrowserTitle();
    }
    /// <summary>由主窗口路由功能快捷键，避免触发关卡操作。</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!(key.CtrlPressed || key.MetaPressed)) return false;
        if (key.Keycode == Key.S) { if (key.ShiftPressed) SaveCopy(); else Save(); }
        else if (key.Keycode == Key.N) NewTree(); else if (key.Keycode == Key.Z) History(key.ShiftPressed); else if (key.Keycode == Key.Y) History(true); else return false; return true;
    }
    /// <summary>离开场景时释放当前图的文件锁。</summary>
    public override void _ExitTree() => Session.Dispose();
}
