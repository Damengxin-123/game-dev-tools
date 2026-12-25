using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时项目验证可交互单位集合、真实字段和持久化。</summary>
public partial class MainUI
{
    /// <summary>检查集合隔离、草稿恢复、图片引用和旧格式兼容。</summary>
    private async Task CheckInteractables()
    {
        // 失败时输出具体业务步骤。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("可交互单位验证失败：" + message); }
        // 通过正式资源树与标签路由打开集合。
        async Task Open(string id)
        {
            RefreshExplorer(true);
            var entry = _explorerEntries.Values.Single(e => e.Page == "interactables" && e.Entry.ResourceId == id).Entry;
            await OpenWorkspaceResourceAsync("interactables", entry);
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        string parent = Path.Combine(Path.GetTempPath(), "Interactables-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent); OpenGame(GameProject.Create(parent, "交互配置验证"), false);
        var store = _itemStudio.Store!; var page = _interactableStudio;
        string doors = store.CreateCollection("门窗", "可交互单位", "interactables"), chests = store.CreateCollection("宝箱", "可交互单位", "interactables");
        await Open(doors); page.NewRecord();
        page.EditWorkspaceFixture("木门");
        var texts = page.FindChildren("*", "TextEdit", true, false).OfType<TextEdit>().Where(c => c.IsVisibleInTree()).ToArray();
        Require(texts.Length == 2, "功能与设定为两个独立多行输入");
        texts[0].Text = "打开或关闭\n需要钥匙"; texts[1].Text = "海港民居的木门"; foreach (var text in texts) text.EmitSignal(TextEdit.SignalName.TextChanged);
        page.FindChildren("*", "CheckBox", true, false).OfType<CheckBox>().Single(c => c.Text == "是否可破坏").ButtonPressed = true;
        await Open(chests); await Open(doors);
        Require(page.WorkspaceFixtureName == "木门" && page.Dirty, "跨集合切换恢复未保存草稿");
        Require(page.Save(), "保存单位");
        var unit = store.CollectionItems(doors).Single(); string unitId = ItemStore.Text(unit, "id");
        Require(ItemStore.Text(unit, "function").Contains("需要钥匙") && ItemStore.Text(unit, "description") == "海港民居的木门" && unit["destructible"]!.GetValue<bool>(), "五个属性中的文字和开关正确持久化");
        Require(!store.CollectionItems(chests).Any(), "不同集合成员隔离");
        using var image = Image.CreateEmpty(32, 48, false, Image.Format.Rgba8); image.Fill(Colors.Red);
        string imagePath = Path.Combine(parent, "效果图.png"); image.SavePng(imagePath);
        // 先在其他集合登记相同图片，确保效果图按目标集合绑定而非按全库首条匹配。
        string otherIcon = store.ImportImages([imagePath], "物品.装备").Single();
        page.FindChildren("*", "Button", true, false).OfType<Button>().Single(b => b.Text == "导入效果图").EmitSignal(Godot.Button.SignalName.Pressed);
        var dialog = page.GetChildren().OfType<FileDialog>().Single(d => d.Title == "导入可交互单位效果图");
        dialog.Hide(); dialog.EmitSignal(FileDialog.SignalName.FileSelected, imagePath);
        Require(page.Save(), "导入图片后保存");
        unit = store.Find("interactables", unitId)!; string icon = ItemStore.Text(unit, "iconId");
        Require(icon.Length > 0 && File.Exists(store.AssetPath(ItemStore.Text(store.Find("assets", icon), "file"))), "效果图复制到项目并建立引用");
        Require(icon != otherIcon && ItemStore.Text(store.Find("assets", icon), "category") == "通用", "效果图不误用其他集合中的同图标识");
        Require(page.FindChildren("*", "TextureRect", true, false).OfType<TextureRect>().Any(t => t.Texture != null && t.IsVisibleInTree()), "实际效果图预览存在");
        bool rejected = false; try { store.Delete("assets", icon); } catch (InvalidDataException) { rejected = true; }
        Require(rejected, "保护已使用效果图");
        string copied = store.DuplicateCollection(doors); Require(store.CollectionItems(copied).Single()["destructible"]!.GetValue<bool>(), "复制集合保留属性");
        store.DeleteCollection(copied); Require(store.FindCollection(copied) == null, "删除集合");
        var disk = JsonNode.Parse(File.ReadAllText(Path.Combine(store.DirectoryPath, "配置.json")))!.AsObject();
        ItemStore.Validate(disk); Require(ItemStore.Array(disk, "interactables").Count == 1, "磁盘数据重新解析");
        var legacy = (JsonObject)disk.DeepClone(); legacy.Remove("interactables"); legacy["categories"]!.AsObject().Remove("interactables");
        foreach (var c in ItemStore.Array(legacy, "collections").Where(c => ItemStore.Text(c, "kind") == "interactables").ToArray()) ItemStore.Array(legacy, "collections").Remove(c);
        string oldDirectory = Path.Combine(parent, "旧库"); Directory.CreateDirectory(oldDirectory); string oldPath = Path.Combine(oldDirectory, "配置.json");
        LevelDocument.AtomicWrite(oldPath, legacy.ToJsonString(LevelDocument.Options)); string original = File.ReadAllText(oldPath);
        using (var reopened = new ItemStore(oldDirectory)) Require(!reopened.Rows("interactables").Any() && File.ReadAllText(oldPath) == original, "旧库打开时兼容且不改写磁盘");
        if (OS.GetCmdlineUserArgs().Contains("--mcp-test")) await CheckInteractableMcp(parent, icon);
        GD.Print("PASS 可交互单位：独立页面 / 集合隔离 / 多行字段 / 可破坏 / 草稿切换 / 效果图导入预览 / 引用保护 / 集合复制删除 / 持久化 / 旧项目兼容");
    }
}
