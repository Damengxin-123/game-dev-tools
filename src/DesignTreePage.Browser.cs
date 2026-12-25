using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>项目内节点图及其嵌套分类的本地管理。</summary>
public partial class DesignTreePage
{
    /// <summary>分类与节点图文件列表。</summary>
    private Tree _browser = null!;
    /// <summary>分类搜索词。</summary>
    private LineEdit _search = null!;
    /// <summary>可收起的列表内容。</summary>
    private VBoxContainer _browserContent = null!;
    /// <summary>右键上下文菜单。</summary>
    private PopupMenu _menu = null!;
    /// <summary>右键目标路径。</summary>
    private string _context = "";
    /// <summary>重建列表时禁止自动打开图。</summary>
    private bool _browsing;
    /// <summary>创建分类栏及右键文件操作。</summary>
    private void BuildBrowser(HBoxContainer body)
    {
        var column = new VBoxContainer(); body.AddChild(column); column.AddChild(Button("列表", () => _browserContent.Visible = !_browserContent.Visible));
        _browserContent = new VBoxContainer { CustomMinimumSize = new Vector2(190, 0), SizeFlagsVertical = SizeFlags.ExpandFill }; column.AddChild(_browserContent);
        _browserContent.AddChild(Text("项目列表", 17)); _search = new LineEdit { PlaceholderText = "搜索节点图或分类…" }; _browserContent.AddChild(_search); _search.TextChanged += _ => RefreshBrowser();
        var actions = new HFlowContainer(); _browserContent.AddChild(actions); actions.AddChild(Button("新建节点图", NewTree)); actions.AddChild(Button("新分类", () => NewCategory(Category()))); actions.AddChild(Button("刷新", () => RefreshBrowser()));
        _browser = new Tree { AllowRmbSelect = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(185, 180) }; _browserContent.AddChild(_browser);
        _browser.ItemSelected += () => { if (_browsing || Input.IsMouseButtonPressed(MouseButton.Right)) return; string path = SelectedPath(); if (File.Exists(path) && !DesignTreeLibrary.Same(path, Session.Path)) Guard(() => Open(path)); };
        _browser.ItemMouseSelected += (position, button) =>
        {
            if (button != (long)MouseButton.Right || Library == null) return; _context = SelectedPath(); _menu.Clear();
            _menu.AddItem("新建" + Title + "…", 0); _menu.AddItem("新增子分类…", 1);
            if (_context != "" && !DesignTreeLibrary.Same(_context, Library.Root)) { _menu.AddSeparator(); _menu.AddItem("重命名…", 2); _menu.AddItem("移动到分类…", 3); if (File.Exists(_context)) _menu.AddItem("复制节点图…", 4); _menu.AddItem("删除…", 5); }
            var transform = GetViewport().GuiEmbedSubwindows ? _browser.GetGlobalTransformWithCanvas() : _browser.GetScreenTransform(); _menu.ResetSize(); _menu.Popup(new Rect2I((Vector2I)(transform * position), Vector2I.Zero));
        };
        _menu = new PopupMenu(); AddChild(_menu); _menu.IdPressed += id => Try(() => BrowserAction((int)id));
        _browserContent.AddChild(Text("右键：重命名 / 移动 / 复制", 11));
    }
    /// <summary>读取选中条目的项目内路径。</summary>
    private string SelectedPath() => _browser.GetSelected()?.GetMetadata(0).AsString() ?? "";
    /// <summary>读取当前分类，选中节点图文件时使用其父分类。</summary>
    private string Category() { string path = Session.Path.Length > 0 ? Session.Path : SelectedPath(); return Directory.Exists(path) ? path : File.Exists(path) ? Path.GetDirectoryName(path)! : Library?.Root ?? ""; }
    /// <summary>重建分类列表并保留选择、展开状态和搜索层次。</summary>
    private void RefreshBrowser(string select = "")
    {
        if (_browser == null) return; _browsing = true;
        try
        {
            string selected = select != "" ? select : SelectedPath(); var closed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 仅刷新目录操作时扫描磁盘，普通节点编辑不触发此流程。
            void Remember(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (item.Collapsed) closed.Add(item.GetMetadata(0).AsString()); Remember(item.GetFirstChild()); } }
            Remember(_browser.GetRoot()); _browser.Clear(); var root = _browser.CreateItem();
            if (Library == null) { root.SetText(0, "请先打开游戏项目"); root.SetSelectable(0, false); return; }
            root.SetText(0, "全部" + Title); root.SetMetadata(0, Library.Root); var folders = new Dictionary<string, TreeItem>(StringComparer.OrdinalIgnoreCase) { [Library.Root] = root };
            string query = _search.Text.Trim();
            // 搜索匹配文件时，仍显示其完整分类路径。
            TreeItem Folder(string path)
            {
                if (folders.TryGetValue(path, out var item)) return item; item = _browser.CreateItem(Folder(Path.GetDirectoryName(path)!)); item.SetText(0, Path.GetFileName(path)); item.SetMetadata(0, path); item.Collapsed = query == "" && closed.Contains(path) && !selected.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); folders[path] = item; if (DesignTreeLibrary.Same(path, selected)) item.Select(0); return item;
            }
            foreach (string dir in Library.Entries(true)) if (Path.GetRelativePath(Library.Root, dir).Contains(query, StringComparison.OrdinalIgnoreCase)) Folder(dir);
            foreach (string path in Library.Entries(false))
            {
                string relative = Path.GetRelativePath(Library.Root, path); if (!relative.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var item = _browser.CreateItem(Folder(Path.GetDirectoryName(path)!)); item.SetText(0, DesignTreeLibrary.Same(path, Session.Path) ? Session.Document!.Title + (Dirty ? " •" : "") : Path.GetFileName(path)[..^Library.Extension.Length]); item.SetMetadata(0, path); item.SetTooltipText(0, relative);
                if (DesignTreeLibrary.Same(path, selected == "" ? Session.Path : selected)) item.Select(0);
            }
        }
        catch (Exception e) { Report("项目列表读取失败：" + e.Message, true); }
        finally { _browsing = false; }
    }
    /// <summary>修改节点图时只更新现有列表项的未保存标记。</summary>
    private void UpdateBrowserTitle()
    {
        if (_browser == null || Session.Document == null) return;
        // 遍历内存树，不扫描文件系统。
        void Visit(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (DesignTreeLibrary.Same(item.GetMetadata(0).AsString(), Session.Path)) item.SetText(0, Session.Document.Title + (Dirty ? " •" : "")); Visit(item.GetFirstChild()); } }
        Visit(_browser.GetRoot());
    }
    /// <summary>提示输入合法名称，失败时保持输入和窗口。</summary>
    private void AskName(string title, string initial, Action<string> action)
    {
        var dialog = new ConfirmationDialog { Title = title, OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false }; var input = new LineEdit { Text = initial, CustomMinimumSize = new Vector2(330, 36) }; dialog.AddChild(input); AddChild(dialog);
        dialog.Confirmed += () => Try(() => { string name = GameProject.ValidName(input.Text); action(name); dialog.QueueFree(); }); dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(); input.GrabFocus(); input.SelectAll();
    }
    /// <summary>当前项目内新建独立节点图。</summary>
    public void NewTree()
    {
        if (Library == null) { Report("请先在项目管理中创建或打开游戏设计项目。", true); return; }
        NewGraphIn(Category());
    }
    /// <summary>只读取用户选定的旧树，在当前分类中生成独立的节点图。</summary>
    private void ImportLegacy(string category)
    {
        if (Library == null) return;
        var dialog = new FileDialog
        {
            Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFile, UseNativeDialog = true,
            Title = "导入旧树为节点图", CurrentDir = Path.GetDirectoryName(Library.Root)!,
            Filters = ["*.behavior.json,*.interaction.json ; 旧版行为树和交互树"]
        };
        AddChild(dialog);
        dialog.FileSelected += source => { dialog.QueueFree(); Try(() => OpenCreated(Library.ImportLegacy(category, source))); };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCenteredRatio(.72f);
    }
    /// <summary>新增嵌套分类，空分类也会显示在树状列表中。</summary>
    private void NewCategory(string parent) { if (Library == null) return; AskName("新增" + Title + "分类", "新分类", name => RefreshBrowser(Library.AddCategory(parent, name))); }
    /// <summary>从当前内存文档保存副本，可用于外部冲突时保全草稿。</summary>
    public void SaveCopy()
    {
        if (Library == null || Session.Document == null) return; CommitMove(); string snapshot = Session.Document.Json();
        AskName("另存" + Title + "副本", Session.Document.Title + " 副本", name => { string path = Library.Copy(Category(), DesignTreeDocument.Parse(snapshot, Kind), name); RefreshBrowser(); Report("已保存本地副本：" + path); });
    }
    /// <summary>针对明确的右键目标操作，不误用画布当前文件。</summary>
    private void BrowserAction(int action)
    {
        if (Library == null) return; string path = _context; string parent = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? Library.Root;
        if (action == 0) { NewTree(); return; } if (action == 1) { NewCategory(parent); return; }
        if (!Library.Contains(path)) throw new IOException("请选择当前项目内的条目。");
        bool folder = Directory.Exists(path);
        if (action == 2) AskName("重命名" + (folder ? "分类" : Title), folder ? Path.GetFileName(path) : Path.GetFileName(path)[..^Library.Extension.Length], name => Guard(() => Try(() => { if (folder) RelocateFolder(path, Path.GetDirectoryName(path)!, name); else RelocateFile(path, Path.Combine(Path.GetDirectoryName(path)!, name + Library.Extension), name); })));
        else if (action == 3) ChooseCategory(path, folder);
        else if (action == 4) AskName("复制" + Title, Path.GetFileName(path)[..^Library.Extension.Length] + " 副本", name => { var doc = DesignTreeLibrary.Same(path, Session.Path) ? Session.Document! : DesignTreeDocument.Parse(File.ReadAllText(path), Kind); string target = Library.Copy(Path.GetDirectoryName(path)!, doc, name); RefreshBrowser(target); Report("已复制到：" + target); });
        else if (action == 5)
        {
            if (folder && Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException("分类不为空，请先移动或删除其中的图。");
            var dialog = new ConfirmationDialog { Title = "删除" + (folder ? "空分类" : Title), DialogText = "确定删除“" + Path.GetFileName(path) + "”？此操作不可撤销。", OkButtonText = "删除", CancelButtonText = "取消" }; AddChild(dialog);
            dialog.Confirmed += () => { dialog.QueueFree(); Guard(() => Try(() => { if (DesignTreeLibrary.Same(path, Session.Path)) Session.Reset(); Library.Delete(path); _selected = ""; SyncGraph(); RenderInspector(); RefreshBrowser(); RefreshState(); })); }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
        }
    }
    /// <summary>选择已有分类作为文件或分类的移动目标。</summary>
    private void ChooseCategory(string source, bool folder)
    {
        if (Library == null) return; string[] paths = new[] { Library.Root }.Concat(Library.Entries(true)).Where(p => !folder || !DesignTreeLibrary.Same(p, source) && !p.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
        var dialog = new ConfirmationDialog { Title = "移动到分类", OkButtonText = "移动", CancelButtonText = "取消" }; var choice = new OptionButton { CustomMinimumSize = new Vector2(340, 36) }; foreach (string p in paths) choice.AddItem(DesignTreeLibrary.Same(p, Library.Root) ? "未分类（根目录）" : Path.GetRelativePath(Library.Root, p)); dialog.AddChild(choice); AddChild(dialog);
        dialog.Confirmed += () => { string target = paths[choice.Selected]; dialog.QueueFree(); Guard(() => Try(() => { if (folder) RelocateFolder(source, target, Path.GetFileName(source)); else RelocateFile(source, Path.Combine(target, Path.GetFileName(source)), null); })); }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }
    /// <summary>节点图文件移动或改名，完成后保留当前会话及稳定节点标识。</summary>
    private void RelocateFile(string source, string target, string? title)
    {
        if (Library == null || !Library.Contains(source) || !Library.Contains(target)) throw new IOException("目标不在当前项目中。");
        if (!DesignTreeLibrary.Same(source, target) && (File.Exists(target) || Directory.Exists(target))) throw new IOException("目标分类中已有同名节点图。");
        bool current = DesignTreeLibrary.Same(source, Session.Path); using var temporary = new DesignTreeSession(); var session = current ? Session : temporary;
        if (!current) session.Open(source, Kind); if (title != null) { session.Document!.Title = title; session.Commit(); } session.Relocate(target); RefreshBrowser(current ? Session.Path : target); RefreshState();
    }
    /// <summary>移动分类前释放当前图的锁，结束后恢复原图或新路径。</summary>
    private void RelocateFolder(string source, string parent, string name)
    {
        if (Library == null) return; string old = Session.Path; bool reopen = old.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); string target = "";
        if (reopen) { Session.Save(); Session.Reset(); }
        try { target = Library.MoveCategory(source, parent, name); }
        finally { if (reopen) Open(target == "" ? old : Path.Combine(target, Path.GetRelativePath(source, old))); }
        RefreshBrowser(target); RefreshState();
    }
}
