using System;

namespace GameDevTools;

/// <summary>将人物设计和背景设定接入导航、项目与未保存保护。</summary>
public partial class MainUI
{
    /// <summary>当前项目人物设计页面。</summary>
    private LorePage _characterStudio = null!;
    /// <summary>当前项目背景设定页面。</summary>
    private LorePage _backgroundStudio = null!;
    /// <summary>创建两个独立的分类文本设计页面。</summary>
    private void BuildLore()
    {
        _characterStudio = new LorePage { Kind = "characters" }; Page("characters").AddChild(_characterStudio);
        _backgroundStudio = new LorePage { Kind = "background" }; Page("background").AddChild(_backgroundStudio);
    }
    /// <summary>项目切换和退出时依次保护两份资料草稿。</summary>
    private void GuardLore(Action next) => _characterStudio.Guard(() => _backgroundStudio.Guard(next));
}
