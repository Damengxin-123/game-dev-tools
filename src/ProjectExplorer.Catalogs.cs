using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>将物品、词条与图标完整目录接入统一资源树。</summary>
public partial class ItemStudioPage
{
    /// <summary>隐藏原有分类和记录两栏，复用已有增删改操作。</summary>
    internal ExplorerSource Explorer()
    {
        _tree.GetParent<Control>().Hide();
        return new ExplorerSource { Read = ExplorerEntries };
    }

    /// <summary>物品配置仅展示物品集合和词条集合。</summary>
    private List<ExplorerEntry> ExplorerEntries() => InteractableOnly ? new() { CollectionEntries("interactables") } : new() { CollectionEntries("items"), CollectionEntries("affixes") };

    /// <summary>生成集合文件目录；图标目录由项目资源页承载。</summary>
    internal ExplorerEntry CollectionEntries(string kind, bool resourcePage = false)
    {
        var root = new ExplorerEntry { Key = kind, IsBranch = true, Title = kind == "assets" ? "图标" : KindTitle(kind) + "集合" };
        if (Store == null) return root;
        foreach (var collection in Store.CollectionsOf(kind).OrderBy(c => ItemStore.Text(c, "name")))
        {
            string id = ItemStore.Text(collection, "id");
            root.Children.Add(new ExplorerEntry { Key = kind + "/collection/" + id, ResourceId = resourcePage ? "icons:" + id : id,
                Title = ItemStore.Text(collection, "name"), Hint = $"{KindTitle(kind)}集合 · {Store.CollectionItems(id).Count()} 个成员", Open = _ => Guard(() => OpenCollection(id)) });
        }
        return root;
    }

}

/// <summary>项目资源分类与文件接入统一资源树。</summary>
public partial class ResourcePage
{
    /// <summary>隐藏分类栏，保留工作区缩略图与详情，树中同时显示资源文件。</summary>
    internal ExplorerSource Explorer()
    {
        var browser = _tree.GetParent().GetParent<Control>(); browser.Hide();
        return new ExplorerSource { SelectRoot = () => ExplorerSource.SelectRootItem(_tree), Read = () =>
        {
            var roots = ExplorerSource.ReadTree(_tree, isBranch: _ => true);
            // 逐层按分类标识补充文件，回收站保留恢复入口。
            void Fill(List<ExplorerEntry> entries)
            {
                foreach (var entry in entries.ToArray())
                {
                    Fill(entry.Children);
                    string category = entry.Key.Split('/').Last();
                    foreach (var file in Store?.Document.Entries.Where(e => category == "$trash" ? e.Deleted : !e.Deleted && e.Category == category) ?? Enumerable.Empty<ResourceEntry>())
                    {
                        string id = file.Id;
                        entry.Children.Add(new ExplorerEntry { Key = "file/" + id, ResourceId = id, Title = file.Name, Open = _ => Guard(() => { _filter = category; RefreshList(); Select(id); }) });
                    }
                }
            }
            Fill(roots);
            foreach (var file in Store?.Document.Entries.Where(e => !e.Deleted && e.Category == "") ?? Enumerable.Empty<ResourceEntry>())
            {
                string id = file.Id;
                roots.Add(new ExplorerEntry { Key = "file/" + id, ResourceId = id, Title = file.Name, Open = _ => Guard(() => { _filter = ""; RefreshList(); Select(id); }) });
            }
            roots.Add(IconEditor.CollectionEntries("assets", true));
            return roots;
        } };
    }
}

/// <summary>界面画布、控件层级与共享预设接入统一资源树。</summary>
public partial class UiDesignPage
{
    /// <summary>隐藏独立浏览栏并导出所有界面及其控件。</summary>
    internal ExplorerSource Explorer()
    {
        var browser = _tree.GetParent().GetParent<Control>(); browser.Hide();
        return new ExplorerSource { Read = ExplorerEntries, SelectMany = keys =>
        {
            var ids = keys.Where(k => k.StartsWith(Canvas.ScreenId + "/")).Select(k => k[(Canvas.ScreenId.Length + 1)..]).ToArray();
            Canvas.Select(ids);
        } };
    }

    /// <summary>按稳定标识显示全部界面层级，选中后复用同一画布。</summary>
    private List<ExplorerEntry> ExplorerEntries()
    {
        var result = new List<ExplorerEntry>();
        if (Session.Document is not { } doc) return result;
        foreach (var screen in doc.Screens)
        {
            var root = new ExplorerEntry { Key = screen.Id, DocumentId = screen.Id, ResourceId = "", Title = screen.Name, Open = _ => ExplorerSelect(screen.Id, "") }; result.Add(root);
            var nodes = screen.Nodes.ToDictionary(n => n.Id, n => new ExplorerEntry { Key = screen.Id + "/" + n.Id, ResourceId = n.Id, DocumentId = screen.Id, DocumentTitle = screen.Name, Title = n.Name, Open = _ => ExplorerSelect(screen.Id, n.Id) });
            foreach (var node in screen.Nodes) (nodes.GetValueOrDefault(node.ParentId) ?? root).Children.Add(nodes[node.Id]);
        }
        var presets = new ExplorerEntry { Key = "$presets", IsBranch = true, Title = "共享控件预设" }; result.Add(presets);
        for (int i = 0; i < _presets.ItemCount; i++)
        {
            string id = doc.Presets[i].Id;
            presets.Children.Add(new ExplorerEntry { Key = "$presets/" + id, ResourceId = id, Title = _presets.GetItemText(i), Open = activated => ContextPreset(id, () => { if (activated) InsertPreset(); }) });
        }
        return result;
    }

    /// <summary>提交正在编辑的属性，再选择目标画布或控件。</summary>
    private void ExplorerSelect(string screen, string node)
    {
        Try(() => { Flush(); bool changed = Canvas.ScreenId != screen; Canvas.ScreenId = screen; Canvas.Select(node.Length == 0 ? Array.Empty<string>() : new[] { node }); Refresh(); if (changed) Canvas.Fit(); });
    }
}
