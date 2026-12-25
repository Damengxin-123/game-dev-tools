using Godot;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace GameDevTools;

/// <summary>游戏项目切换、项目内关卡分类树与文件操作。</summary>
public partial class MainUI
{
    /// <summary>当前打开的游戏设计项目。</summary>
    private GameProject? _game;
    /// <summary>关卡项目列表树。</summary>
    private Tree _levelTree = null!;
    /// <summary>列表面板的可收起内容。</summary>
    private VBoxContainer _levelBrowser = null!;
    /// <summary>关卡列表搜索输入。</summary>
    private LineEdit _levelSearch = null!;
    /// <summary>树的右键菜单。</summary>
    private PopupMenu _levelMenu = null!;
    /// <summary>右键操作的路径，独立于画布当前文件。</summary>
    private string _contextLevel = "";
    /// <summary>树刷新期间忽略事件。</summary>
    private bool _treeRefreshing;
    /// <summary>游戏项目目录选择器。</summary>
    private FileDialog _gameOpen = null!, _gameParent = null!;
    /// <summary>等待选择父目录的新项目名称。</summary>
    private string _newGameName = "";
    /// <summary>关卡菜单操作标识。</summary>
    private enum LevelAction { Open, Add, Category, Rename, Move, Delete, Png, Svg, AiRead }

