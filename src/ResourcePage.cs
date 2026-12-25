using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>面向整个游戏项目的资源管理页面，提供分类、缩略图、预览与资料编辑。</summary>
public partial class ResourcePage : VBoxContainer
{
    /// <summary>当前游戏项目独立的资源库。</summary>
    public ResourceStore? Store { get; private set; }
    /// <summary>将资源图片送入物品图标库的业务接口。</summary>
    public Action<string, string>? UseAsItemIcon { get; set; }
    /// <summary>尚未保存的资源名称、分类、标签或说明。</summary>
    public bool Dirty => IconsVisible ? IconEditor.Dirty : _selected != "" && _baseline != "" && DraftJson() != _baseline;
    /// <summary>当前项目名。</summary>
    private string _project = "";
    /// <summary>分类筛选标识，特殊值表示回收站。</summary>
    private string _filter = "";
    /// <summary>当前资源稳定标识。</summary>
    private string _selected = "";
    /// <summary>最近读取到表单中的资料基线。</summary>
    private string _baseline = "";
    /// <summary>刷新控件期间屏蔽回写与选择事件。</summary>
    private bool _syncing;
    /// <summary>项目名称、统计、提示和资源文件信息。</summary>
    private Label _heading = null!, _status = null!, _statistics = null!, _facts = null!, _empty = null!;
    /// <summary>左侧分类树。</summary>
    private Tree _tree = null!;
    /// <summary>资源缩略图列表。</summary>
    private ItemList _list = null!;
    /// <summary>当前列表对应的资源标识。</summary>
    private readonly List<string> _ids = new();
    /// <summary>全文搜索、资源名称及标签输入。</summary>
    private LineEdit _search = null!, _name = null!, _tags = null!;
    /// <summary>资源类型筛选与所属分类。</summary>
    private OptionButton _type = null!, _category = null!;
    /// <summary>多行资源用途说明。</summary>
    private TextEdit _description = null!;
    /// <summary>资源资料面板。</summary>
    private VBoxContainer _details = null!;
    /// <summary>大图预览控件。</summary>
    private TextureRect _preview = null!;
    /// <summary>大图预览提示。</summary>
    private Label _previewHint = null!;
    /// <summary>当前大图纹理，仅保留一张，选择切换后释放。</summary>
    private Texture2D? _previewTexture;
    /// <summary>缩略图缓存，避免搜索和分类切换时重复读取。</summary>
    private readonly Dictionary<string, Texture2D> _thumbnails = new();
    /// <summary>非图像资源的统一文件图标。</summary>
    private Texture2D _fileIcon = null!;
    /// <summary>资源资料操作按钮。</summary>
    private Button _save = null!, _restore = null!, _trash = null!, _itemIcon = null!;
    /// <summary>批量导入与原文件导出选择器。</summary>
    private FileDialog _import = null!, _export = null!;
    /// <summary>未保存确认对话框。</summary>
    private ConfirmationDialog _unsaved = null!;
    /// <summary>资料保存或放弃后继续执行的操作。</summary>
    private Action? _afterGuard;

