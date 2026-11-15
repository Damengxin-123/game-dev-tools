namespace GameDevTools;

/// <summary>将独立文档库接入工具导航。</summary>
public partial class MainUI
{
    /// <summary>跨游戏项目使用的文档页面。</summary>
    private DocumentsPage _documentsStudio = null!;

    /// <summary>创建文档页面，复用主窗口主题偏好。</summary>
    private void BuildDocuments()
    {
        _documentsStudio = new DocumentsPage { Appearance = () => _themeId == "midnight" ? "dark" : "gold" };
        Page("documents").AddChild(_documentsStudio);
    }
}
