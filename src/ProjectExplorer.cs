using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>资源树展示项；业务操作仍由原功能页执行。</summary>
internal sealed class ExplorerEntry
{
    /// <summary>功能内稳定标识，用于保留选择与折叠状态。</summary>
    public string Key { get; init; } = "";
    /// <summary>文件路径或库内稳定标识，不包含分类路径。</summary>
    public string ResourceId { get; init; } = "";
    /// <summary>控件等子资源归属的文件身份。</summary>
    public string DocumentId { get; init; } = "";
    /// <summary>子资源归属文件的显示名称。</summary>
    public string DocumentTitle { get; init; } = "";
    /// <summary>显示名称。</summary>
    public string Title { get; init; } = "";
    /// <summary>可搜索的补充说明。</summary>
    public string Hint { get; init; } = "";
    /// <summary>分组说明节点保持原页面的不可选状态。</summary>
    public bool Selectable { get; init; } = true;
    /// <summary>分类或功能分组，即使暂时没有子项也不通过单击打开编辑器。</summary>
    public bool IsBranch { get; init; }
    /// <summary>子分类及资源。</summary>
    public List<ExplorerEntry> Children { get; init; } = new();
    /// <summary>选择或双击时调用，参数表示双击。</summary>
    public Action<bool>? Open { get; init; }
    /// <summary>管理操作前仅同步原树选择，不自动打开其他文档。</summary>
    public Action? Prepare { get; init; }
    /// <summary>可拖动记录的稳定标识。</summary>
    public string DragKey { get; init; } = "";
    /// <summary>判断是否能接收指定记录。</summary>
    public Func<string, bool>? CanDrop { get; init; }
    /// <summary>通过原业务会话移动拖入的记录。</summary>
    public Action<string>? Drop { get; init; }
}

/// <summary>各独立页面向统一资源树提供的只读目录适配器。</summary>
internal sealed class ExplorerSource
{
    /// <summary>读取当前内存目录，不在刷新时扫描磁盘。</summary>
    public Func<List<ExplorerEntry>> Read { get; init; } = () => new();
    /// <summary>复用支持多选的目录，其他页面仍然单选编辑。</summary>
    public Action<IReadOnlyList<string>>? SelectMany { get; init; }
    /// <summary>选中功能根节点时同步默认分类。</summary>
    public Action? SelectRoot { get; init; }

    /// <summary>隐藏旧浏览栏，复用目录结构与选择回调。</summary>
    public static ExplorerSource FromTree(Tree tree, Control browser, Func<string, bool>? isBranch = null)
    {
        browser.Hide();
        return new ExplorerSource { Read = () => ReadTree(tree, isBranch: isBranch), SelectRoot = () => SelectRootItem(tree) };
    }

    /// <summary>复制目录结构，以稳定路径查找最新树项，避免持有刷新后失效的节点。</summary>
    public static List<ExplorerEntry> ReadTree(Tree tree, Func<string, bool>? isBranch = null)
    {
        // 递归生成键，兼容时间线无元数据的分组节点。
        List<ExplorerEntry> Read(TreeItem? item, string parent)
        {
            var result = new List<ExplorerEntry>();
            for (; item != null; item = item.GetNext())
            {
                string value = item.GetMetadata(0).AsString();
                string key = parent + "/" + (value.Length > 0 ? value : item.GetText(0));
                result.Add(new ExplorerEntry { Key = key, ResourceId = value, IsBranch = isBranch?.Invoke(value) == true, Title = item.GetText(0), Hint = item.GetTooltipText(0), Selectable = item.IsSelectable(0), Children = Read(item.GetFirstChild(), key),
                    Open = activated => Select(tree, key, activated), Prepare = () => Select(tree, key, false) });
            }
            return result;
        }
        return Read(tree.GetRoot()?.GetFirstChild(), "");
    }

    /// <summary>在当前树中解析稳定键，不依赖旧 TreeItem 实例。</summary>
    private static TreeItem? Find(TreeItem? item, string parent, string key)
    {
        for (; item != null; item = item.GetNext())
        {
            string value = item.GetMetadata(0).AsString();
            string path = parent + "/" + (value.Length > 0 ? value : item.GetText(0));
            if (path == key) return item;
            if (Find(item.GetFirstChild(), path, key) is { } nested) return nested;
        }
        return null;
    }

