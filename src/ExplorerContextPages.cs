using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>节点图按目录或文件提供管理命令。</summary>
public partial class DesignTreePage
{
    /// <summary>在指定分类新建节点图，并保留其他标签中的编辑草稿。</summary>
    private void NewGraphIn(string category) => AskName("新建节点图", "新节点图", name => OpenCreated(Library!.Create(category, name)));

    /// <summary>仅返回目标适用的文件与分类操作。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target)
    {
        string path = target.ResourceId.Length > 0 ? target.ResourceId : Library?.Root ?? "";
        var commands = new List<ExplorerContextCommand>();
        // 固定右键路径，原操作继续负责保存、锁与命名校验。
        void Act(int id) { _context = path; Try(() => BrowserAction(id)); }
        if (target.IsBranch)
        {
            commands.Add(new("新建节点图", () => NewGraphIn(path)));
            commands.Add(new("新建子分类", () => NewCategory(path)));
            commands.Add(new("导入旧树…", () => ImportLegacy(path)));
            if (Library != null && !DesignTreeLibrary.Same(path, Library.Root))
            {
                commands.Add(new("重命名分类", () => Act(2), Separator: true)); commands.Add(new("移动分类", () => Act(3)));
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) commands.Add(new("删除空分类", () => Act(5)));
            }
            commands.Add(new("刷新列表", () => RefreshBrowser(), Separator: true));
        }
        else
        {
            commands.Add(new("重命名" + Title, () => Act(2), ActivateEditor: true, Separator: true));
            commands.Add(new("移动到分类", () => Act(3), ActivateEditor: true));
            commands.Add(new("复制" + Title, () => Act(4), ActivateEditor: true));
            commands.Add(new("删除" + Title, () => Act(5), ActivateEditor: true, Separator: true, RemovesFile: true));
        }
        return commands;
    }
}

/// <summary>集合文件命令仅在资源树显示，工作区按钮只操作成员。</summary>
public partial class ItemStudioPage
{
    /// <summary>根据目标集合类型创建资源菜单。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target)
    {
        var commands = new List<ExplorerContextCommand>();
        if (target.Key == "$page")
        {
            if (InteractableOnly) { commands.Add(new("新建可交互单位集合", () => CollectionDialog(kind: "interactables"), ShowEditor: true)); return commands; }
            commands.Add(new("新建物品集合", () => CollectionDialog(), ShowEditor: true));
            commands.Add(new("新建词条集合", () => CollectionDialog(kind: "affixes"), ShowEditor: true));
            return commands;
        }
        string kind = target.Key.Split('/')[0], title = KindTitle(kind);
        if (target.IsBranch) commands.Add(new("新建" + title + "集合", () => CollectionDialog(kind: kind), ShowEditor: true));
        else
        {
            string id = target.ResourceId.StartsWith("icons:") ? target.ResourceId[6..] : target.ResourceId;
            commands.Add(new("重命名" + title + "集合", () => CollectionDialog(id), ActivateEditor: true));
            if (kind is not ("assets" or "interactables")) commands.Add(new("设置默认图标集合", () => CollectionDialog(id, settings: true), ActivateEditor: true));
            commands.Add(new("复制" + title + "集合", () => Guard(() => Try(() => OpenCollection(Store!.DuplicateCollection(id)))), ActivateEditor: true));
            commands.Add(new("删除" + title + "集合", () => DeleteCollectionDialog(id), ActivateEditor: true, Separator: true, RemovesFile: true));
        }
        return commands;
    }
}

/// <summary>人物和背景的目录操作不修改当前正文目标。</summary>
public partial class LorePage
{
    /// <summary>分别提供分类管理和条目管理。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target)
    {
        var commands = new List<ExplorerContextCommand>(); string id = target.ResourceId;
        if (target.IsBranch)
        {
            commands.Add(new(Kind == "characters" ? "新增人物" : "新增设定", () => { Select(id); CreateEntry(); }, ShowEditor: true));
            commands.Add(new("新建子分类", () => AskName("新建分类", "新分类", name => { string previous = _selected; CreateCategory(name, id); _selected = previous; Refresh(); })));
            if (Session.Document?.Categories.Any(c => c.Id == id) == true)
            {
                commands.Add(new("重命名分类", () => ContextCategoryAction(id, Rename), Separator: true));
                commands.Add(new("移动分类", () => ContextMoveCategory(id)));
                if (!Session.Document.Categories.Any(c => c.Parent == id) && !Session.Document.Entries.Any(e => e.Category == id)) commands.Add(new("删除空分类", () => ContextCategoryAction(id, Delete)));
            }
            commands.Add(new("刷新列表", RefreshTree, Separator: true));
        }
        else
        {
            commands.Add(new("重命名条目", Rename, ActivateEditor: true, Separator: true));
            commands.Add(new("移动到分类", Move, ActivateEditor: true));
            commands.Add(new("复制条目", Duplicate, ActivateEditor: true));
            commands.Add(new("删除条目", Delete, ActivateEditor: true, Separator: true, RemovesFile: true));
        }
        return commands;
    }

    /// <summary>仅在同步操作中借用分类选择，结束后恢复当前正文。</summary>
    private void ContextCategoryAction(string id, Action action)
    {
        Flush(); string previous = _selected; _selected = id;
        try { action(); } finally { _selected = previous; Refresh(); }
    }

