using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时项目中验证多文件标签、草稿保留和关闭保护。</summary>
public partial class MainUI
{
    /// <summary>覆盖同类型多文件、跨功能切换、去重、关闭取消及保存。</summary>
    private async Task CheckWorkspaceTabs(bool visual)
    {
        // 报告具体的交互失败，而不是只验证标签数量。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("标签验证失败：" + message); }
        // 等待容器布局与原生点击回调。
        async Task Settle() { for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 从当前内存资源目录取得真实条目。
        ExplorerEntry Entry(string page, string title) { RefreshExplorer(true); return _explorerEntries.Values.Single(e => e.Page == page && e.Entry.Title.TrimEnd(' ', '•') == title).Entry; }
        string parent = Path.Combine(Path.GetTempPath(), "WorkspaceTabs-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string project = GameProject.Create(parent, "多文件工作区"); OpenGame(project, false);
        string first = _game!.NewLevelPath(_game.LevelsPath, "海港"), second = _game.NewLevelPath(_game.LevelsPath, "山道");
        var harbor = Presets.Demo(); harbor.Title = "海港";
        LevelDocument.AtomicWrite(first, harbor.Json()); LevelDocument.AtomicWrite(second, new LevelDocument { Title = "山道" }.Json()); RefreshLevelTree();
        await OpenWorkspaceResourceAsync("layout", Entry("layout", "海港"));
        var firstTab = _activeWorkspaceDocument!;
        _session.Document.Objects[0].Name = "海港未保存修改"; _canvas.Commit();
        await OpenWorkspaceResourceAsync("layout", Entry("layout", "山道")); var secondTab = _activeWorkspaceDocument!;
        Require(_workspaceDocuments.Count == 2 && SamePath(_session.Path, second), "两张关卡同时打开");
        Require(WorkspaceDirty(firstTab) && !_unsaved.Visible, "切换关卡保留草稿且不弹确认");
        _workspaceTabBar.EmitSignal(TabBar.SignalName.TabSelected, _workspaceDocuments.IndexOf(firstTab)); await Settle();
        Require(_session.Document.Objects[0].Name == "海港未保存修改", "切回关卡恢复草稿");
        _canvas.History(false); Require(_session.Document.Objects[0].Name != "海港未保存修改", "切回后撤销历史仍有效");
        _canvas.History(true);
        await OpenWorkspaceResourceAsync("layout", Entry("layout", "海港")); Require(_workspaceDocuments.Count == 2, "重复打开定位已有标签");

        string collectionA = _itemStudio.Store!.CreateCollection("晶石集合", "物品.材料"), collectionB = _itemStudio.Store.CreateCollection("矿石集合", "物品.材料");
        var a = ItemStore.NewRecord("items", "物品.材料"); a["name"] = "蓝晶石"; a["collectionId"] = collectionA; _itemStudio.Store!.Save("items", a);
        var b = ItemStore.NewRecord("items", "物品.材料"); b["name"] = "赤铁矿"; b["collectionId"] = collectionB; _itemStudio.Store.Save("items", b);
        await OpenWorkspaceResourceAsync("items", Entry("items", "晶石集合")); var itemTab = _activeWorkspaceDocument!;
        _itemStudio.EditWorkspaceFixture("蓝晶石草稿");
        await OpenWorkspaceResourceAsync("items", Entry("items", "矿石集合"));
        Require(_itemStudio.ExplorerDisplays("items", ItemStore.Text(b, "id")), "同类型物品标签目标正确");
        await SwitchWorkspaceTab(itemTab); Require(_itemStudio.WorkspaceFixtureName == "蓝晶石草稿", "物品独立草稿保留");
        _workspaceTabBar.EmitSignal(TabBar.SignalName.TabClosePressed, _workspaceDocuments.IndexOf(itemTab)); await Settle(); Require(_workspaceCloseDialog?.Visible == true, "关闭修改文件先确认");
        _workspaceCloseDialog!.Hide(); _workspaceCloseDialog.EmitSignal(ConfirmationDialog.SignalName.Canceled); await Settle();
        Require(_workspaceDocuments.Contains(itemTab) && _itemStudio.WorkspaceFixtureName == "蓝晶石草稿", "取消关闭保留标签与输入");
        CloseWorkspaceTab(itemTab); await Settle(); _workspaceCloseDialog!.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(!_workspaceDocuments.Contains(itemTab) && ItemStore.Text(_itemStudio.Store.Find("items", ItemStore.Text(a, "id")), "name") == "蓝晶石草稿", "保存关闭写入正确物品");

        string graphA = _graphStudio.Library!.Create(_graphStudio.Library.Root, "守卫巡逻"), graphB = _graphStudio.Library.Create(_graphStudio.Library.Root, "战斗警戒");
        _graphStudio.Bind(_graphStudio.Library);
        await OpenWorkspaceResourceAsync("graph", Entry("graph", "守卫巡逻")); var graphTab = _activeWorkspaceDocument!;
        _graphStudio.Session.Document!.Title = "守卫巡逻草稿"; _graphStudio.Session.Commit();
        await OpenWorkspaceResourceAsync("graph", Entry("graph", "战斗警戒")); await SwitchWorkspaceTab(graphTab);
        Require(_graphStudio.Session.Document!.Title == "守卫巡逻草稿" && SamePath(_graphStudio.Session.Path, graphA), "多份节点图分别保留会话");

        var personA = _characterStudio.CreateEntry()!; personA.Name = "向导"; var personB = _characterStudio.CreateEntry()!; personB.Name = "守卫"; _characterStudio.Save();
        await OpenWorkspaceResourceAsync("characters", Entry("characters", "向导")); var personTab = _activeWorkspaceDocument!;
        personA.Summary = "向导草稿"; _characterStudio.Session.Commit();
        await OpenWorkspaceResourceAsync("characters", Entry("characters", "守卫")); personB.Summary = "守卫草稿"; _characterStudio.Session.Commit();
        CloseWorkspaceTab(personTab); await Settle(); _workspaceCloseDialog!.EmitSignal(ConfirmationDialog.SignalName.CustomAction, "discard"); await Settle();
        Require(_characterStudio.Session.Document!.Entries.Single(e => e.Id == personB.Id).Summary == "守卫草稿", "关闭放弃一个条目不丢弃其他标签");
        Require(_characterStudio.Session.Document.Entries.Single(e => e.Id == personA.Id).Summary != "向导草稿", "仅恢复关闭条目的保存点");

        var uiA = new UiDesignScreen { Name = "角色面板" }; var uiB = new UiDesignScreen { Name = "任务面板" };
        _uiDesignStudio.Session.Document!.Screens.AddRange([uiA, uiB]); _uiDesignStudio.Session.Commit(); _uiDesignStudio.Refresh(); _uiDesignStudio.Save();
        await OpenWorkspaceResourceAsync("ui_design", Entry("ui_design", uiA.Name)); var uiTab = _activeWorkspaceDocument!;
        _uiDesignStudio.Canvas.BeginWorkspacePolygonFixture();
        await OpenWorkspaceResourceAsync("ui_design", Entry("ui_design", uiB.Name));
        Require(WorkspaceDirty(uiTab), "未完成 UI 多边形在后台标签仍显示未保存");
        await SwitchWorkspaceTab(uiTab); Require(_uiDesignStudio.Canvas.Interacting, "UI 界面切换保留绘制草稿"); _uiDesignStudio.Canvas.Cancel();
        string resourceA = Path.Combine(parent, "资源甲.txt"), resourceB = Path.Combine(parent, "资源乙.txt");
        File.WriteAllText(resourceA, "甲"); File.WriteAllText(resourceB, "乙");
        _resourceStudio.Store!.Import([resourceA, resourceB], ""); _resourceStudio.Refresh();
        await OpenWorkspaceResourceAsync("resources", Entry("resources", "资源甲")); var resourceTab = _activeWorkspaceDocument!;
        await OpenWorkspaceResourceAsync("resources", Entry("resources", "资源乙")); var otherResourceTab = _activeWorkspaceDocument!;
        var state = JsonSerializer.SerializeToElement(await ExecuteEditorMcp("resources.get_document", JsonSerializer.SerializeToElement(new { }))).GetProperty("structuredContent");
        await ExecuteEditorMcp("resources.manage", JsonSerializer.SerializeToElement(new {
            expectedRevision = state.GetProperty("revision").GetString(), action = "update", id = resourceTab.Resource, description = "接口更新的说明"
        }));
        await SwitchWorkspaceTab(resourceTab);
        Require(_resourceStudio.WorkspaceFixtureDescription == "接口更新的说明" && !_resourceStudio.Dirty, "未修改的资源标签恢复最新资料");
        _resourceStudio.EditWorkspaceFixtureDescription("资料甲的未保存说明");
        await SwitchWorkspaceTab(otherResourceTab);
        state = JsonSerializer.SerializeToElement(await ExecuteEditorMcp("resources.get_document", JsonSerializer.SerializeToElement(new { }))).GetProperty("structuredContent");
        Require(state.GetProperty("dirty").GetBoolean(), "资源接口识别后台标签中的草稿");
        await SwitchWorkspaceTab(resourceTab);
        Require(_resourceStudio.WorkspaceFixtureDescription == "资料甲的未保存说明", "资源资料独立保留输入");

        string docA = await _documentsStudio.CreateExplorerOpenFixture();
        string docB = await _documentsStudio.CreateSecondWorkspaceFixture();
        // 从真实文件树双击两个不同文档，检查实际原生视图，而不只检查会话标识。
        async Task DoubleClickDocument(string id)
        {
            _explorerSearch.Text = ""; RefreshExplorer(true);
            TreeItem? FindDocument(TreeItem? item)
            {
                for (; item != null; item = item.GetNext())
                {
                    if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var entry) && entry.Page == "documents" && entry.Entry.ResourceId == "d:" + id) return item;
                    if (FindDocument(item.GetFirstChild()) is { } found) return found;
                }
                return null;
            }
            var target = FindDocument(_explorer.GetRoot())!;
            for (var ancestor = target.GetParent(); ancestor != null; ancestor = ancestor.GetParent()) ancestor.Collapsed = false;
            _explorer.ScrollToItem(target); await Settle();
            var area = _explorer.GetItemAreaRect(target); var position = _explorer.GetGlobalTransformWithCanvas() * new Vector2(area.Position.X + 70, area.GetCenter().Y);
            foreach (bool twice in new[] { false, true })
            {
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = twice }, true);
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = false }, true);
                await Settle();
            }
            await _documentsStudio.WaitForExplorerEditor(); await Settle();
            Require(_documentsStudio.WorkspaceId == id, "文件树双击定位指定文档");
        }
        await DoubleClickDocument(docA); var docTab = _activeWorkspaceDocument!;
        var viewA = _documentsStudio.WorkspaceBodyFixture;
        await _documentsStudio.EditWorkspaceFixture();
        await DoubleClickDocument(docB); var viewB = _documentsStudio.WorkspaceBodyFixture;
        if (visual) Require(viewA != viewB && !await viewA!.NativeVisible() && await viewB!.NativeVisible(), "打开第二篇文档后第一篇的原生正文必须隐藏");
        await SwitchWorkspaceTab(docTab);
        await Settle();
        if (visual) Require(await viewA!.NativeVisible() && !await viewB!.NativeVisible(), "切回原文档时仅当前正文可见");
        Require(_documentsStudio.ExplorerDisplays(docA, visual) && _documentsStudio.Dirty, "文档正文草稿和原生编辑器保留");
        if (visual) { await _documentsStudio.UndoWorkspaceFixture(); Require(!_documentsStudio.Dirty, "文档切回后保留原生撤销历史"); await _documentsStudio.RedoWorkspaceFixture(); }
        await SwitchWorkspaceTab(firstTab); RefreshWorkspaceTabs(); await Settle();
        Require(_workspaceTabBar.GetTabTitle(_workspaceDocuments.IndexOf(firstTab)).StartsWith("海港"), "标签名称随当前文件显示");
        Require(_workspaceTabBar.TabCount == _workspaceDocuments.Count && _workspaceTabBar.TabCount >= 6, "顶部显示多个可关闭文件标签");
        if (visual)
        {
            string output = ProjectSettings.GlobalizePath("res://build/验证/标签页"); Directory.CreateDirectory(output);
            GetWindow().Size = new Vector2I(1440, 900); await Settle(); _canvas.Fit(); RenderingServer.ForceDraw();
            using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, "多文件标签.png"));
        }
        string nextProject = GameProject.Create(parent, "下一个项目");
        GuardGame(() => OpenGame(nextProject, false)); await Settle();
        Require(_workspaceCloseDialog?.Visible == true && _game!.DirectoryPath == project, "切换项目检查后台标签草稿");
        _workspaceCloseDialog!.Hide(); _workspaceCloseDialog.EmitSignal(ConfirmationDialog.SignalName.Canceled); await Settle();
        Require(_game!.DirectoryPath == project && _workspaceDocuments.Count > 0, "取消项目切换保留标签");
        GuardGame(() => OpenGame(nextProject, false));
        for (int i = 0; i < 120 && _game!.DirectoryPath != nextProject; i++)
        {
            await Settle(); if (_workspaceCloseDialog?.Visible == true) _workspaceCloseDialog.EmitSignal(ConfirmationDialog.SignalName.CustomAction, "discard");
        }
        Require(_game!.DirectoryPath == nextProject && _workspaceDocuments.Count == 0, "确认后切换项目并清理旧标签");
        Require(!File.Exists(first + ".lock") && !File.Exists(second + ".lock") && !File.Exists(graphA + ".lock") && !File.Exists(graphB + ".lock"), "关闭工作区释放全部文件锁");
        await CheckWorkspaceTabMenus();
        GD.Print("PASS 标签：同类多文件 / 跨功能切换 / 重复打开去重 / 草稿与撤销保留 / 取消关闭 / 保存关闭 / 单条放弃隔离 / UI 草稿 / 资源资料 / 文档正文及撤销 / 项目切换取消与清理 / 释放所有锁");
    }
}

