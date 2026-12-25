using System;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>共享资料库中按标签判断和放弃修改，保留其他标签的内容。</summary>
public partial class MainUI
{
    /// <summary>比较单个条目的保存点，避免一个条目修改使所有标签都显示未保存。</summary>
    private static bool WorkspaceDifferent(object? current, object? saved) => JsonSerializer.Serialize(current, LevelDocument.Options) != JsonSerializer.Serialize(saved, LevelDocument.Options);

    /// <summary>共享库的记录级未保存状态。</summary>
    private bool WorkspaceSharedDirty(WorkspaceDocument tab)
    {
        string id = tab.Resource;
        switch (tab.Page)
        {
            case "characters": case "background":
                var lore = tab.Page == "characters" ? _characterStudio.Session : _backgroundStudio.Session;
                if (lore.Document == null) return false;
                var savedLore = LoreDocument.Parse(lore.WorkspaceSavedJson, lore.Kind, true);
                return WorkspaceDifferent(lore.Document.Entries.FirstOrDefault(e => e.Id == id), savedLore.Entries.FirstOrDefault(e => e.Id == id)) || WorkspaceDifferent(lore.Document.Categories, savedLore.Categories);
            case "ui_design":
                var ui = _uiDesignStudio.Session; if (ui.Document == null) return false; var savedUi = UiDesignDocument.Parse(ui.WorkspaceSavedJson);
                return WorkspaceDifferent(ui.Document.Screens.FirstOrDefault(s => s.Id == id), savedUi.Screens.FirstOrDefault(s => s.Id == id)) || WorkspaceDifferent(ui.Document.Presets, savedUi.Presets) || _activeWorkspaceDocument == tab && _uiDesignStudio.Canvas.Interacting;
            case "timeline":
                var timeline = _timelineStudio.Session; if (timeline.Document == null) return false;
                var savedTimeline = TimelineDocument.Parse(timeline.WorkspaceSavedJson);
                return WorkspaceDifferent(timeline.Document.Entries.FirstOrDefault(e => e.Id == id), savedTimeline.Entries.FirstOrDefault(e => e.Id == id)) || timeline.Document.ZeroYear != savedTimeline.ZeroYear || timeline.Document.BasicStep != savedTimeline.BasicStep;
            default: return false;
        }
    }

    /// <summary>放弃当前标签，其他已打开条目的编辑仍保留在共享资料库中。</summary>
    private void DiscardWorkspaceDocument(WorkspaceDocument tab)
    {
        string id = tab.Resource; bool last = _workspaceDocuments.Count(t => t.Page == tab.Page) == 1;
        switch (tab.Page)
        {
            case "items": _itemStudio.DiscardWorkspace(); break;
            case "interactables": _interactableStudio.DiscardWorkspace(); break;
            case "resources": _resourceStudio.DiscardWorkspace(); break;
            case "characters": case "background":
                var page = tab.Page == "characters" ? _characterStudio : _backgroundStudio; var lore = page.Session;
                if (last) lore.Discard();
                else
                {
                    var saved = LoreDocument.Parse(lore.WorkspaceSavedJson, lore.Kind, true).Entries.FirstOrDefault(e => e.Id == id);
                    int index = lore.Document!.Entries.FindIndex(e => e.Id == id); if (index >= 0) lore.Document.Entries.RemoveAt(index);
                    if (saved != null) lore.Document.Entries.Insert(Math.Clamp(index, 0, lore.Document.Entries.Count), saved); lore.Commit();
                }
                page.Select(id); break;
            case "ui_design":
                var ui = _uiDesignStudio.Session; _uiDesignStudio.Canvas.Cancel();
                if (last) ui.Discard();
                else
                {
                    var saved = UiDesignDocument.Parse(ui.WorkspaceSavedJson).Screens.FirstOrDefault(s => s.Id == id);
                    int index = ui.Document!.Screens.FindIndex(s => s.Id == id); if (index >= 0) ui.Document.Screens.RemoveAt(index);
                    if (saved != null) ui.Document.Screens.Insert(Math.Clamp(index, 0, ui.Document.Screens.Count), saved); ui.Commit();
                }
                _uiDesignStudio.Refresh(); break;
            case "timeline":
                var timeline = _timelineStudio.Session;
                if (last) timeline.Discard();
                else
                {
                    var saved = TimelineDocument.Parse(timeline.WorkspaceSavedJson).Entries.FirstOrDefault(e => e.Id == id);
                    int index = timeline.Document!.Entries.FindIndex(e => e.Id == id); if (index >= 0) timeline.Document.Entries.RemoveAt(index);
                    if (saved != null) timeline.Document.Entries.Insert(Math.Clamp(index, 0, timeline.Document.Entries.Count), saved); timeline.Commit();
                }
                _timelineStudio.Canvas.RefreshVisuals(); break;
        }
    }
}

/// <summary>向工作区提供只读保存点，避免为标签状态反复读盘。</summary>
public sealed partial class LoreSession
{
    /// <summary>最近成功保存的完整资料。</summary>
    internal string WorkspaceSavedJson => _saved;
}

/// <summary>向工作区提供 UI 资料的保存点。</summary>
public sealed partial class UiDesignSession
{
    /// <summary>最近成功保存的全部界面与预设。</summary>
    internal string WorkspaceSavedJson => _saved;
}

/// <summary>向工作区提供时间线的保存点。</summary>
public sealed partial class TimelineSession
{
    /// <summary>最近成功保存的背景故事时间线。</summary>
    internal string WorkspaceSavedJson => _saved;
}