    /// <summary>分类移动使用固定标识，避免弹窗确认时移动当前正文。</summary>
    private void ContextMoveCategory(string id)
    {
        var doc = Session.Document; var category = doc?.Categories.FirstOrDefault(c => c.Id == id); if (doc == null || category == null) return;
        var targets = new[] { "" }.Concat(doc.Categories.Where(c => doc.CanParent(id, c.Id)).Select(c => c.Id)).ToArray();
        var choice = new OptionButton { CustomMinimumSize = new Vector2(360, 32) }; foreach (string target in targets) choice.AddItem(doc.CategoryPath(target));
        var dialog = new ConfirmationDialog { Title = "移动分类", OkButtonText = "移动", CancelButtonText = "取消" }; AddChild(dialog); dialog.AddChild(choice);
        dialog.Confirmed += () => { Try(() => { string previous = _selected; _selected = id; try { MoveSelected(targets[choice.Selected]); } finally { _selected = previous; Refresh(); } }); dialog.QueueFree(); };
        dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }
}

/// <summary>项目资源将分类、普通文件和回收站内容分别提供操作。</summary>
public partial class ResourcePage
{
    /// <summary>判断菜单目标是否已进入回收站。</summary>
    internal bool ContextDeleted(string id) => Store?.Document.Entries.FirstOrDefault(e => e.Id == id)?.Deleted == true;

    /// <summary>返回与当前资源或分类匹配的菜单。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target)
    {
        if (target.Key == "assets" || target.Key.StartsWith("assets/")) return IconCommands(target);
        var commands = new List<ExplorerContextCommand>(); string id = target.ResourceId;
        if (target.Key == "$page") commands.Add(new("新建图标集合", NewIconCollection, ShowEditor: true));
        if (target.IsBranch)
        {
            if (id != "$trash")
            {
                commands.Add(new("导入资源", () => { _filter = id; BeginImport(); }));
                commands.Add(new(id.Length == 0 ? "新建分类" : "新建子分类", () => AskName("新建资源分类", "新分类", name => { Store!.SaveCategory("", name, id); RefreshTree(); })));
                if (id.Length > 0)
                {
                    commands.Add(new("重命名分类", () => { _filter = id; RenameCategory(); }, Separator: true));
                    commands.Add(new("移动分类", () => { _filter = id; MoveCategory(); }));
                    if (Store != null && !Store.Document.Categories.Any(c => c.Parent == id) && !Store.Document.Entries.Any(e => e.Category == id))
                        commands.Add(new("删除空分类", () => Guard(() => { Store.DeleteCategory(id); _filter = ""; RefreshTree(); })));
                }
            }
            commands.Add(new("刷新资源库", () => Guard(() => { Store?.Reload(); ClearTextures(); Refresh(); }), Separator: true));
            if (target.Key == "$page") commands.Add(new("打开资源目录", () => { if (Store != null) OS.ShellOpen(Store.Root); }));
        }
        else
        {
            var entry = Store?.Document.Entries.FirstOrDefault(e => e.Id == id);
            commands.Add(new("打开原文件", OpenFile, ActivateEditor: true, Separator: true));
            commands.Add(new("导出原文件", () => { if (Entry() is { } e) { _export.CurrentFile = e.OriginalName; _export.PopupCenteredRatio(.72f); } }, ActivateEditor: true));
            commands.Add(new("复制文件路径", () => { if (Entry() is { } e) DisplayServer.ClipboardSet(Store!.Resolve(e.File)); }, ActivateEditor: true));
            if (entry?.Deleted == true) commands.Add(new("恢复资源", () => SetDeleted(false), ActivateEditor: true, Separator: true));
            else
            {
                if (entry?.Width > 0 && UseAsItemIcon != null) commands.Add(new("添加到图标集合", () => { if (Entry() is { } e) UseAsItemIcon?.Invoke(Store!.Resolve(e.File), e.Name); }, ActivateEditor: true));
                commands.Add(new("移入回收站", () => Guard(() => SetDeleted(true)), ActivateEditor: true, Separator: true));
            }
        }
        return commands;
    }
}

/// <summary>时间线分组只提供对应类型的新建操作，记录只提供编辑操作。</summary>
public partial class TimelinePage
{
    /// <summary>为时间线根节点、类型分组和具体条目生成菜单。</summary>
    internal List<ExplorerContextCommand> ContextCommands(ExplorerEntry target)
    {
        var commands = new List<ExplorerContextCommand>();
        if (target.IsBranch)
        {
            foreach (var (kind, title) in new[] { ("point", "时间点"), ("period", "时间段"), ("era", "时代轴") })
                if (target.Key == "$page" || target.ResourceId == "$kind:" + kind) commands.Add(new("新增" + title, () => CreateAtView(kind), ShowEditor: true));
            commands.Add(new("刷新列表", RefreshTree, Separator: true));
        }
        else
        {
            commands.Add(new("复制条目", Duplicate, ActivateEditor: true, Separator: true));
            commands.Add(new("删除条目", Delete, ActivateEditor: true, Separator: true, RemovesFile: true));
        }
        return commands;
    }
}
