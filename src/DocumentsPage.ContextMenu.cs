using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>文档上下文命令，显式区分目标类型与命令分组。</summary>
internal sealed record DocumentContextCommand(
    /// <summary>原有文档业务命令标识。</summary>
    int Id,
    /// <summary>针对当前目标的中文名称。</summary>
    string Text,
    /// <summary>在该项前插入分隔线。</summary>
    bool Separator = false,
    /// <summary>命令当前是否可用。</summary>
    bool Enabled = true);

/// <summary>分类和文件使用各自的右键菜单，不显示不适用的操作。</summary>
public partial class DocumentsPage
{
    /// <summary>工作区接管文档菜单，确保操作指定标签而不是碰巧激活的正文。</summary>
    internal Action<string, string[], int>? WorkspaceContextAction { get; set; }

    /// <summary>生成目录、单文件或多选文件菜单；默认分类不提供改名和删除。</summary>
    internal List<DocumentContextCommand> ContextCommands(string resource, int fileCount, bool opened, bool dirty)
    {
        bool online = HasProject && !_busy && _backend?.Online == true;
        var result = new List<DocumentContextCommand>();
        // 命令按操作用途分组，连接状态只控制可用性，不混入其他目标的操作。
        void Add(int id, string text, bool separator = false, bool enabled = true) => result.Add(new(id, text, separator, online && enabled));
        if (resource.StartsWith("d:"))
        {
            bool multiple = fileCount > 1;
            Add(0, multiple ? "打开选中文档" : "打开文档");
            if (!multiple)
            {
                Add(8, "重命名文档", true); Add(4, "移动 / 排序");
                Add(9, "保存文档", true, opened && dirty); Add(10, "导出文档"); Add(11, "文档密码");
            }
            Add(5, multiple ? "删除选中文档" : "删除文档", true);
            if (opened) Add(15, multiple ? "关闭选中标签" : "关闭文档标签", true);
        }
        else
        {
            bool category = resource.StartsWith("c:") && resource.Length > 2;
            Add(1, "新建文档"); Add(12, "导入文档"); Add(2, category ? "新建同级分类" : "新建分类");
            if (category && resource != "c:default") { Add(3, "重命名分类", true); Add(6, "删除分类"); }
            Add(7, category ? "全选此分类文档" : "全选文档", true);
            result.Add(new(13, "刷新列表", true, HasProject && !_busy));
            if (!category) result.Add(new(14, "打开文档库目录", false, HasProject && !_busy));
        }
        return result;
    }

    /// <summary>原生文档树也使用同一套目标规则。</summary>
    private void FillContextMenu()
    {
        string resource = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "c:";
        string[] ids = Selected(); bool opened = _document != null && ids.Contains(WorkspaceId);
        _context.Clear();
        foreach (var command in ContextCommands(resource, ids.Length, opened, opened && Dirty))
        {
            if (command.Separator) _context.AddSeparator();
            _context.AddItem(command.Text, command.Id); _context.SetItemDisabled(_context.ItemCount - 1, !command.Enabled);
        }
    }

    /// <summary>固定原生菜单目标并交由工作区执行，保留原始业务入口作为后备。</summary>
    private void RunContextMenuAction(long id)
    {
        if (WorkspaceContextAction != null) WorkspaceContextAction(_tree.GetSelected()?.GetMetadata(0).AsString() ?? "c:", Selected(), (int)id);
        else HandleContextAction(id);
    }

    /// <summary>读取指定分类中的文档，根目录选择表示全部文档。</summary>
    internal string[] ContextDocumentIds(string resource)
    {
        if (_catalog.ValueKind != System.Text.Json.JsonValueKind.Object) return Array.Empty<string>();
        string category = resource.StartsWith("c:") ? resource[2..] : "";
        return _catalog.GetProperty("items").EnumerateArray().Where(item => category.Length == 0 || McpText(item, "categoryId") == category).Select(item => McpText(item, "id")).ToArray();
    }

    /// <summary>在工作区关闭相关标签后删除明确指定的文档，保留其他正文。</summary>
    internal void DeleteContextDocuments(string[] ids) => Run(async () =>
    {
        await _backend!.Request("deleteNotes", (object)ids);
        if (ids.Contains(WorkspaceId)) CloseDocument(); await RefreshCatalog();
    });

    /// <summary>分类和根节点命令以指定分类执行，不沿用上一次文件的分类。</summary>
    internal void RunDirectoryContext(string resource, int action)
    {
        _tree.SetBlockSignals(true); _tree.DeselectAll(); _tree.SetBlockSignals(false);
        _category = resource.StartsWith("c:") ? resource[2..] : "";
        HandleContextAction(action);
    }

    /// <summary>文件命令仅作用于已由工作区打开的目标文档。</summary>
    internal void RunFileContext(int action)
    {
        switch (action)
        {
            case 8: RenameDocument(); break; case 9: Run(SaveDocument); break;
            case 10: ExportDocument(); break; case 11: PasswordDialog(); break;
            case 4: HandleContextAction(4); break;
        }
    }
}
