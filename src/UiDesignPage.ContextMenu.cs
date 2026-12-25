using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>UI 界面、控件和共享预设使用互不混淆的菜单。</summary>
public partial class UiDesignPage
{
    /// <summary>获取预设插入操作的界面目标。</summary>
    internal ExplorerEntry? ContextScreen() => Canvas.Screen is { } screen ? new ExplorerEntry { Key = screen.Id, DocumentId = screen.Id, Title = screen.Name } : null;

    /// <summary>按条目类型和控件选择范围生成 UI 命令。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target, ExplorerEntry[] selected)
    {
        var commands = new List<ExplorerContextCommand>();
        if (target.IsBranch)
        {
            if (target.Key == "$page") commands.Add(new("新建界面", () => Try(NewScreen), ShowEditor: true));
            commands.Add(new("刷新列表", Refresh)); return commands;
        }
        if (target.Key.StartsWith("$presets/"))
        {
            commands.Add(new("插入预设到当前界面", () => ContextPreset(target.ResourceId, InsertPreset), ActivateEditor: true, Enabled: Canvas.Screen != null));
            commands.Add(new("重命名预设", () => ContextPreset(target.ResourceId, RenamePreset), Separator: true));
            commands.Add(new("删除预设", () => ContextPreset(target.ResourceId, DeletePreset))); return commands;
        }
        if (target.ResourceId.Length == 0)
        {
            commands.Add(new("复制界面", () => Try(DuplicateScreen), ActivateEditor: true, Separator: true));
            commands.Add(new("导出 PNG", () => Try(() => { Flush(); if (Canvas.Screen != null) { _exportDialog.CurrentFile = GameProject.ValidName(Canvas.Screen.Name) + ".png"; _exportDialog.PopupCenteredRatio(.7f); } }), ActivateEditor: true));
            commands.Add(new("删除界面", () => Try(DeleteScreen), ActivateEditor: true, Separator: true, RemovesFile: true)); return commands;
        }
        var screen = Session.Document?.Screens.FirstOrDefault(s => s.Id == target.DocumentId);
        var node = screen?.Nodes.FirstOrDefault(n => n.Id == target.ResourceId); if (screen == null || node == null) return commands;
        commands.Add(new("复制控件", () => Try(DuplicateSelection), ActivateEditor: true, Separator: true));
        commands.Add(new("删除控件", () => Try(DeleteSelection), ActivateEditor: true));
        if (selected.Length > 1) commands.Add(new("组合控件", () => Try(GroupSelection), ActivateEditor: true, Separator: true));
        else
        {
            if (node.Kind == "group") commands.Add(new("解除组合", () => Try(Ungroup), ActivateEditor: true, Separator: true));
            if (node.ParentId.Length == 0) commands.Add(new("保存为共享预设", () => Try(SavePreset), ActivateEditor: true, Separator: true));
            var siblings = screen.Nodes.Where(n => n.ParentId == node.ParentId).ToList(); int index = siblings.IndexOf(node);
            if (index + 1 < siblings.Count) commands.Add(new("控件上移", () => Try(() => Reorder(1)), ActivateEditor: true));
            if (index > 0) commands.Add(new("控件下移", () => Try(() => Reorder(-1)), ActivateEditor: true));
        }
        if (selected.Any(e => screen.Nodes.Any(n => n.Id == e.ResourceId && n.ParentId.Length > 0))) commands.Add(new("移出父级", () => Try(Detach), ActivateEditor: true));
        return commands;
    }

    /// <summary>通过稳定标识选中预设，避免排序变化后操作到相邻预设。</summary>
    private void ContextPreset(string id, Action action)
    {
        Try(() =>
        {
            int index = Session.Document?.Presets.FindIndex(p => p.Id == id) ?? -1;
            if (index < 0) throw new InvalidOperationException("预设已不存在，请刷新列表。");
            _presets.Select(index); action();
        });
    }
}
