using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>文件标签工作区：切换保留草稿，关闭才保存确认。</summary>
public partial class MainUI
{
    /// <summary>顶部文件标签栏。</summary>
    private TabBar _workspaceTabBar = null!;
    /// <summary>按显示顺序保存打开的文件。</summary>
    private readonly List<WorkspaceDocument> _workspaceDocuments = new();
    /// <summary>当前装载到编辑器的文件。</summary>
    private WorkspaceDocument? _activeWorkspaceDocument;
    /// <summary>串行切换正文和会话，防止异步操作交错。</summary>
    private readonly SemaphoreSlim _workspaceTabQueue = new(1, 1);
    /// <summary>标签切换中允许页面直接显示，旧状态已暂存。</summary>
    private bool _workspaceTabSwitching;
    /// <summary>关闭确认窗口，取消时保持原标签。</summary>
    private ConfirmationDialog? _workspaceCloseDialog;
    /// <summary>合并旧页面内部新建与选择产生的当前文件变化。</summary>
    private bool _adoptingWorkspace;

    /// <summary>建立带关闭按钮和溢出滚动的紧凑文件标签栏。</summary>
    private void BuildWorkspaceTabs(VBoxContainer workbench)
    {
        _workspaceTabBar = new TabBar { Name = "工作区文件标签", Visible = false, ClipTabs = true, ScrollingEnabled = true, ScrollToSelected = true,
            TabCloseDisplayPolicy = TabBar.CloseButtonDisplayPolicy.ShowAlways, CloseWithMiddleMouse = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        workbench.AddChild(_workspaceTabBar); BuildWorkspaceTabMenu();
        _workspaceTabBar.TabSelected += index => { if (index >= 0 && index < _workspaceDocuments.Count) ActivateWorkspaceTab(_workspaceDocuments[(int)index]); };
        _workspaceTabBar.TabClosePressed += index => { if (index >= 0 && index < _workspaceDocuments.Count) CloseWorkspaceTab(_workspaceDocuments[(int)index]); };
    }

    /// <summary>从资源描述解析稳定文件身份，UI 子控件归属于同一个界面标签。</summary>
    private string WorkspaceIdentity(string page, ExplorerEntry entry)
    {
        string id = entry.DocumentId.Length > 0 ? entry.DocumentId : entry.ResourceId.Length > 0 ? entry.ResourceId : entry.Key;
        if (page == "items") id = entry.Key.Split('/')[0] + "/" + id;
        return (_game?.DirectoryPath ?? "") + "|" + page + "|" + id;
    }

    /// <summary>双击已有文件定位原标签，新文件才创建标签。</summary>
    private async void OpenWorkspaceResource(string page, ExplorerEntry entry)
    {
        try { var selected = ExplorerSelectedKeys(page); await OpenWorkspaceResourceAsync(page, entry); if (page == "ui_design" && selected.Count > 1) _explorerSources[page].SelectMany?.Invoke(selected); } catch (Exception error) { Error(error); }
    }

    /// <summary>可等待的文件打开入口，供实际 UI 和必要验证共用。</summary>
    private async Task OpenWorkspaceResourceAsync(string page, ExplorerEntry entry)
    {
        await AdoptCurrentWorkspaceAsync();
        // 共享预设是插入操作，仍作用于当前 UI 文件，不制造虚假的预设文件标签。
        if (page == "ui_design" && entry.Key.StartsWith("$presets/")) { ShowPage(page); entry.Open?.Invoke(true); return; }
        string key = WorkspaceIdentity(page, entry);
        var tab = _workspaceDocuments.FirstOrDefault(t => t.Key == key);
        if (tab == null)
        {
            tab = new WorkspaceDocument { Key = key, Page = page, Resource = entry.DocumentId.Length > 0 ? entry.DocumentId : entry.ResourceId,
                Title = entry.DocumentTitle.Length > 0 ? entry.DocumentTitle : entry.Title, Entry = entry };
            _workspaceDocuments.Add(tab);
        }
        else tab.Entry = entry;
        await SwitchWorkspaceTab(tab, true);
    }

    /// <summary>点击顶部标签只恢复原会话，不重新读取文件。</summary>
    private async void ActivateWorkspaceTab(WorkspaceDocument tab)
    { try { await AdoptCurrentWorkspaceAsync(); await SwitchWorkspaceTab(tab); } catch (Exception error) { Error(error); } }

    /// <summary>完成焦点输入，停放旧会话后装载目标文件。</summary>
    private async Task SwitchWorkspaceTab(WorkspaceDocument tab, bool locate = false, bool closing = false)
    {
        await _workspaceTabQueue.WaitAsync(); var previous = _activeWorkspaceDocument; bool destinationStarted = false;
        try
        {
            _workspaceTabSwitching = true;
            if (!_workspaceDocuments.Contains(tab)) return;
            if (previous == tab && tab.Page == "documents" && tab.Parked == null && _documentsStudio.WorkspaceId.Length == 0) tab.Loaded = false;
            if (previous == tab && tab.Parked == null && tab.Loaded)
            {
                DisplayWorkspacePage(tab.Page);
                // 直接关闭当前文档不会经过停放流程，需在切换队列内等最后的输入和图片同步。
                if (closing && tab.Page == "documents") await _documentsStudio.CaptureWorkspaceBody();
                if (locate && tab.Page == "ui_design" && tab.Entry.ResourceId.Length > 0 && tab.Entry.ResourceId != tab.Resource) _uiDesignStudio.Canvas.Select([tab.Entry.ResourceId]);
                return;
            }
            var focus = GetViewport().GuiGetFocusOwner(); if (focus is LineEdit line && line.GetParent() is SpinBox number) number.Apply(); focus?.ReleaseFocus();
            if (previous != null && previous.Parked == null && previous.Loaded) previous.Parked = await ParkWorkspaceDocument(previous);
            _activeWorkspaceDocument = null; destinationStarted = true;
            DisplayWorkspacePage(tab.Page);
            if (tab.Parked != null) { var parked = tab.Parked; await parked.Restore(); tab.Parked = null; }
            else await LoadWorkspaceDocument(tab);
            tab.Loaded = true;
            _activeWorkspaceDocument = tab;
            if (locate && tab.Page == "ui_design" && tab.Entry.ResourceId.Length > 0 && tab.Entry.ResourceId != tab.Resource) _uiDesignStudio.Canvas.Select([tab.Entry.ResourceId]);
        }
        catch
        {
            if (tab != previous && tab.Parked == null) { if (destinationStarted) ClearCurrentWorkspaceEditor(tab.Page); _workspaceDocuments.Remove(tab); }
            if (previous?.Parked != null) { await previous.Parked.Restore(); previous.Parked = null; _activeWorkspaceDocument = previous; DisplayWorkspacePage(previous.Page); }
            throw;
        }
        finally { _workspaceTabSwitching = false; RefreshWorkspaceTabs(); _workspaceTabQueue.Release(); }
    }

    /// <summary>只改变工作区可见页面，不在标签间切换时弹保存确认。</summary>
    private void DisplayWorkspacePage(string id)
    {
        _page = id; foreach (var (key, page) in _pages) page.Visible = key == id;
        if (id == "projects") RefreshRecent();
        if (_activePageLabel != null) _activePageLabel.Text = (_game?.Name ?? "从零开始的游戏创造") + "  ·  " + PageTitle(id);
    }

    /// <summary>将同步恢复函数包装为统一的标签状态。</summary>
    private static WorkspaceSnapshot WorkspaceState(Action restore, Func<bool> dirty, string title, Action? release = null)
        => new(() => { restore(); return Task.CompletedTask; }, dirty, release ?? (() => { }), title);

    /// <summary>暂存编辑状态；多文件会话保留文件锁，资料库保持共享。</summary>
    private async Task<WorkspaceSnapshot> ParkWorkspaceDocument(WorkspaceDocument tab)
    {
        switch (tab.Page)
        {
            case "layout":
                var view = _canvas.CaptureWorkspaceView(); bool draft = _canvas.HasDraft; var session = new DocumentSession(); string title = _session.Document.Title;
                _session.SwapWorkspace(session);
                return WorkspaceState(() => { _session.SwapWorkspace(session); view(); _layoutEditor.Show(); Refresh(); }, () => session.Dirty || draft, title, session.Dispose);
            case "graph":
                var graph = _graphStudio.ParkWorkspace(); return WorkspaceState(graph.Restore, graph.Dirty, graph.Title, graph.Dispose);
            case "interactables": var unit = _interactableStudio.ParkWorkspace(); return WorkspaceState(unit.Restore, unit.Dirty, unit.Title);
            case "items": var item = _itemStudio.ParkWorkspace(); return WorkspaceState(item.Restore, item.Dirty, item.Title);
            case "resources": var resource = _resourceStudio.ParkWorkspace(); return WorkspaceState(resource.Restore, resource.Dirty, resource.Title);
            case "characters": case "background":
                var lore = tab.Page == "characters" ? _characterStudio : _backgroundStudio; return WorkspaceState(lore.ParkWorkspace(), () => WorkspaceSharedDirty(tab), tab.Title);
            case "ui_design": bool uiDraft = _uiDesignStudio.Canvas.Interacting; return WorkspaceState(_uiDesignStudio.ParkWorkspace(), () => WorkspaceSharedDirty(tab) || uiDraft, tab.Title);
            case "timeline": return WorkspaceState(_timelineStudio.Canvas.CaptureWorkspaceView(), () => WorkspaceSharedDirty(tab), tab.Title);
            case "documents": return await _documentsStudio.ParkWorkspace();
            default: throw new InvalidOperationException("此功能没有文件编辑器。");
        }
    }

    /// <summary>首次装载目标文件；调用时旧文件状态已经停放。</summary>
    private async Task LoadWorkspaceDocument(WorkspaceDocument tab)
    {
        string id = tab.Resource;
        switch (tab.Page)
        {
            case "layout": if (!SamePath(_session.Path, id)) _session.Open(id); _layoutEditor.Show(); ResetLevelCanvas(); break;
            case "graph":
                _graphStudio.Open(id);
                if (!SamePath(_graphStudio.Session.Path, id)) throw new IOException("无法打开节点图文件。"); break;
            case "interactables": if (!_interactableStudio.WorkspaceExists("interactables", id)) throw new IOException("可交互单位集合已不存在。"); _interactableStudio.OpenWorkspace("interactables", id); break;
            case "items": if (!_itemStudio.WorkspaceExists(tab.Entry.Key.Split('/')[0], id)) throw new IOException("所选物品集合或记录已不存在。"); _itemStudio.OpenWorkspace(tab.Entry.Key.Split('/')[0], id); break;
            case "resources": _resourceStudio.Select(id); break;
            case "characters": _characterStudio.Select(id); break;
            case "background": _backgroundStudio.Select(id); break;
            case "ui_design": _uiDesignStudio.OpenWorkspace(id, tab.Entry.ResourceId == id ? "" : tab.Entry.ResourceId); break;
            case "timeline": _timelineStudio.Canvas.Select(id, true); break;
            case "documents": await _documentsStudio.OpenWorkspace(id.StartsWith("d:") ? id[2..] : id); break;
        }
    }

    /// <summary>读取标签是否有未保存修改，包含暂存而未显示的编辑器。</summary>
    private bool WorkspaceDirty(WorkspaceDocument tab) => tab.Parked?.Dirty() ?? (!tab.Loaded ? WorkspaceSharedDirty(tab) : tab.Page switch
    {
        "layout" => _session.Dirty || _canvas.HasDraft, "graph" => _graphStudio.Dirty,
        "interactables" => _interactableStudio.Dirty, "items" => _itemStudio.Dirty, "resources" => _resourceStudio.Dirty, "characters" or "background" or "ui_design" or "timeline" => WorkspaceSharedDirty(tab), "documents" => _documentsStudio.Dirty, _ => false
    });

    /// <summary>更新标签标题、未保存标记和当前选择，不触发用户切换事件。</summary>
    private void RefreshWorkspaceTabs()
    {
        if (_workspaceTabBar == null) return;
        _workspaceTabBar.SetBlockSignals(true);
        while (_workspaceTabBar.TabCount > _workspaceDocuments.Count) _workspaceTabBar.RemoveTab(_workspaceTabBar.TabCount - 1);
        for (int i = 0; i < _workspaceDocuments.Count; i++)
        {
            var tab = _workspaceDocuments[i]; if (i >= _workspaceTabBar.TabCount) _workspaceTabBar.AddTab(tab.Title, UiIcon("project_file"));
            if (tab.Parked?.Title is { Length: > 0 } title) tab.Title = title;
            if (_activeWorkspaceDocument == tab && DescribeCurrentWorkspace(tab.Page) is { } shown && shown.ResourceId == tab.Resource) tab.Title = shown.Title;
            _workspaceTabBar.SetTabTitle(i, tab.Title + (WorkspaceDirty(tab) ? " •" : ""));
            _workspaceTabBar.SetTabTooltip(i, PageTitle(tab.Page) + "\n" + tab.Title + "\n" + tab.Resource);
        }
        int current = _activeWorkspaceDocument == null ? -1 : _workspaceDocuments.IndexOf(_activeWorkspaceDocument);
        if (current >= 0) _workspaceTabBar.CurrentTab = current;
        _workspaceTabBar.Visible = _workspaceDocuments.Count > 0; _workspaceTabBar.SetBlockSignals(false);
    }

    /// <summary>把原有菜单的新建或选择结果登记为标签，不把新文件误存到旧标签。</summary>
    private async void AdoptCurrentWorkspace()
    {
        if (_adoptingWorkspace || _workspaceTabSwitching || _workspaceCloseDialog != null || _workspaceTabQueue.CurrentCount == 0) return;
        _adoptingWorkspace = true;
        try { await AdoptCurrentWorkspaceAsync(); } catch (Exception error) { Error(error); }
        finally { _adoptingWorkspace = false; }
    }

    /// <summary>保留其他功能当前草稿，并接管页面已完成的新建或打开操作。</summary>
    private async Task AdoptCurrentWorkspaceAsync()
    {
        if (_workspaceTabSwitching || DescribeCurrentWorkspace(_page) is not { } entry) return;
        string page = _page, key = WorkspaceIdentity(page, entry);
        if (_activeWorkspaceDocument?.Key == key) return;
        await _workspaceTabQueue.WaitAsync();
        try
        {
            _workspaceTabSwitching = true;
            if (_activeWorkspaceDocument is { } previous && previous.Parked == null)
            {
                // 同页内部切换已经通过原有草稿保护；原文件保持标签，按需重新载入。
                if (previous.Page == page && page is "layout" or "graph" && !File.Exists(previous.Resource))
                {
                    previous.Resource = entry.ResourceId; previous.Key = key; previous.Entry = entry; previous.Title = entry.Title; RefreshWorkspaceTabs(); return;
                }
                if (previous.Page == page) previous.Loaded = false;
                else previous.Parked = await ParkWorkspaceDocument(previous);
            }
            var tab = _workspaceDocuments.FirstOrDefault(t => t.Key == key);
            if (tab == null) { tab = new WorkspaceDocument { Key = key, Page = page, Resource = entry.ResourceId, Title = entry.Title, Entry = entry, Loaded = true }; _workspaceDocuments.Add(tab); }
            else if (tab.Parked is { } parked) { await parked.Restore(); tab.Parked = null; }
            tab.Loaded = true; _activeWorkspaceDocument = tab; RefreshWorkspaceTabs();
        }
        finally { _workspaceTabSwitching = false; _workspaceTabQueue.Release(); }
    }

    /// <summary>读取真正显示在编辑器中的文件身份，不依赖资源树的单击高亮。</summary>
    private ExplorerEntry? DescribeCurrentWorkspace(string page)
    {
        string id = "", title = "", key = "";
        switch (page)
        {
            case "layout": id = _session.Path; title = _session.Document.Title; break;
            case "graph": id = _graphStudio.Session.Path; title = _graphStudio.Session.Document?.Title ?? ""; break;
            case "interactables": id = _interactableStudio.WorkspaceResourceId; title = _interactableStudio.WorkspaceTitle; key = "interactables/collection/" + id; break;
            case "items": id = _itemStudio.WorkspaceResourceId; title = _itemStudio.WorkspaceTitle; key = _itemStudio.WorkspaceKind + "/collection/" + id; break;
            case "resources": id = _resourceStudio.WorkspaceResourceId; title = _resourceStudio.WorkspaceTitle; break;
            case "characters": case "background": var lore = page == "characters" ? _characterStudio : _backgroundStudio; id = lore.WorkspaceResourceId; title = lore.WorkspaceTitle; break;
            case "ui_design": id = _uiDesignStudio.Canvas.ScreenId; title = _uiDesignStudio.Canvas.Screen?.Name ?? ""; break;
            case "timeline": id = _timelineStudio.Canvas.Selected; title = _timelineStudio.Canvas.Entry(id)?.Name ?? ""; break;
            case "documents": id = _documentsStudio.WorkspaceId; title = _documentsStudio.WorkspaceTitle; if (id.Length > 0) id = "d:" + id; break;
        }
        if (id.Length == 0 || title.Length == 0) return null;
        return new ExplorerEntry { Key = key.Length > 0 ? key : id, ResourceId = id, DocumentId = page == "ui_design" ? id : "", Title = title };
    }

    /// <summary>关闭指定标签，先激活以确保保存和确认针对正确文件。</summary>
    private async void CloseWorkspaceTab(WorkspaceDocument tab, Action? continued = null, Action? stopped = null)
    {
        if (_workspaceCloseDialog != null) { stopped?.Invoke(); return; }
        try
        {
            await AdoptCurrentWorkspaceAsync();
            await SwitchWorkspaceTab(tab, closing: true);
            if (!_workspaceDocuments.Contains(tab)) { continued?.Invoke(); return; }
            if (!WorkspaceDirty(tab)) { await RemoveWorkspaceTab(tab); continued?.Invoke(); return; }
            var dialog = new ConfirmationDialog { ForceNative = true, Title = "关闭文件", DialogText = "“" + tab.Title + "”尚未保存，是否保存后关闭？", OkButtonText = "保存并关闭", CancelButtonText = "取消", DialogHideOnOk = false };
            if (tab.Page is "characters" or "background" or "ui_design" or "timeline" && _workspaceDocuments.Count(t => t.Page == tab.Page) > 1) dialog.DialogText += "\n此功能共用资料库，保存会一起保存该资料库中的修改。";
            _workspaceCloseDialog = dialog; dialog.AddButton("不保存并关闭", false, "discard"); AddChild(dialog);
            bool canceled = false;
            dialog.Canceled += () => { canceled = true; _workspaceCloseDialog = null; dialog.QueueFree(); stopped?.Invoke(); };
            // 保存失败保持标签与确认框，用户仍可取消或修正内容。
            bool finishing = false;
            async void Finish(bool save)
            {
                if (finishing) return; finishing = true;
                try
                {
                    if (save && !await SaveWorkspaceDocument(tab)) return;
                    if (canceled || _workspaceCloseDialog != dialog) return;
                    if (!save) DiscardWorkspaceDocument(tab);
                    _workspaceCloseDialog = null; dialog.Hide(); dialog.QueueFree(); await RemoveWorkspaceTab(tab); continued?.Invoke();
                }
                catch (Exception error) { if (_workspaceCloseDialog == null) stopped?.Invoke(); Error(error); }
                finally { finishing = false; }
            }
            dialog.Confirmed += () => Finish(true); dialog.CustomAction += _ => Finish(false); dialog.PopupCentered(new Vector2I(480, 160));
        }
        catch (Exception error) { stopped?.Invoke(); Error(error); }
    }

    /// <summary>保存当前文件，失败不关闭标签。</summary>
    private async Task<bool> SaveWorkspaceDocument(WorkspaceDocument tab)
    {
        switch (tab.Page)
        {
            case "layout": Save(false); return !_session.Dirty && !_canvas.HasDraft;
            case "graph": return _graphStudio.Save();
            case "interactables": return _interactableStudio.Save(); case "items": return _itemStudio.Save(); case "resources": return _resourceStudio.Save();
            case "characters": return _characterStudio.Save(); case "background": return _backgroundStudio.Save();
            case "ui_design": return _uiDesignStudio.Save(); case "timeline": return _timelineStudio.Save();
            case "documents": return await _documentsStudio.SaveWorkspace(); default: return true;
        }
    }

    /// <summary>真正移除标签并切换到相邻标签，最后一个关闭后显示空工作区。</summary>
    private async Task RemoveWorkspaceTab(WorkspaceDocument tab)
    {
        int index = _workspaceDocuments.IndexOf(tab); if (index < 0) return;
        if (_activeWorkspaceDocument == tab) { ClearCurrentWorkspaceEditor(tab.Page); _activeWorkspaceDocument = null; }
        tab.Parked?.Release(); tab.Parked = null; _workspaceDocuments.RemoveAt(index);
        if (_workspaceDocuments.Count > 0) await SwitchWorkspaceTab(_workspaceDocuments[Math.Min(index, _workspaceDocuments.Count - 1)]);
        else DisplayWorkspacePage("empty");
        RefreshWorkspaceTabs();
    }

    /// <summary>仅释放独立文件会话，项目级共享资料仍由项目生命周期持有。</summary>
    private void ClearCurrentWorkspaceEditor(string page)
    {
        switch (page)
        {
            case "layout": _session.Reset(new LevelDocument()); _canvas.Cancel(); _canvas.Sync(); _layoutEditor.Hide(); break;
            case "graph": _graphStudio.ClearWorkspace(); break;
            case "documents": _documentsStudio.ClearWorkspace(); break;
        }
    }

    /// <summary>项目切换和退出按标签逐一处理未保存内容。</summary>
    private void GuardWorkspaceTabs(Action next)
    {
        if (_workspaceDocuments.Count == 0) { next(); return; }
        CloseWorkspaceTab(_workspaceDocuments[0], () => GuardWorkspaceTabs(next));
    }

    /// <summary>已确认切换项目或进程退出时释放所有停放会话。</summary>
    private void ClearWorkspaceTabs(bool exiting = false)
    {
        foreach (var tab in _workspaceDocuments) tab.Parked?.Release();
        if (!exiting && _activeWorkspaceDocument != null) ClearCurrentWorkspaceEditor(_activeWorkspaceDocument.Page);
        _workspaceBatchClosing = false; _workspaceMenuAnchor = null; _workspaceMenuTargets = Array.Empty<WorkspaceDocument[]>();
        _contextRemovalCandidates.Clear(); _workspaceDocuments.Clear(); _activeWorkspaceDocument = null; if (!exiting) RefreshWorkspaceTabs();
    }
}
