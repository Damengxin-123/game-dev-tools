using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>以右键标签为基准关闭页面，按文件逐一保留保存确认。</summary>
public partial class MainUI
{
    /// <summary>标签栏的原生右键菜单，可覆盖正文子窗口。</summary>
    private PopupMenu _workspaceTabMenu = null!;
    /// <summary>菜单打开时确定的目标标签。</summary>
    private WorkspaceDocument? _workspaceMenuAnchor;
    /// <summary>四个命令各自的固定目标快照，避免关闭后索引偏移。</summary>
    private WorkspaceDocument[][] _workspaceMenuTargets = Array.Empty<WorkspaceDocument[]>();
    /// <summary>批量关闭期间不启动另一组批量操作。</summary>
    private bool _workspaceBatchClosing;

    /// <summary>登记标签右键，右键本身不切换当前正文。</summary>
    private void BuildWorkspaceTabMenu()
    {
        _workspaceTabBar.SelectWithRmb = false;
        _workspaceTabMenu = new PopupMenu { ForceNative = true }; AddChild(_workspaceTabMenu);
        _workspaceTabBar.TabRmbClicked += index =>
        {
            if (index >= 0 && index < _workspaceDocuments.Count) ShowWorkspaceTabMenu(_workspaceDocuments[(int)index]);
        };
        _workspaceTabMenu.IdPressed += id =>
        {
            if (_workspaceMenuAnchor == null || !_workspaceDocuments.Contains(_workspaceMenuAnchor) || id < 0 || id >= _workspaceMenuTargets.Length) return;
            CloseWorkspaceBatch(_workspaceMenuAnchor, _workspaceMenuTargets[(int)id]);
        };
    }

    /// <summary>按右键标签的左右位置生成关闭范围，空范围禁用。</summary>
    private void ShowWorkspaceTabMenu(WorkspaceDocument anchor)
    {
        int index = _workspaceDocuments.IndexOf(anchor); if (index < 0) return;
        _workspaceMenuAnchor = anchor;
        _workspaceMenuTargets = new[] {
            _workspaceDocuments.Take(index).ToArray(),
            _workspaceDocuments.Skip(index + 1).ToArray(),
            _workspaceDocuments.Where(tab => tab != anchor).ToArray(),
            _workspaceDocuments.ToArray()
        };
        _workspaceTabMenu.Clear();
        string[] labels = { "关闭左侧", "关闭右侧", "关闭除自己外所有", "关闭所有打开页面" };
        for (int i = 0; i < labels.Length; i++)
        {
            _workspaceTabMenu.AddItem(labels[i], i);
            _workspaceTabMenu.SetItemDisabled(i, _workspaceMenuTargets[i].Length == 0 || _workspaceBatchClosing || _workspaceCloseDialog != null || _workspaceTabSwitching);
        }
        _workspaceTabMenu.ResetSize(); _workspaceTabMenu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }

    /// <summary>逐个关闭快照中的标签；取消立即停止，保存失败继续保留确认窗口。</summary>
    private void CloseWorkspaceBatch(WorkspaceDocument anchor, WorkspaceDocument[] targets)
    {
        if (_workspaceBatchClosing || _workspaceCloseDialog != null || targets.Length == 0) return;
        var pending = new Queue<WorkspaceDocument>(targets); var preferred = _activeWorkspaceDocument;
        _workspaceBatchClosing = true;
        // 每次在下一帧继续，避免大量干净标签同步关闭时产生递归栈或界面冻结。
        void Next()
        {
            if (!_workspaceBatchClosing) return;
            while (pending.Count > 0 && !_workspaceDocuments.Contains(pending.Peek())) pending.Dequeue();
            if (pending.Count == 0)
            {
                _workspaceBatchClosing = false;
                var remaining = preferred != null && _workspaceDocuments.Contains(preferred) ? preferred : _workspaceDocuments.Contains(anchor) ? anchor : null;
                if (remaining != null) ActivateWorkspaceTab(remaining);
                return;
            }
            CloseWorkspaceTab(pending.Dequeue(), () => Callable.From(Next).CallDeferred(), () => _workspaceBatchClosing = false);
        }
        Next();
    }
}
