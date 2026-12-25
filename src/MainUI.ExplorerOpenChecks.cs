using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>通过真实树点击检查每类资源是否进入对应的编辑界面。</summary>
public partial class MainUI
{
    /// <summary>使用临时项目和文档库逐项检查文件双击，不操作用户数据。</summary>
    private async Task CheckExplorerFileOpen(string temporaryDirectory, bool visual)
    {
        // 让容器、目录刷新和延迟的点击处理完成。
        async Task Settle() { for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 查找当前资源树中的稳定标识。
        TreeItem? Find(TreeItem? item, string key)
        {
            for (; item != null; item = item.GetNext()) { if (item.GetMetadata(0).AsString() == key) return item; if (Find(item.GetFirstChild(), key) is { } child) return child; }
            return null;
        }
        // 每次从其他工作区开始，发送完整的单击、双击序列，避免直接切页掩盖路由问题。
        async Task Open(string page, string title, Func<bool> editorReady)
        {
            ShowPage("help"); _explorerSearch.Text = title; RefreshExplorer(true); await Settle();
            string key = _explorerEntries.Single(p => p.Value.Page == page && p.Value.Entry.Title == title).Key;
            var item = Find(_explorer.GetRoot(), key) ?? throw new InvalidOperationException("找不到验证文件：" + title);
            _explorer.ScrollToItem(item); await Settle();
            var area = _explorer.GetItemAreaRect(item);
            var position = _explorer.GetGlobalTransformWithCanvas() * new Vector2(Math.Min(area.End.X - 4, area.Position.X + 70), area.GetCenter().Y);
            // 双击的第一下也经过真实事件分发，覆盖单击触发刷新后第二下失效的情况。
            void Click(bool twice)
            {
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = twice }, true);
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = false }, true);
            }
            Click(false); await Settle();
            if (_page != "help") throw new InvalidOperationException(title + "单击应仅选中，不提前切换工作区。");
            Click(true); await Settle();
            // 文档正文的首次创建包含异步初始化，等待可编辑状态后再断言。
            if (page == "documents") await _documentsStudio.WaitForExplorerEditor();
            if (_page != page || !_pages[page].IsVisibleInTree() || !editorReady())
                throw new InvalidOperationException($"文件双击验证失败：{title} 未打开对应编辑器，当前页面 {_page}。");
            GD.Print("PASS 文件双击：" + title + " → " + PageTitle(page));
        }

        string levelPath = _session.Path;
        string levelTitle = _session.Document.Title;
        var ui = _uiDesignStudio.Session.Document!;
        var screen = ui.Screens[0];
        var group = new UiDesignNode { Name = "状态栏组合", Kind = "group" };
        screen.Nodes.Add(group); screen.Nodes[0].ParentId = group.Id;
        _uiDesignStudio.Session.Commit(); _uiDesignStudio.Refresh(); _uiDesignStudio.Save();

        var background = _backgroundStudio.CreateEntry()!; background.Name = "海港世界观";
        _backgroundStudio.Session.Commit(); _backgroundStudio.Save();
        var affix = ItemStore.NewRecord("affixes", "词条.属性加成"); affix["name"] = "海风词条";
        _itemStudio.Store!.Save("affixes", affix);
        string imagePath = Path.Combine(temporaryDirectory, "双击图标.png");
        using (var image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8)) { image.Fill(new Color("55aadd")); image.SavePng(imagePath); }
        _itemStudio.Store.ImportImages([imagePath], "通用", "海港图标");
        string iconId = ItemStore.Text(_itemStudio.Store.Rows("assets").Single(), "id");
        string resourceId = _resourceStudio.Store!.Import([imagePath], "").Single(); _resourceStudio.Refresh();
        var resource = _resourceStudio.Store.Document.Entries.Single(e => e.Id == resourceId);
        string graphPath = _graphStudio.Library!.Create(_graphStudio.Library.Root, "商人对话"); _graphStudio.Bind(_graphStudio.Library);
        var point = _timelineStudio.Create("point", 5)!; point.Name = "海港奠基"; _timelineStudio.Session.Commit(); _timelineStudio.Save();
        string documentId = await _documentsStudio.CreateExplorerOpenFixture();

        await Open("layout", levelTitle, () => SamePath(_session.Path, levelPath) && _layoutEditor.IsVisibleInTree());
        await Open("ui_design", screen.Name, () => _uiDesignStudio.Canvas.ScreenId == screen.Id && _uiDesignStudio.Canvas.IsVisibleInTree());
        await Open("ui_design", group.Name, () => _uiDesignStudio.Canvas.ScreenId == screen.Id && _uiDesignStudio.Canvas.Selection.Contains(group.Id));
        var itemRecord = _itemStudio.Store.Rows("items").Single();
        await Open("items", ItemStore.Text(_itemStudio.Store.FindCollection(ItemStore.Text(itemRecord, "collectionId")), "name"), () => _itemStudio.ExplorerDisplays("items", ItemStore.Text(itemRecord, "id")));
        await Open("items", ItemStore.Text(_itemStudio.Store.FindCollection(ItemStore.Text(_itemStudio.Store.Find("affixes", ItemStore.Text(affix, "id")), "collectionId")), "name"), () => _itemStudio.ExplorerDisplays("affixes", ItemStore.Text(affix, "id")));
        await Open("resources", ItemStore.Text(_itemStudio.Store.FindCollection(ItemStore.Text(_itemStudio.Store.Find("assets", iconId), "collectionId")), "name"), () => _resourceStudio.IconEditor.ExplorerDisplays("assets", iconId));
        await Open("resources", resource.Name, () => _resourceStudio.ExplorerDisplays(resourceId));
        var character = _characterStudio.Session.Document!.Entries.Single(e => e.Name == "港口向导");
        await Open("characters", character.Name, () => _characterStudio.ExplorerDisplays(character.Id));
        await Open("background", background.Name, () => _backgroundStudio.ExplorerDisplays(background.Id));
        await Open("graph", "商人对话", () => SamePath(_graphStudio.Session.Path, graphPath) && _graphStudio.Session.Document != null);
        await Open("timeline", point.Name, () => _timelineStudio.Canvas.Selected == point.Id && _timelineStudio.Canvas.IsVisibleInTree());
        await Open("documents", "双击编辑文档", () => _documentsStudio.ExplorerDisplays(documentId, visual));
        // 文件标签之间切换不再弹保存确认，未显示页面的草稿仍然保留。
        ShowPage("characters"); await Settle(); character.Summary += "待保存"; _characterStudio.Session.Commit();
        await OpenWorkspaceResourceAsync("documents", _explorerEntries.Values.Single(p => p.Page == "documents" && p.Entry.Title == "双击编辑文档").Entry);
        await Settle(); await _documentsStudio.WaitForExplorerEditor();
        if (_page != "documents" || !_documentsStudio.ExplorerDisplays(documentId, visual) || !_characterStudio.Dirty) throw new InvalidOperationException("标签切换未保留其他页面草稿或未显示文档。");
        _explorerSearch.Text = ""; RefreshExplorer(true);
        await SwitchWorkspaceTab(_workspaceDocuments.Single(t => t.Page == "layout" && SamePath(t.Resource, levelPath)));
    }
}

