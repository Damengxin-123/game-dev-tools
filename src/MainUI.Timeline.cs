namespace GameDevTools;

/// <summary>将独立时间线页面接入统一导航。</summary>
public partial class MainUI
{
    /// <summary>当前游戏项目的背景故事时间线编辑页。</summary>
    private TimelinePage _timelineStudio = null!;
    /// <summary>创建与关卡、物品及设计树无耦合的时间线页面。</summary>
    private void BuildTimeline()
    { _timelineStudio = new TimelinePage(); Page("timeline").AddChild(_timelineStudio); }
}
