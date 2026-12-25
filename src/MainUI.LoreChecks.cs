using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>人物设计和背景设定的集中验证，仅使用临时游戏项目。</summary>
public partial class MainUI
{
    /// <summary>验证原生文本输入、多级分类、历史、保存、保护提示及项目隔离。</summary>
    private async Task CheckLore(bool visual)
    {
        // 失败时报告具体功能，避免静默通过。
        void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException("设定资料验证失败：" + message); }
        // 验证非法分类和文件冲突确实被拒绝。
        void Reject(Action action, string message) { bool rejected = false; try { action(); } catch (Exception error) when (error is IOException or InvalidDataException or System.Text.Json.JsonException) { rejected = true; } Require(rejected, message); }
        // 遍历真实控件，验证输入信号而非直接替换模型字段。
        IEnumerable<Node> Descendants(Node node) { foreach (var child in node.GetChildren()) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
        string parent = Path.Combine(Path.GetTempPath(), "Lore-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海风设定集"), second = GameProject.Create(parent, "空白设定集");
        // 模拟已有项目尚未增加两个功能目录的情况。
        Directory.Delete(Path.Combine(second, "人物设计")); Directory.Delete(Path.Combine(second, "背景设定"));
        OpenGame(first); Require(_game?.DirectoryPath == first, "项目打开成功");
        foreach (var (id, page) in new[] { ("characters", _characterStudio), ("background", _backgroundStudio) })
        {
            ShowPage(id); var session = page.Session;
            Require(session.Document!.Entries.Count == 0 && session.Document.Categories.Count == 0 && !page.Dirty, id + "空白初始化");
            var root = page.CreateCategory(id == "characters" ? "城镇居民" : "世界观", "")!; var child = page.CreateCategory("海滨新城", root.Id)!;
            Reject(() => page.CreateCategory("海滨新城", root.Id), "拒绝同级重名分类");
            var entry = page.CreateEntry()!; string entryId = entry.Id;
            Require(entry.Category == child.Id, "在选中的子分类中新建条目");
            var controls = Descendants(page).ToArray();
            var name = controls.OfType<LineEdit>().Single(c => c.Name == "资料名称"); var role = controls.OfType<LineEdit>().Single(c => c.Name == "人物类型");
            var gender = controls.OfType<LineEdit>().Single(c => c.Name == "人物性别");
            Require(gender.IsVisibleInTree() == (id == "characters") && entry.Gender == "", "性别仅人物设计显示且默认留空");
            var summary = controls.OfType<LineEdit>().Single(c => c.Name == "资料简介"); var description = controls.OfType<TextEdit>().Single(c => c.Name == "资料正文");
            name.Text = id == "characters" ? "港口向导" : "潮汐魔法"; name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text);
            role.Text = "NPC / 向导"; role.EmitSignal(LineEdit.SignalName.TextChanged, role.Text);
            string genderText = id == "characters" ? "自定义性别" : "";
            gender.Text = genderText; gender.EmitSignal(LineEdit.SignalName.TextChanged, gender.Text);
            summary.Text = "海风与日常生活"; summary.EmitSignal(LineEdit.SignalName.TextChanged, summary.Text);
            string body = id == "characters" ? "年轻的港口向导。\n性格开朗，熟悉海滨新城。\n与灯塔守卫一同引导旅人。" : "潮汐魔法源自海风与月相。\n居民以微光为航船指路。\n规则：每日仅可引导三次潮流。";
            description.Text = body; description.EmitSignal(TextEdit.SignalName.TextChanged);
            Require(page.Dirty && session.Document.Entries.Single().Description == body, "尚未失焦的多行文本写入草稿");
            Require(page.Save() && !page.Dirty, "未失焦输入正确保存");
            var saved = LoreDocument.Parse(File.ReadAllText(session.Path), id); Require(saved.Entries.Single().Name == name.Text && saved.Entries.Single().Description == body, "中文名称和换行正文写入磁盘");
            Require(saved.Entries.Single().Gender == genderText, "手动输入性别写入磁盘");
            page.Duplicate(); var copy = session.Document.Entries.Last(); Require(copy.Id != entryId && copy.Description == body && copy.Gender == genderText, "复制条目保留正文并使用新标识");
            var tree = controls.OfType<Tree>().Single();
            // 通过实际鼠标事件切换，覆盖编辑框失焦和树选择信号的执行顺序。
            async Task ClickItem(string target)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var item = tree.GetRoot()!;
                while (item.GetMetadata(0).AsString() != target) item = item.GetNextInTree() ?? throw new InvalidOperationException("找不到待点击的设定条目。");
                tree.ScrollToItem(item);
                var rect = tree.GetItemAreaRect(item); var position = tree.GetGlobalTransform() * new Vector2(rect.Position.X + 60, rect.GetCenter().Y);
                GetViewport().PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true }, true);
                GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = false }, true);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            description.GrabFocus(); description.Text = "副本专用正文"; description.EmitSignal(TextEdit.SignalName.TextChanged);
            await ClickItem(entryId); Require(name.Text == entry.Name && description.Text == body && tree.GetSelected()?.GetMetadata(0).AsString() == entryId, "编辑框失焦后单击原条目切换正文");
            await ClickItem(copy.Id); Require(description.Text == "副本专用正文", "单击副本恢复其独立草稿");
            await ClickItem(child.Id); Require(!description.IsVisibleInTree(), "单击分类显示分类提示");
            await ClickItem(copy.Id); Require(description.IsVisibleInTree() && description.Text == "副本专用正文", "从分类单击条目恢复编辑区");
            page.MoveSelected(""); Require(copy.Category == "", "条目移回根目录");
            page.Delete(); page.History(false); Require(session.Document.Entries.Any(e => e.Id == copy.Id), "删除条目可撤销恢复"); page.History(true); Require(!session.Document.Entries.Any(e => e.Id == copy.Id), "删除条目可重做");
            page.Select(root.Id); Reject(() => page.MoveSelected(child.Id), "拒绝循环分类"); Reject(page.Delete, "拒绝删除非空分类");
            page.Select(child.Id); page.MoveSelected(""); Require(session.Document.Categories.Single(c => c.Id == child.Id).Parent == "" && session.Document.Entries.Single().Category == child.Id, "移动整个分类保留条目归属");
            var rename = controls.OfType<Button>().Single(b => b.Text == "重命名"); rename.EmitSignal(BaseButton.SignalName.Pressed);
            var naming = page.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title == "重命名分类"); naming.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "海港"; naming.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
            Require(session.Document.Categories.Single(c => c.Id == child.Id).Name == "海港", "分类重命名保留稳定标识");
            var search = controls.OfType<LineEdit>().Single(c => c.Name == "资料搜索");
            if (id == "characters")
            {
                search.Text = genderText; search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
                Require(tree.GetRoot()!.GetFirstChild()?.GetFirstChild()?.GetMetadata(0).AsString() == entryId, "按自定义性别搜索人物");
            }
            search.Text = "找不到的资料"; search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text); Require(tree.GetRoot()!.GetFirstChild() == null, "全文搜索无匹配");
            search.Text = id == "characters" ? "灯塔守卫" : "月相"; search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text); Require(tree.GetRoot()!.GetFirstChild()?.GetFirstChild()?.GetMetadata(0).AsString() == entryId, "正文搜索保留祖先分类");
            search.Text = ""; search.EmitSignal(LineEdit.SignalName.TextChanged, ""); page.Select(entryId); Require(page.Save(), "分类操作保存");
            using (var locked = new LoreSession()) Reject(() => locked.Open(_game!, id), "侧车锁阻止重复编辑");
            File.AppendAllText(session.Path, "\n"); description.Text += "\n外部冲突草稿"; description.EmitSignal(TextEdit.SignalName.TextChanged); Require(!page.Save() && page.Dirty && session.Document.Entries.Single().Description.Contains("外部冲突草稿"), "外部修改拒绝覆盖且草稿保留"); session.Discard(); page.Select(entryId);
            description.Text += "\n尚未保存"; description.EmitSignal(TextEdit.SignalName.TextChanged); ShowPage("layout");
            var guard = page.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title.StartsWith("保存")); Require(guard.Visible && _page == id, "切页前保护文本草稿"); guard.Hide(); guard.EmitSignal(ConfirmationDialog.SignalName.Canceled); Require(page.Dirty && _page == id, "取消切页保留草稿");
            RequestOpenGame(second); Require(guard.Visible && _game!.DirectoryPath == first, "切项目保护文本草稿"); guard.Hide(); guard.EmitSignal(ConfirmationDialog.SignalName.CustomAction, "discard");
            Require(_game!.DirectoryPath == second && page.Session.Document!.Entries.Count == 0, "放弃后切换到独立空白项目");
            OpenGame(first); ShowPage(id); Require(page.Session.Document!.Entries.Single().Id == entryId && page.Session.Document.Entries.Single().Description == body && page.Session.Document.Categories.Any(c => c.Id == child.Id && c.Name == "海港"), "重开恢复正文、分类和稳定标识");
            Require(page.Session.Document.Entries.Single().Gender == genderText, "重开项目保留性别");
            if (visual)
            {
                GetWindow().Size = new Vector2I(1180, 760); page.Select(entryId);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(page.GetGlobalRect().End.X <= GetViewportRect().End.X + 1 && page.GetGlobalRect().End.Y <= GetViewportRect().End.Y + 1 && description.Size.Y >= 200, "小窗口文本编辑区保持可用");
                RenderingServer.ForceDraw();
                string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, LoreDocument.Label(id) + ".png"));
            }
        }
        // 旧资料缺少可选性别字段时仍能打开。
        var legacy = new LoreDocument { Entries = new() { new LoreEntry() } };
        Require(LoreDocument.Parse(legacy.Json().Replace("\"gender\": \"\",", ""), "characters").Entries.Single().Gender == "", "旧资料兼容空性别");
        // 文件解析拒绝错误的父分类和功能类型。
        var invalid = new LoreDocument(); invalid.Categories.Add(new LoreCategory { Id = "a", Parent = "a" }); Reject(() => LoreDocument.Parse(invalid.Json(), "characters"), "损坏分类不加载");
        Reject(() => LoreDocument.Parse(_characterStudio.Session.Document!.Json(), "background"), "两个功能文件不会混用");
        Reject(() => LoreDocument.Parse("{}", "characters"), "缺少必需字段的文件不会作为空白数据覆盖");
        GD.Print("PASS：人物设计 / 背景设定 / 原生文本编辑 / 多级分类增改移删 / 全文搜索 / 复制与历史 / 原子保存重开 / 锁与外部冲突 / 切页与切项目保护 / 项目隔离。临时目录：" + parent);
    }
}
