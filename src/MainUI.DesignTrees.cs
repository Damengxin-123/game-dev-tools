using System;

namespace GameDevTools;

/// <summary>将两种本地设计树登记到游戏项目和统一功能导航。</summary>
public partial class MainUI
{
    /// <summary>当前游戏项目中的行为树编辑页。</summary>
    private DesignTreePage _behaviorStudio = null!;
    /// <summary>当前游戏项目中的交互树编辑页。</summary>
    private DesignTreePage _interactionStudio = null!;
    /// <summary>创建两个与关卡画布无关的独立原生页面。</summary>
    private void BuildDesignTrees()
    {
        _behaviorStudio = new DesignTreePage { Kind = "behavior", Items = () => _itemStudio.Store }; Page("behavior").AddChild(_behaviorStudio);
        _interactionStudio = new DesignTreePage { Kind = "interaction", Items = () => _itemStudio.Store }; Page("interaction").AddChild(_interactionStudio);
    }
    /// <summary>项目切换和退出前依次保护两个页面的未保存数据。</summary>
    private void GuardTrees(Action next) => _behaviorStudio.Guard(() => _interactionStudio.Guard(next));
}
