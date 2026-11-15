using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>文档工作区：顶部菜单、可收起分类树与内嵌富文本编辑器。</summary>
public partial class DocumentsPage : VBoxContainer
{
    /// <summary>进程内文档库连接。</summary>
    private DocumentBackend? _backend;
    /// <summary>防止重复启动或并发界面操作。</summary>
    private bool _busy;
    /// <summary>页面释放后禁止异步回调访问控件。</summary>
    private bool _alive;
    /// <summary>合并后端文档变更通知。</summary>
    private bool _refreshPending;
    /// <summary>当前选中文档或分类的归属。</summary>
    private string _category = "";
    /// <summary>按标题搜索文档。</summary>
    private LineEdit _search = null!;
    /// <summary>分类与文档树，支持多选和右键操作。</summary>
    private Tree _tree = null!;
    /// <summary>展开时显示的完整文档浏览区。</summary>
    private VBoxContainer _browser = null!;
    /// <summary>仅收起列表时显示的窄边框及展开按钮。</summary>
    private VBoxContainer _rail = null!;
    /// <summary>文档树右键菜单。</summary>
    private PopupMenu _context = null!;
    /// <summary>正文控件布局区域。</summary>
    private Control _surface = null!;
    /// <summary>主页面富文本正文控件。</summary>
    private DocumentBodyView? _bodyView;
    /// <summary>空白编辑区提示。</summary>
    private Label _empty = null!;
    /// <summary>树刷新时阻止选中事件反馈。</summary>
    private bool _drawingTree;
    /// <summary>连接状态和操作结果。</summary>
    private Label _status = null!;
    /// <summary>当前显示的条目数量。</summary>
    private Label _count = null!;
    /// <summary>需要连接后才可使用的动作。</summary>
    private readonly List<Button> _actions = new();
    /// <summary>当前文档目录快照。</summary>
    private JsonElement _catalog;
    /// <summary>列表索引对应的稳定文档标识。</summary>
    private readonly List<string> _ids = new();
    /// <summary>由主窗口提供当前明暗主题。</summary>
    internal Func<string> Appearance { get; set; } = () => "gold";
    /// <summary>本工具独立的文档库路径，不访问旧工作台数据。</summary>
    internal static string DataDirectory => ProjectSettings.GlobalizePath("user://documents");
    /// <summary>文档库已在主进程运行，兼容验证入口的占位参数。</summary>
    internal static string ExecutablePath => "";

