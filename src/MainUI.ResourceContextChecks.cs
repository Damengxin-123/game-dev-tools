using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时项目中验证各功能菜单范围及实际执行目标。</summary>
public partial class MainUI
{
    /// <summary>复用资源树验证素材，检查分类、文件、控件、预设及回收站。</summary>
    private async Task CheckResourceContextMenus(string directory)
    {
        // 失败时明确指出不适用的命令或错误的目标。
        void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("资源菜单验证失败：" + message); }
        // 等待菜单回调和标签装载完成。
        async Task Settle() { for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var previous = _activeWorkspaceDocument;
        // 从完整内存目录取得真实条目。
        ExplorerEntry Entry(string page, Func<ExplorerEntry, bool> match) { RefreshExplorer(true); return _explorerEntries.Values.First(e => e.Page == page && match(e.Entry)).Entry; }
        // 通过统一资源树打开真实上下文菜单。
        string[] Menu(string page, ExplorerEntry entry)
        {
            _explorer.SetBlockSignals(true); _explorer.DeselectAll(); _explorer.SetBlockSignals(false); ShowResourceContext(page, entry);
            var titles = Enumerable.Range(0, _explorerMenu.ItemCount).Where(i => !_explorerMenu.IsItemSeparator(i)).Select(_explorerMenu.GetItemText).ToArray();
            Require(titles.Distinct().Count() == titles.Length && !titles.Any(t => t.StartsWith("更多操作")), page + "没有重复或全功能入口");
            return titles;
        }
        // 命令 ID 与分隔线位置相互独立。
        void Run(string title)
        { int index = Enumerable.Range(0, _explorerMenu.ItemCount).Single(i => _explorerMenu.GetItemText(i) == title); long id = _explorerMenu.GetItemId(index); _explorerMenu.Hide(); _explorerMenu.EmitSignal(PopupMenu.SignalName.IdPressed, id); }
        foreach (string page in new[] { "layout", "items", "resources", "characters", "background", "graph", "timeline", "ui_design" })
        {
            var root = Entry(page, e => e.Key == "$page"); var rootMenu = Menu(page, root);
            if (page == "graph") Require(rootMenu.Contains("新建节点图") && rootMenu.Contains("导入旧树…"), "节点图分类可新建和导入旧树");
            Require(!rootMenu.Any(t => t is "保存文件" or "关闭文件标签" or "打开文件" || t.StartsWith("复制") || t.StartsWith("导出")), page + "根目录不含文件命令"); _explorerMenu.Hide();
            var file = Entry(page, e => !e.IsBranch && (page != "ui_design" || e.DocumentId.Length > 0 && e.ResourceId.Length == 0));
            var fileMenu = Menu(page, file);
            Require(!fileMenu.Any(t => t.Contains("新建") || t.Contains("新增") || t is "重命名分类" or "移动分类" or "删除空分类" || t.StartsWith("导入")), page + "具体文件不含目录命令"); _explorerMenu.Hide();
        }
        var builtIn = Entry("items", e => e.Key == "affixes"); var builtInMenu = Menu("items", builtIn);
        Require(!builtInMenu.Contains("重命名分类") && !builtInMenu.Contains("删除空分类"), "固定分类无改名或删除入口"); _explorerMenu.Hide();
        var icon = Entry("resources", e => e.Key.StartsWith("assets/collection/")); Require(Menu("resources", icon).Contains("复制图标集合"), "图标集合归属于项目资源"); _explorerMenu.Hide();

        var screen = _uiDesignStudio.Session.Document!.Screens[0]; var rootNode = screen.Nodes.First(n => n.ParentId.Length == 0);
        _uiDesignStudio.Session.Document.Presets.Add(UiDesignEditing.MakePreset(screen, rootNode, "菜单预设")); _uiDesignStudio.Session.Commit(); _uiDesignStudio.Refresh(); _uiDesignStudio.Save();
        var preset = Entry("ui_design", e => e.Key.StartsWith("$presets/")); var presetMenu = Menu("ui_design", preset);
        Require(presetMenu.Contains("重命名预设") && presetMenu.Contains("删除预设") && !presetMenu.Contains("删除界面") && !presetMenu.Contains("删除控件"), "预设不混入界面或实例操作"); _explorerMenu.Hide();
        var node = Entry("ui_design", e => e.DocumentId.Length > 0 && e.ResourceId.Length > 0 && !e.IsBranch); var nodeMenu = Menu("ui_design", node);
        Require(nodeMenu.Contains("删除控件") && !nodeMenu.Contains("删除界面") && !nodeMenu.Contains("保存文件"), "控件不显示所属文件操作"); _explorerMenu.Hide();
        var timelineGroup = Entry("timeline", e => e.ResourceId == "$kind:point"); var groupMenu = Menu("timeline", timelineGroup);
        Require(groupMenu.Contains("新增时间点") && !groupMenu.Contains("新增时间段") && !groupMenu.Contains("删除条目"), "时间线分组只新建对应类型"); _explorerMenu.Hide();

        string trashPath = Path.Combine(directory, "菜单回收资源.txt"); File.WriteAllText(trashPath, "仅用于回收站菜单验证");
        string trashId = _resourceStudio.Store!.Import([trashPath], "").Single(); _resourceStudio.Store.SetDeleted(trashId, true); _resourceStudio.Refresh();
        var trash = Entry("resources", e => e.ResourceId == "$trash"); Require(!Menu("resources", trash).Any(t => t.Contains("分类") || t.StartsWith("导入")), "回收站不显示普通分类管理"); _explorerMenu.Hide();
        var trashedFile = Entry("resources", e => e.ResourceId == trashId); var trashMenu = Menu("resources", trashedFile);
        Require(trashMenu.Contains("恢复资源") && !trashMenu.Contains("移入回收站") && !trashMenu.Contains("保存文件"), "回收站文件只提供恢复及读取操作"); _explorerMenu.Hide();

        string category = Path.Combine(_game!.LevelsPath, "菜单目标分类"); Directory.CreateDirectory(category); RefreshLevelTree();
        Menu("layout", Entry("layout", e => e.ResourceId == category)); Run("新建关卡"); await Settle();
        var dialog = GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "新增关卡布局");
        dialog.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "目标分类关卡"; dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(Path.GetDirectoryName(_session.Path) == category, "新建关卡使用右键目录而非旧树选择");

