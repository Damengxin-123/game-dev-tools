using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在隔离项目中检查集合入口、成员操作及默认图标选择。</summary>
public partial class MainUI
{
    /// <summary>验证物品、词条和项目资源图标的完整集合流程。</summary>
    private async Task CheckCollectionWorkflow(string directory, bool visual)
    {
        // 失败时报告具体用户操作。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("集合验证失败：" + message); }
        // 等待标签和布局完成后再读取实际控件。
        async Task Settle() { for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 从资源树读取集合文件，避免绕过工作区路由。
        ExplorerEntry Entry(string page, string id) { RefreshExplorer(true); return _explorerEntries.Values.Single(e => e.Page == page && e.Entry.ResourceId == id).Entry; }
        var store = _itemStudio.Store!;
        string metal = store.CreateCollection("基础材料-金属", "通用", "assets"), wood = store.CreateCollection("基础材料-木材", "通用", "assets");
        using var image = Image.CreateEmpty(24, 24, false, Image.Format.Rgba8);
        string iron = Path.Combine(directory, "铁矿.png"), copper = Path.Combine(directory, "铜矿.png");
        image.Fill(Colors.Silver); image.SavePng(iron); image.Fill(Colors.Orange); image.SavePng(copper);
        await OpenWorkspaceResourceAsync("resources", Entry("resources", "icons:" + metal));
        _resourceStudio.ImportFiles([iron, copper]);
        Require(store.CollectionItems(metal).Count() == 2 && !store.CollectionItems(wood).Any(), "多张图标导入当前集合，集合互不混入");
        store.ImportImages([iron], "通用", collectionId: wood); Require(store.CollectionItems(wood).Count() == 1, "跨集合允许使用相同图片");
        string firstIcon = ItemStore.Text(store.CollectionItems(metal).First(), "id");
        _resourceStudio.IconEditor.SelectRecord(firstIcon); _resourceStudio.IconEditor.EditWorkspaceFixture("铁矿图标草稿");
        var iconTab = _activeWorkspaceDocument!;
        var regular = _resourceStudio.Store!.Document.Entries.First(e => !e.Deleted);
        await OpenWorkspaceResourceAsync("resources", Entry("resources", regular.Id));
        Require(!_resourceStudio.IconsVisible && WorkspaceDirty(iconTab), "切到普通资源保留图标集合草稿");
        await SwitchWorkspaceTab(iconTab); Require(_resourceStudio.IconsVisible && _resourceStudio.IconEditor.WorkspaceFixtureName == "铁矿图标草稿", "返回图标集合恢复成员草稿");
        Require(_resourceStudio.Save(), "图标集合保存实际成员");

        // 通过真实新建窗口设置默认图标集合。
        _itemStudio.CollectionDialog();
        var dialog = _itemStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "新建物品集合");
        dialog.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "基础材料";
        var choices = dialog.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().ToArray();
        var type = choices.Single(c => c.GetItemText(0) != "不指定（显示全部图标）");
        type.Select(Enumerable.Range(0, type.ItemCount).Single(i => type.GetItemText(i) == "物品.材料"));
        var icons = choices.Single(c => c.GetItemText(0) == "不指定（显示全部图标）");
        icons.Select(Enumerable.Range(0, icons.ItemCount).Single(i => icons.GetItemText(i) == "图标 / 基础材料-金属"));
        dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        string materials = ItemStore.Text(store.CollectionsOf("items").Single(c => ItemStore.Text(c, "name") == "基础材料"), "id");
        await OpenWorkspaceResourceAsync("items", Entry("items", materials));
        _itemStudio.NewRecord(); _itemStudio.EditWorkspaceFixture("精铁矿"); Require(_itemStudio.Save(), "集合内增加物品");
        string itemId = ItemStore.Text(store.CollectionItems(materials).Single(), "id");
        Require(_itemStudio.PreferredIconCollection == metal, "新建集合保存默认图标集合");
        var pick = _itemStudio.OpenIconPickerFixture(); await Settle();
        var pickerChoice = pick.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>().Single();
        var pickerList = pick.FindChildren("*", "ItemList", true, false).OfType<ItemList>().Single();
        Require(pickerChoice.GetItemText(pickerChoice.Selected) == "基础材料-金属" && pickerList.ItemCount == 2, "选图优先展示默认图标集合");
        pickerChoice.Select(0); pickerChoice.EmitSignal(OptionButton.SignalName.ItemSelected, 0L); Require(pickerList.ItemCount == store.Rows("assets").Count(), "可切换全部图标");
        pick.Hide(); pick.EmitSignal(ConfirmationDialog.SignalName.Canceled);
        var member = (JsonObject)store.Find("items", itemId)!.DeepClone(); member["iconId"] = firstIcon; store.Save("items", member); _itemStudio.ReloadSavedSelection();
        string affixes = store.CreateCollection("矿物词条", "词条.属性加成", "affixes");
        await OpenWorkspaceResourceAsync("items", Entry("items", affixes));
        _itemStudio.NewRecord(); _itemStudio.EditWorkspaceFixture("坚固"); Require(_itemStudio.Save(), "词条集合增加成员");
        _itemStudio.NewRecord(); _itemStudio.EditWorkspaceFixture("轻盈"); Require(_itemStudio.Save() && store.CollectionItems(affixes).Count() == 2, "词条集合保存多个词条");
        var link = (JsonObject)store.Find("items", itemId)!.DeepClone();
        link["affixes"] = new JsonArray(new JsonObject { ["affixId"] = ItemStore.Text(store.CollectionItems(affixes).First(), "id"), ["kind"] = "普通" }); store.Save("items", link);
        bool protectedAffix = false, protectedIcon = false;
        try { store.DeleteCollection(affixes); } catch (InvalidDataException) { protectedAffix = true; }
        try { store.DeleteCollection(metal); } catch (InvalidDataException) { protectedIcon = true; }
        Require(protectedAffix && protectedIcon, "词条和图标集合删除保护既有引用");
        string copied = store.DuplicateCollection(affixes); Require(store.CollectionItems(copied).Count() == 2, "词条集合整体复制");
        var mcp = new ItemMcpTools(_itemStudio);
        var filtered = JsonSerializer.SerializeToNode(mcp.Execute("item.list_records", JsonSerializer.SerializeToElement(new { kind = "affixes", collectionId = affixes })))!;
        Require(filtered["structuredContent"]!["total"]!.GetValue<int>() == 2, "MCP 按词条集合筛选");
        foreach (var (page, id, editor) in new[] { ("items", materials, _itemStudio), ("items", affixes, _itemStudio), ("resources", "icons:" + metal, _resourceStudio.IconEditor) })
        {
            await OpenWorkspaceResourceAsync(page, Entry(page, id)); await Settle();
            Require(editor.CollectionLayoutValid() && editor.MemberActionsOnlyFixture(), "工作区只有成员按钮和左右布局");
            if (visual)
            {
                string output = ProjectSettings.GlobalizePath("res://build/验证/集合"); Directory.CreateDirectory(output); CollapseExplorer(false);
                await Settle(); RenderingServer.ForceDraw(); using var screenshot = GetViewport().GetTexture().GetImage(); screenshot.SavePng(Path.Combine(output, editor.WorkspaceKind + ".png"));
            }
        }
        Require(!_itemStudio.Explorer().Read().Any(e => e.Key == "assets") && _resourceStudio.Explorer().Read().Any(e => e.Key == "assets"), "图标目录只出现在项目资源");
        GD.Print("PASS 集合：成员按钮 / 词条多成员 / 项目资源图标集合 / 批量导入 / 默认图标集合 / 全部图标切换 / 普通资源与图标草稿隔离 / 引用保护 / MCP 集合筛选");
    }
}

/// <summary>集合界面验证读取真实控件，避免只验证内部状态。</summary>
public partial class ItemStudioPage
{
    /// <summary>显示实际图标选择器，检查默认集合筛选。</summary>
    internal ConfirmationDialog OpenIconPickerFixture()
    {
        PickRecord("assets", "选择图标验证", _ => { }, true);
        return GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "选择图标验证");
    }
    /// <summary>确认旧功能按钮移除，成员操作正常显示。</summary>
    internal bool MemberActionsOnlyFixture() => !FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.IsVisibleInTree() && b.Text is "物品配置" or "词条配置" or "物品图标" or "新建物品集合" or "导入图标")
        && _addMember.IsVisibleInTree() && _deleteMember.IsVisibleInTree();
}
