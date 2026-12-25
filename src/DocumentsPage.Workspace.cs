using System;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>文档标签保留各自的正文控件与撤销历史，共享一个文档库连接。</summary>
public partial class DocumentsPage
{
    /// <summary>共享库需识别停放标签中的编辑器，保持原有 MCP 写入保护。</summary>
    internal Func<bool>? WorkspaceHasDocuments { get; set; }
    /// <summary>当前文档标题。</summary>
    internal string WorkspaceTitle => _title.Text;
    /// <summary>等待当前保存事务结束后捕获正文；正在弹出确认时拒绝切换。</summary>
    internal async Task CaptureWorkspaceBody()
    {
        if (_guarding) throw new InvalidOperationException("请先处理文档的保存确认。");
        for (int i = 0; i < 200 && _busy; i++) await ToSignal(GetTree().CreateTimer(.05), Godot.Timer.SignalName.Timeout);
        if (_busy) throw new InvalidOperationException("文档操作尚未完成，请稍后切换。");
        await CaptureBody();
    }

    /// <summary>暂存前同步正文，保留文档和独立的编辑器实例。</summary>
    internal async Task<WorkspaceSnapshot> ParkWorkspace()
    {
        await CaptureWorkspaceBody();
        var document = _document; var body = _bodyView; int version = _editVersion;
        string title = _title.Text, html = _draftHtml, baselineHtml = _baselineHtml, baselineTitle = _baselineTitle, category = _documentCategory, baselineCategory = _baselineCategory;
        var styles = _styles; string? password = _newPassword; bool changed = _stylesChanged, dirty = Dirty;
        if (body != null) body.Editing = false;
        _bodyView = null; CloseDocument();
        return new WorkspaceSnapshot(async () =>
        {
            _document = document; _bodyView = body; _editVersion = version; _title.Text = title;
            _draftHtml = html; _baselineHtml = baselineHtml; _baselineTitle = baselineTitle; _documentCategory = category; _baselineCategory = baselineCategory;
            // 分类可在其他标签停放期间移动或删除，恢复时采用目录中最新的归属。
            if (document != null && category == baselineCategory && _catalog.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var current = _catalog.GetProperty("items").EnumerateArray().FirstOrDefault(item => McpText(item, "id") == McpText(document.Value, "id"));
                if (current.ValueKind == System.Text.Json.JsonValueKind.Object) _documentCategory = _baselineCategory = McpText(current, "categoryId", "default");
            }
            _styles = styles; _newPassword = password; _stylesChanged = changed; _editor.Visible = document != null; _empty.Visible = document == null;
            if (body != null) body.Editing = true;
            RefreshPresets(); _outlineSnapshot = "";
            using var headings = System.Text.Json.JsonDocument.Parse(await BodyScript("outline()")); UpdateOutline(headings.RootElement); UpdateEditStatus();
        }, () => dirty, () => body?.Dispose(), title);
    }

    /// <summary>从标签打开文档，旧正文已停放，不重复触发离开确认。</summary>
    internal async Task OpenWorkspace(string id)
    {
        for (int i = 0; i < 200 && _busy; i++) await ToSignal(GetTree().CreateTimer(.05), Godot.Timer.SignalName.Timeout);
        if (_busy) throw new InvalidOperationException("文档操作尚未完成，请稍后打开。");
        _busy = true; UpdateActions();
        try { if (_backend?.Online != true) await ConnectLibrary(DataDirectory); await OpenEmbedded(id); }
        finally { _busy = false; UpdateActions(); }
    }

    /// <summary>保存当前标签，错误由工作区统一展示并保留标签。</summary>
    internal async Task<bool> SaveWorkspace()
    {
        if (_busy) return false;
        _busy = true; UpdateActions();
        try { await SaveDocument(); return !Dirty; }
        finally { _busy = false; UpdateActions(); }
    }

    /// <summary>关闭标签时释放独立正文控件，保留共享文档库。</summary>
    internal void ClearWorkspace() { CloseDocument(); _bodyView?.Dispose(); _bodyView = null; }

    /// <summary>当前文档身份，用于确认异步打开结果。</summary>
    internal string WorkspaceId => _document == null ? "" : McpText(_document.Value, "id");
}