        string created = _session.Path;
        if (previous != null) await SwitchWorkspaceTab(previous);
        Menu("layout", Entry("layout", e => e.ResourceId == created)); Run("删除关卡"); await Settle();
        dialog = GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "删除关卡");
        dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        await ToSignal(GetTree().CreateTimer(.65), Timer.SignalName.Timeout); await Settle();
        Require(!File.Exists(created) && !_workspaceDocuments.Any(t => t.Page == "layout" && SamePath(t.Resource, created)) && previous != null && _workspaceDocuments.Contains(previous), "删除右键关卡仅清理对应标签");
        string collection = _itemStudio.Store!.CreateCollection("菜单集合", "物品.材料");
        var affix = Entry("items", e => e.Key.StartsWith("affixes/collection/")); await OpenWorkspaceResourceAsync("items", affix);
        Menu("items", Entry("items", e => e.Key == "items/collection/" + collection)); Run("重命名物品集合"); await Settle();
        dialog = _itemStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "重命名物品集合");
        dialog.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "已改名集合"; dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await Settle();
        Require(ItemStore.Text(_itemStudio.Store.FindCollection(collection), "name") == "已改名集合" && _itemStudio.WorkspaceResourceId == collection, "集合改名针对右键集合，保留集合标签身份");
        Menu("items", Entry("items", e => e.Key == "items/collection/" + collection)); Run("删除物品集合"); await Settle();
        dialog = _itemStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "删除物品集合");
        dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await ToSignal(GetTree().CreateTimer(.65), Timer.SignalName.Timeout); await Settle();
        Require(_itemStudio.Store.FindCollection(collection) == null && !_workspaceDocuments.Any(t => t.Page == "items" && t.Resource == collection), "删除集合清理对应标签");
        if (previous != null) await SwitchWorkspaceTab(previous);
        RefreshExplorer(true);
        GD.Print("PASS 资源菜单：全部功能根目录 / 文件操作隔离 / 固定分类保护 / UI 文件控件预设分离 / 回收站 / 时间线类型 / 去重 / 实际新建目标 / 集合改名与删除标签");
    }
}