/// <summary>验证物品编辑表单的实际记录，而非只检查页面可见性。</summary>
public partial class ItemStudioPage
{
    /// <summary>确认目标类型、记录和表单均已打开。</summary>
    internal bool ExplorerDisplays(string kind, string id) => _kind == kind && _selected == id && ItemStore.Text(_draft, "id") == id && _form.IsVisibleInTree();
}

/// <summary>验证资源详情已绑定双击目标。</summary>
public partial class ResourcePage
{
    /// <summary>确认目标资源的详情输入框可见。</summary>
    internal bool ExplorerDisplays(string id) => _selected == id && _name.IsVisibleInTree();
}

/// <summary>验证人物和背景的正文表单已绑定双击目标。</summary>
public partial class LorePage
{
    /// <summary>确认目标条目和编辑面板均已打开。</summary>
    internal bool ExplorerDisplays(string id) => _selected == id && _editor.IsVisibleInTree();
}

/// <summary>项目文档库的资源树打开验证。</summary>
public partial class DocumentsPage
{
    /// <summary>创建隔离文档，供统一树执行真实的双击打开。</summary>
    internal async Task<string> CreateExplorerOpenFixture()
    {
        await ConnectLibrary(DataDirectory);
        var saved = await _backend!.Request("saveNote", new { title = "双击编辑文档", html = "<h1>海港设计</h1><p>双击打开正文编辑器。</p>", categoryId = "default" });
        await RefreshCatalog(); return saved.GetProperty("id").GetString()!;
    }

    /// <summary>等待异步正文初始化结束，超时由调用方报告目标文件。</summary>
    internal async Task WaitForExplorerEditor()
    {
        for (int i = 0; i < 200 && _busy; i++) await ToSignal(GetTree().CreateTimer(.05), Timer.SignalName.Timeout);
    }

    /// <summary>确认实际文档与正文编辑控件，图形模式还要求浏览器正文进入编辑状态。</summary>
    internal bool ExplorerDisplays(string id, bool visual) => !_busy && _document != null && McpText(_document.Value, "id") == id && _editor.IsVisibleInTree() && (!visual || _bodyView?.Editing == true);

    /// <summary>关闭验证正文，避免后续窗口尺寸验证受到浏览器焦点影响。</summary>
    internal void CloseExplorerFixture() => CloseDocument();
}
