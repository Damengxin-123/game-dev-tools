namespace GameDevTools;

/// <summary>独立 UI 设计功能的主窗口接入。</summary>
public partial class MainUI
{
    /// <summary>项目专属 UI 设计页面。</summary>
    private UiDesignPage _uiDesignStudio = null!;
    /// <summary>创建 UI 设计页面，保持与关卡画布解耦。</summary>
    private void BuildUiDesign() { _uiDesignStudio = new UiDesignPage(); Page("ui_design").AddChild(_uiDesignStudio); }
}
