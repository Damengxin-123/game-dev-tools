using System.Linq;
using Godot;
namespace GameDevTools;
/// <summary>节点图编辑后的页面同步入口。</summary>
public partial class DesignTreePage
{
    /// <summary>同步画布、属性与文件列表，保留仍然存在的节点选择。</summary>
    public void RefreshMcp()
    {
        if (Session.Document?.Nodes.Any(n => n.Id == _selected) != true) _selected = "";
        SyncGraph(); RenderInspector(); RefreshBrowser(); RefreshState();
    }
}
/// <summary>时间线编辑后的页面同步入口。</summary>
public partial class TimelinePage
{
    /// <summary>刷新复用卡片及左侧目录。</summary>
    public void RefreshMcp() { Canvas.RefreshVisuals(); Refresh(); }
}
/// <summary>通用资源编辑后的页面同步入口。</summary>
public partial class ResourcePage
{
    /// <summary>清理过期纹理并刷新资料与目录。</summary>
    public void RefreshMcp() { ClearTextures(); Refresh(); }
}