/// <summary>通过物品草稿验证标签切换。</summary>
public partial class ItemStudioPage
{
    /// <summary>模拟当前表单输入，不写入磁盘。</summary>
    internal void EditWorkspaceFixture(string name) { _draft!["name"] = name; Changed(); RenderForm(); }
    /// <summary>读取当前显示的草稿名称。</summary>
    internal string WorkspaceFixtureName => ItemStore.Text(_draft, "name");
}

/// <summary>文档多标签的独立验证素材。</summary>
public partial class DocumentsPage
{
    /// <summary>取得当前真实正文控件，验证多个标签的显示隔离。</summary>
    internal DocumentBodyView? WorkspaceBodyFixture => _bodyView;
    /// <summary>在已建立的临时文档库中创建第二篇文档。</summary>
    internal async Task<string> CreateSecondWorkspaceFixture()
    { var saved = await _backend!.Request("saveNote", new { title = "第二篇文档", html = "<p>第二篇正文</p>", categoryId = "default" }); await RefreshCatalog(); return saved.GetProperty("id").GetString()!; }
    /// <summary>确认批量关闭保存了对应文档的草稿。</summary>
    internal async Task<bool> WorkspaceSavedFixture(string id) => McpText(await _backend!.Request("getNote", id), "html").Contains(Godot.DisplayServer.GetName() == "headless" ? "草稿" : "未保存的标签正文");
    /// <summary>通过正文原生撤销栈验证切换后仍能撤销。</summary>
    internal async Task UndoWorkspaceFixture() { await BodyScript("command('undo')"); await CaptureBody(); }
    /// <summary>恢复验证正文的未保存状态。</summary>
    internal async Task RedoWorkspaceFixture() { await BodyScript("command('redo')"); await CaptureBody(); }
    /// <summary>修改真实正文并捕获编辑草稿。</summary>
    internal async Task EditWorkspaceFixture()
    { if (Godot.DisplayServer.GetName() == "headless") _draftHtml += "草稿"; else { await BodyScript("command('insertText','未保存的标签正文')"); await CaptureBody(); } }
}

/// <summary>UI 标签草稿验证。</summary>
public partial class UiDesignCanvas
{
    /// <summary>建立尚未完成的多边形，检查它不会在标签切换时丢失。</summary>
    internal void BeginWorkspacePolygonFixture() { SetTool("polygon"); _polygon.Add(new Vector2(1, 1)); _polygon.Add(new Vector2(2, 3)); Redraw(); }
}

/// <summary>资源标签资料验证。</summary>
public partial class ResourcePage
{
    /// <summary>模拟资料输入。</summary>
    internal void EditWorkspaceFixtureDescription(string value) { _description.Text = value; RefreshState(); }
    /// <summary>读取显示中的未保存资料。</summary>
    internal string WorkspaceFixtureDescription => _description.Text;
}
