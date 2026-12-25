using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>统一资源树中的文档菜单与文件标签协作。</summary>
public partial class MainUI
{
    /// <summary>显示精确匹配目录或文档的菜单，不再套用通用的全部功能列表。</summary>
    private void ShowDocumentExplorerCommands(ExplorerEntry? target)
    {
        string resource = target?.ResourceId is { Length: > 0 } value ? value : "c:";
        var selected = new List<string>(); TreeItem? item = null;
        while ((item = _explorer.GetNextSelected(item)) != null)
            if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var entry) && entry.Page == "documents" && entry.Entry.ResourceId.StartsWith("d:")) selected.Add(entry.Entry.ResourceId[2..]);
        if (resource.StartsWith("d:") && !selected.Contains(resource[2..])) selected = new List<string> { resource[2..] };
        if (!resource.StartsWith("d:")) selected.Clear();
        string[] ids = selected.ToArray();
        var tabs = _workspaceDocuments.Where(t => t.Page == "documents" && ids.Contains(t.Resource.StartsWith("d:") ? t.Resource[2..] : t.Resource)).ToArray();
        _explorerMenu.Clear(); _explorerActions.Clear();
        foreach (var command in _documentsStudio.ContextCommands(resource, ids.Length, tabs.Length > 0, tabs.Any(WorkspaceDirty)))
        {
            if (command.Separator) _explorerMenu.AddSeparator();
            int index = _explorerActions.Count;
            _explorerActions.Add(() => RunDocumentExplorerAction(resource, ids, command.Id));
            _explorerMenu.AddItem(command.Text, index); _explorerMenu.SetItemDisabled(_explorerMenu.ItemCount - 1, !command.Enabled);
        }
        _explorerMenu.ResetSize(); _explorerMenu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }

    /// <summary>打开、保存、导出及关闭均以右键文件身份为准。</summary>
    private async void RunDocumentExplorerAction(string resource, string[] ids, int action)
    {
        try
        {
            if (!resource.StartsWith("d:"))
            {
                if (action == 7) { SelectDocumentContextItems(_documentsStudio.ContextDocumentIds(resource)); return; }
                if (action is 1 or 12) ShowPage("documents");
                _documentsStudio.RunDirectoryContext(resource, action); return;
            }
            if (action == 15) { CloseDocumentContextTabs(ids, () => { }); return; }
            if (action == 5)
            {
                var confirm = new ConfirmationDialog { ForceNative = true, Title = "删除文档", DialogText = $"确认删除选中的 {ids.Length} 篇文档？", OkButtonText = "删除", CancelButtonText = "取消" }; AddChild(confirm);
                confirm.Confirmed += () => { confirm.QueueFree(); CloseDocumentContextTabs(ids, () => _documentsStudio.DeleteContextDocuments(ids)); };
                confirm.Canceled += confirm.QueueFree; confirm.PopupCentered(); return;
            }
            if (action != 0 && ids.Length != 1) return;
            foreach (string id in ids)
            {
                RefreshExplorer(true);
                var entry = _explorerEntries.Values.FirstOrDefault(e => e.Page == "documents" && e.Entry.ResourceId == "d:" + id).Entry;
                if (entry == null) throw new InvalidOperationException("所选文档已不存在，请刷新列表。");
                await OpenWorkspaceResourceAsync("documents", entry);
                if (action != 0)
                {
                    entry.Prepare?.Invoke(); _documentsStudio.RunFileContext(action);
                }
            }
        }
        catch (Exception error) { Error(error); }
    }

    /// <summary>按当前分类同步统一树多选，不打开正文或切换工作区。</summary>
    private void SelectDocumentContextItems(string[] ids)
    {
        _explorerUpdating = true; _explorer.DeselectAll();
        // 分类选择只包含文档文件，排除分类节点本身。
        void Visit(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var entry) && entry.Page == "documents" && entry.Entry.ResourceId.StartsWith("d:") && ids.Contains(entry.Entry.ResourceId[2..]))
                { item.Select(0); for (var parent = item.GetParent(); parent != null; parent = parent.GetParent()) parent.Collapsed = false; }
                Visit(item.GetFirstChild());
            }
        }
        Visit(_explorer.GetRoot()); _explorerUpdating = false;
    }

    /// <summary>逐个关闭指定文档标签，任何保存确认取消都会停止后续删除或关闭。</summary>
    private void CloseDocumentContextTabs(string[] ids, Action finished)
    {
        var tab = _workspaceDocuments.FirstOrDefault(t => t.Page == "documents" && ids.Contains(t.Resource.StartsWith("d:") ? t.Resource[2..] : t.Resource));
        if (tab == null) { finished(); return; }
        CloseWorkspaceTab(tab, () => CloseDocumentContextTabs(ids, finished));
    }
}
