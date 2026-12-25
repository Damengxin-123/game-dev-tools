using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GameDevTools;

/// <summary>紧凑菜单和统一项目资源管理器；各功能页面保持独立会话。</summary>
public partial class MainUI
{
    /// <summary>资源树及其搜索输入。</summary>
    private Tree _explorer = null!;
    /// <summary>全功能目录搜索。</summary>
    private LineEdit _explorerSearch = null!;
    /// <summary>可调宽度的左侧资源面板。</summary>
    private VBoxContainer _explorerPanel = null!;
    /// <summary>资源管理器和工作区之间的分隔。</summary>
    private HSplitContainer _explorerSplit = null!;
    /// <summary>功能页的目录适配器。</summary>
    private readonly Dictionary<string, ExplorerSource> _explorerSources = new();
    /// <summary>当前展示节点和所属页面。</summary>
    private readonly Dictionary<string, (string Page, ExplorerEntry Entry)> _explorerEntries = new();
    /// <summary>当前节点管理菜单。</summary>
    private PopupMenu _explorerMenu = null!;
    /// <summary>菜单条目对应的操作。</summary>
    private readonly List<Action> _explorerActions = new();
    /// <summary>工作区当前功能标题。</summary>
    private Label _activePageLabel = null!;
    /// <summary>重建资源树时避免触发业务操作。</summary>
    private bool _explorerUpdating;
    /// <summary>合并同一帧的多选变化，避免重复弹出未保存确认。</summary>
    private bool _explorerSelectionQueued;
    /// <summary>同一帧发生双击时保留打开意图，不被随后到达的选择信号覆盖。</summary>
    private bool _explorerActivationQueued;
    /// <summary>目录内容指纹；无变化时不重建树。</summary>
    private string _explorerFingerprint = "";
    /// <summary>跨刷新保留的目录折叠偏好。</summary>
    private readonly Dictionary<string, bool> _explorerCollapsed = new();
    /// <summary>资源树完整选择标识。</summary>
    private string _explorerSelection = "";
    /// <summary>上次重建是否处于搜索状态，防止临时展开覆盖用户偏好。</summary>
    private bool _explorerFiltering;
    /// <summary>所有功能的中文名称和固定显示顺序。</summary>
    private static readonly (string Id, string Title)[] ExplorerPages = {
        ("layout", "关卡布局"), ("ui_design", "UI 设计"), ("items", "物品配置"), ("interactables", "可交互单位"), ("resources", "项目资源"),
        ("characters", "人物设计"), ("background", "背景设定"), ("graph", "节点图"), ("timeline", "时间线"), ("documents", "文档") };

