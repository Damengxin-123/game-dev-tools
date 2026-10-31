namespace GameDevTools;

/// <summary>将项目资源库登记到统一导航并连接物品图标导入。</summary>
public partial class MainUI
{
    /// <summary>当前游戏项目的独立资源管理页面。</summary>
    private ResourcePage _resourceStudio = null!;
    /// <summary>创建资源页面，图片可显式复制到当前项目物品图标库。</summary>
    private void BuildResources()
    {
        _resourceStudio = new ResourcePage();
        _resourceStudio.UseAsItemIcon = (path, name) =>
        {
            if (_itemStudio.Store == null) return;
            _itemStudio.Store.ImportImages([path], "通用", name); _itemStudio.Refresh();
        };
        Page("resources").AddChild(_resourceStudio);
    }
}