    /// <summary>在原树中选择目标；右键只更新目标，不触发文档切换。</summary>
    private static TreeItem? Select(Tree tree, string key, bool activated, bool notify = true)
    {
        var item = Find(tree.GetRoot()?.GetFirstChild(), "", key); if (item == null) return null;
        tree.SetBlockSignals(true); tree.DeselectAll(); item.Select(0); tree.SetBlockSignals(false);
        if (notify)
        {
            if (tree.SelectMode == Tree.SelectModeEnum.Multi) tree.EmitSignal(Tree.SignalName.MultiSelected, item, 0, true);
            else tree.EmitSignal(Tree.SignalName.ItemSelected);
            if (activated) tree.EmitSignal(Tree.SignalName.ItemActivated);
        }
        return item;
    }

    /// <summary>将当前功能的分类恢复到根目录。</summary>
    public static void SelectRootItem(Tree tree)
    {
        if (tree.GetRoot() is not { } root) return;
        tree.SetBlockSignals(true); tree.DeselectAll(); root.Select(0); tree.SetBlockSignals(false);
        if (tree.SelectMode == Tree.SelectModeEnum.Multi) tree.EmitSignal(Tree.SignalName.MultiSelected, root, 0, true);
        else tree.EmitSignal(Tree.SignalName.ItemSelected);
    }

    /// <summary>一次同步多个文档，保留批量移动和删除功能。</summary>
    public static void SelectManyItems(Tree tree, IReadOnlyList<string> keys)
    {
        tree.SetBlockSignals(true); tree.DeselectAll(); TreeItem? last = null;
        foreach (string key in keys) if (Find(tree.GetRoot()?.GetFirstChild(), "", key) is { } item) { item.Select(0); last = item; }
        tree.SetBlockSignals(false);
        if (last != null) tree.EmitSignal(Tree.SignalName.MultiSelected, last, 0, true);
    }
}

/// <summary>人物与背景目录接入统一资源管理器。</summary>
public partial class LorePage
{
    /// <summary>导出目录及管理命令，隐藏独立浏览栏。</summary>
    internal ExplorerSource Explorer() => ExplorerSource.FromTree(_tree, _tree.GetParent().GetParent<Control>(), isBranch: id => Session.Document?.Categories.Any(c => c.Id == id) == true);
}

/// <summary>节点图文件目录接入统一资源管理器。</summary>
public partial class DesignTreePage
{
    /// <summary>工作台负责切换节点图标签并保留原会话。</summary>
    internal Action<ExplorerEntry>? OpenGraphTab { get; set; }

    /// <summary>新建或导入后打开新文件，独立运行页面时先保护当前草稿。</summary>
    private void OpenCreated(string path)
    {
        if (OpenGraphTab == null) { Guard(() => Open(path)); return; }
        string title = System.IO.Path.GetFileName(path)[..^Library!.Extension.Length];
        OpenGraphTab(new ExplorerEntry { Key = path, ResourceId = path, Title = title });
    }

    /// <summary>导出文件目录及原有右键操作。</summary>
    internal ExplorerSource Explorer() => ExplorerSource.FromTree(_browser, _browserContent.GetParent<Control>(), isBranch: path => !path.EndsWith(Library?.Extension ?? ".json", StringComparison.OrdinalIgnoreCase));
}

/// <summary>时间线目录接入统一资源管理器。</summary>
public partial class TimelinePage
{
    /// <summary>导出时代、时间点、时间段及管理命令。</summary>
    internal ExplorerSource Explorer()
    {
        var source = ExplorerSource.FromTree(_tree, _tree.GetParent<Control>(), isBranch: id => id.StartsWith("$kind:"));
        return new ExplorerSource { Read = source.Read, SelectRoot = () => { Canvas.Flush(); Canvas.Select(""); } };
    }
}

/// <summary>项目文档库接入统一资源管理器。</summary>
public partial class DocumentsPage
{
    /// <summary>公开当前项目文档的保存操作。</summary>
    internal void ExplorerSave() { if (_document != null) Run(SaveDocument); }

    /// <summary>已有文档库连接时不重复刷新，避免切换条目打断选择。</summary>
    internal void EnsureExplorerLibrary() { if (HasProject && _backend?.Online != true) Activate(); }

    /// <summary>导出文档目录和管理命令。</summary>
    internal ExplorerSource Explorer()
    {
        _rail.Hide(); _browser.Hide();
        return new ExplorerSource { Read = () => ExplorerSource.ReadTree(_tree, key => key.StartsWith("c:")), SelectRoot = () => ExplorerSource.SelectRootItem(_tree), SelectMany = keys => ExplorerSource.SelectManyItems(_tree, keys) };
    }
}
