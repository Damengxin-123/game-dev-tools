using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>检查标签右键的相对范围、边界状态与未保存取消。</summary>
public partial class MainUI
{
    /// <summary>在当前临时项目建立五张空关卡，不触碰用户打开的页面。</summary>
    private async Task CheckWorkspaceTabMenus()
    {
        // 检查实际保留的标签身份，避免只验证菜单文案。
        void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("标签菜单验证失败：" + message); }
        // 等待菜单、原生容器和关闭回调完成。
        async Task Settle() { for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        string[] files = Enumerable.Range(1, 5).Select(i => Path.Combine(_game!.LevelsPath, $"标签菜单{i}.level.json")).ToArray();
        foreach (string file in files) LevelDocument.AtomicWrite(file, new LevelDocument { Title = Path.GetFileName(file)[..^11] }.Json());
        // 每种关闭范围从相同的五个干净标签开始。
        async Task<WorkspaceDocument[]> OpenFive()
        {
            ClearWorkspaceTabs();
            foreach (string file in files) await OpenWorkspaceResourceAsync("layout", new ExplorerEntry { Key = file, ResourceId = file, Title = Path.GetFileName(file)[..^11] });
            await Settle(); return _workspaceDocuments.ToArray();
        }
        // 从真实标签栏发出右键事件，确认不会顺便切换当前编辑器。
        async Task Menu(WorkspaceDocument anchor)
        {
            await Settle();
            var before = _activeWorkspaceDocument; int index = _workspaceDocuments.IndexOf(anchor);
            var point = _workspaceTabBar.GetGlobalTransformWithCanvas() * _workspaceTabBar.GetTabRect(index).GetCenter();
            GetViewport().PushInput(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Right, Pressed = true }, true);
            GetViewport().PushInput(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Right, Pressed = false }, true);
            await Settle(); Require(_workspaceTabMenu.Visible && _workspaceMenuAnchor == anchor, "右键命中指定标签：目标 " + anchor.Title + "，实际 " + _workspaceMenuAnchor?.Title + "，菜单可见 " + _workspaceTabMenu.Visible);
            Require(_activeWorkspaceDocument == before, "右键不切换正文");
        }
        // 菜单打开时已捕获目标对象，关闭过程中的索引变化不能扩大范围。
        void Execute(int id) { _workspaceTabMenu.Hide(); _workspaceTabMenu.EmitSignal(PopupMenu.SignalName.IdPressed, id); }
        // 批量操作按帧推进，限制等待次数以报告停滞。
        async Task FinishBatch()
        {
            for (int i = 0; i < 300 && (_workspaceBatchClosing || _workspaceTabSwitching); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Settle(); Require(!_workspaceBatchClosing && !_workspaceTabSwitching, "批量关闭能够结束");
        }
        for (int action = 0; action < 4; action++)
        {
            var tabs = await OpenFive(); await Menu(tabs[2]); Execute(action); await FinishBatch();
            var expected = action switch { 0 => tabs.Skip(2).ToArray(), 1 => tabs.Take(3).ToArray(), 2 => new[] { tabs[2] }, _ => Array.Empty<WorkspaceDocument>() };
            Require(_workspaceDocuments.SequenceEqual(expected), new[] { "关闭左侧", "关闭右侧", "关闭其他", "关闭全部" }[action] + "范围准确");
            if (action == 2)
            {
                await Menu(tabs[2]); Require(_workspaceTabMenu.IsItemDisabled(0) && _workspaceTabMenu.IsItemDisabled(1) && _workspaceTabMenu.IsItemDisabled(2) && !_workspaceTabMenu.IsItemDisabled(3), "单个标签时禁用空范围"); _workspaceTabMenu.Hide();
            }
            if (action == 3) Require(_pages["empty"].IsVisibleInTree(), "关闭全部后显示空工作区");
        }
        var pending = await OpenFive();
        await Menu(pending[0]); Require(_workspaceTabMenu.IsItemDisabled(0), "第一个标签没有左侧页面"); _workspaceTabMenu.Hide();
        await Menu(pending[^1]); Require(_workspaceTabMenu.IsItemDisabled(1), "最后一个标签没有右侧页面"); _workspaceTabMenu.Hide();
        await SwitchWorkspaceTab(pending[0]); _session.Document.Title += "未保存"; _canvas.Commit(); await SwitchWorkspaceTab(pending[^1]);
        await Menu(pending[2]); Execute(0); await Settle();
        Require(_workspaceCloseDialog?.Visible == true && _workspaceBatchClosing, "批量关闭检查后台草稿");
        _workspaceCloseDialog!.Hide(); _workspaceCloseDialog.EmitSignal(ConfirmationDialog.SignalName.Canceled); await Settle();
        Require(!_workspaceBatchClosing && _workspaceDocuments.SequenceEqual(pending) && WorkspaceDirty(pending[0]), "取消后立即停止并保留剩余标签与修改");
        await Menu(pending[2]); Execute(3); await Settle();
        _workspaceCloseDialog!.EmitSignal(ConfirmationDialog.SignalName.CustomAction, "discard"); await FinishBatch();
        Require(_workspaceDocuments.Count == 0 && !LevelDocument.Parse(File.ReadAllText(files[0])).Title.Contains("未保存"), "明确放弃后继续关闭全部且不隐式保存");
        string documentA = await _documentsStudio.CreateExplorerOpenFixture(), documentB = await _documentsStudio.CreateSecondWorkspaceFixture();
        RefreshExplorer(true);
        var entryA = _explorerEntries.Values.Single(e => e.Page == "documents" && e.Entry.ResourceId == "d:" + documentA).Entry;
        var entryB = _explorerEntries.Values.Single(e => e.Page == "documents" && e.Entry.ResourceId == "d:" + documentB).Entry;
        await OpenWorkspaceResourceAsync("documents", entryA); await _documentsStudio.EditWorkspaceFixture();
        await OpenWorkspaceResourceAsync("documents", entryB); var keep = _activeWorkspaceDocument!;
        await Menu(keep); Execute(0); await Settle(); await _documentsStudio.WaitForExplorerEditor(); await Settle();
        Require(_workspaceCloseDialog?.Visible == true, "批量关闭正文前显示保存确认");
        _workspaceCloseDialog!.EmitSignal(ConfirmationDialog.SignalName.Confirmed); await FinishBatch();
        Require(_workspaceDocuments.Count == 1 && _workspaceDocuments[0] == keep && await _documentsStudio.WorkspaceSavedFixture(documentA), "批量关闭文档时保存正确正文并保留右侧标签");
        await Menu(keep); Execute(3); await FinishBatch();
        GD.Print("PASS 标签右键：实际鼠标右键 / 不切换正文 / 左侧 / 右侧 / 其他 / 全部 / 空范围禁用 / 草稿确认 / 取消停止 / 放弃后继续 / 文档保存后关闭");
    }
}
