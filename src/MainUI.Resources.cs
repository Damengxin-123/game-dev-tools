namespace GameDevTools;

/// <summary>项目资源承载普通文件与图标集合。</summary>
public partial class MainUI
{
    /// <summary>当前游戏项目的资源管理页面。</summary>
    private ResourcePage _resourceStudio = null!;
    /// <summary>创建资源页面，图标仓库在打开项目时绑定。</summary>
    private void BuildResources()
    {
        _resourceStudio = new ResourcePage(); Page("resources").AddChild(_resourceStudio);
    }
}
