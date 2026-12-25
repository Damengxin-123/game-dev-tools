using System;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>工作区标签记录，身份与资源树所在分类分离。</summary>
internal sealed class WorkspaceDocument
{
    /// <summary>唯一身份，同一文件仅打开一个标签。</summary>
    public string Key { get; set; } = "";
    /// <summary>功能页面标识。</summary>
    public string Page { get; init; } = "";
    /// <summary>文件路径或库内记录标识。</summary>
    public string Resource { get; set; } = "";
    /// <summary>标签显示名称。</summary>
    public string Title { get; set; } = "";
    /// <summary>最近一次打开时的资源描述。</summary>
    public ExplorerEntry Entry { get; set; } = null!;
    /// <summary>离开标签时暂存的编辑状态，当前标签为空。</summary>
    public WorkspaceSnapshot? Parked { get; set; }
    /// <summary>首次装载完成；被原有新建流程替换的干净文件可按需重新读取。</summary>
    public bool Loaded { get; set; }
}

/// <summary>可恢复的标签编辑状态，资源仅在真正关闭时释放。</summary>
internal sealed record WorkspaceSnapshot(
    /// <summary>恢复内存会话和编辑视图。</summary>
    Func<Task> Restore,
    /// <summary>读取暂存草稿的未保存状态。</summary>
    Func<bool> Dirty,
    /// <summary>关闭未激活标签时释放其独立资源。</summary>
    Action Release,
    /// <summary>暂存时的文件名称。</summary>
    string Title);
