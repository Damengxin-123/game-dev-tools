using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时项目验证资源管理，不访问用户的真实文件。</summary>
public partial class MainUI
{
    /// <summary>集中检查原件保真、分类、预览、资料保存、回收站、锁和项目隔离。</summary>
    private async Task CheckResources(bool visual)
    {
        // 失败时输出明确的功能位置。
        void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("资源管理验证失败：" + message); }
        // 非法操作必须拒绝且不改变已保存数据。
        void Reject(Action action, string message) { bool failed = false; try { action(); } catch (Exception error) when (error is IOException or InvalidDataException or System.Text.Json.JsonException) { failed = true; } Require(failed, message); }
        // 通过控件信号覆盖实际页面的编辑路径。
        IEnumerable<Node> Descendants(Node node) { foreach (var child in node.GetChildren()) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
        string parent = Path.Combine(Path.GetTempPath(), "Resources-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海风资源集"), second = GameProject.Create(parent, "空白资源集"); Directory.Delete(Path.Combine(second, "资源管理"));
        string png = Path.Combine(parent, "海滨配色.png"), svg = Path.Combine(parent, "航海徽章.svg"), note = Path.Combine(parent, "资源说明.txt");
        using (var image = Image.CreateEmpty(192, 128, false, Image.Format.Rgba8))
        {
            for (int y = 0; y < 128; y++) for (int x = 0; x < 192; x++) image.SetPixel(x, y, y < 72 ? new Color(.42f + y / 400f, .73f + y / 800f, .96f) : new Color(.15f, .52f + y / 600f, .76f));
            image.SavePng(png);
        }
        File.WriteAllText(svg, "<svg xmlns='http://www.w3.org/2000/svg' width='96' height='96'><circle cx='48' cy='48' r='42' fill='#e5f2ff' stroke='#4589c7' stroke-width='4'/><path d='M48 18 72 65H24z' fill='#f0c36b'/><path d='M25 74h46M48 22v47' stroke='#315e9c' stroke-width='4'/></svg>", new UTF8Encoding(false));
        File.WriteAllText(note, "项目资源的制作说明。", new UTF8Encoding(false)); byte[] original = File.ReadAllBytes(png), vector = File.ReadAllBytes(svg);
        OpenGame(first); ShowPage("resources"); var page = _resourceStudio; var store = page.Store!;
        Require(store.Document.Entries.Count == 0 && store.Document.Categories.Count == 0, "新项目资源库为空");
        string folder = store.SaveCategory("", "美术", ""), child = store.SaveCategory("", "界面图标", folder); page.Refresh();
        var controls = Descendants(page).ToArray(); var tree = controls.OfType<Tree>().Single(c => c.Name == "资源分类树"); var list = controls.OfType<ItemList>().Single(c => c.Name == "资源缩略图");
        // 选择真实分类树，验证导入落在该分类中。
        var categoryItem = tree.GetRoot()!.GetFirstChild()!.GetFirstChild()!; categoryItem.Select(0); tree.EmitSignal(Tree.SignalName.ItemSelected);
        page.ImportFiles([png, svg, note]); Require(store.Document.Entries.Count == 3 && store.Document.Entries.All(e => e.Category == child), "批量导入到选中的子分类");
        page.ImportFiles([png]); Require(store.Document.Entries.Count == 3, "同分类按内容去重");
        var picture = store.Document.Entries.Single(e => e.OriginalName.EndsWith(".png")); var emblem = store.Document.Entries.Single(e => e.OriginalName.EndsWith(".svg"));
        Require(File.ReadAllBytes(store.Resolve(picture.File)).SequenceEqual(original) && File.ReadAllBytes(store.Resolve(emblem.File)).SequenceEqual(vector) && File.ReadAllBytes(png).SequenceEqual(original), "原始图片和 SVG 字节保持不变且源文件未修改");
        Require(File.Exists(store.Resolve(picture.Thumbnail)) && emblem.Width == 96 && list.ItemCount == 3, "原生缩略图与矢量图预览");
        page.Select(picture.Id); var preview = controls.OfType<TextureRect>().Single(c => c.Name == "资源预览"); Require(preview.Texture != null, "选中图片显示大图预览");
        var name = controls.OfType<LineEdit>().Single(c => c.Name == "资源名称"); var tags = controls.OfType<LineEdit>().Single(c => c.Name == "资源标签"); var description = controls.OfType<TextEdit>().Single(c => c.Name == "资源说明");
        name.Text = "海滨界面背景"; name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text); tags.Text = "海洋 图像 界面"; tags.EmitSignal(LineEdit.SignalName.TextChanged, tags.Text); description.Text = "用于出海准备界面。\n保持明亮、清爽的海滨配色。"; description.EmitSignal(TextEdit.SignalName.TextChanged);
        Require(page.Dirty && page.Save() && !page.Dirty && store.Document.Entries.Single(e => e.Id == picture.Id).Description.Contains('\n'), "未失焦资料和多行说明原子保存");
        var search = controls.OfType<LineEdit>().Single(c => c.Name == "资源搜索"); search.Text = "出海"; search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text); Require(list.ItemCount == 1, "说明全文搜索"); search.Text = ""; search.EmitSignal(LineEdit.SignalName.TextChanged, "");
        var types = controls.OfType<OptionButton>().Single(c => c.ItemCount == 3 && c.GetItemText(0) == "全部资源类型"); types.Select(1); types.EmitSignal(OptionButton.SignalName.ItemSelected, 1L); Require(list.ItemCount == 2, "图片类型筛选"); types.Select(2); types.EmitSignal(OptionButton.SignalName.ItemSelected, 2L); Require(list.ItemCount == 1, "其他文件筛选"); types.Select(0); types.EmitSignal(OptionButton.SignalName.ItemSelected, 0L);
        string iconCollection = _itemStudio.Store!.CreateCollection("资源图标", "通用", "assets");
        controls.OfType<Button>().Single(b => b.Text == "添加到图标集合").EmitSignal(BaseButton.SignalName.Pressed);
        var chooseIcon = page.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible && d.Title == "添加到图标集合"); chooseIcon.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        var icon = _itemStudio.Store!.Rows("assets").Single(); Require(ItemStore.Text(icon, "name") == "海滨界面背景", "物品图标沿用资源显示名称"); var item = ItemStore.NewRecord("items", "物品.材料"); item["name"] = "航海图"; item["iconId"] = ItemStore.Text(icon, "id"); _itemStudio.Store.Save("items", item);
        page.SetDeleted(true); Require(store.Document.Entries.Single(e => e.Id == picture.Id).Deleted && File.Exists(store.Resolve(picture.File)) && _itemStudio.Store.Find("items", ItemStore.Text(item, "id")) != null, "回收站保留原件且不破坏已发布的物品图标");
        var trash = tree.GetRoot()!.GetChildren().Last(); trash.Select(0); tree.EmitSignal(Tree.SignalName.ItemSelected); Require(list.ItemCount == 1, "回收站单独浏览"); page.SetDeleted(false); Require(!store.Document.Entries.Single(e => e.Id == picture.Id).Deleted, "恢复回收站资源");
        Reject(() => store.SaveCategory(folder, "美术", child), "阻止循环分类"); Reject(() => store.DeleteCategory(child), "禁止删除非空分类");
        store.SaveCategory(child, "图像与图标", ""); Require(store.Document.Entries.All(e => e.Category == child), "分类改名和移动保留资源关联");
        string exported = Path.Combine(parent, "导出背景.png"); store.Export(picture.Id, exported); Require(File.ReadAllBytes(exported).SequenceEqual(original), "导出原始字节"); Reject(() => store.Export(picture.Id, store.IndexPath), "禁止导出覆盖资源库"); Reject(() => store.Resolve("../外部.png"), "阻止资源目录逃逸");
        Reject(() => { using var duplicate = new ResourceStore(_game!); }, "资源库独占锁");
        int filesBefore = Directory.GetFiles(store.Root, "*", SearchOption.AllDirectories).Length; string extra = Path.Combine(parent, "新资源.txt"); File.WriteAllText(extra, "独立的批量导入回滚检查。");
        Reject(() => store.Import([extra, Path.Combine(parent, "不存在的图片.png")], child), "批量导入失败不发布部分资源"); Require(store.Document.Entries.Count == 3 && Directory.GetFiles(store.Root, "*", SearchOption.AllDirectories).Length == filesBefore, "失败导入清理本批文件");
        page.Refresh(); page.Select(picture.Id); description.Text += "\n未保存资料"; description.EmitSignal(TextEdit.SignalName.TextChanged); File.AppendAllText(store.IndexPath, "\n"); Require(!page.Save() && page.Dirty, "外部索引冲突保留资料草稿"); store.Reload();
        ShowPage("layout"); var guard = page.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title == "保存资源资料修改？"); Require(guard.Visible && _page == "resources", "切页保护草稿"); guard.Hide(); guard.EmitSignal(ConfirmationDialog.SignalName.Canceled); Require(page.Dirty, "取消切页保留草稿");
        RequestOpenGame(second); Require(guard.Visible && _game!.DirectoryPath == first, "切项目保护草稿"); guard.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        Require(_game!.DirectoryPath == second && page.Store!.Document.Entries.Count == 0, "保存后切换空白项目并按需创建目录"); OpenGame(first); ShowPage("resources");
        store = page.Store!; Require(store.Document.Entries.Count == 3 && store.Document.Entries.Single(e => e.Id == picture.Id).Description.Contains("未保存资料") && store.Document.Categories.Any(c => c.Id == child && c.Name == "图像与图标"), "重新打开恢复资源、分类和资料");
        var textFile = store.Document.Entries.Single(e => e.OriginalName.EndsWith(".txt")); File.Delete(store.Resolve(textFile.File)); page.Select(textFile.Id); Require(controls.OfType<Label>().Any(l => l.Text.Contains("原始文件缺失")), "缺失文件清晰提示且不崩溃");
        store.Import([note], child); Require(File.Exists(store.Resolve(textFile.File)) && store.Document.Entries.Count == 3 && store.Document.Entries.Any(e => e.Id == textFile.Id), "重新导入补回缺失文件且标识不变");
        ResourceDocument.Parse(store.Document.Json()); Reject(() => ResourceDocument.Parse("{}"), "损坏索引不当作空白数据覆盖");
        page.Select(picture.Id); page.Refresh();
        if (visual)
        {
            GetWindow().Size = new Vector2I(1180, 760); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(page.GetGlobalRect().End.X <= GetViewportRect().End.X + 1 && page.GetGlobalRect().End.Y <= GetViewportRect().End.Y + 1 && preview.Texture != null && list.Size.X >= 265, "小窗口原生资源界面布局与预览");
            RenderingServer.ForceDraw(); string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); using var screenshot = GetViewport().GetTexture().GetImage(); screenshot.SavePng(Path.Combine(output, "资源管理.png"));
        }
        GD.Print("PASS：资源批量导入 / 原件保真与去重 / 多级分类 / 缩略图与预览 / 搜索与类型筛选 / 资料编辑 / 回收站 / 物品图标衔接 / 导出 / 锁与外部冲突 / 保存重开 / 项目隔离。临时目录：" + parent);
    }

}
