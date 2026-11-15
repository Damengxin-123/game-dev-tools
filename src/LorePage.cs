using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>独立的文本设计页面：左侧分类项目树，右侧人物或背景设定编辑区。</summary>
public partial class LorePage : VBoxContainer
{
    /// <summary>当前页面功能，创建页面时指定。</summary>
    public string Kind { get; set; } = "characters";
    /// <summary>当前项目的独立资料会话。</summary>
    public LoreSession Session { get; private set; } = new();
    /// <summary>包括尚未失焦输入的未保存状态。</summary>
    public bool Dirty => Session.Dirty;
    /// <summary>当前游戏项目名称，供 MCP 返回明确的操作目标。</summary>
    public string ProjectName => _project;
    /// <summary>功能中文名称。</summary>
    private string Label => LoreDocument.Label(Kind);
    /// <summary>当前项目名称。</summary>
    private string _project = "";
    /// <summary>选中的分类或记录稳定标识，空值代表根目录。</summary>
    private string _selected = "";
    /// <summary>防止界面刷新触发回写。</summary>
    private bool _syncing;
    /// <summary>标题、状态、空白提示与字数显示。</summary>
    private Label _heading = null!, _status = null!, _empty = null!, _count = null!;
    /// <summary>项目树和全文搜索框。</summary>
    private Tree _tree = null!;
    /// <summary>搜索输入。</summary>
    private LineEdit _search = null!;
    /// <summary>条目编辑区。</summary>
    private VBoxContainer _editor = null!;
    /// <summary>人物或设定名称、人物类型、性别和简介。</summary>
    private LineEdit _entryName = null!, _role = null!, _gender = null!, _summary = null!;
    /// <summary>人物类型与性别所在区域，仅人物设计显示。</summary>
    private VBoxContainer _roleFields = null!;
    /// <summary>多行设定正文。</summary>
    private TextEdit _description = null!;
    /// <summary>所属分类说明。</summary>
    private Label _category = null!;
    /// <summary>保存及历史操作按钮。</summary>
    private Button _save = null!, _undo = null!, _redo = null!;
    /// <summary>未保存修改保护弹窗。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>等待保存或放弃后执行的操作。</summary>
    private Action? _afterGuard;
    /// <summary>保存本地副本的文件选择器。</summary>
    private FileDialog _copy = null!;

