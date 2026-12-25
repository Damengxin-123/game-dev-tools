using System;

namespace GameDevTools;

/// <summary>将通用节点图登记到游戏项目和统一功能导航。</summary>
public partial class MainUI
{
    /// <summary>当前游戏项目中的节点图编辑页。</summary>
    private DesignTreePage _graphStudio = null!;
    /// <summary>创建独立的节点图编辑页面。</summary>
    private void BuildDesignTrees()
    {
        _graphStudio = new DesignTreePage { OpenGraphTab = entry => OpenWorkspaceResource("graph", entry) };
        Page("graph").AddChild(_graphStudio);
    }
    /// <summary>项目切换和退出前保护节点图的未保存数据。</summary>
    private void GuardTrees(Action next) => _graphStudio.Guard(next);
}
