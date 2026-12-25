using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>统一资源树的针对性验证，仅使用隔离的临时项目。</summary>
public partial class MainUI
{
    /// <summary>检查目录合并、真实选择、搜索、草稿保护及小窗口渲染。</summary>
    private async Task CheckExplorer(bool visual)
    {
        // 验证失败时报告具体功能。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("资源树验证失败：" + message); }
        // 等待原生容器完成布局与延迟选择。
        async Task Settle() { for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 从真实资源树查找指定展示项。
        TreeItem? Find(TreeItem? item, string title)
        {
            for (; item != null; item = item.GetNext()) { if (item.GetText(0) == title) return item; if (Find(item.GetFirstChild(), title) is { } found) return found; }
            return null;
        }
        // 使用资源树信号走页面保护和业务选择流程。
        void Choose(string title, bool open = true)
        {
            var item = Find(_explorer.GetRoot(), title) ?? throw new InvalidOperationException("找不到资源：" + title);
            _explorer.SetBlockSignals(true); _explorer.DeselectAll(); item.Select(0); _explorer.SetBlockSignals(false); _explorer.EmitSignal(Tree.SignalName.MultiSelected, item, 0, true);
            if (open) _explorer.EmitSignal(Tree.SignalName.ItemActivated);
        }
        string parent = Path.Combine(Path.GetTempPath(), "Explorer-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海滨冒险"), second = GameProject.Create(parent, "空白项目"); OpenGame(first, false);
        string category = Path.Combine(_game!.LevelsPath, "主城"); Directory.CreateDirectory(category);
        string level = _game.NewLevelPath(category, "海滨街区"); var demo = Presets.Demo(); demo.Title = "海滨街区"; LevelDocument.AtomicWrite(level, demo.Json()); RefreshLevelTree();
        string materialCollection = _itemStudio.Store!.CreateCollection("海蓝晶石集合", "物品.材料");
        var material = ItemStore.NewRecord("items", "物品.材料"); material["name"] = "海蓝晶石"; material["collectionId"] = materialCollection; _itemStudio.Store!.Save("items", material);
        var person = _characterStudio.CreateEntry()!; person.Name = "港口向导"; _characterStudio.Session.Commit(); _characterStudio.Save();
        var screen = new UiDesignScreen { Name = "冒险界面" }; screen.Nodes.Add(new UiDesignNode { Name = "生命条", Kind = "rect" }); screen.Nodes.Add(new UiDesignNode { Name = "魔力条", Kind = "rect" });
        _uiDesignStudio.Session.Document!.Screens.Add(screen); _uiDesignStudio.Session.Commit(); _uiDesignStudio.Refresh(); _uiDesignStudio.Save();
        RefreshExplorer(true); CollapseExplorer(false); await Settle();
        Require(ExplorerPages.All(p => Find(_explorer.GetRoot(), p.Title) != null), "全部功能合并在同一棵树");
        Require(Find(_explorer.GetRoot(), "海蓝晶石集合") != null && Find(_explorer.GetRoot(), "冒险界面") != null, "物品集合与 UI 画布直接可见");
        Choose("海滨街区"); await Settle(); Require(_page == "layout" && SamePath(_session.Path, level), "树中双击关卡进入编辑器");
        Choose("UI 设计", false); await Settle(); Require(_page == "layout", "单击功能父项不切换右侧页面");
        var uiBranch = Find(_explorer.GetRoot(), "UI 设计")!; uiBranch.Collapsed = true; await Settle();
        // 发送真实视口双击，确认父项只切换一次展开状态。
        async Task DoubleClickBranch(TreeItem item)
        {
            var area = _explorer.GetItemAreaRect(item); var position = _explorer.GetGlobalTransformWithCanvas() * new Vector2(area.Position.X + 65, area.GetCenter().Y);
            GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true }, true);
            GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = false }, true);
            await Settle();
        }
        await DoubleClickBranch(uiBranch); Require(!uiBranch.Collapsed && _page == "layout", "双击父项展开且不打开功能");
        await DoubleClickBranch(uiBranch); Require(uiBranch.Collapsed && _page == "layout", "再次双击父项收起");
        uiBranch.Collapsed = false;
        Choose("背景设定", false); await Settle(); Require(_page == "layout", "空功能父项也不切换页面");
        Choose("主城", false); await Settle(); Require(_page == "layout" && SamePath(_session.Path, level), "单击分类保留当前资源");
        Choose("海蓝晶石集合"); await Settle(); Require(_page == "items", "跨功能直接打开物品");
        Choose("港口向导"); await Settle(); Require(_page == "characters", "跨功能直接打开人物");
        person.Summary = "未保存的简介"; _characterStudio.Session.Commit();
        Choose("关卡布局", false); await Settle(); Require(_page == "characters" && !_characterStudio.GetChildren().OfType<ConfirmationDialog>().Any(d => d.Visible), "选择父项不打断草稿或弹出保存确认");
        Choose("海滨街区"); await Settle();
        Require(_page == "layout" && _characterStudio.Dirty && !_characterStudio.GetChildren().OfType<ConfirmationDialog>().Any(d => d.Visible), "标签切换保留资料草稿且不弹保存确认");
        _characterStudio.Save(); Choose("海滨街区"); await Settle();
        var otherPerson = _characterStudio.CreateEntry()!; otherPerson.Name = "灯塔守卫"; _characterStudio.Session.Commit(); _characterStudio.Save(); RefreshExplorer(true);
        Choose("港口向导"); await Settle();
        // 右键只改变树目标，复制命令必须同步业务选择，不能复制上一次打开的人物。
        var contextTarget = Find(_explorer.GetRoot(), "灯塔守卫")!;
        _explorer.SetBlockSignals(true); _explorer.DeselectAll(); contextTarget.Select(0); _explorer.SetBlockSignals(false);
        ShowExplorerCommands(); int duplicate = Enumerable.Range(0, _explorerMenu.ItemCount).Single(i => _explorerMenu.GetItemText(i) == "复制条目");
        _explorerMenu.Hide(); _explorerMenu.EmitSignal(PopupMenu.SignalName.IdPressed, _explorerMenu.GetItemId(duplicate)); await Settle();
        Require(_characterStudio.Session.Document!.Entries.Any(e => e.Name.StartsWith("灯塔守卫") && e.Id != otherPerson.Id), "右键复制使用实际选中人物"); _characterStudio.Save();
        Choose("生命条"); await Settle();
        var secondControl = Find(_explorer.GetRoot(), "魔力条")!;
        _explorer.SetBlockSignals(true); secondControl.Select(0); _explorer.SetBlockSignals(false); _explorer.EmitSignal(Tree.SignalName.MultiSelected, secondControl, 0, true); await Settle();
        Require(_uiDesignStudio.Canvas.Selection.Count == 1, "单击追加树选择不改变右侧控件选择");
        _explorer.EmitSignal(Tree.SignalName.ItemActivated); await Settle();
        Require(_uiDesignStudio.Canvas.Selection.Count == 2, "双击后同步多选 UI 控件");
        var materialEntry = _explorerEntries.Values.Single(t => t.Entry.Title == "海蓝晶石集合").Entry;
        Require(materialEntry.ResourceId == materialCollection && !materialEntry.IsBranch && materialEntry.Children.Count == 0, "集合是文件，成员只在工作区列表显示");
        Choose("海滨街区"); await Settle();
        _explorerSearch.Text = "港口向导"; RefreshExplorer(true);
        Require(Find(_explorer.GetRoot(), "港口向导") != null && Find(_explorer.GetRoot(), "海蓝晶石集合") == null, "全功能搜索与父级路径保留");
        _explorerSearch.Text = ""; RefreshExplorer(true); CollapseExplorer(false);
        var canvas = _canvas; SetExplorerVisible(false); await Settle(); Require(!_explorerPanel.IsVisibleInTree(), "隐藏资源栏"); SetExplorerVisible(true); await Settle(); Require(_canvas == canvas, "显示资源栏复用编辑对象");
        await CheckExplorerFileOpen(parent, visual);
        await CheckResourceContextMenus(parent);
        await CheckCollectionWorkflow(parent, visual);
        if (visual)
        {
            CollapseExplorer(true);
            Find(_explorer.GetRoot(), "关卡布局")!.Collapsed = false; Find(_explorer.GetRoot(), "主城")!.Collapsed = false;
            Find(_explorer.GetRoot(), "UI 设计")!.Collapsed = false; Find(_explorer.GetRoot(), "人物设计")!.Collapsed = false;
            string output = ProjectSettings.GlobalizePath("res://build/验证/资源树"); Directory.CreateDirectory(output);
            GetWindow().Mode = Window.ModeEnum.Windowed; GetWindow().Size = new Vector2I(1440, 900); await Settle(); _canvas.Fit(); await Settle(); RenderingServer.ForceDraw();
            using (var image = GetViewport().GetTexture().GetImage()) image.SavePng(Path.Combine(output, "统一资源树.png"));
            GetWindow().Size = new Vector2I(1180, 760); await Settle();
            Require(_workspace.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "最小窗口工作区不越界");
            foreach (string page in new[] { "layout", "ui_design", "items", "characters", "resources", "graph", "timeline", "mcp", "settings" })
            {
                ShowPage(page); await Settle(); RenderingServer.ForceDraw();
                Require(_pages[page].GetGlobalRect().End.X <= GetViewportRect().End.X + 1, page + "页面不越界");
                using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, "小窗口_" + page + ".png"));
            }
        }
        OpenGame(second, false); RefreshExplorer(true);
        Require(Find(_explorer.GetRoot(), "海蓝晶石集合") == null && Find(_explorer.GetRoot(), "海滨街区") == null, "项目切换不残留旧资源");
        GD.Print("PASS：父项单击不切页 / 父项真实双击展开收起 / 统一功能目录 / 分类与实际资源 / 跨页选择 / 未保存取消保护 / 右键命令目标 / UI 多选 / 物品拖放 / 搜索 / 资源栏隐藏恢复 / 项目隔离" + (visual ? " / 1440 与 1180 窗口截图" : ""));
    }
}
