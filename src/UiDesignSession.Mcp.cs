using System;
using System.Linq;
namespace GameDevTools;
/// <summary>通过既有文件会话提交 MCP 编辑，保存失败恢复原文档及历史。</summary>
public sealed partial class UiDesignSession
{
    /// <summary>先校验候选文档，再保存并登记一次历史；失败不污染内存。</summary>
    public void ApplyMcp(string json)
    {
        if (Document == null || Dirty) throw new InvalidOperationException("请先打开文档并处理人工未保存修改。");
        if ((System.IO.File.GetAttributes(Path) & System.IO.FileAttributes.ReparsePoint) != 0) throw new System.IO.IOException("文档被替换为链接，请重新打开项目。");
        var next = UiDesignDocument.Parse(json); var previous = Document;
        foreach (var screen in next.Screens)
        {
            foreach (string asset in new[] { screen.BackgroundImage, screen.Font }.Concat(screen.Nodes.SelectMany(n => new[] { n.Image, n.Font })))
                if (asset != "" && !System.IO.File.Exists(ResolveAsset(asset))) throw new System.IO.IOException("UI 素材不存在，请先导入素材。");
        }
        foreach (var node in next.Presets.SelectMany(p => p.Nodes))
            foreach (string asset in new[] { node.Image, node.Font })
                if (asset != "" && !System.IO.File.Exists(ResolveAsset(asset))) throw new System.IO.IOException("预设素材不存在。");
        Document = next;
        try { Save(); } catch { Document = previous; throw; }
        Commit();
    }
    /// <summary>撤销重做并立即保存，磁盘冲突时恢复历史游标。</summary>
    public void HistoryMcp(bool redo)
    {
        if (Dirty) throw new InvalidOperationException("存在人工未保存内容。");
        var previous = Document;
        int cursor = _cursor;
        History(redo);
        try { Save(); } catch { Document = previous; _cursor = cursor; throw; }
    }
}
