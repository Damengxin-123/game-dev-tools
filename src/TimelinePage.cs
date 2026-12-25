using Godot;
using System;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>独立的游戏背景故事时间线页面，左侧管理数据，右侧直接编辑时间轴卡片。</summary>
public partial class TimelinePage : VBoxContainer
{
    /// <summary>当前项目时间线会话。</summary>
    public TimelineSession Session { get; private set; } = new();
    /// <summary>是否有需要保护的未保存修改。</summary>
    public bool Dirty => Session.Dirty;
    /// <summary>时间线原生画布。</summary>
    public TimelineCanvas Canvas { get; private set; } = null!;
    /// <summary>当前项目名。</summary>
    private string _project = "";
    /// <summary>页面标题及未保存标志。</summary>
    private Label _heading = null!;
    /// <summary>操作反馈。</summary>
    private Label _status = null!;
    /// <summary>条目搜索。</summary>
    private LineEdit _search = null!;
    /// <summary>分组条目列表。</summary>
    private Tree _tree = null!;
    /// <summary>画布右键菜单。</summary>
    private PopupMenu _menu = null!;
    /// <summary>列表刷新期间屏蔽信号。</summary>
    private bool _syncing;
    /// <summary>基本刻度输入。</summary>
    private SpinBox _step = null!;
    /// <summary>保存与撤销重做按钮。</summary>
    private Button _save = null!, _undo = null!, _redo = null!;
    /// <summary>右键菜单创建时的绝对故事年。</summary>
    private double _contextYear;
    /// <summary>未保存保护对话框。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>保护完成后继续的操作。</summary>
    private Action? _afterGuard;
    /// <summary>用于保全内存草稿的另存对话框。</summary>
    private FileDialog _copy = null!;