    /// <summary>创建浅色蓝白的原生资源浏览和预览界面。</summary>
    public override void _Ready()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill; SizeFlagsVertical = SizeFlags.ExpandFill;
        _heading = Text("资源管理", 25); AddChild(_heading);
        AddChild(Text("集中整理项目图像、图标与其他资源；导入时复制原文件，保留源文件。", 13));
        var tools = new HFlowContainer(); AddChild(tools);
        tools.AddChild(Button("导入资源…", BeginImport)); tools.AddChild(Button("刷新资源库", () => Guard(() => { Store?.Reload(); ClearTextures(); Refresh(); Report("已重新读取资源库。"); })));
        tools.AddChild(Button("打开资源文件夹", () => { if (Store != null) OS.ShellOpen(Store.Root); }));
        tools.AddChild(Text("支持批量选择或拖入文件", 12));
        var body = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(body);
        var browserPanel = new PanelContainer(); body.AddChild(browserPanel); var browser = new VBoxContainer { CustomMinimumSize = new Vector2(190, 0) }; browserPanel.AddChild(browser);
        browser.AddChild(Text("资源分类", 17));
        _tree = new Tree { Name = "资源分类树", HideRoot = false, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(175, 180) }; browser.AddChild(_tree);
        _tree.ItemSelected += () => { if (!_syncing) { _filter = _tree.GetSelected()?.GetMetadata(0).AsString() ?? ""; RefreshList(); } };
        var folders = new HFlowContainer(); browser.AddChild(folders);
        folders.AddChild(Button("新增分类", () => AskName("新增资源分类", "新分类", name => { _filter = Store!.SaveCategory("", name, FolderTarget()); Refresh(); })));
        folders.AddChild(Button("重命名", RenameCategory)); folders.AddChild(Button("移动", MoveCategory)); folders.AddChild(Button("删除分类", () => Guard(() => { Store?.DeleteCategory(_filter); _filter = ""; Refresh(); })));
        var right = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(right);
        var gallery = new VBoxContainer { CustomMinimumSize = new Vector2(265, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill }; right.AddChild(gallery);
        _search = new LineEdit { Name = "资源搜索", PlaceholderText = "查找名称、标签、说明或文件名…" }; gallery.AddChild(_search); _search.TextChanged += _ => RefreshList();
        _type = new OptionButton(); foreach (string label in new[] { "全部资源类型", "图像 / 图标", "其他文件" }) _type.AddItem(label); gallery.AddChild(_type); _type.ItemSelected += _ => RefreshList();
        _statistics = Text("", 12); gallery.AddChild(_statistics);
        _list = new ItemList { Name = "资源缩略图", IconMode = ItemList.IconModeEnum.Top, MaxColumns = 0, SameColumnWidth = true, FixedColumnWidth = 128, FixedIconSize = new Vector2I(96, 96), MaxTextLines = 2, SizeFlagsVertical = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }; gallery.AddChild(_list);
        _list.ItemSelected += index =>
        {
            if (_syncing || index < 0 || index >= _ids.Count) return; string id = _ids[(int)index];
            Guard(() => Select(id)); RestoreSelection();
        };
        var detailPanel = new PanelContainer { CustomMinimumSize = new Vector2(290, 0) }; right.AddChild(detailPanel);
        var detailArea = new VBoxContainer(); detailPanel.AddChild(detailArea);
        _empty = Text("请先打开游戏设计项目。", 15); _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart; detailArea.AddChild(_empty);
        _details = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; detailArea.AddChild(_details);
        var editTools = new HFlowContainer(); _details.AddChild(editTools); _save = Button("保存资料", () => Save()); editTools.AddChild(_save); editTools.AddChild(Button("放弃修改", () => Guard(RefreshDetails)));
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; _details.AddChild(scroll);
        var form = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(form);
        var previewPanel = new PanelContainer(); previewPanel.AddThemeStyleboxOverride("panel", UiTheme.Track(new StyleBoxFlat { BgColor = new Color("e7edf6"), ContentMarginLeft = 8, ContentMarginTop = 8, ContentMarginRight = 8, ContentMarginBottom = 8 })); form.AddChild(previewPanel);
        _preview = new TextureRect { Name = "资源预览", CustomMinimumSize = new Vector2(235, 180), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered }; previewPanel.AddChild(_preview);
        _previewHint = Text("", 11); _previewHint.AutowrapMode = TextServer.AutowrapMode.WordSmart; form.AddChild(_previewHint);
        _name = new LineEdit { Name = "资源名称", MaxLength = 80 }; Field(form, "名称", _name);
        _category = new OptionButton { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }; Field(form, "所属分类", _category);
        _tags = new LineEdit { Name = "资源标签", PlaceholderText = "例如：图标、角色、UI、海滨" }; Field(form, "标签", _tags);
        _description = new TextEdit { Name = "资源说明", WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new Vector2(235, 100), PlaceholderText = "资源用途、制作要求、来源说明等…" }; Field(form, "说明", _description);
        _facts = Text("", 12); _facts.AutowrapMode = TextServer.AutowrapMode.WordSmart; form.AddChild(_facts);
        var actions = new HFlowContainer(); form.AddChild(actions);
        actions.AddChild(Button("打开原文件", OpenFile)); actions.AddChild(Button("复制路径", () => { if (Entry() is { } e) { DisplayServer.ClipboardSet(Store!.Resolve(e.File)); Report("已复制项目内资源的绝对路径。"); } }));
        actions.AddChild(Button("导出原文件…", () => { if (Entry() is { } e) { _export.CurrentFile = e.OriginalName; _export.PopupCenteredRatio(.72f); } }));
        _itemIcon = Button("添加到图标集合", () => Guard(() => { if (Entry() is { } e) { UseAsItemIcon?.Invoke(Store!.Resolve(e.File), e.Name); } })); form.AddChild(_itemIcon);
        _trash = Button("移入回收站", () => Guard(() => SetDeleted(true))); form.AddChild(_trash); _restore = Button("从回收站恢复", () => Guard(() => SetDeleted(false))); form.AddChild(_restore);
        _name.TextChanged += _ => RefreshState(); _tags.TextChanged += _ => RefreshState(); _description.TextChanged += RefreshState; _category.ItemSelected += _ => RefreshState();
        _status = Text("请先在项目管理中创建或打开游戏设计项目。", 12); _status.AutowrapMode = TextServer.AutowrapMode.WordSmart; AddChild(_status);
        _import = new FileDialog { Title = "复制导入项目资源", FileMode = FileDialog.FileModeEnum.OpenFiles, Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.png,*.jpg,*.jpeg,*.webp,*.bmp,*.tga,*.svg ; 图像与图标", "* ; 所有资源文件"], UseNativeDialog = true }; AddChild(_import);
        _import.FilesSelected += paths => Try(() => Guard(() => ImportFiles(paths)));
        _export = new FileDialog { Title = "导出原始资源文件", FileMode = FileDialog.FileModeEnum.SaveFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true }; AddChild(_export); _export.FileSelected += path => Try(() => { if (Entry() is { } e) { Store!.Export(e.Id, path); Report("已导出原文件：" + path); } });
        _unsaved = new ConfirmationDialog { Title = "保存资源资料修改？", DialogText = "当前资源的名称、分类、标签或说明有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消", DialogHideOnOk = false }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) { _unsaved.Hide(); ContinueGuard(); } };
        _unsaved.CustomAction += _ => { _unsaved.Hide(); RefreshDetails(); ContinueGuard(); }; _unsaved.Canceled += () => { _afterGuard = null; RestoreSelection(); };
        using var icon = new Image(); icon.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='96' height='96'><path d='M25 10h30l18 18v58H25z' fill='#edf3ff' stroke='#6b91ce' stroke-width='3'/><path d='M55 10v20h18M35 48h28M35 60h28M35 72h18' fill='none' stroke='#6b91ce' stroke-width='3'/></svg>"); _fileIcon = ImageTexture.CreateFromImage(icon);
        BuildIconEditor(); GetWindow().FilesDropped += OnFilesDropped; Refresh();
    }
    /// <summary>创建统一中文标签。</summary>
    private static Label Text(string text, int size = 14) { var label = new Label { Text = text }; label.AddThemeFontSizeOverride("font_size", size); return label; }
    /// <summary>添加输入字段标签。</summary>
    private static void Field(VBoxContainer parent, string text, Control input) { parent.AddChild(Text(text, 12)); parent.AddChild(input); }
    /// <summary>创建自动反馈操作异常的按钮。</summary>
    private Button Button(string text, Action action) { var button = new Button { Text = text }; button.Pressed += () => Try(action); return button; }
    /// <summary>保留当前资料并显示可恢复错误。</summary>
    private void Try(Action action) { try { action(); } catch (Exception error) { Report(error.Message); } }
    /// <summary>更新页内操作提示。</summary>
    private void Report(string message) { _status.Text = message; _status.TooltipText = message; }
    /// <summary>获取当前选中的资源记录。</summary>
    private ResourceEntry? Entry() => Store?.Document.Entries.FirstOrDefault(e => e.Id == _selected);
    /// <summary>获取新增分类或导入时的目标分类。</summary>
    private string FolderTarget() => _filter == "$trash" ? "" : _filter;
    /// <summary>读取草稿分类标识。</summary>
    private string DraftCategory() => _category.Selected >= 0 ? _category.GetItemMetadata(_category.Selected).AsString() : "";
    /// <summary>比较表单可编辑字段，不把大图内容重复序列化。</summary>
    private string DraftJson() => JsonSerializer.Serialize(new[] { _name.Text, DraftCategory(), _tags.Text, _description.Text });
    /// <summary>绑定已成功打开的资源库，释放旧项目的锁和纹理。</summary>
    public void Bind(ResourceStore store, string project)
    { ShowIconEditor(false); Store?.Dispose(); ClearTextures(); Store = store; _project = project; _selected = ""; _baseline = ""; _filter = ""; _search.Text = ""; _type.Select(0); Refresh(); Report("资源库已打开。选择分类后可批量导入图像、图标或其他文件。"); }
    /// <summary>清理项目切换或外部刷新时的纹理缓存。</summary>
    private void ClearTextures()
    { _list.Clear(); _preview.Texture = null; _previewTexture?.Dispose(); _previewTexture = null; foreach (var texture in _thumbnails.Values) texture.Dispose(); _thumbnails.Clear(); }
    /// <summary>刷新索引变更后的分类、列表和当前资料。</summary>
    public void Refresh() { RefreshTree(); RefreshList(); RefreshDetails(); }
    /// <summary>更新分类树，保留折叠状态，并单独列出可恢复的回收站。</summary>
    private void RefreshTree()
    {
        _syncing = true; var collapsed = new HashSet<string>();
        // 记录所有层级的分类折叠状态。
        void Remember(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (item.Collapsed) collapsed.Add(item.GetMetadata(0).AsString()); Remember(item.GetFirstChild()); } }
        Remember(_tree.GetRoot()); _tree.Clear(); var root = _tree.CreateItem(); root.SetMetadata(0, ""); root.SetText(0, Store == null ? "请先打开游戏项目" : "全部资源");
        try
        {
            if (Store == null) return;
            var nodes = new Dictionary<string, TreeItem> { [""] = root };
            // 按需建立父分类，保持真实层次顺序。
            TreeItem Folder(string id)
            {
                if (nodes.TryGetValue(id, out var found)) return found; var category = Store.Document.Categories.Single(c => c.Id == id);
                var node = _tree.CreateItem(Folder(category.Parent)); node.SetText(0, category.Name); node.SetMetadata(0, id); node.SetTooltipText(0, Store.Document.CategoryPath(id)); node.Collapsed = collapsed.Contains(id); return nodes[id] = node;
            }
            foreach (var category in Store.Document.Categories.OrderBy(c => c.Name)) Folder(category.Id);
            var trash = _tree.CreateItem(root); trash.SetText(0, "回收站（" + Store.Document.Entries.Count(e => e.Deleted) + "）"); trash.SetMetadata(0, "$trash"); nodes["$trash"] = trash;
            if (!nodes.TryGetValue(_filter, out var selected)) { _filter = ""; selected = root; } selected.Select(0);
            for (var ancestor = selected.GetParent(); ancestor != null; ancestor = ancestor.GetParent()) ancestor.Collapsed = false;
        }
        finally { _syncing = false; }
    }
    /// <summary>只读取缓存缩略图，不在列表刷新时解码原始大图。</summary>
    private Texture2D Thumbnail(ResourceEntry entry)
    {
        if (Store == null || entry.Thumbnail == "") return _fileIcon;
        if (_thumbnails.TryGetValue(entry.Hash, out var texture)) return texture;
        try
        {
            string path = Store.Resolve(entry.Thumbnail); if (!File.Exists(path)) return _fileIcon;
            using var image = Image.LoadFromFile(path); if (image == null || image.IsEmpty()) return _fileIcon;
            return _thumbnails[entry.Hash] = ImageTexture.CreateFromImage(image);
        }
        catch { return _fileIcon; }
    }
    /// <summary>按分类、类型和文字过滤列表，保留当前编辑草稿。</summary>
    private void RefreshList()
    {
        _syncing = true; _list.Clear(); _ids.Clear();
        try
        {
            if (Store == null) { _statistics.Text = "尚未打开资源库"; return; }
            string query = _search.Text.Trim();
            foreach (var entry in Store.Document.Entries.Where(e => (_filter == "$trash" ? e.Deleted : !e.Deleted && Store.Document.Within(e.Category, _filter)) && (_type.Selected == 0 || (_type.Selected == 1 ? e.Width > 0 : e.Width == 0))).OrderBy(e => e.Name))
            {
                if (!(entry.Name + " " + entry.Tags + " " + entry.Description + " " + entry.OriginalName + " " + Store.Document.CategoryPath(entry.Category)).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                _ids.Add(entry.Id); _list.AddItem(entry.Name, Thumbnail(entry)); _list.SetItemTooltip(_ids.Count - 1, entry.Name + "\n" + Store.Document.CategoryPath(entry.Category) + "\n" + entry.OriginalName);
            }
            _statistics.Text = "显示 " + _ids.Count + " 项 · 库内 " + Store.Document.Entries.Count(e => !e.Deleted) + " 项" + (_ids.Count == 0 ? " · 可导入资源或调整筛选" : ""); RestoreSelection();
        }
        finally { _syncing = false; }
    }
    /// <summary>取消切换资源时恢复列表中的旧选择。</summary>
    private void RestoreSelection() { _list.DeselectAll(); int index = _ids.IndexOf(_selected); if (index >= 0) _list.Select(index); }
    /// <summary>选择资源并载入独立的可编辑资料。</summary>
    public void Select(string id) { if (id.StartsWith("icons:")) { ShowIconEditor(true); IconEditor.OpenCollection(id[6..]); return; } ShowIconEditor(false); _selected = id; RefreshDetails(); RestoreSelection(); }
    /// <summary>载入资料和选中大图，不重建分类及缩略图列表。</summary>
    private void RefreshDetails()
    {
        _syncing = true; _baseline = ""; var entry = Entry(); _details.Visible = entry != null; _empty.Visible = entry == null;
        _empty.Text = Store == null ? "请先创建或打开游戏设计项目。" : "选择资源查看预览和资料。\n可将图片、图标等文件拖入此页面。";
        _preview.Texture = null; _previewTexture?.Dispose(); _previewTexture = null; _category.Clear();
        if (Store != null)
        {
            _category.AddItem("未分类（根目录）"); _category.SetItemMetadata(0, "");
            foreach (var folder in Store.Document.Categories.OrderBy(c => Store.Document.CategoryPath(c.Id))) { _category.AddItem(Store.Document.CategoryPath(folder.Id)); _category.SetItemMetadata(_category.ItemCount - 1, folder.Id); }
        }
        _name.Text = entry?.Name ?? ""; _tags.Text = entry?.Tags ?? ""; _description.Text = entry?.Description ?? ""; _category.Select(Store == null ? -1 : 0);
        if (entry != null)
        {
            for (int i = 0; i < _category.ItemCount; i++) if (_category.GetItemMetadata(i).AsString() == entry.Category) _category.Select(i);
            _facts.Text = "原文件：" + entry.OriginalName + "\n格式：" + Path.GetExtension(entry.File).TrimStart('.').ToUpperInvariant() + " · " + (entry.Bytes / 1024d).ToString("F2") + " KiB" + (entry.Width > 0 ? "\n尺寸：" + entry.Width + " × " + entry.Height + " 像素" : "") + "\n资源标识：" + entry.Id;
            _facts.TooltipText = entry.File + "\nSHA256：" + entry.Hash; _previewHint.Text = entry.Width > 0 ? "完整图像按比例预览，原始文件保持不变。" : "此格式提供文件管理，暂无内置预览。";
            try
            {
                string path = Store!.Resolve(entry.File);
                if (!File.Exists(path)) _previewHint.Text = "原始文件缺失，请检查项目资源文件夹。";
                else if (entry.Width > 0)
                {
                    using var image = ResourceStore.Decode(File.ReadAllBytes(path), Path.GetExtension(path));
                    if (image.GetWidth() > 2048 || image.GetHeight() > 2048) { double scale = 2048d / Math.Max(image.GetWidth(), image.GetHeight()); image.Resize(Math.Max(1, (int)(image.GetWidth() * scale)), Math.Max(1, (int)(image.GetHeight() * scale))); }
                    _previewTexture = ImageTexture.CreateFromImage(image); _preview.Texture = _previewTexture;
                }
            }
            catch (Exception error) { _previewHint.Text = "预览不可用：" + error.Message; }
            _trash.Visible = !entry.Deleted; _restore.Visible = entry.Deleted; _itemIcon.Disabled = entry.Deleted || entry.Width == 0 || UseAsItemIcon == null; _baseline = DraftJson();
        }
        _syncing = false; RefreshState();
    }
    /// <summary>文本输入时仅刷新未保存状态。</summary>
    private void RefreshState() { if (_syncing) return; _heading.Text = "资源管理 · " + (_project == "" ? "请先打开游戏设计项目" : _project) + (Dirty ? " •" : ""); _save.Disabled = !Dirty; }
    /// <summary>原子保存名称、分类、标签和说明，失败保留输入。</summary>
    public bool Save()
    {
        if (IconsVisible) return IconEditor.Save();
        if (Store == null || Entry() == null) return false;
        try { Store.SaveMetadata(_selected, _name.Text, DraftCategory(), _tags.Text, _description.Text); _name.Text = Entry()!.Name; _baseline = DraftJson(); RefreshTree(); RefreshList(); RefreshState(); Report("资源资料已保存。"); return true; }
        catch (Exception error) { Report(error.Message); return false; }
    }
    /// <summary>批量导入成功后显示最后一项，保留源文件。</summary>
    public void ImportFiles(string[] paths)
    {
        if (IconsVisible) { IconEditor.ImportCollectionImages(paths); return; }
        if (Store == null) { Report("请先打开游戏设计项目。"); return; }
        var ids = Store.Import(paths, FolderTarget()); _selected = ids.LastOrDefault() ?? ""; if (_filter == "$trash") _filter = ""; _search.Text = ""; _type.Select(0); Refresh(); Report("已完成 " + paths.Length + " 个文件的导入，同一分类中的相同内容已去重。");
    }
    /// <summary>进入文件导入选择，先保护当前资料。</summary>
    private void BeginImport() { if (IconsVisible) { IconEditor.NewRecord(); return; } if (Store == null) { Report("请先打开游戏设计项目。"); return; } Guard(() => _import.PopupCenteredRatio(.75f)); }
    /// <summary>当前页面接收系统拖入文件，其他页面不导入资源。</summary>
    private void OnFilesDropped(string[] paths) { if (IsVisibleInTree()) Try(() => Guard(() => ImportFiles(paths))); }
    /// <summary>切换回收站状态，原始文件继续保留。</summary>
    public void SetDeleted(bool deleted) { if (Store == null || Entry() == null) return; Store.SetDeleted(_selected, deleted); Refresh(); Report(deleted ? "已移入回收站，原始文件仍保留，可随时恢复。" : "资源已恢复到原分类。"); }
    /// <summary>使用系统默认应用打开项目内的原始文件。</summary>
    private void OpenFile() { if (Entry() is not { } e) return; string path = Store!.Resolve(e.File); if (!File.Exists(path)) throw new IOException("资源原文件已缺失。"); OS.ShellOpen(path); }
    /// <summary>创建中文命名对话框，失败时保留输入。</summary>
    private void AskName(string title, string value, Action<string> accept)
    {
        if (Store == null) { Report("请先打开游戏设计项目。"); return; }
        Guard(() =>
        {
            var dialog = new ConfirmationDialog { Title = title, OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false }; var input = new LineEdit { Text = value, CustomMinimumSize = new Vector2(340, 36) }; dialog.AddChild(input); AddChild(dialog);
            dialog.Confirmed += () => Try(() => { accept(GameProject.ValidName(input.Text)); dialog.Hide(); dialog.QueueFree(); }); dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(); input.GrabFocus(); input.SelectAll();
        });
    }
    /// <summary>重命名所选资源分类，保持子分类和资源关联。</summary>
    private void RenameCategory()
    {
        var category = Store?.Document.Categories.FirstOrDefault(c => c.Id == _filter); if (category == null) { Report("请先选择资源分类。"); return; }
        AskName("重命名资源分类", category.Name, name => { Store!.SaveCategory(category.Id, name, category.Parent); Refresh(); });
    }
    /// <summary>移动整个分类，排除自身和所有子分类。</summary>
    private void MoveCategory()
    {
        var category = Store?.Document.Categories.FirstOrDefault(c => c.Id == _filter); if (category == null) { Report("请先选择资源分类。"); return; }
        Guard(() =>
        {
            var targets = new[] { "" }.Concat(Store!.Document.Categories.Where(c => !Store.Document.Within(c.Id, category.Id)).Select(c => c.Id)).ToArray();
            var dialog = new ConfirmationDialog { Title = "移动资源分类", OkButtonText = "移动", CancelButtonText = "取消", DialogHideOnOk = false }; var choice = new OptionButton { CustomMinimumSize = new Vector2(340, 36) }; foreach (string id in targets) choice.AddItem(Store.Document.CategoryPath(id)); dialog.AddChild(choice); AddChild(dialog);
            dialog.Confirmed += () => Try(() => { Store.SaveCategory(category.Id, category.Name, targets[choice.Selected]); Refresh(); dialog.Hide(); dialog.QueueFree(); }); dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
        });
    }
    /// <summary>切换资源、页面、项目和退出前保护资料草稿。</summary>
    public void Guard(Action next) { if (IconsVisible) { IconEditor.Guard(next); return; } if (!Dirty) { next(); return; } _afterGuard = next; _unsaved.PopupCentered(new Vector2I(500, 180)); }
    /// <summary>保护完成后执行后续动作，并捕获文件操作错误。</summary>
    private void ContinueGuard() { var next = _afterGuard; _afterGuard = null; if (next != null) Try(next); }
    /// <summary>在本页面处理保存与导入快捷键，保留文本框自身撤销。</summary>
    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree() || @event is not InputEventKey key || !key.Pressed || key.Echo || !(key.CtrlPressed || key.MetaPressed)) return;
        if (GetViewport().GuiGetFocusOwner() is { } focus && focus.GetWindow() != GetWindow()) return;
        if (key.Keycode == Key.S) Save(); else if (key.Keycode == Key.O) BeginImport(); else return; GetViewport().SetInputAsHandled();
    }
    /// <summary>退出页面时解除拖入事件，并释放本功能持有的纹理与锁。</summary>
    public override void _ExitTree() { GetWindow().FilesDropped -= OnFilesDropped; Store?.Dispose(); ClearTextures(); _fileIcon?.Dispose(); }
}
