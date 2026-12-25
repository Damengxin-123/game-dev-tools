namespace GameDevTools;

/// <summary>将物品功能登记到工具套件的独立页面。</summary>
public partial class MainUI
{
    /// <summary>可交互单位的独立集合编辑页面，共享项目图片库。</summary>
    private ItemStudioPage _interactableStudio = null!;
    /// <summary>创建与关卡画布无关的原生物品编辑页面。</summary>
    private void BuildItems() { var page = Page("items"); _itemStudio = new ItemStudioPage(); page.AddChild(_itemStudio); _interactableStudio = new ItemStudioPage { SharedStore = true, InteractableOnly = true }; Page("interactables").AddChild(_interactableStudio); }
    /// <summary>验证时切换到物品页面以检查真实布局。</summary>
    public void ShowItemsForCheck() => ShowPage("items");
}
