using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>全部功能统一按分类、文件和多选生成菜单，业务命令由所属页面提供。</summary>
public partial class MainUI
{
    /// <summary>等待删除确认完成后清理的文件标签。</summary>
    private readonly Dictionary<string, (string Page, ExplorerEntry Entry)> _contextRemovalCandidates = new();

    /// <summary>收集同一功能内实际选中的条目，保持右键目标为唯一确定的主目标。</summary>
    private List<ExplorerEntry> ContextSelection(string page, ExplorerEntry target)
    {
        var selected = new List<ExplorerEntry>(); TreeItem? item = null;
        while ((item = _explorer.GetNextSelected(item)) != null)
            if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var entry) && entry.Page == page) selected.Add(entry.Entry);
        return selected.Any(e => e.Key == target.Key) ? selected : new() { target };
    }

    /// <summary>显示目标适用的操作；没有实现的批量操作不出现在菜单中。</summary>
    private void ShowResourceContext(string page, ExplorerEntry? selectedTarget)
    {
        if (!_explorerSources.ContainsKey(page)) return;
        var target = selectedTarget ?? new ExplorerEntry { Key = "$page", IsBranch = true, Title = PageTitle(page) };
        var selection = ContextSelection(page, target);
        var files = selection.Where(e => !e.IsBranch).ToArray();
        bool uiNodes = page == "ui_design" && !target.IsBranch && target.DocumentId.Length > 0 && target.ResourceId.Length > 0;
        bool preset = page == "ui_design" && target.Key.StartsWith("$presets/");
        bool multiple = files.Length > 1 && !target.IsBranch;
        bool sameUi = uiNodes && files.All(e => e.DocumentId == target.DocumentId && e.ResourceId.Length > 0);
        _explorerMenu.Clear(); _explorerActions.Clear();
        // 统一去重及分隔线处理，索引始终映射到本次捕获的操作。
        void Add(string text, Action run, bool enabled = true, bool separator = false)
        {
            if (Enumerable.Range(0, _explorerMenu.ItemCount).Any(i => _explorerMenu.GetItemText(i) == text)) return;
            if (separator && _explorerMenu.ItemCount > 0) _explorerMenu.AddSeparator();
            int id = _explorerActions.Count; _explorerActions.Add(run); _explorerMenu.AddItem(text, id);
            _explorerMenu.SetItemDisabled(_explorerMenu.ItemCount - 1, _game == null || !enabled);
        }
        if (!target.IsBranch && !preset)
            Add(multiple ? (uiNodes ? "定位选中控件" : "打开选中文件") : uiNodes ? "定位控件" : "打开文件", () => OpenContextFiles(page, multiple ? files : [target]));
        if (!multiple || sameUi)
        {
            var commands = page switch
            {
                "layout" => LevelContextCommands(target),
                "graph" => _graphStudio.ContextCommands(target),
                "items" => _itemStudio.ContextCommands(target),
                "interactables" => _interactableStudio.ContextCommands(target),
                "resources" => _resourceStudio.ContextCommands(target),
                "characters" or "background" => (page == "characters" ? _characterStudio : _backgroundStudio).ContextCommands(target),
                "timeline" => _timelineStudio.ContextCommands(target),
                "ui_design" => _uiDesignStudio.ContextCommands(target, sameUi ? files : [target]),
                _ => new List<ExplorerContextCommand>()
            };
            foreach (var command in commands) Add(command.Text, () => RunResourceContext(page, target, sameUi ? files : [target], command), command.Enabled, command.Separator);
        }
        if (!target.IsBranch && !uiNodes && !preset)
        {
            var targets = multiple ? files : [target];
            var keys = targets.Select(e => WorkspaceIdentity(page, e)).Distinct().ToHashSet();
            var tabs = _workspaceDocuments.Where(t => keys.Contains(t.Key)).ToArray();
            if (!multiple && !(page == "resources" && _resourceStudio.ContextDeleted(target.ResourceId)))
                Add("保存文件", () => SaveContextFile(page, target), tabs.Any(WorkspaceDirty), true);
            if (tabs.Length > 0) Add(multiple ? "关闭选中标签" : "关闭文件标签", () => CloseResourceContextTabs(keys, () => { }), true, true);
        }
        if (_explorerMenu.ItemCount == 0) Add("刷新列表", () => RefreshExplorer(true));
        _explorerMenu.ResetSize(); _explorerMenu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }

    /// <summary>批量打开只包含明确的文件条目，UI 控件仍归属于同一界面标签。</summary>
    private async void OpenContextFiles(string page, ExplorerEntry[] entries)
    {
        try { foreach (var entry in entries) await OpenWorkspaceResourceAsync(page, entry); if (page == "ui_design" && entries.Length > 1 && entries.All(e => e.DocumentId == entries[0].DocumentId && e.ResourceId.Length > 0)) _explorerSources[page].SelectMany?.Invoke(entries.Select(e => e.Key).ToArray()); }
        catch (Exception error) { Error(error); }
    }

    /// <summary>保存右键指定的文件，不依据碰巧激活的编辑器。</summary>
    private async void SaveContextFile(string page, ExplorerEntry entry)
    {
        try { await OpenWorkspaceResourceAsync(page, entry); if (_activeWorkspaceDocument != null) await SaveWorkspaceDocument(_activeWorkspaceDocument); RefreshWorkspaceTabs(); }
        catch (Exception error) { Error(error); }
    }

    /// <summary>按命令要求准备目标编辑器，目录命令不切换到无关文件。</summary>
    private async void RunResourceContext(string page, ExplorerEntry target, ExplorerEntry[] selected, ExplorerContextCommand command)
    {
        try
        {
            if (command.ActivateEditor)
            {
                if (page == "ui_design" && target.Key.StartsWith("$presets/"))
                {
                    var owner = _uiDesignStudio.ContextScreen(); if (owner == null) return;
                    await OpenWorkspaceResourceAsync(page, owner);
                }
                else await OpenWorkspaceResourceAsync(page, target);
                if (page == "ui_design" && selected.Length > 1) _explorerSources[page].SelectMany?.Invoke(selected.Select(e => e.Key).ToArray());
            }
            else if (command.ShowEditor) { await AdoptCurrentWorkspaceAsync(); ShowPage(page); }
            if (command.RemovesFile) _contextRemovalCandidates[WorkspaceIdentity(page, target)] = (page, target);
            command.Run(); RefreshExplorer(true);
        }
        catch (Exception error) { Error(error); }
    }

    /// <summary>按标签顺序关闭指定文件，保存确认取消时停止后续操作。</summary>
    private void CloseResourceContextTabs(HashSet<string> keys, Action completed)
    {
        var tab = _workspaceDocuments.FirstOrDefault(t => keys.Contains(t.Key));
        if (tab == null) { completed(); return; }
        CloseWorkspaceTab(tab, () => CloseResourceContextTabs(keys, completed));
    }

    /// <summary>删除确认结束后移除失效标签；取消删除不会保留待删除状态。</summary>
    private async void RefreshContextRemovals()
    {
        if (_contextRemovalCandidates.Count == 0 || _workspaceTabSwitching || _workspaceTabQueue.CurrentCount == 0) return;
        // 保存和删除确认尚未结束时，不能提前释放编辑会话。
        bool HasDialog(Node node) => node.GetChildren().Any(child => child is AcceptDialog dialog && dialog.Visible || HasDialog(child));
        if (HasDialog(this)) return;
        foreach (var (key, value) in _contextRemovalCandidates.ToArray())
        {
            _contextRemovalCandidates.Remove(key);
            bool exists = value.Page switch
            {
                "layout" or "graph" => File.Exists(value.Entry.ResourceId),
                "items" => _itemStudio.WorkspaceExists(value.Entry.Key.Split('/')[0], value.Entry.ResourceId),
                "interactables" => _interactableStudio.WorkspaceExists("interactables", value.Entry.ResourceId),
                "resources" when value.Entry.ResourceId.StartsWith("icons:") => _resourceStudio.IconEditor.WorkspaceExists("assets", value.Entry.ResourceId[6..]),
                "characters" or "background" => (value.Page == "characters" ? _characterStudio : _backgroundStudio).Session.Document?.Entries.Any(e => e.Id == value.Entry.ResourceId) == true,
                "timeline" => _timelineStudio.Session.Document?.Entries.Any(e => e.Id == value.Entry.ResourceId) == true,
                "ui_design" => _uiDesignStudio.Session.Document?.Screens.Any(e => e.Id == value.Entry.DocumentId) == true,
                _ => true
            };
            if (!exists && _workspaceDocuments.FirstOrDefault(t => t.Key == key) is { } tab)
            { try { await RemoveWorkspaceTab(tab); } catch (Exception error) { Error(error); } }
        }
    }

    /// <summary>关卡分类只提供创建和目录管理；关卡文件只提供文件操作。</summary>
    private List<ExplorerContextCommand> LevelContextCommands(ExplorerEntry target)
    {
        var commands = new List<ExplorerContextCommand>();
        string path = target.ResourceId.Length > 0 ? target.ResourceId : _game?.LevelsPath ?? "";
        if (target.IsBranch)
        {
            commands.Add(new("新建关卡", () => AskName("新增关卡布局", "新关卡", title => { string file = _game!.NewLevelPath(path, title); LevelDocument.AtomicWrite(file, new LevelDocument { Title = title }.Json()); OpenProject(file); })));
            commands.Add(new("新建子分类", () => AddLevelCategory(path)));
            commands.Add(new("导入关卡", () => { _levelImportCategory = path; _openDialog.PopupCenteredRatio(.72f); }));
            if (_game != null && !SamePath(path, _game.LevelsPath) && Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) commands.Add(new("删除空分类", () => DeleteLevelEntry(path), Separator: true));
            commands.Add(new("刷新列表", () => RefreshLevelTree(), Separator: true));
        }
        else
        {
            commands.Add(new("重命名关卡", RenameProject, ActivateEditor: true, Separator: true));
            commands.Add(new("移动到分类", () => MoveLevel(path), ActivateEditor: true));
            commands.Add(new("导出 PNG", () => BeginExport(false), ActivateEditor: true, Separator: true));
            commands.Add(new("导出 SVG", () => BeginExport(true), ActivateEditor: true));
            commands.Add(new("让 AI 读取", () => EnableAiLevelRead(), ActivateEditor: true));
            commands.Add(new("删除关卡", () => DeleteLevelEntry(path), ActivateEditor: true, Separator: true, RemovesFile: true));
        }
        return commands;
    }
    /// <summary>从分类菜单导入旧关卡时固定目标目录，避免使用先前选择。</summary>
    private string _levelImportCategory = "";
}
