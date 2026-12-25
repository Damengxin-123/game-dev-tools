using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时项目中检查文档菜单分组与实际操作对象。</summary>
public partial class MainUI
{
    /// <summary>验证目录和文件菜单分离、分类全选范围及关闭指定标签。</summary>
    private async Task CheckDocumentContextMenus(string firstId)
    {
        // 菜单断言失败时给出具体目标类型。
        void Require(bool valid, string message) { if (!valid) throw new InvalidOperationException("文档菜单验证失败：" + message); }
        // 等待原生菜单回调、文档操作与标签切换完成。
        async Task Settle() { for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await _documentsStudio.WaitForExplorerEditor(); }
        var (categoryId, secondId, categoryFile) = await _documentsStudio.CreateContextFixture();
        // 查找真实资源树项并模拟右键目标，不触发双击打开。
        TreeItem Find(TreeItem? item, string resource)
        {
            for (; item != null; item = item.GetNext())
            {
                if (_explorerEntries.TryGetValue(item.GetMetadata(0).AsString(), out var entry) && entry.Page == "documents" && (entry.Entry.ResourceId == resource || resource == "$page" && entry.Entry.Key == "$page")) return item;
                if (item.GetFirstChild() is { } child) { var found = Find(child, resource); if (found != null) return found; }
            }
            return null!;
        }
        // 展示原生菜单并返回可见命令名称，分隔线不计入。
        string[] Menu(string resource)
        {
            RefreshExplorer(true); var item = Find(_explorer.GetRoot(), resource); Require(item != null, "资源目录存在：" + resource);
            _explorer.SetBlockSignals(true); _explorer.DeselectAll(); item!.Select(0); _explorer.SetBlockSignals(false); ShowExplorerCommands();
            return Enumerable.Range(0, _explorerMenu.ItemCount).Where(i => !_explorerMenu.IsItemSeparator(i)).Select(_explorerMenu.GetItemText).ToArray();
        }
        // 用实际菜单命令标识执行，覆盖分隔线插入后的索引映射。
        void Run(string title)
        {
            int index = Enumerable.Range(0, _explorerMenu.ItemCount).Single(i => _explorerMenu.GetItemText(i) == title);
            long command = _explorerMenu.GetItemId(index); _explorerMenu.Hide(); _explorerMenu.EmitSignal(PopupMenu.SignalName.IdPressed, command);
        }
        var root = Menu("$page"); Require(root.Contains("新建分类") && root.Contains("打开文档库目录") && !root.Contains("打开文档") && !root.Contains("导出文档"), "根菜单仅提供库和目录操作"); _explorerMenu.Hide();
        var defaults = Menu("c:default"); Require(defaults.Contains("新建文档") && defaults.Contains("导入文档") && !defaults.Contains("重命名分类") && !defaults.Contains("删除分类") && !defaults.Contains("保存文档"), "默认分类不含文件或受保护分类操作"); _explorerMenu.Hide();
        var category = Menu("c:" + categoryId); Require(category.Contains("重命名分类") && category.Contains("删除分类") && !category.Contains("重命名文档") && !category.Any(s => s.StartsWith("更多操作")), "自建分类专属菜单且无重复入口");
        Run("全选此分类文档");
        var selected = ExplorerSelectedKeys("documents"); Require(selected.Count == 1 && selected[0].EndsWith("/d:" + categoryFile), "分类全选只选该目录文件");
        Menu("c:" + categoryId); Run("重命名分类"); await Settle();
        var rename = _documentsStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "重命名分类");
        rename.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "分类改名验证"; rename.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(_documentsStudio.ContextCategoryName(categoryId) == "分类改名验证", "分类操作指向右键分类");

        var file = Menu("d:" + firstId); Require(file.Contains("打开文档") && file.Contains("导出文档") && file.Contains("移动 / 排序") && !file.Contains("新建分类") && !file.Contains("删除分类") && !file.Contains("打开文档库目录"), "文件菜单不混入目录操作");
        Run("打开文档"); await Settle();
        Menu("d:" + firstId); Run("重命名文档"); await Settle();
        rename = _documentsStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "重命名文档");
        rename.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "右键文件目标"; rename.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(await _documentsStudio.ContextDocumentTitle(firstId) == "右键文件目标" && await _documentsStudio.ContextDocumentTitle(secondId) == "菜单文件乙", "文件改名不作用于其他文档");
        Menu("d:" + secondId); Run("打开文档"); await Settle();
        Menu("d:" + firstId); Run("关闭文档标签"); await Settle();
        Require(!_workspaceDocuments.Any(t => t.Resource == "d:" + firstId) && _workspaceDocuments.Any(t => t.Resource == "d:" + secondId) && _documentsStudio.WorkspaceId == secondId, "关闭右键文件而非当前文档");
        Menu("d:" + categoryFile); Run("删除文档"); await Settle();
        var delete = GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "删除文档");
        delete.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(!_documentsStudio.ContextDocumentExists(categoryFile) && _documentsStudio.ContextDocumentExists(secondId) && _workspaceDocuments.Any(t => t.Resource == "d:" + secondId), "文件删除仅作用于右键目标，保留当前文档标签");
        var multiple = _documentsStudio.ContextCommands("d:" + secondId, 2, true, false).Select(c => c.Text).ToArray();
        Require(multiple.Contains("打开选中文档") && multiple.Contains("删除选中文档") && !multiple.Contains("重命名文档") && !multiple.Contains("移动 / 排序"), "多选仅提供可批量执行的命令");
        ClearWorkspaceTabs();
        GD.Print("PASS 文档菜单：根 / 默认分类 / 自建分类 / 单文件 / 多文件分组 / 目录全选范围 / 分类改名目标 / 文件改名目标 / 指定标签关闭");
    }
}

/// <summary>文档菜单验证所需的项目内素材。</summary>
public partial class DocumentsPage
{
    /// <summary>创建一个分类和两篇文档，仅供临时项目验证。</summary>
    internal async Task<(string Category, string Second, string Child)> CreateContextFixture()
    {
        await _backend!.Request("saveNoteCategory", "", "菜单分类"); await RefreshCatalog();
        string category = _catalog.GetProperty("categories").EnumerateArray().Single(c => McpText(c, "name") == "菜单分类").GetProperty("id").GetString()!;
        var second = await _backend.Request("saveNote", new { title = "菜单文件乙", html = "<p>乙</p>", categoryId = "default" });
        var child = await _backend.Request("saveNote", new { title = "分类中的文档", html = "<p>分类正文</p>", categoryId = category });
        await RefreshCatalog(); return (category, McpText(second, "id"), McpText(child, "id"));
    }
    /// <summary>读取保存后的分类名称。</summary>
    internal string ContextCategoryName(string id) => McpText(_catalog.GetProperty("categories").EnumerateArray().Single(c => McpText(c, "id") == id), "name");
    /// <summary>检查删除后的目录内容。</summary>
    internal bool ContextDocumentExists(string id) => _catalog.GetProperty("items").EnumerateArray().Any(item => McpText(item, "id") == id);
    /// <summary>读取保存后的文档标题。</summary>
    internal async Task<string> ContextDocumentTitle(string id) => McpText(await _backend!.Request("getNote", id), "title");
}
