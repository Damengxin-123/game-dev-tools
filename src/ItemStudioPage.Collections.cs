using Godot;
using System;
using System.Linq;

namespace GameDevTools;

/// <summary>物品、词条与图标集合的统一双栏编辑器。</summary>
public partial class ItemStudioPage
{
    /// <summary>页面是否专用于可交互单位集合。</summary>
    internal bool InteractableOnly { get; init; }
    /// <summary>MCP 写入后通知共享图标视图更新。</summary>
    internal Action? ExternalSaved { get; set; }
    /// <summary>共享仓库的图标编辑器不自行打开目录或释放项目数据锁。</summary>
    internal bool SharedStore { get; init; }
    /// <summary>按成员类型生成中文界面名称。</summary>
    internal static string KindTitle(string kind) => kind == "interactables" ? "可交互单位" : kind == "items" ? "物品" : kind == "affixes" ? "词条" : "图标";
    /// <summary>检查集合列表的范围与左右布局。</summary>
    internal bool CollectionLayoutValid() => _list.IsVisibleInTree() && !_tree.IsVisibleInTree()
        && _form.IsVisibleInTree() && _list.GlobalPosition.X < _form.GlobalPosition.X
        && _ids.Count == Store!.CollectionItems(_collection).Count();
    /// <summary>按集合类型确认文件仍存在。</summary>
    internal bool WorkspaceExists(string kind, string id) => Store?.FindCollection(id) is { } c && ItemStore.Text(c, "kind", "items") == kind;
    /// <summary>打开集合并选择首个成员，空集合保留添加入口。</summary>
    internal void OpenCollection(string id)
    {
        var collection = Store?.FindCollection(id) ?? throw new InvalidOperationException("集合不存在。");
        _kind = ItemStore.Text(collection, "kind", "items"); _collection = id; _category = ""; _selected = ""; _draft = null; Dirty = false; _search.Text = "";
        SelectRecord(ItemStore.Text(Store!.CollectionItems(id).FirstOrDefault(), "id")); Refresh();
    }
    /// <summary>从资源树创建或配置集合；物品和词条可以指定优先使用的图标集合。</summary>
    internal void CollectionDialog(string id = "", string kind = "items", bool settings = false)
    {
        if (Store == null) return;
        Guard(() =>
        {
            var existing = id.Length == 0 ? null : Store.FindCollection(id);
            if (existing != null) kind = ItemStore.Text(existing, "kind", "items");
            string title = KindTitle(kind);
            var dialog = new ConfirmationDialog { Title = (existing == null ? "新建" : settings ? "设置" : "重命名") + title + "集合", OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false };
            var body = new VBoxContainer { CustomMinimumSize = new Vector2(430, 0) }; dialog.AddChild(body);
            body.AddChild(Label("集合名称")); var name = new LineEdit { Text = ItemStore.Text(existing, "name"), PlaceholderText = kind == "assets" ? "例如：基础材料-金属" : "填写这一类内容的名称" }; body.AddChild(name);
            string[] categories = Store.Categories(kind).Where(c => kind != "items" || c is not ("物品" or "物品.装备")).ToArray();
            var type = new OptionButton(); foreach (string category in categories) type.AddItem(category);
            if (existing == null && kind != "assets") body.AddChild(Label("新增成员的默认类型"));
            body.AddChild(type); type.Visible = existing == null && kind != "assets";
            string[] iconIds = new[] { "" }.Concat(Store.CollectionsOf("assets").Select(c => ItemStore.Text(c, "id"))).ToArray();
            var icons = new OptionButton(); icons.AddItem("不指定（显示全部图标）");
            foreach (string icon in iconIds.Skip(1)) icons.AddItem("图标 / " + ItemStore.Text(Store.FindCollection(icon), "name"));
            icons.Select(Math.Max(0, System.Array.IndexOf(iconIds, ItemStore.Text(existing, "defaultIconCollectionId"))));
            bool showIcons = kind is not ("assets" or "interactables") && (existing == null || settings);
            if (showIcons) body.AddChild(Label("默认" + title + "图标集合")); body.AddChild(icons); icons.Visible = showIcons;
            AddChild(dialog); dialog.Confirmed += () => Try(() =>
            {
                if (existing == null) OpenCollection(Store.CreateCollection(name.Text, kind == "assets" ? "通用" : categories[type.Selected], kind, iconIds[icons.Selected]));
                else { Store.ConfigureCollection(id, name.Text, showIcons ? iconIds[icons.Selected] : null); Refresh(); }
                dialog.Hide(); dialog.QueueFree();
            });
            dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
        });
    }
    /// <summary>删除集合及成员前明确确认，业务层保护图标、词条和配方引用。</summary>
    private void DeleteCollectionDialog(string id)
    {
        if (Store?.FindCollection(id) is not { } collection) return;
        Guard(() =>
        {
            var dialog = new ConfirmationDialog { Title = "删除" + KindTitle(ItemStore.Text(collection, "kind", "items")) + "集合", DialogText = $"删除“{ItemStore.Text(collection, "name")}”及其中的 {Store.CollectionItems(id).Count()} 个成员？被其他配置引用时无法删除。", OkButtonText = "删除", CancelButtonText = "取消", DialogHideOnOk = false };
            AddChild(dialog); dialog.Confirmed += () => Try(() =>
            {
                Store.DeleteCollection(id); if (_collection == id) { _collection = ""; _selected = ""; _draft = null; Dirty = false; }
                Refresh(); dialog.Hide(); dialog.QueueFree();
            });
            dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
        });
    }
    /// <summary>向当前图标集合批量添加图片，保留当前人工草稿。</summary>
    internal void ImportCollectionImages(string[] paths)
    {
        if (_kind != "assets" || Store?.FindCollection(_collection) is not { } collection) throw new InvalidOperationException("请先打开图标集合。");
        Guard(() => Try(() => { Store.ImportImages(paths, ItemStore.Text(collection, "category"), collectionId: _collection); Refresh(); }));
    }
    /// <summary>返回当前记录所在集合的默认图标集合。</summary>
    internal string PreferredIconCollection => ItemStore.Text(Store?.FindCollection(_collection), "defaultIconCollectionId");
}