    /// <summary>构建原生导航、时间项目树、画板及画板右上角刻度设置。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        _heading = Text("时间线 · 请先打开游戏设计项目", 20); AddChild(_heading);
        var body = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body);
        var browser = new VBoxContainer { CustomMinimumSize = new Vector2(225, 0) }; body.AddChild(browser);
        browser.AddChild(Text("时间线项目管理", 17));
        _search = new LineEdit { PlaceholderText = "查找名称、时间或设定…" }; browser.AddChild(_search); _search.TextChanged += _ => RefreshTree();
        var add = new HFlowContainer(); browser.AddChild(add);
        add.AddChild(Button("＋时间点", () => CreateAtView("point"))); add.AddChild(Button("＋时间段", () => CreateAtView("period"))); add.AddChild(Button("＋时代", () => CreateAtView("era")));
        _tree = new Tree { HideRoot = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(220, 180), AllowRmbSelect = true }; browser.AddChild(_tree);
        _tree.ItemSelected += () => { if (!_syncing && _tree.GetSelected() is { } item && item.GetMetadata(0).AsString() is { Length: > 0 } id && !id.StartsWith("$kind:")) { Canvas.Flush(); Canvas.Select(id, true); } };
        _tree.ItemActivated += () => { string id = _tree.GetSelected()?.GetMetadata(0).AsString() ?? ""; Canvas.Select(id, true); };
        var manage = new HBoxContainer(); browser.AddChild(manage); manage.AddChild(Button("复制条目", Duplicate)); manage.AddChild(Button("删除条目", Delete));
        var guide = Text("点击列表定位卡片\n拖动卡片标题调整排版\n红色手柄调整日期\n时代轴单独分组管理", 12); guide.AutowrapMode = TextServer.AutowrapMode.WordSmart; browser.AddChild(guide);
        var area = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(area);
        var toolbar = new HFlowContainer(); area.AddChild(toolbar);
        _save = Button("保存时间线", () => Save()); toolbar.AddChild(_save); toolbar.AddChild(Button("另存副本", SaveCopy));
        _undo = Button("撤销", () => History(false)); toolbar.AddChild(_undo); _redo = Button("重做", () => History(true)); toolbar.AddChild(_redo);
        toolbar.AddChild(Button("回到零点", () => Canvas.Home())); toolbar.AddChild(Button("查看全部", () => Canvas.Fit()));
        toolbar.AddChild(Button("－", () => Canvas.Zoom(1 / 1.2, Canvas.Size.X / 2))); toolbar.AddChild(Button("＋", () => Canvas.Zoom(1.2, Canvas.Size.X / 2)));
        var settings = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End }; area.AddChild(settings);
        settings.AddChild(Text("基本刻度（年）", 12)); _step = new DecimalSpinBox { MinValue = .01, MaxValue = 1000000, Step = .01, Value = 1, CustomMinimumSize = new Vector2(125, 0), UpdateOnTextChanged = false }; settings.AddChild(_step);
        _step.TooltipText = "默认每年一格；十倍和百倍刻度逐级加粗。缩远时自动省略过密细线。拖动日期按此步长吸附。";
        _step.ValueChanged += value => { if (!_syncing && Session.Document is { } doc) { Canvas.Flush(); doc.BasicStep = value; Canvas.CommitEdit(); } };
        Canvas = new TimelineCanvas { Session = Session, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; area.AddChild(Canvas);
        Canvas.Changed += Refresh; Canvas.DraftChanged += RefreshHeading; Canvas.Message += Report;
        Canvas.SelectionChanged += SelectTree;
        _menu = new PopupMenu(); AddChild(_menu); _menu.AddItem("创建时间点", 0); _menu.AddItem("创建时间段", 1); _menu.AddItem("创建时代", 2);
        _menu.IdPressed += id => Try(() => Create(id == 0 ? "point" : id == 1 ? "period" : "era", _contextYear));
        Canvas.ContextRequested += (year, position) => { _contextYear = year; var transform = GetViewport().GuiEmbedSubwindows ? Canvas.GetGlobalTransformWithCanvas() : Canvas.GetScreenTransform(); _menu.ResetSize(); _menu.Popup(new Rect2I((Vector2I)(transform * position), Vector2I.Zero)); };
        _status = Text("请先打开游戏设计项目。", 12); _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; AddChild(_status);
        AddChild(Text("左键拖动画布 · 右键创建 · 滚轮缩放 · 拖动红色零点／箭头／区间两端 · Esc 取消拖动 · Ctrl+S 保存", 11));
        _unsaved = new ConfirmationDialog { Title = "保存时间线修改？", DialogText = "当前游戏的背景故事时间线有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) ContinueGuard(); };
        _unsaved.CustomAction += _ => Try(() => { Session.Discard(); Canvas.RefreshVisuals(); Refresh(); ContinueGuard(); });
        _unsaved.Canceled += () => _afterGuard = null;
        _copy = new FileDialog { Title = "另存时间线副本", FileMode = FileDialog.FileModeEnum.SaveFile, Access = FileDialog.AccessEnum.Filesystem, Filters = new[] { "*.timeline.json ; 时间线文件" }, UseNativeDialog = true }; AddChild(_copy);
        _copy.FileSelected += path => Try(() => { Canvas.Flush(); if (string.Equals(Path.GetFullPath(path), Session.Path, StringComparison.OrdinalIgnoreCase)) { Save(); return; } if (File.Exists(path + ".lock")) throw new IOException("目标时间线已有编辑锁。"); if (Session.Document is { } doc) { TimelineDocument.Parse(doc.Json()); LevelDocument.AtomicWrite(path, doc.Json()); Report("已另存副本，当前时间线的未保存状态保持不变。" ); } });
        Refresh();
    }

    /// <summary>创建统一中文标签。</summary>
    private static Label Text(string value, int size = 14) { var label = new Label { Text = value }; label.AddThemeFontSizeOverride("font_size", size); return label; }
    /// <summary>创建中文操作按钮，异常在当前页面反馈。</summary>
    private Button Button(string text, Action action) { var button = new Button { Text = text }; button.Pressed += () => Try(action); return button; }
    /// <summary>捕获可恢复异常，保留编辑草稿。</summary>
    private void Try(Action action) { try { action(); } catch (Exception error) { Report(error.Message); } }
    /// <summary>显示可读操作反馈及完整悬停文本。</summary>
    private void Report(string text) { _status.Text = text; _status.TooltipText = text; }

    /// <summary>绑定已成功读取的候选会话，之后才释放旧项目锁。</summary>
    public void Bind(TimelineSession session, string project)
    {
        Canvas.FinishDrag(); Session.Dispose(); Session = session; Canvas.Session = session; _project = project; _search.Text = ""; Canvas.ResetView(); Refresh();
    }

    /// <summary>为新条目选择当前视口中心对应的故事年。</summary>
    private void CreateAtView(string kind)
    {
        if (Session.Document == null) { Report("请先在项目管理中创建或打开游戏设计项目。"); return; }
        Canvas.Flush(); Create(kind, Math.Round((Canvas.YearAt(Canvas.Size.X / 2) - Session.Document.ZeroYear) / Session.Document.BasicStep) * Session.Document.BasicStep + Session.Document.ZeroYear);
    }

    /// <summary>创建一个时间点、时间段或时代，不允许时代范围重叠。</summary>
    public TimelineEntry? Create(string kind, double year)
    {
        var doc = Session.Document; if (doc == null) return null; Canvas.Flush();
        string title = kind == "era" ? "新时代" : kind == "period" ? "新时间段" : "新时间点";
        int suffix = 1; string name = title; while (doc.Entries.Any(e => e.Name == name)) name = title + " " + suffix++;
        var entry = new TimelineEntry { Kind = kind, Name = name, CardY = kind == "era" ? -345 : 105, Start = year, End = kind == "point" ? year : year + 10 * doc.BasicStep };
        doc.SetDates(entry, entry.Start, entry.End);
        // 同一日期附近新增时水平错开卡片，保留箭头与真实日期的关联。
        entry.CardOffset = doc.Entries.Count(e => e.Kind == kind && Math.Abs(e.Start - year) < 2 * doc.BasicStep) * 290;
        doc.Entries.Add(entry); Canvas.CommitEdit(); Canvas.Select(entry.Id, true); Report("已创建“" + entry.Name + "”。可直接在卡片中编辑名称、年份和设定描述。"); return entry;
    }

    /// <summary>复制选中条目的文本与日期；时代副本自动放到最后时代之后。</summary>
    private void Duplicate()
    {
        Canvas.Flush(); var doc = Session.Document; var source = Canvas.Entry(Canvas.Selected); if (doc == null || source == null) return;
        var copy = System.Text.Json.JsonSerializer.Deserialize<TimelineEntry>(System.Text.Json.JsonSerializer.Serialize(source, LevelDocument.Options), LevelDocument.Options)!;
        copy.Id = Guid.NewGuid().ToString("N"); copy.Name += " 副本"; copy.CardOffset += 290;
        if (copy.Kind == "era") { double length = copy.End - copy.Start; copy.Start = doc.Entries.Where(e => e.Kind == "era").Max(e => e.End); copy.End = copy.Start + length; doc.SetDates(copy, copy.Start, copy.End); }
        doc.Entries.Add(copy); Canvas.CommitEdit(); Canvas.Select(copy.Id, true);
    }

    /// <summary>删除当前选中条目，可通过撤销恢复；删除时代后自动刷新纪年归属。</summary>
    private void Delete()
    { Canvas.Flush(); if (Canvas.Entry(Canvas.Selected) is not { } e) return; Session.Document!.Entries.Remove(e); Canvas.Select(""); Canvas.CommitEdit(); Report("已删除“" + e.Name + "”，可撤销恢复。"); }

    /// <summary>更新标题和按钮，不重建列表或卡片。</summary>
    private void RefreshHeading()
    {
        _heading.Text = "时间线 · " + (_project == "" ? "请先打开游戏设计项目" : _project + " · 背景故事" + (Dirty ? " •" : ""));
        _save.Disabled = Session.Document == null || !Dirty; _undo.Disabled = !Session.CanUndo; _redo.Disabled = !Session.CanRedo;
    }

    /// <summary>刷新提交后的树、设置和保存状态。</summary>
    private void Refresh()
    { RefreshHeading(); _syncing = true; _step.Editable = Session.Document != null; _step.Value = Session.Document?.BasicStep ?? 1; _syncing = false; RefreshTree(); }

    /// <summary>按类型与时间顺序分组管理条目，保留搜索、选择和折叠状态。</summary>
    private void RefreshTree()
    {
        if (_tree == null) return; _syncing = true;
        var collapsed = new System.Collections.Generic.HashSet<string>();
        for (var group = _tree.GetRoot()?.GetFirstChild(); group != null; group = group.GetNext()) if (group.Collapsed) collapsed.Add(group.GetText(0).Split('（')[0]);
        _tree.Clear(); var root = _tree.CreateItem();
        try
        {
            foreach (var (kind, title) in new[] { ("point", "时间点"), ("period", "时间段"), ("era", "时代轴") })
            {
                var group = _tree.CreateItem(root); var entries = Session.Document?.Entries.Where(e => e.Kind == kind).OrderBy(e => e.Start).ToArray() ?? Array.Empty<TimelineEntry>();
                group.SetText(0, title + "（" + entries.Length + "）"); group.SetSelectable(0, false); group.SetMetadata(0, "$kind:" + kind); group.Collapsed = collapsed.Contains(title) && !entries.Any(e => e.Id == Canvas.Selected);
                foreach (var e in entries)
                {
                    string date = Session.Document!.Dates(e), query = _search.Text.Trim(); if (query != "" && !(e.Name + " " + e.Description + " " + date).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    var item = _tree.CreateItem(group); item.SetText(0, e.Name); item.SetTooltipText(0, date + "\n" + e.Description); item.SetMetadata(0, e.Id);
                    if (e.Id == Canvas.Selected) item.Select(0);
                }
            }
        }
        finally { _syncing = false; }
    }

    /// <summary>画布选择时同步已有树项，不重建项目列表。</summary>
    private void SelectTree(string id)
    {
        _syncing = true; _tree.DeselectAll();
        for (var group = _tree.GetRoot()?.GetFirstChild(); group != null; group = group.GetNext())
            for (var item = group.GetFirstChild(); item != null; item = item.GetNext()) if (item.GetMetadata(0).AsString() == id) { item.Select(0); group.Collapsed = false; }
        _syncing = false;
    }

    /// <summary>撤销重做后按稳定标识恢复卡片、日期和时代归属。</summary>
    public void History(bool redo) { Canvas.Flush(); Session.History(redo); Canvas.RefreshVisuals(); Refresh(); }
    /// <summary>保存草稿；失败时保留会话与页面。</summary>
    public bool Save()
    {
        try { Canvas.Flush(); Session.Save(); Refresh(); Report("已保存时间线：" + Session.Path); return true; }
        catch (Exception error) { Report(error.Message); return false; }
    }
    /// <summary>将当前草稿另存本地副本，不移动项目中的正式时间线。</summary>
    private void SaveCopy() { if (Session.Document == null) return; Canvas.Flush(); _copy.CurrentFile = "背景故事副本.timeline.json"; _copy.PopupCenteredRatio(.75f); }
    /// <summary>切页、切项目和退出前保护未保存的时间线。</summary>
    public void Guard(Action next) { Canvas.Flush(); if (!Dirty) { next(); return; } _afterGuard = next; _unsaved.PopupCentered(new Vector2I(500, 180)); }
    /// <summary>未保存对话框成功完成后继续原操作。</summary>
    private void ContinueGuard() { var next = _afterGuard; _afterGuard = null; next?.Invoke(); }
    /// <summary>仅在本页面处理保存和历史快捷键。</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!(key.CtrlPressed || key.MetaPressed)) return false;
        if (key.Keycode == Key.S) { if (key.ShiftPressed) SaveCopy(); else Save(); }
        else if (key.Keycode == Key.Z) History(key.ShiftPressed); else if (key.Keycode == Key.Y) History(true); else return false; return true;
    }
    /// <summary>退出时释放当前项目的时间线锁。</summary>
    public override void _ExitTree() => Session.Dispose();
}