    /// <summary>创建原生文档页面，文档库在首次打开该页时连接。</summary>
    public override void _Ready()
    {
        _alive = true; SizeFlagsVertical = SizeFlags.ExpandFill; SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status = new Label { Visible = false }; AddChild(_status);
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; body.AddThemeConstantOverride("separation", 4); AddChild(body);
        _rail = new VBoxContainer { Visible = false }; body.AddChild(_rail);
        var expand = new Button { Text = "›", TooltipText = "展开文档列表", CustomMinimumSize = new Vector2(24, 28) }; _rail.AddChild(expand); expand.Pressed += () => SetBrowserCollapsed(false);
        _rail.AddChild(new VSeparator { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        _browser = new VBoxContainer { CustomMinimumSize = new Vector2(230, 0) }; body.AddChild(_browser);
        var actions = new HBoxContainer(); _browser.AddChild(actions);
        var collapse = new Button { Text = "‹", TooltipText = "收起文档列表", CustomMinimumSize = new Vector2(24, 28) }; actions.AddChild(collapse); collapse.Pressed += () => SetBrowserCollapsed(true);
        _search = new LineEdit { PlaceholderText = "搜索文档…" }; _browser.AddChild(_search); _search.TextChanged += _ => DrawList();
        _tree = new Tree { Name = "文档树", HideRoot = false, AllowRmbSelect = true, SelectMode = Tree.SelectModeEnum.Multi, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(230, 120) }; _browser.AddChild(_tree);
        _tree.MultiSelected += (selected, column, active) => { if (!_drawingTree && active) { string key = selected.GetMetadata(0).AsString(); _category = key.StartsWith("c:") ? key[2..] : selected.GetParent().GetMetadata(0).AsString()[2..]; } };
        _tree.ItemActivated += OpenSelected;
        _context = new PopupMenu { ForceNative = true }; AddChild(_context);
        foreach (string label in new[] { "打开文档", "新建文档", "新建分类", "重命名分类", "移动 / 排序", "删除已选文档", "删除分类", "全选文档", "重命名文档", "保存文档", "导出文档", "文档密码", "导入文档", "刷新 / 重新连接", "打开文档库目录", "关闭当前文档" }) _context.AddItem(label);
        _context.IdPressed += HandleContextAction;
        _tree.ItemMouseSelected += (position, button) => { if (button == (long)MouseButton.Right) ShowContextMenu(position); };
        _tree.EmptyClicked += (position, button) => { if (button == (long)MouseButton.Right) ShowContextMenu(position); };
        _count = new Label { Visible = false };  _browser.AddChild(_count);
        BuildEditor(body);
        UseNativePopups(this);
        UpdateActions();
    }

    /// <summary>使用独立原生弹出层覆盖正文窗口，避免为了显示菜单而隐藏正文。</summary>
    private static void UseNativePopups(Node node)
    {
        foreach (var child in node.GetChildren(true))
        {
            if (child is Window window && !window.Visible) window.ForceNative = true;
            UseNativePopups(child);
        }
    }

    /// <summary>按连接和选中状态启用右键功能，空白处也允许新建及重新连接。</summary>
    private void ShowContextMenu(Vector2 position)
    {
        bool online = !_busy && _backend?.Online == true;
        string[] selected = Selected();
        for (int index = 0; index < _context.ItemCount; index++)
        {
            bool enabled = index is 13 or 14 ? !_busy : online;
            if (index is 0 or 4) enabled &= selected.Length == 1;
            if (index is 8 or 10 or 11) enabled &= selected.Length == 1 || selected.Length == 0 && _document != null;
            if (index == 5) enabled &= selected.Length > 0;
            if (index is 3 or 6) enabled &= Category(false) is not "" and not "default";
            if (index == 9) enabled &= selected.Length == 1 || _document != null;
            if (index == 15) enabled &= _document != null;
            _context.SetItemDisabled(index, !enabled);
        }
        _context.ResetSize();
        _context.Popup(new Rect2I((Vector2I)(_tree.GetScreenTransform() * position), Vector2I.Zero));
    }

    /// <summary>集中处理列表右键操作，文档功能以选中的条目为目标。</summary>
    private void HandleContextAction(long id)
    {
        if (_busy || (_backend?.Online != true && id is not 13 and not 14)) return;
        switch (id)
        {
            case 0: OpenSelected(); break;
            case 1: Open(""); break;
            case 2: CategoryDialog(false); break;
            case 3: CategoryDialog(true); break;
            case 4: MoveDialog(); break;
            case 5: DeleteSelected(); break;
            case 6: DeleteCategory(); break;
            case 7: SelectAllDocuments(); break;
            case 8: WithSelectedDocument(RenameDocument); break;
            case 9: WithSelectedDocument(() => Run(SaveDocument)); break;
            case 10: WithSelectedDocument(ExportDocument); break;
            case 11: WithSelectedDocument(PasswordDialog); break;
            case 12: ImportDocument(); break;
            case 13: Activate(); break;
            case 14: Directory.CreateDirectory(DataDirectory); OS.ShellOpen(DataDirectory); break;
            case 15: Guard(CloseDocument); break;
        }
    }

    /// <summary>切换到右键选中的文档后执行动作，保留草稿确认及加密解锁流程。</summary>
    private void WithSelectedDocument(Action action)
    {
        string[] selected = Selected();
        if (selected.Length == 0 && _document != null) { action(); return; }
        if (selected.Length != 1) return;
        string id = selected[0];
        if (_document != null && McpText(_document.Value, "id") == id) { action(); return; }
        Guard(() => Run(() => OpenEmbedded(id, action)));
    }

    /// <summary>通过弹窗修改文档标题并保存，替代常驻标题输入栏。</summary>
    private void RenameDocument()
    {
        var input = new LineEdit { Text = _title.Text, PlaceholderText = "文档标题", MaxLength = 200 };
        var dialog = Dialog("重命名文档", () => { if (string.IsNullOrWhiteSpace(input.Text)) return; _title.Text = input.Text.Trim(); Run(SaveDocument); });
        dialog.AddChild(input); dialog.PopupCentered(new Vector2I(420, 130)); input.GrabFocus(); input.SelectAll();
    }

    /// <summary>仅用弹窗显示需要处理的错误或操作反馈，不占用常驻状态栏。</summary>
    private void ShowNotice(string message)
    {
        var dialog = new AcceptDialog { ForceNative = true, Title = "文档", DialogText = message, OkButtonText = "确定" };
        AddChild(dialog); dialog.Confirmed += dialog.QueueFree; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }

    /// <summary>仅折叠浏览区，保留窄边框及单个展开按钮。</summary>
    private void SetBrowserCollapsed(bool collapsed)
    { _browser.Visible = !collapsed; _rail.Visible = collapsed; }
    /// <summary>打开唯一选中的文档。</summary>
    private void OpenSelected() { var ids = Selected(); if (ids.Length == 1) Open(ids[0]); else ShowNotice("请选择一篇文档。"); }
    /// <summary>选择树中所有可见文档，排除分类节点。</summary>
    private void SelectAllDocuments()
    { for (var folder = _tree.GetRoot()?.GetFirstChild(); folder != null; folder = folder.GetNext()) for (var item = folder.GetFirstChild(); item != null; item = item.GetNext()) item.Select(0); }
    /// <summary>仅在其他页面的内嵌模态窗口出现时让出覆盖层；文档自身使用原生弹窗。</summary>
    private static bool HasPopup(Node node)
    { foreach (var child in node.GetChildren(true)) { if (child is Window window && window.Visible && !window.ForceNative && (window is PopupMenu || window is AcceptDialog || window.Exclusive) || HasPopup(child)) return true; } return false; }

    /// <summary>创建受连接状态约束的动作按钮。</summary>
    private void AddAction(Node parent, string text, Action action)
    { var button = new Button { Text = text }; parent.AddChild(button); button.Pressed += action; _actions.Add(button); }

    /// <summary>首次打开或重连时启动隔离服务，随后获取文档目录。</summary>
    internal void Activate() => Run(() => ConnectLibrary(DataDirectory));

    /// <summary>连接指定的独立文档库，验证时传入临时目录。</summary>
    internal async Task ConnectLibrary(string directory)
    {
        if (_backend?.Online != true)
        {
            _backend?.Dispose(); _backend = new DocumentBackend();
            _status.Text = "正在连接文档服务…";
            await _backend.Start(ExecutablePath, directory); _backend.EmbeddedEditorOpen = () => _document != null; _libraryDirectory = Path.GetFullPath(directory);
        }
        await RefreshCatalog();
    }

    /// <summary>统一处理异步操作、错误与按钮状态，避免阻塞 Godot 界面。</summary>
    private async void Run(Func<Task> operation)
    {
        if (_busy || !_alive) return;
        _busy = true; UpdateActions();
        try { await operation(); }
        catch (Exception error) { if (_alive) ShowNotice("操作未完成：" + error.Message); }
        finally { _busy = false; if (_alive) UpdateActions(); }
    }

    /// <summary>更新后台动作可用性。</summary>
    private void UpdateActions() { foreach (var button in _actions) button.Disabled = _busy || _backend?.Online != true; }

    /// <summary>在主线程合并保存和分类变更通知。</summary>
    public override void _Process(double delta)
    {
        ProcessEditor();
        _bodyView?.Update(HasPopup(GetTree().Root));
        while (_backend != null && _backend.Events.TryDequeue(out string? topic))
        {
            if (topic == "notes") _refreshPending = true;
            if (topic == "disconnected") { ShowNotice("文档服务已断开，请点击重新连接。"); UpdateActions(); }
        }
        if (_refreshPending && !_busy && _backend?.Online == true)
        { _refreshPending = false; Run(RefreshCatalog); }
    }

    /// <summary>释放连接，正文控件和文档库在页面释放时一并关闭。</summary>
    public override void _ExitTree() { _alive = false; _bodyView?.Dispose(); _backend?.Dispose(); }

    /// <summary>获取当前分类标识，创建文档时使用默认分类兜底。</summary>
    private string Category(bool fallback = true) => _category.Length == 0 && fallback ? "default" : _category;

    /// <summary>读取多选树中文档的稳定标识。</summary>
    private string[] Selected()
    {
        var ids = new List<string>(); TreeItem? item = null;
        while ((item = _tree.GetNextSelected(item)) != null) { string key = item.GetMetadata(0).AsString(); if (key.StartsWith("d:")) ids.Add(key[2..]); }
        return ids.ToArray();
    }

    /// <summary>刷新分类快照并重建文档树，保留选中和展开状态。</summary>
    private async Task RefreshCatalog()
    {
        var data = await _backend!.Request("getNotes"); if (!_alive) return;
        _catalog = data; if (!_catalog.GetProperty("categories").EnumerateArray().Any(x => x.GetProperty("id").GetString() == _category)) _category = ""; DrawList();
        if (_document != null) { string id = McpText(_document.Value, "id"); var item = _catalog.GetProperty("items").EnumerateArray().FirstOrDefault(x => McpText(x, "id") == id); if (item.ValueKind == JsonValueKind.Object) _documentCategory = _baselineCategory = McpText(item, "categoryId"); }
        _status.Text = "已连接 · 保存后自动刷新";
    }

    /// <summary>按分类显示树状文档列表，搜索时仅显示匹配标题及所属分类。</summary>
    private void DrawList()
    {
        if (_tree == null || _catalog.ValueKind != JsonValueKind.Object) return;
        var selected = Selected().ToHashSet(); var collapsed = new HashSet<string>();
        for (var old = _tree.GetRoot()?.GetFirstChild(); old != null; old = old.GetNext()) if (old.Collapsed) collapsed.Add(old.GetMetadata(0).AsString());
        _drawingTree = true; _tree.Clear(); _ids.Clear();
        var root = _tree.CreateItem(); root.SetText(0, "全部文档"); root.SetMetadata(0, "c:"); string query = _search.Text.Trim();
        foreach (var category in _catalog.GetProperty("categories").EnumerateArray())
        {
            string categoryId = category.GetProperty("id").GetString()!;
            var entries = _catalog.GetProperty("items").EnumerateArray().Where(x => x.GetProperty("categoryId").GetString() == categoryId && (x.GetProperty("title").GetString() ?? "").Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (query.Length > 0 && entries.Length == 0) continue;
            var folder = _tree.CreateItem(root); folder.SetText(0, category.GetProperty("name").GetString()); folder.SetMetadata(0, "c:" + categoryId); folder.Collapsed = query.Length == 0 && collapsed.Contains("c:" + categoryId);
            foreach (var entry in entries)
            {
                string id = entry.GetProperty("id").GetString()!; var node = _tree.CreateItem(folder); node.SetText(0, entry.GetProperty("title").GetString()); node.SetMetadata(0, "d:" + id); node.SetTooltipText(0, "双击打开 · 右键管理\n更新于：" + entry.GetProperty("updatedAt").GetString()); _ids.Add(id);
                if (selected.Contains(id)) node.Select(0);
            }
        }
        _drawingTree = false; _count.Text = $"{_ids.Count} 篇文档 · 右键管理";
    }

    /// <summary>打开新文档或已有文档，编辑器处理切换确认及密码解锁。</summary>
    private void Open(string id) => Guard(() => Run(() => OpenEmbedded(id)));

    /// <summary>建立可取消、确认后自动释放的原生对话框。</summary>
    private ConfirmationDialog Dialog(string title, Action confirmed)
    {
        var dialog = new ConfirmationDialog { ForceNative = true, Title = title, OkButtonText = "确定", CancelButtonText = "取消" }; AddChild(dialog);
        dialog.Confirmed += () => { confirmed(); dialog.QueueFree(); }; dialog.Canceled += dialog.QueueFree; return dialog;
    }

    /// <summary>创建或重命名分类，默认分类保留原有名称。</summary>
    private void CategoryDialog(bool rename)
    {
        string id = rename ? Category(false) : "";
        if (rename && (id == "" || id == "default")) { ShowNotice("请选择一个自建分类。"); return; }
        var input = new LineEdit { PlaceholderText = "分类名称", Text = rename ? _catalog.GetProperty("categories").EnumerateArray().First(x => x.GetProperty("id").GetString() == id).GetProperty("name").GetString() : "" };
        var dialog = Dialog(rename ? "重命名分类" : "新建分类", () =>
        {
            string name = (input.Text ?? "").Trim(); if (name.Length == 0) { ShowNotice("分类名称不能为空。"); return; }
            Run(async () => { await _backend!.Request("saveNoteCategory", id, name); await RefreshCatalog(); });
        });
        dialog.AddChild(input); dialog.PopupCentered(new Vector2I(420, 130)); input.GrabFocus();
    }

    /// <summary>删除分类前说明文档将移回默认分类。</summary>
    private void DeleteCategory()
    {
        string id = Category(false); if (id == "" || id == "default") { ShowNotice("请选择一个自建分类。"); return; }
        var dialog = Dialog("删除分类", () => Run(async () => { await _backend!.Request("deleteNoteCategory", id); await RefreshCatalog(); }));
        dialog.DialogText = "删除当前分类？其中的文档将移回默认分类。"; dialog.PopupCentered();
    }

    /// <summary>批量删除前明确显示数量，只有确认后才提交。</summary>
    private void DeleteSelected()
    {
        string[] ids = Selected(); if (ids.Length == 0) { ShowNotice("请先选择要删除的文档。"); return; }
        var dialog = Dialog("删除文档", () => Guard(() => Run(async () => { await _backend!.Request("deleteNotes", (object)ids); if (_document != null && ids.Contains(McpText(_document.Value, "id"))) CloseDocument(); await RefreshCatalog(); })));
        dialog.DialogText = $"确认删除选中的 {ids.Length} 篇文档？"; dialog.PopupCentered();
    }

    /// <summary>选择目标分类与插入位置，支持跨分类移动和同分类排序。</summary>
    private void MoveDialog()
    {
        string[] ids = Selected(); if (ids.Length != 1) { ShowNotice("请选择一篇需要移动的文档。"); return; }
        string id = ids[0]; var category = new OptionButton(); var before = new OptionButton();
        var entries = _catalog.GetProperty("items").EnumerateArray().ToArray(); string current = entries.First(x => x.GetProperty("id").GetString() == id).GetProperty("categoryId").GetString()!;
        foreach (var entry in _catalog.GetProperty("categories").EnumerateArray())
        { int index = category.ItemCount; category.AddItem(entry.GetProperty("name").GetString()); category.SetItemMetadata(index, entry.GetProperty("id").GetString()!); if (entry.GetProperty("id").GetString() == current) category.Select(index); }
        // 分类变更时仅列出目标分类中的插入位置。
        void FillPositions()
        {
            before.Clear(); before.AddItem("放到分类末尾"); before.SetItemMetadata(0, "");
            foreach (var entry in entries.Where(x => x.GetProperty("categoryId").GetString() == category.GetSelectedMetadata().AsString() && x.GetProperty("id").GetString() != id))
            { int index = before.ItemCount; before.AddItem("放在「" + entry.GetProperty("title").GetString() + "」之前"); before.SetItemMetadata(index, entry.GetProperty("id").GetString()!); }
        }
        FillPositions(); category.ItemSelected += _ => FillPositions();
        var dialog = Dialog("移动与排序", () => { string target = category.GetSelectedMetadata().AsString(), position = before.GetSelectedMetadata().AsString(); Guard(() => Run(async () => { await _backend!.Request("moveNote", id, target, position); await RefreshCatalog(); if (_document != null && McpText(_document.Value, "id") == id) { _documentCategory = target; _baselineCategory = target; } })); });
        var fields = new VBoxContainer(); fields.AddChild(new Label { Text = "目标分类" }); fields.AddChild(category); fields.AddChild(new Label { Text = "插入位置" }); fields.AddChild(before); dialog.AddChild(fields); dialog.PopupCentered(new Vector2I(460, 220));
    }
}