    /// <summary>建立当前游戏的关卡列表和收起按钮。</summary>
    private void BuildLevelBrowser(HBoxContainer body)
    {
        var column = new VBoxContainer(); body.AddChild(Card(column));
        Button toggle = null!; toggle = IconButton("collapse", "收起 / 展开关卡项目列表", () => { _levelBrowser.Visible = !_levelBrowser.Visible; toggle.Icon = UiIcon(_levelBrowser.Visible ? "collapse" : "expand"); }); column.AddChild(toggle);
        _levelBrowser = new VBoxContainer { CustomMinimumSize = new Vector2(200, 0), SizeFlagsVertical = SizeFlags.ExpandFill }; column.AddChild(_levelBrowser);
        _levelBrowser.AddChild(Text("项目列表", 17)); _levelSearch = new LineEdit { PlaceholderText = "查找关卡或分类…" }; _levelBrowser.AddChild(_levelSearch); _levelSearch.TextChanged += _ => RefreshLevelTree();
        var actions = new HBoxContainer(); _levelBrowser.AddChild(actions);
        actions.AddChild(IconButton("add", "新增关卡", NewProject)); actions.AddChild(IconButton("folder", "新增分类", () => AddLevelCategory(SelectedCategory())));
        actions.AddChild(IconButton("delete", "删除选中的关卡或空分类", () => DeleteLevelEntry(SelectedEntry())));
        actions.AddChild(IconButton("projects", "导入旧版关卡（复制到当前项目）", () => { if (RequireGame()) _openDialog.PopupCenteredRatio(.72f); }));
        _levelTree = new Tree { HideRoot = false, AllowRmbSelect = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 180) }; _levelBrowser.AddChild(_levelTree);
        _levelTree.ItemActivated += () => { string path = SelectedEntry(); if (!_treeRefreshing && File.Exists(path) && !SamePath(path, _session.Path)) Guard(() => OpenProject(path)); };
        _levelTree.ItemSelected += () => { if (_treeRefreshing || Input.IsMouseButtonPressed(MouseButton.Right)) return; string path = SelectedEntry(); if (File.Exists(path) && !SamePath(path, _session.Path)) Guard(() => OpenProject(path)); };
        _levelTree.ItemMouseSelected += (position, button) => { if (button != (long)MouseButton.Right) return; _contextLevel = SelectedEntry(); ShowLevelMenu(position); };
        _levelBrowser.AddChild(Text("右键关卡可导出图片 / SVG", 11, "7d8798"));
        _levelMenu = new PopupMenu(); AddChild(_levelMenu); _levelMenu.IdPressed += id => RunLevelAction((LevelAction)id);
    }

    /// <summary>比较 Windows 路径。</summary>
    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    /// <summary>读取树选择项路径。</summary>
    private string SelectedEntry() => _levelTree.GetSelected()?.GetMetadata(0).AsString() ?? "";
    /// <summary>读取选中关卡所在分类，默认使用关卡根目录。</summary>
    private string SelectedCategory()
    { string path = SelectedEntry(); return Directory.Exists(path) ? path : File.Exists(path) ? Path.GetDirectoryName(path)! : _game?.LevelsPath ?? ""; }
    /// <summary>没有游戏项目时引导到项目管理。</summary>
    private bool RequireGame()
    { if (_game != null) return true; ShowPage("projects"); Status("请先创建或打开游戏设计项目。"); return false; }

    /// <summary>仅更新当前关卡的未保存标记，绘图时不扫描磁盘或重建项目树。</summary>
    private void UpdateLevelTreeTitle()
    {
        if (_levelTree == null || _session.Path == "") return;
        // 遍历已有树项，不改变用户选择和分类展开状态。
        void Update(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (SamePath(item.GetMetadata(0).AsString(), _session.Path)) item.SetText(0, _session.Document.Title + (_session.Dirty || _canvas.HasDraft ? " •" : ""));
                Update(item.GetFirstChild());
            }
        }
        Update(_levelTree.GetRoot()?.GetFirstChild());
    }

    /// <summary>重建当前游戏项目的关卡与分类，保留展开状态和选择。</summary>
    private void RefreshLevelTree(bool selectCurrent = false)
    {
        if (_levelTree == null) return; _treeRefreshing = true;
        var collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string selected = selectCurrent && _session.Path != "" ? _session.Path : SelectedEntry();
        // 遍历旧树以保留用户折叠的分类。
        void RememberCollapsed(TreeItem? item) { for (; item != null; item = item.GetNext()) { if (item.Collapsed) collapsed.Add(item.GetMetadata(0).AsString()); RememberCollapsed(item.GetFirstChild()); } }
        RememberCollapsed(_levelTree.GetRoot()?.GetFirstChild()); _levelTree.Clear(); var root = _levelTree.CreateItem();
        try
        {
            if (_game == null) { root.SetText(0, "请先打开游戏项目"); root.SetSelectable(0, false); return; }
            root.SetText(0, "全部关卡"); root.SetMetadata(0, _game.LevelsPath); root.SetIcon(0, UiIcon("folder"));
            string query = _levelSearch.Text.Trim(); var folders = new Dictionary<string, TreeItem>(StringComparer.OrdinalIgnoreCase) { [_game.LevelsPath] = root };
            // 按需添加祖先节点，搜索时保留关卡所属的分类层次。
            TreeItem Folder(string path)
            {
                if (folders.TryGetValue(path, out var existing)) return existing;
                var parent = Folder(Path.GetDirectoryName(path)!); var node = _levelTree.CreateItem(parent); node.SetText(0, Path.GetFileName(path)); node.SetIcon(0, UiIcon("folder")); node.SetMetadata(0, path); node.Collapsed = query == "" && collapsed.Contains(path) && !selected.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); folders[path] = node;
                if (SamePath(path, selected)) node.Select(0); return node;
            }
            foreach (string directory in _game.Entries(true)) if (Path.GetRelativePath(_game.LevelsPath, directory).Contains(query, StringComparison.OrdinalIgnoreCase)) Folder(directory);
            foreach (string file in _game.Entries(false))
            {
                string relative = Path.GetRelativePath(_game.LevelsPath, file); if (!relative.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var item = _levelTree.CreateItem(Folder(Path.GetDirectoryName(file)!)); string title = Path.GetFileName(file)[..^11];
                if (SamePath(file, _session.Path)) title = _session.Document.Title + (_session.Dirty || _canvas.HasDraft ? " •" : "");
                item.SetText(0, title); item.SetIcon(0, UiIcon("layout")); item.SetMetadata(0, file); item.SetTooltipText(0, relative);
                if (SamePath(file, selected) || (selected == "" && SamePath(file, _session.Path))) item.Select(0);
            }
        }
        catch (Exception e) { Status("关卡列表读取失败：" + e.Message); }
        finally { _treeRefreshing = false; }
    }

    /// <summary>在树内右键点击位置显示菜单，分别处理嵌入视口与原生窗口坐标。</summary>
    private void ShowLevelMenu(Vector2 treePosition)
    {
        _levelMenu.Clear(); bool file = File.Exists(_contextLevel);
        if (file) { _levelMenu.AddItem("打开关卡", (int)LevelAction.Open); _levelMenu.AddItem("重命名关卡", (int)LevelAction.Rename); _levelMenu.AddItem("移动到分类…", (int)LevelAction.Move); _levelMenu.AddSeparator(); _levelMenu.AddItem("让 AI 读取", (int)LevelAction.AiRead); _levelMenu.AddSeparator(); _levelMenu.AddItem("导出 PNG…", (int)LevelAction.Png); _levelMenu.AddItem("导出 SVG…", (int)LevelAction.Svg); _levelMenu.AddSeparator(); }
        _levelMenu.AddItem("新增关卡…", (int)LevelAction.Add); _levelMenu.AddItem("新增子分类…", (int)LevelAction.Category);
        if (_contextLevel != "" && !SamePath(_contextLevel, _game?.LevelsPath ?? "")) _levelMenu.AddItem(file ? "删除关卡…" : "删除空分类…", (int)LevelAction.Delete);
        var transform = GetViewport().GuiEmbedSubwindows ? _levelTree.GetGlobalTransformWithCanvas() : _levelTree.GetScreenTransform();
        _levelMenu.ResetSize(); _levelMenu.Popup(new Rect2I((Vector2I)(transform * treePosition), Vector2I.Zero));
    }

    /// <summary>对右键目标执行操作，导出前先切换到该关卡并处理未保存修改。</summary>
    private void RunLevelAction(LevelAction action)
    {
        string path = _contextLevel;
        if (action == LevelAction.Add) { NewProject(); return; }
        if (action == LevelAction.Category) { AddLevelCategory(Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? ""); return; }
        if (action == LevelAction.Delete) { DeleteLevelEntry(path); return; }
        if (action == LevelAction.Move) { MoveLevel(path); return; }
        if (action == LevelAction.Rename) { Guard(() => { OpenProject(path); if (SamePath(path, _session.Path)) RenameProject(); }); return; }
        // 导出当前关卡时保留当前修改，导出其他关卡时走正常切换保护。
        void Execute()
        {
            if (!SamePath(path, _session.Path)) OpenProject(path); if (!SamePath(path, _session.Path)) return;
            if (action == LevelAction.AiRead) { try { EnableAiLevelRead(); } catch (Exception e) { Error(e); } }
            else if (action != LevelAction.Open) BeginExport(action == LevelAction.Svg);
        }
        if (SamePath(path, _session.Path)) Execute(); else Guard(Execute);
    }

    /// <summary>创建中文名称输入框，校验失败保留输入内容。</summary>
    private void AskName(string title, string value, Action<string> accept)
    {
        var dialog = new ConfirmationDialog { Title = title, OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false }; var input = new LineEdit { Text = value, CustomMinimumSize = new Vector2(360, 40) }; dialog.AddChild(input); AddChild(dialog);
        dialog.Confirmed += () => { try { string name = GameProject.ValidName(input.Text); dialog.Hide(); accept(name); dialog.QueueFree(); } catch (Exception e) { dialog.PopupCentered(); Error(e); } }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(); input.GrabFocus(); input.SelectAll();
    }

    /// <summary>在当前项目内新增一个目录分类。</summary>
    private void AddLevelCategory(string parent)
    {
        if (!RequireGame()) return; if (parent == "") parent = _game!.LevelsPath;
        AskName("新增关卡分类", "新分类", name => { string path = Path.Combine(parent, name); if (!_game!.ContainsLevel(Path.Combine(path, "占位.level.json"))) throw new IOException("分类超出当前项目。"); if (Directory.Exists(path) || File.Exists(path)) throw new IOException("该分类已存在。"); Directory.CreateDirectory(path); RefreshLevelTree(); });
    }

    /// <summary>删除关卡前明确确认，只允许删除空分类。</summary>
    private void DeleteLevelEntry(string path)
    {
        if (!RequireGame() || path == "") return;
        bool directory = Directory.Exists(path);
        if (!_game!.ContainsLevel(directory ? Path.Combine(path, "占位.level.json") : path) || SamePath(path, _game.LevelsPath)) return;
        if (directory && Directory.EnumerateFileSystemEntries(path).Any()) { Error(new IOException("分类不为空，请先移动或删除其中的关卡。")); return; }
        var dialog = new ConfirmationDialog { Title = directory ? "删除空分类" : "删除关卡", DialogText = "确定删除“" + Path.GetFileName(path) + "”？此操作不可撤销。", OkButtonText = "删除", CancelButtonText = "取消" }; AddChild(dialog);
        dialog.Confirmed += () =>
        {
            dialog.QueueFree();
            void Delete()
            {
                try
                {
                    if (SamePath(path, _session.Path)) { _session.Reset(new LevelDocument()); ResetLevelCanvas(); }
                    if (directory) Directory.Delete(path, false); else { if (File.Exists(path + ".lock")) throw new IOException("关卡已被其他程序锁定，无法删除。"); File.Delete(path); }
                    RefreshLevelTree(); Refresh();
                }
                catch (Exception e) { Error(e); }
            }
            if (SamePath(path, _session.Path)) Guard(Delete); else Delete();
        }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }

    /// <summary>选择目标分类，保存成功后才移除原关卡文件。</summary>
    private void MoveLevel(string source)
    {
        if (_game == null || !File.Exists(source)) return;
        var dialog = new ConfirmationDialog { Title = "移动关卡到分类", OkButtonText = "移动", CancelButtonText = "取消" }; var choice = new OptionButton { CustomMinimumSize = new Vector2(360, 40) }; dialog.AddChild(choice); AddChild(dialog);
        string[] paths = new[] { _game.LevelsPath }.Concat(_game.Entries(true)).ToArray(); foreach (string path in paths) choice.AddItem(SamePath(path, _game.LevelsPath) ? "未分类（根目录）" : Path.GetRelativePath(_game.LevelsPath, path));
        dialog.Confirmed += () => { string target = paths[choice.Selected]; dialog.QueueFree(); Guard(() => { OpenProject(source); if (!SamePath(source, _session.Path)) return; try { string destination = Path.Combine(target, Path.GetFileName(source)); if (SamePath(source, destination)) return; if (File.Exists(destination)) throw new IOException("目标分类中已有同名关卡。"); _session.Save(destination); File.Delete(source); Refresh(); RefreshLevelTree(true); } catch (Exception e) { Error(e); } }); }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }

    /// <summary>清理旧关卡的交互状态并重用同一画布。</summary>
    private void ResetLevelCanvas() { _canvas.Cancel(); _canvas.Select(-1); _canvas.Sync(); _canvas.Fit(); _canvas.CallDeferred(nameof(LevelCanvas.Fit)); Refresh(); }

    /// <summary>创建游戏项目管理页面和目录选择器。</summary>
    private void BuildProjects()
    {
        var page = Page("projects"); page.AddChild(Text("游戏项目管理", 29)); page.AddChild(Text("每个游戏设计项目独立保存物品、词条、图标、项目资源、关卡布局、人物设计、背景设定、节点图与背景故事时间线。新项目从空白数据开始。", 14, "7d8798"));
        var actions = new HBoxContainer(); page.AddChild(actions); actions.AddChild(Button("新建游戏设计项目", () => AskName("新建游戏设计项目", "新游戏项目", name => { _newGameName = name; _gameParent.PopupCenteredRatio(.7f); }), true)); actions.AddChild(Button("打开游戏项目目录", () => _gameOpen.PopupCenteredRatio(.7f)));
        page.AddChild(new HSeparator()); page.AddChild(Text("游戏项目列表", 18)); var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; page.AddChild(scroll); _recentList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(_recentList);
        _gameOpen = FilePicker("选择游戏项目目录", FileDialog.FileModeEnum.OpenDir, Array.Empty<string>()); _gameOpen.DirSelected += RequestOpenGame;
        _gameParent = FilePicker("选择新游戏项目的存放位置（将在其中新建项目文件夹）", FileDialog.FileModeEnum.OpenDir, Array.Empty<string>()); _gameParent.DirSelected += parent => GuardGame(() => { try { OpenGame(GameProject.Create(parent, _newGameName)); } catch (Exception e) { Error(e); } });
    }

    /// <summary>项目切换同时保护物品草稿和关卡修改。</summary>
    private void GuardGame(Action next) => GuardWorkspaceTabs(() => GuardCurrentEditors(next));

    /// <summary>保护未登记到标签的当前编辑内容。</summary>
    private void GuardCurrentEditors(Action next) => _uiDesignStudio.Guard(() => _documentsStudio.Guard(() => _resourceStudio.Guard(() => GuardLore(() => _timelineStudio.Guard(() => GuardTrees(() => _itemStudio.Guard(() => _interactableStudio.Guard(() => Guard(next)))))))));

    /// <summary>返回当前项目时保留编辑，切换其他项目时检查未保存数据。</summary>
    private void RequestOpenGame(string directory)
    { if (_game != null && SamePath(_game.DirectoryPath, Path.GetFullPath(directory))) OpenGame(directory); else GuardGame(() => OpenGame(directory)); }

    /// <summary>打开项目成功后统一绑定物品数据和关卡根目录；MCP 调用可选择直接传播错误。</summary>
    private void OpenGame(string directory, bool reportErrors = true)
    {
        GameProject? candidate = null; ItemStore? items = null; UiDesignSession? uiDesign = null; TimelineSession? timeline = null; LoreSession? characters = null, background = null; ResourceStore? resources = null; DocumentBackend? documents = null;
        try
        {
            if (_game != null && SamePath(_game.DirectoryPath, Path.GetFullPath(directory))) { ShowPage("layout"); return; }
            if (_documentsStudio.ProjectSwitchBlocked) throw new InvalidOperationException("文档操作尚未完成，请稍后切换项目。");
            candidate = new GameProject(directory); items = new ItemStore(candidate.ItemsPath);
            var graphs = new DesignTreeLibrary(candidate, "graph");
            timeline = new TimelineSession(); timeline.Open(candidate); uiDesign = new UiDesignSession(); uiDesign.Open(candidate);
            characters = new LoreSession(); characters.Open(candidate, "characters"); background = new LoreSession(); background.Open(candidate, "background"); resources = new ResourceStore(candidate);
            documents = new DocumentBackend(); documents.Open(candidate.DocumentsPath);
            ClearWorkspaceTabs();
            _documentsStudio.BindProject(documents, candidate); documents = null;
            _uiDesignStudio.Bind(uiDesign, candidate.Name); uiDesign = null;
            _graphStudio.Bind(graphs); _timelineStudio.Bind(timeline, candidate.Name); timeline = null;
            _characterStudio.Bind(characters, candidate.Name); characters = null; _backgroundStudio.Bind(background, candidate.Name); background = null;
            _resourceStudio.Bind(resources, candidate.Name); resources = null;
            _session.Reset(new LevelDocument()); _itemStudio.BindStore(items); _interactableStudio.BindStore(items); _resourceStudio.BindIcons(items); items = null; _game?.Dispose(); _game = candidate; candidate = null;
            _gameHeading.Text = _game.Name; _layoutEditor.Visible = false; _levelSearch.Text = ""; _contextLevel = ""; ResetLevelCanvas(); RefreshLevelTree();
            var recent = _preferences.GetValue("games", "recent", Array.Empty<string>()).AsStringArray().Where(p => !SamePath(p, _game.DirectoryPath)).Prepend(_game.DirectoryPath).ToArray();
            if (!_checking) { _preferences.SetValue("games", "recent", recent); _preferences.SetValue("games", "current", _game.DirectoryPath); _preferences.Save("user://settings.cfg"); }
            ShowPage("layout"); Status("已打开游戏项目“" + _game.Name + "”。在左侧新增或打开关卡。"); RefreshRecent(); RefreshExplorer(true);
        }
        catch (Exception e) { if (!reportErrors) throw; Error(e); }
        finally { documents?.Dispose(); uiDesign?.Dispose(); resources?.Dispose(); characters?.Dispose(); background?.Dispose(); timeline?.Dispose(); items?.Dispose(); candidate?.Dispose(); }
    }

    /// <summary>显示全部最近游戏项目，不混入单张关卡或旧版数据目录。</summary>
    private void RefreshRecent()
    {
        foreach (Node child in _recentList.GetChildren()) { _recentList.RemoveChild(child); child.QueueFree(); }
        var paths = _preferences.GetValue("games", "recent", Array.Empty<string>()).AsStringArray();
        if (paths.Length == 0) { _recentList.AddChild(Text("还没有游戏设计项目。请新建项目，或打开已有的游戏项目目录。", 14, "7d8798")); return; }
        foreach (string path in paths)
        {
            bool exists = File.Exists(Path.Combine(path, GameProject.Manifest)); var row = new HBoxContainer(); var detail = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var name = Text(Path.GetFileName(path) + (_game != null && SamePath(path, _game.DirectoryPath) ? " · 当前项目" : ""), 17); name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; detail.AddChild(name);
            var location = Text(path, 12, "7d8798"); location.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; location.TooltipText = path; detail.AddChild(location); row.AddChild(detail);
            var open = Button(exists ? "打开项目" : "目录已移动", () => RequestOpenGame(path)); open.Disabled = !exists; row.AddChild(open); _recentList.AddChild(Card(row));
        }
    }
}