    /// <summary>建立蓝白原生控件布局和独立编辑交互。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        _heading = Text(Label, 24); AddChild(_heading);
        AddChild(Text(Kind == "characters" ? "为 NPC、怪物和其他角色整理名称、身份与设定，按项目分类管理。" : "将世界观、地域、历史、组织及规则整理为独立文本设定。", 13));
        var toolbar = new HFlowContainer(); AddChild(toolbar);
        _save = Button("保存" + Label, () => Save()); toolbar.AddChild(_save);
        toolbar.AddChild(Button("另存副本", SaveCopy)); _undo = Button("撤销", () => History(false)); toolbar.AddChild(_undo); _redo = Button("重做", () => History(true)); toolbar.AddChild(_redo);
        var body = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body);
        var browserPanel = new PanelContainer(); body.AddChild(browserPanel);
        var browser = new VBoxContainer { CustomMinimumSize = new Vector2(235, 0) }; browserPanel.AddChild(browser);
        browser.AddChild(Text("项目列表", 17));
        _search = new LineEdit { Name = "资料搜索", PlaceholderText = "查找名称、分类或设定正文…" }; browser.AddChild(_search); _search.TextChanged += _ => RefreshTree();
        var add = new HFlowContainer(); browser.AddChild(add);
        add.AddChild(Button(Kind == "characters" ? "新增人物" : "新增设定", () => CreateEntry()));
        add.AddChild(Button("新增分类", () => AskName("新增分类", "新分类", name => CreateCategory(name, SelectedCategory()))));
        _tree = new Tree { Name = "资料项目树", HideRoot = false, AllowRmbSelect = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(220, 180) }; browser.AddChild(_tree);
        _tree.ItemSelected += () =>
        {
            if (_syncing) return;
            // 先记录稳定标识，等树结束选中事件后再提交文本和重建列表，避免控件被锁定。
            string id = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
            Callable.From(() => Select(id)).CallDeferred();
        };
        var manage = new HFlowContainer(); browser.AddChild(manage);
        manage.AddChild(Button("重命名", Rename)); manage.AddChild(Button("移动分类", Move)); manage.AddChild(Button("复制条目", Duplicate)); manage.AddChild(Button("删除", Delete));
        browser.AddChild(Text("分类可嵌套；非空分类不能删除。", 11));
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(panel);
        var area = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; panel.AddChild(area);
        _empty = Text("请先打开游戏设计项目。", 17); _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart; area.AddChild(_empty);
        _editor = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; area.AddChild(_editor);
        _category = Text("", 12); _category.AutowrapMode = TextServer.AutowrapMode.WordSmart; _editor.AddChild(_category);
        _entryName = new LineEdit { Name = "资料名称", PlaceholderText = Kind == "characters" ? "输入人物名称" : "输入设定名称", MaxLength = 80 }; Field(_editor, "名称", _entryName);
        _roleFields = new VBoxContainer { Visible = Kind == "characters" }; _editor.AddChild(_roleFields);
        _role = new LineEdit { Name = "人物类型", PlaceholderText = "NPC、怪物、首领、同伴等，可自定义" }; Field(_roleFields, "人物类型", _role);
        _gender = new LineEdit { Name = "人物性别", PlaceholderText = "手动输入性别，可留空" }; Field(_roleFields, "性别", _gender);
        _summary = new LineEdit { Name = "资料简介", PlaceholderText = "用一句话概括，便于查找与浏览" }; Field(_editor, "简介", _summary);
        _editor.AddChild(Text(Kind == "characters" ? "详细设定" : "设定正文", 13));
        _description = new TextEdit { Name = "资料正文", PlaceholderText = Kind == "characters" ? "可描述外貌、性格、身份、经历、能力、阵营、关系及在游戏中的作用……" : "在此描述世界观、历史、地理、社会、组织、魔法规则或其他背景设定……", WrapMode = TextEdit.LineWrappingMode.Boundary, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(320, 200) };
        _description.AddThemeFontSizeOverride("font_size", 16); _editor.AddChild(_description); _count = Text("", 11); _editor.AddChild(_count);
        _entryName.TextChanged += _ => Edit(); _role.TextChanged += _ => Edit(); _gender.TextChanged += _ => Edit(); _summary.TextChanged += _ => Edit(); _description.TextChanged += Edit;
        foreach (Control input in new Control[] { _entryName, _role, _gender, _summary, _description }) input.FocusExited += Flush;
        _status = Text("请先打开游戏设计项目。", 12); _status.AutowrapMode = TextServer.AutowrapMode.WordSmart; AddChild(_status);
        _unsaved = new ConfirmationDialog { Title = "保存" + Label + "修改？", DialogText = "当前游戏项目的" + Label + "有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) ContinueGuard(); };
        _unsaved.CustomAction += _ => Try(() => { Session.Discard(); Refresh(); ContinueGuard(); }); _unsaved.Canceled += () => _afterGuard = null;
        _copy = new FileDialog { Title = "另存" + Label + "副本", FileMode = FileDialog.FileModeEnum.SaveFile, Access = FileDialog.AccessEnum.Filesystem, Filters = new[] { "*.json ; 设定资料文件" }, UseNativeDialog = true }; AddChild(_copy);
        _copy.FileSelected += path => Try(() =>
        {
            if (Session.Document == null) return; Flush();
            if (string.Equals(Path.GetFullPath(path), Session.Path, StringComparison.OrdinalIgnoreCase)) { Save(); return; }
            if (File.Exists(path + ".lock")) throw new IOException("目标文件已有编辑锁。");
            string json = Session.Document.Json(); LoreDocument.Parse(json, Kind); LevelDocument.AtomicWrite(path, json); Report("已另存全部分类和条目，当前资料的未保存状态保持不变。");
        });
        Refresh();
    }

    /// <summary>创建统一的中文标签。</summary>
    private static Label Text(string text, int size = 14) { var label = new Label { Text = text }; label.AddThemeFontSizeOverride("font_size", size); return label; }
    /// <summary>添加字段标签和输入控件。</summary>
    private static void Field(VBoxContainer box, string label, Control input) { box.AddChild(Text(label, 13)); box.AddChild(input); }
    /// <summary>创建可反馈异常的操作按钮。</summary>
    private Button Button(string text, Action action) { var button = new Button { Text = text }; button.Pressed += () => Try(action); return button; }
    /// <summary>保留草稿并反馈操作错误。</summary>
    private void Try(Action action) { try { action(); } catch (Exception error) { Report(error.Message); } }
    /// <summary>在页内显示操作结果。</summary>
    private void Report(string message) { _status.Text = message; _status.TooltipText = message; }
    /// <summary>读取当前选中的文本条目。</summary>
    private LoreEntry? Entry() => Session.Document?.Entries.FirstOrDefault(e => e.Id == _selected);
    /// <summary>读取创建条目或子分类时使用的目标分类。</summary>
    private string SelectedCategory() => Entry()?.Category ?? (Session.Document?.Categories.Any(c => c.Id == _selected) == true ? _selected : "");

    /// <summary>绑定已读取并锁定的新项目会话，成功后释放旧会话。</summary>
    public void Bind(LoreSession session, string project)
    { Session.Dispose(); Session = session; _project = project; _selected = ""; _search.Text = ""; Refresh(); Report("已打开“" + project + "”的" + Label + "。新增条目开始设计，Ctrl+S 保存。"); }
    /// <summary>选择条目前提交当前文本，分类选择时展示分类提示。</summary>
    public void Select(string id) { Flush(); _selected = id; Refresh(); }
    /// <summary>MCP 保存后恢复选中条目及编辑区，清除可能隐藏目标的旧搜索条件。</summary>
    public void ReloadMcpSelection(string id) { _selected = id; _search.Text = ""; Refresh(); Report("AI 已保存" + Label + "修改，可撤销。撤销后需要重新保存。"); }
    /// <summary>将文本即时写入内存，打字时仅更新标题与字数，不重建项目树。</summary>
    private void Edit()
    {
        if (_syncing || Entry() is not { } entry) return;
        entry.Name = _entryName.Text; entry.Role = _role.Text; entry.Gender = _gender.Text; entry.Summary = _summary.Text; entry.Description = _description.Text; RefreshHeading();
    }
    /// <summary>一次文本编辑结束后提交历史，并刷新名称与搜索结果。</summary>
    public void Flush() { if (_syncing) return; Session.Commit(); RefreshHeading(); RefreshTree(); }
    /// <summary>同步编辑区域，使用文档稳定标识恢复内容。</summary>
    private void RefreshEditor()
    {
        _syncing = true; var entry = Entry(); _editor.Visible = entry != null; _empty.Visible = entry == null;
        _empty.Text = Session.Document == null ? "请先在项目管理中创建或打开游戏设计项目。" : "选择左侧条目进行编辑，或在当前分类中新增" + (Kind == "characters" ? "人物。" : "设定。") + "\n当前分类：" + Session.Document.CategoryPath(SelectedCategory());
        _entryName.Text = entry?.Name ?? ""; _role.Text = entry?.Role ?? ""; _gender.Text = entry?.Gender ?? ""; _summary.Text = entry?.Summary ?? ""; _description.Text = entry?.Description ?? "";
        _description.ClearUndoHistory(); _category.Text = "所属分类：" + (Session.Document?.CategoryPath(entry?.Category ?? "") ?? "");
        _syncing = false; RefreshHeading();
    }
    /// <summary>仅更新标题、字数与按钮状态。</summary>
    private void RefreshHeading()
    {
        _heading.Text = Label + " · " + (_project == "" ? "请先打开游戏设计项目" : _project) + (Dirty ? " •" : "");
        _save.Disabled = Session.Document == null || !Dirty; _undo.Disabled = !Session.CanUndo; _redo.Disabled = !Session.CanRedo;
        _count.Text = "正文 " + (Entry()?.Description.Length ?? 0) + " 字符 · Ctrl+S 保存 · Ctrl+Z / Y 撤销重做";
    }
    /// <summary>刷新操作完成后的项目树和详情。</summary>
    private void Refresh() { RefreshTree(); RefreshEditor(); }
    /// <summary>按层次显示分类与条目，全文搜索保留祖先目录和原折叠状态。</summary>
    private void RefreshTree()
    {
        if (_tree == null) return; _syncing = true;
        var collapsed = new HashSet<string>();
        // 遍历已有分类，记住用户折叠状态。
        void Remember(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (item.Collapsed) collapsed.Add(item.GetMetadata(0).AsString()); Remember(item.GetFirstChild()); } }
        Remember(_tree.GetRoot()); _tree.Clear(); var root = _tree.CreateItem(); root.SetMetadata(0, "");
        try
        {
            var doc = Session.Document; root.SetText(0, doc == null ? "请先打开游戏项目" : "全部" + (Kind == "characters" ? "人物" : "设定") + "（" + doc.Entries.Count + "）");
            if (doc == null) return;
            string query = _search.Text.Trim(); var nodes = new Dictionary<string, TreeItem> { [""] = root };
            // 搜索命中子条目时补齐祖先分类，避免丢失目录关系。
            TreeItem Folder(string id)
            {
                if (nodes.TryGetValue(id, out var existing)) return existing;
                var category = doc.Categories.Single(c => c.Id == id); var parent = Folder(category.Parent); var node = _tree.CreateItem(parent);
                node.SetText(0, "▸ " + category.Name); node.SetMetadata(0, id); node.SetTooltipText(0, doc.CategoryPath(id)); node.Collapsed = query == "" && collapsed.Contains(id); nodes[id] = node; return node;
            }
            foreach (var category in doc.Categories.OrderBy(c => c.Name)) if (query == "" || doc.CategoryPath(category.Id).Contains(query, StringComparison.OrdinalIgnoreCase)) Folder(category.Id);
            foreach (var entry in doc.Entries.OrderBy(e => e.Name))
            {
                if (query != "" && !(entry.Name + " " + entry.Role + " " + entry.Gender + " " + entry.Summary + " " + entry.Description + " " + doc.CategoryPath(entry.Category)).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var node = _tree.CreateItem(Folder(entry.Category)); node.SetText(0, string.IsNullOrWhiteSpace(entry.Name) ? "（待命名）" : entry.Name); node.SetMetadata(0, entry.Id); node.SetTooltipText(0, entry.Role + "\n" + entry.Summary); nodes[entry.Id] = node;
            }
            if (nodes.TryGetValue(_selected, out var selected))
            {
                selected.Select(0);
                for (var ancestor = selected.GetParent(); ancestor != null; ancestor = ancestor.GetParent()) ancestor.Collapsed = false;
            }
        }
        finally { _syncing = false; }
    }

    /// <summary>在当前分类创建新人物或背景设定，不添加示例数据。</summary>
    public LoreEntry? CreateEntry()
    {
        var doc = Session.Document; if (doc == null) { Report("请先创建或打开游戏设计项目。"); return null; }
        Flush(); string category = SelectedCategory(), stem = Kind == "characters" ? "新人物" : "新设定", name = stem; int i = 2;
        while (doc.Entries.Any(e => e.Category == category && e.Name == name)) name = stem + " " + i++;
        var entry = new LoreEntry { Name = name, Category = category, Role = Kind == "characters" ? "NPC" : "" }; doc.Entries.Add(entry); _selected = entry.Id; _search.Text = ""; Session.Commit(); Refresh(); _entryName.GrabFocus(); _entryName.SelectAll(); return entry;
    }
    /// <summary>创建指定父分类下的子分类，禁止同级重名。</summary>
    public LoreCategory? CreateCategory(string name, string parent)
    {
        var doc = Session.Document; if (doc == null) { Report("请先创建或打开游戏设计项目。"); return null; }
        Flush(); name = GameProject.ValidName(name);
        if (parent != "" && !doc.Categories.Any(c => c.Id == parent)) throw new IOException("父分类不存在。");
        if (doc.Categories.Any(c => c.Parent == parent && c.Name == name)) throw new IOException("当前分类中已有同名分类。");
        var category = new LoreCategory { Name = name, Parent = parent }; doc.Categories.Add(category); _selected = category.Id; _search.Text = ""; Session.Commit(); Refresh(); return category;
    }
    /// <summary>弹出中文名称输入，校验失败时保留输入。</summary>
    private void AskName(string title, string value, Action<string> accept)
    {
        if (Session.Document == null) { Report("请先打开游戏设计项目。"); return; }
        var dialog = new ConfirmationDialog { Title = title, OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false }; var input = new LineEdit { Text = value, CustomMinimumSize = new Vector2(360, 36) }; dialog.AddChild(input); AddChild(dialog);
        dialog.Confirmed += () => Try(() => { accept(GameProject.ValidName(input.Text)); dialog.Hide(); dialog.QueueFree(); }); dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(); input.GrabFocus(); input.SelectAll();
    }
    /// <summary>重命名所选条目或分类，分类内的条目引用保持稳定。</summary>
    private void Rename()
    {
        var doc = Session.Document; if (doc == null || _selected == "") return; Flush();
        var entry = Entry(); var category = doc.Categories.FirstOrDefault(c => c.Id == _selected);
        AskName("重命名" + (entry != null ? "条目" : "分类"), entry?.Name ?? category!.Name, name =>
        {
            if (entry != null) entry.Name = name;
            else { if (doc.Categories.Any(c => c.Id != category!.Id && c.Parent == category!.Parent && c.Name == name)) throw new IOException("同级分类已存在。"); category!.Name = name; }
            Session.Commit(); Refresh();
        });
    }
    /// <summary>为条目或分类选择迁入目标，支持移回根目录。</summary>
    private void Move()
    {
        var doc = Session.Document; if (doc == null || _selected == "") return; Flush();
        bool folder = Entry() == null; var targets = new[] { "" }.Concat(doc.Categories.Where(c => !folder || doc.CanParent(_selected, c.Id)).Select(c => c.Id)).ToArray();
        var dialog = new ConfirmationDialog { Title = "移动到分类", OkButtonText = "移动", CancelButtonText = "取消", DialogHideOnOk = false }; var choice = new OptionButton { CustomMinimumSize = new Vector2(360, 36) }; foreach (var id in targets) choice.AddItem(doc.CategoryPath(id)); dialog.AddChild(choice); AddChild(dialog);
        dialog.Confirmed += () => Try(() => { MoveSelected(targets[choice.Selected]); dialog.Hide(); dialog.QueueFree(); }); dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }
    /// <summary>移动当前条目或整个分类，保留标识和正文，阻止循环分类。</summary>
    public void MoveSelected(string parent)
    {
        var doc = Session.Document; if (doc == null || _selected == "") return; Flush();
        if (parent != "" && !doc.Categories.Any(c => c.Id == parent)) throw new IOException("目标分类不存在。");
        if (Entry() is { } entry) entry.Category = parent;
        else
        {
            var category = doc.Categories.Single(c => c.Id == _selected);
            if (!doc.CanParent(category.Id, parent)) throw new IOException("不能将分类移动到自身或子分类。");
            if (doc.Categories.Any(c => c.Id != category.Id && c.Parent == parent && c.Name == category.Name)) throw new IOException("目标位置已有同名分类。");
            category.Parent = parent;
        }
        Session.Commit(); Refresh(); Report("已移动到“" + doc.CategoryPath(parent) + "”。");
    }
    /// <summary>复制当前条目，生成新的稳定标识并保留类型、简介与正文。</summary>
    public void Duplicate()
    {
        Flush(); var doc = Session.Document; var source = Entry(); if (doc == null || source == null) { Report("请先选择要复制的人物或设定。"); return; }
        var copy = JsonSerializer.Deserialize<LoreEntry>(JsonSerializer.Serialize(source, LevelDocument.Options), LevelDocument.Options)!;
        copy.Id = Guid.NewGuid().ToString("N"); string stem = source.Name + " 副本", name = stem; int i = 2;
        while (doc.Entries.Any(e => e.Category == source.Category && e.Name == name)) name = stem + " " + i++; copy.Name = name;
        doc.Entries.Add(copy); _selected = copy.Id; _search.Text = ""; Session.Commit(); Refresh();
    }
    /// <summary>删除当前条目或空分类，未保存前可撤销；禁止批量删除非空分类。</summary>
    public void Delete()
    {
        Flush(); var doc = Session.Document; if (doc == null || _selected == "") return;
        string parent;
        if (Entry() is { } entry) { parent = entry.Category; doc.Entries.Remove(entry); }
        else
        {
            var category = doc.Categories.FirstOrDefault(c => c.Id == _selected); if (category == null) return;
            if (doc.Categories.Any(c => c.Parent == category.Id) || doc.Entries.Any(e => e.Category == category.Id)) throw new IOException("分类不为空，请先移动或删除其中的条目及子分类。");
            parent = category.Parent; doc.Categories.Remove(category);
        }
        _selected = parent; Session.Commit(); Refresh(); Report("已删除，可通过撤销恢复。");
    }
    /// <summary>对完整资料执行撤销或重做，避免文本框局部历史与文档不一致。</summary>
    public void History(bool redo) { Flush(); Session.History(redo); Refresh(); }
    /// <summary>保存完整分类和文本，失败时继续保留草稿。</summary>
    public bool Save()
    {
        if (Session.Document == null) { Report("请先打开游戏设计项目。"); return false; }
        try { Flush(); Session.Save(); RefreshHeading(); Report("已保存" + Label + "：" + Session.Path); return true; }
        catch (Exception error) { Report(error.Message); return false; }
    }
    /// <summary>另存整个资料库以保全草稿，保持项目内当前资料不变。</summary>
    private void SaveCopy() { if (Session.Document == null) return; Flush(); _copy.CurrentFile = Label + "副本.json"; _copy.PopupCenteredRatio(.72f); }
    /// <summary>切页、切项目和关闭程序前检查未保存修改。</summary>
    public void Guard(Action next) { Flush(); if (!Dirty) { next(); return; } _afterGuard = next; _unsaved.PopupCentered(new Vector2I(500, 180)); }
    /// <summary>保护完成后继续待执行操作。</summary>
    private void ContinueGuard() { var next = _afterGuard; _afterGuard = null; next?.Invoke(); }
    /// <summary>在输入控件处理之前统一接管保存和文档历史快捷键。</summary>
    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree() || GetViewport().GuiGetFocusOwner() is { } focus && focus.GetWindow() != GetWindow() || @event is not InputEventKey key || !key.Pressed || key.Echo || !(key.CtrlPressed || key.MetaPressed)) return;
        if (key.Keycode == Key.S) { if (key.ShiftPressed) SaveCopy(); else Save(); }
        else if (key.Keycode == Key.N) CreateEntry(); else if (key.Keycode == Key.Z) History(key.ShiftPressed); else if (key.Keycode == Key.Y) History(true); else return;
        GetViewport().SetInputAsHandled();
    }
    /// <summary>页面退出时释放本功能文件锁。</summary>
    public override void _ExitTree() => Session.Dispose();
}