    /// <summary>创建顶部菜单，项目创建、MCP 和设置统一放入工具菜单。</summary>
    private void BuildTopMenus(VBoxContainer root)
    {
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 0); root.AddChild(Card(row));
        // 菜单调用现有入口，点击时才解析当前页面与编辑状态。
        void Menu(string title, params (string Title, Action Action)[] commands)
        {
            var button = new MenuButton { Text = title, Flat = true, SwitchOnHover = true }; row.AddChild(button);
            var popup = button.GetPopup(); popup.ForceNative = true;
            for (int i = 0; i < commands.Length; i++) popup.AddItem(commands[i].Title, i);
            popup.IdPressed += id => commands[(int)id].Action();
        }
        Menu("文件(F)", ("打开项目…", () => _gameOpen.PopupCenteredRatio(.7f)), ("最近项目", () => ShowPage("projects")),
            ("保存当前内容    Ctrl+S", SaveActivePage), ("退出", () => GuardGame(() => GetTree().Quit())));
        Menu("编辑(E)", ("撤销    Ctrl+Z", () => HistoryActivePage(false)), ("重做    Ctrl+Y", () => HistoryActivePage(true)));
        Menu("视图(V)", ("显示 / 隐藏项目资源树", () => SetExplorerVisible(!_explorerPanel.Visible)), ("展开全部资源", () => CollapseExplorer(false)), ("折叠全部资源", () => CollapseExplorer(true)));
        Menu("项目(P)", ("项目管理", () => ShowPage("projects")), ("当前资源操作…", ShowExplorerCommands));
        Menu("工具(Tools)", ("创建游戏项目…", CreateGameFromMenu), ("打开游戏项目…", () => _gameOpen.PopupCenteredRatio(.7f)),
            ("MCP 服务", () => ShowPage("mcp")), ("设置", () => ShowPage("settings")));
        Menu("帮助(H)", ("使用指南", () => ShowPage("help")));
        row.AddChild(Spacer()); _activePageLabel = Text("从零开始的游戏创造", 12); row.AddChild(_activePageLabel);
        var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 2); root.AddChild(Card(bar));
        bar.AddChild(IconButton("projects", "打开游戏项目", () => _gameOpen.PopupCenteredRatio(.7f)));
        bar.AddChild(IconButton("save", "保存当前内容（Ctrl+S）", SaveActivePage));
        bar.AddChild(new VSeparator()); bar.AddChild(IconButton("undo", "撤销", () => HistoryActivePage(false))); bar.AddChild(IconButton("redo", "重做", () => HistoryActivePage(true)));
        bar.AddChild(new VSeparator()); bar.AddChild(IconButton("folder", "显示 / 隐藏项目资源树", () => SetExplorerVisible(!_explorerPanel.Visible)));
        bar.AddChild(IconButton("add", "当前资源的新建与管理操作", ShowExplorerCommands));
        bar.AddChild(Spacer()); bar.AddChild(Text("项目资源管理器", 12, "7d8798"));
    }

    /// <summary>从工具菜单创建项目，沿用原有命名、目录及未保存保护。</summary>
    private void CreateGameFromMenu() => AskName("新建游戏设计项目", "新游戏项目", name => { _newGameName = name; _gameParent.PopupCenteredRatio(.7f); });

    /// <summary>按当前功能分派保存，不误保存其他页面的关卡。</summary>
    private void SaveActivePage()
    {
        switch (_page)
        {
            case "layout": Save(false); break; case "ui_design": _uiDesignStudio.Save(); break; case "items": _itemStudio.Save(); break; case "interactables": _interactableStudio.Save(); break;
            case "resources": _resourceStudio.Save(); break; case "characters": _characterStudio.Save(); break; case "background": _backgroundStudio.Save(); break;
            case "graph": _graphStudio.Save(); break; case "timeline": _timelineStudio.Save(); break;
            case "documents": _documentsStudio.ExplorerSave(); break; default: Status("当前页面没有需要保存的编辑内容。"); break;
        }
    }

    /// <summary>按当前编辑器分派历史操作。</summary>
    private void HistoryActivePage(bool redo)
    {
        switch (_page)
        {
            case "layout": _canvas.History(redo); break; case "ui_design": _uiDesignStudio.History(redo); break;
            case "characters": _characterStudio.History(redo); break; case "background": _backgroundStudio.History(redo); break;
            case "graph": _graphStudio.History(redo); break; case "timeline": _timelineStudio.History(redo); break;
            default: Status("此页面请使用编辑框自身的撤销 / 重做快捷键。"); break;
        }
    }

    /// <summary>建立一棵可调宽度、可搜索、可折叠的全功能资源树。</summary>
    private void BuildExplorer(HSplitContainer split)
    {
        _explorerSplit = split;
        _explorerPanel = new VBoxContainer { CustomMinimumSize = new Vector2(210, 0), SizeFlagsHorizontal = SizeFlags.Fill }; split.AddChild(_explorerPanel);
        var heading = new HBoxContainer(); _explorerPanel.AddChild(heading); heading.AddChild(Text("项目资源管理器", 13)); heading.AddChild(Spacer());
        heading.AddChild(IconButton("collapse", "隐藏资源树（视图菜单可恢复）", () => SetExplorerVisible(false)));
        var tools = new HBoxContainer(); tools.AddThemeConstantOverride("separation", 1); _explorerPanel.AddChild(tools);
        tools.AddChild(IconButton("add", "所选资源的操作", ShowExplorerCommands));
        tools.AddChild(IconButton("fit", "展开全部", () => CollapseExplorer(false))); tools.AddChild(IconButton("collapse", "折叠全部", () => CollapseExplorer(true)));
        _explorerSearch = new LineEdit { PlaceholderText = "搜索项目资源…", ClearButtonEnabled = true }; _explorerPanel.AddChild(_explorerSearch);
        _explorerSearch.TextChanged += _ => RefreshExplorer(true);
        _explorer = new ProjectResourceTree { Name = "统一项目资源树", HideRoot = false, AllowRmbSelect = true, SelectMode = Tree.SelectModeEnum.Multi, SizeFlagsVertical = SizeFlags.ExpandFill,
            Resolve = key => _explorerEntries.TryGetValue(key, out var target) ? target.Entry : null }; _explorerPanel.AddChild(_explorer);
        _explorer.AddThemeConstantOverride("v_separation", 1); _explorer.AddThemeConstantOverride("h_separation", 4); _explorer.AddThemeConstantOverride("item_margin", 14);
        _explorer.ItemSelected += () => QueueExplorerSelection();
        _explorer.MultiSelected += (_, _, _) => QueueExplorerSelection();
        _explorer.ItemActivated += () => QueueExplorerSelection(true);
        _explorer.ItemCollapsed += item =>
        {
            if (_explorerUpdating) return;
            string key = item.GetMetadata(0).AsString(); _explorerCollapsed[key] = item.Collapsed;
            if (key == "documents:$page" && !item.Collapsed && !_checking) _documentsStudio.EnsureExplorerLibrary();
        };
        _explorer.ItemMouseSelected += (_, button) => { if (button == (long)MouseButton.Right) ShowExplorerCommands(); };
        _explorerMenu = new PopupMenu { ForceNative = true }; AddChild(_explorerMenu); _explorerMenu.IdPressed += id => { if (id >= 0 && id < _explorerActions.Count) _explorerActions[(int)id](); };
        split.SplitOffsets = [Math.Clamp((int)_preferences.GetValue("ui", "explorer_width", 260), 210, 440)];
        split.Dragged += offset => { _preferences.SetValue("ui", "explorer_width", Math.Clamp(offset, 210, 440)); SavePreferences(); };
    }

    /// <summary>在全部页面建好后接入目录，并定时检查内存目录变化。</summary>
    private void BindExplorer()
    {
        _explorerSources["layout"] = ExplorerSource.FromTree(_levelTree, _levelBrowser.GetParent().GetParent<Control>(), isBranch: path => !path.EndsWith(".level.json", StringComparison.OrdinalIgnoreCase));
        _explorerSources["ui_design"] = _uiDesignStudio.Explorer(); _explorerSources["items"] = _itemStudio.Explorer(); _explorerSources["interactables"] = _interactableStudio.Explorer();
        _explorerSources["resources"] = _resourceStudio.Explorer(); _explorerSources["characters"] = _characterStudio.Explorer();
        _explorerSources["background"] = _backgroundStudio.Explorer(); _explorerSources["graph"] = _graphStudio.Explorer();
        _explorerSources["timeline"] = _timelineStudio.Explorer();
        _explorerSources["documents"] = _documentsStudio.Explorer();
        _documentsStudio.WorkspaceContextAction = RunDocumentExplorerAction;
        _documentsStudio.WorkspaceHasDocuments = () => _workspaceDocuments.Any(t => t.Page == "documents");
        _itemStudio.WorkspaceHasDrafts = () => _interactableStudio.Dirty || _resourceStudio.IconEditor.Dirty || _workspaceDocuments.Any(t => (t.Page is "items" or "interactables" || t.Page == "resources" && t.Resource.StartsWith("icons:")) && t.Parked?.Dirty() == true);
        _itemStudio.ExternalSaved = () => { _resourceStudio.ReloadIcons(); _interactableStudio.ReloadSavedSelection(); };
        foreach (var page in _pages.Values) CompactPage(page);
        var timer = new Timer { WaitTime = .5, Autostart = true }; AddChild(timer); timer.Timeout += () => { RefreshContextRemovals(); AdoptCurrentWorkspace(); RefreshExplorer(); };
        RefreshExplorer(true);
    }

    /// <summary>读取各目录内容指纹；只在内容变化时重建，保持选择、滚动和折叠。</summary>
    private void RefreshExplorer(bool force = false)
    {
        RefreshWorkspaceTabs();
        if (_explorerSources.Count == 0) return;
        var catalogs = _explorerSources.ToDictionary(p => p.Key, p => p.Value.Read());
        var signature = new StringBuilder(_game?.DirectoryPath ?? ""); signature.Append(_explorerSearch.Text);
        // 仅计算目录展示字段，避免重绘或扫描用户磁盘。
        void Fingerprint(List<ExplorerEntry> nodes) { foreach (var node in nodes) { signature.Append('\n').Append(node.Key).Append('\t').Append(node.Title).Append('\t').Append(node.Hint); Fingerprint(node.Children); } }
        foreach (var catalog in catalogs) { signature.Append(catalog.Key); Fingerprint(catalog.Value); }
        string fingerprint = signature.ToString(); if (!force && fingerprint == _explorerFingerprint) return;
        _explorerFingerprint = fingerprint;
        // 搜索期间临时展开，不覆盖平时的折叠偏好。
        void Remember(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (!_explorerFiltering) _explorerCollapsed[item.GetMetadata(0).AsString()] = item.Collapsed; Remember(item.GetFirstChild()); } }
        Remember(_explorer.GetRoot()?.GetFirstChild());
        var selectedKeys = new HashSet<string>(); TreeItem? selectedItem = null;
        while ((selectedItem = _explorer.GetNextSelected(selectedItem)) != null) selectedKeys.Add(selectedItem.GetMetadata(0).AsString());
        float scroll = (float)_explorer.GetScroll().Y;
        _explorerUpdating = true; _explorer.Clear(); _explorerEntries.Clear();
        var root = _explorer.CreateItem(); root.SetText(0, _game?.Name ?? "未打开游戏项目"); root.SetTooltipText(0, _game?.DirectoryPath ?? "工具 → 创建游戏项目 / 打开游戏项目"); root.SetMetadata(0, "$project"); root.SetSelectable(0, true); root.SetIcon(0, UiIcon("workspace")); root.SetIconModulate(0, UiTheme.Color("accent"));
        string query = _explorerSearch.Text.Trim();
        _explorerFiltering = query.Length > 0;
        // 递归搜索保留命中项的父级；分组名称命中时展示整个分组。
        bool Matches(ExplorerEntry entry) => (entry.Title + " " + entry.Hint).Contains(query, StringComparison.OrdinalIgnoreCase) || entry.Children.Any(Matches);
        void Add(TreeItem parent, string page, ExplorerEntry entry, bool all)
        {
            if (!all && !Matches(entry)) return;
            string key = page + ":" + entry.Key; var item = _explorer.CreateItem(parent);
            item.SetText(0, entry.Title); item.SetTooltipText(0, (entry.IsBranch ? "分类 · 双击展开 / 收起" : "项目文件 · 双击打开编辑器") + "\n" + (entry.Hint.Length > 0 ? entry.Hint : entry.Title)); item.SetMetadata(0, key);
            item.SetSelectable(0, entry.Selectable || entry.IsBranch || entry.Children.Count > 0);
            // 分类使用暖色文件夹，可编辑项目使用蓝色折角文件，形状与颜色同时区分。
            item.SetIcon(0, UiIcon(entry.IsBranch ? "folder" : "project_file"));
            item.SetIconModulate(0, new Color(entry.IsBranch ? (_themeId == "midnight" ? "e7be67" : "987020") : (_themeId == "midnight" ? "83baff" : "326fa8")));
            _explorerEntries[key] = (page, entry); item.Collapsed = query.Length == 0 && _explorerCollapsed.GetValueOrDefault(key, entry.IsBranch || entry.Children.Count > 0);
            if (selectedKeys.Contains(key) || selectedKeys.Count == 0 && key == _explorerSelection) item.Select(0);
            foreach (var child in entry.Children) Add(item, page, child, all || entry.Title.Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        foreach (var (id, title) in ExplorerPages)
        {
            var entry = new ExplorerEntry { Key = "$page", IsBranch = true, Title = title, Children = catalogs[id], Open = _ => _explorerSources[id].SelectRoot?.Invoke() };
            Add(root, id, entry, query.Length == 0 || title.Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        _explorerUpdating = false;
        var scrollbar = _explorer.GetChildren(true).OfType<VScrollBar>().FirstOrDefault();
        if (scrollbar != null) scrollbar.SetDeferred(Godot.Range.PropertyName.Value, scroll);
        if (_activePageLabel != null) _activePageLabel.Text = (_game?.Name ?? "从零开始的游戏创造") + "  ·  " + PageTitle(_page);
    }

    /// <summary>返回页面中文名称。</summary>
    private static string PageTitle(string id) => ExplorerPages.FirstOrDefault(p => p.Id == id).Title ?? (id switch { "projects" => "项目管理", "mcp" => "MCP 服务", "settings" => "设置", "help" => "使用指南", _ => id });

    /// <summary>分类分组双击展开或收起；可编辑资源即使包含子项，也进入对应编辑器。</summary>
    private void ActivateExplorer(bool activated)
    {
        if (_explorerUpdating) return;
        var selectedItem = _explorer.GetSelected();
        if (selectedItem?.IsSelected(0) != true) selectedItem = _explorer.GetNextSelected(null);
        string key = selectedItem?.GetMetadata(0).AsString() ?? "";
        if (key.Length == 0) return;
        if (key == "$project") { if (activated && selectedItem != null) selectedItem.Collapsed = !selectedItem.Collapsed; return; }
        if (!_explorerEntries.TryGetValue(key, out var target)) return;
        if (target.Entry.IsBranch)
        {
            _explorerSelection = key;
            if (activated && selectedItem != null)
            {
                selectedItem.Collapsed = !selectedItem.Collapsed;
                _explorerCollapsed[key] = selectedItem.Collapsed;
            }
            return;
        }
        _explorerSelection = key;
        // 单击只改变资源树高亮，不切页、不加载记录，也不改变右侧编辑器的选择。
        if (!activated) return;
        OpenWorkspaceResource(target.Page, target.Entry);
    }

    /// <summary>等原生多选批次结束后再执行一次业务选择。</summary>
    private void QueueExplorerSelection(bool activated = false)
    {
        if (_explorerUpdating || Input.IsMouseButtonPressed(MouseButton.Right)) return;
        _explorerActivationQueued |= activated;
        if (_explorerSelectionQueued) return;
        _explorerSelectionQueued = true;
        Callable.From(() =>
        {
            bool open = _explorerActivationQueued;
            _explorerSelectionQueued = false; _explorerActivationQueued = false;
            ActivateExplorer(open);
        }).CallDeferred();
    }

    /// <summary>按右键目标分派对应功能的分类或文件菜单。</summary>
    private void ShowExplorerCommands()
    {
        string key = _explorer.GetSelected()?.GetMetadata(0).AsString() ?? "";
        var target = _explorerEntries.GetValueOrDefault(key);
        string page = target.Page ?? _page;
        if (page == "documents") { ShowDocumentExplorerCommands(target.Entry); return; }
        ShowResourceContext(page, target.Entry);
    }

    /// <summary>整体隐藏资源栏，为工作区释放宽度，并允许从顶部恢复。</summary>
    private void SetExplorerVisible(bool visible) => _explorerPanel.Visible = visible;

    /// <summary>提取同一功能内的多选标识，避免跨库批量操作。</summary>
    private List<string> ExplorerSelectedKeys(string page)
    {
        var keys = new List<string>(); TreeItem? item = null;
        while ((item = _explorer.GetNextSelected(item)) != null)
            if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var target) && target.Page == page) keys.Add(target.Entry.Key);
        return keys;
    }

    /// <summary>缩小页面标题与显式按钮高度，保留输入和画布的可读字号。</summary>
    private static void CompactPage(Node node)
    {
        if (node is Label label && label.HasThemeFontSizeOverride("font_size") && label.GetThemeFontSize("font_size") > 17) label.AddThemeFontSizeOverride("font_size", 16);
        if (node is Button button && button.CustomMinimumSize.Y > 28) button.CustomMinimumSize = new Vector2(button.CustomMinimumSize.X, 28);
        foreach (var child in node.GetChildren()) if (child is not Window) CompactPage(child);
    }

    /// <summary>批量展开或折叠，不改变业务选中资源。</summary>
    private void CollapseExplorer(bool collapsed)
    {
        // 只改变资源项，项目根始终展开。
        void Visit(TreeItem? item) { for (; item != null; item = item.GetNext()) { item.Collapsed = collapsed; _explorerCollapsed[item.GetMetadata(0).AsString()] = collapsed; Visit(item.GetFirstChild()); } }
        Visit(_explorer.GetRoot()?.GetFirstChild());
    }
}
