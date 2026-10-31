using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时游戏项目中验证故事时间线，不访问用户的正式项目。</summary>
public partial class MainUI
{
    /// <summary>检查日期纪年、原生卡片、拖动、历史、锁、保存冲突和项目切换。</summary>
    private async Task CheckTimeline(bool visual)
    {
        // 所有测试数据均写入临时游戏项目。
        void Require(bool ok, string text) { if (!ok) throw new InvalidOperationException("时间线验证失败：" + text); }
        // 验证无效日期和文件冲突不会被静默接受。
        void Reject(Action action, string text) { bool rejected = false; try { action(); } catch (Exception error) when (error is IOException or InvalidDataException) { rejected = true; } Require(rejected, text); }
        string parent = Path.Combine(Path.GetTempPath(), "Timeline-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海滨编年史"), second = GameProject.Create(parent, "空白故事"); OpenGame(first); ShowPage("timeline");
        var page = _timelineStudio; var session = page.Session; var canvas = page.Canvas; var doc = session.Document!;
        Require(doc.Entries.Count == 0 && !session.Dirty, "新项目时间线为空白且独立");
        var ancient = page.Create("era", -10)!; ancient.Name = "潮汐时代"; doc.SetDates(ancient, -10, 0); ancient.Description = "沿海聚落建立，航海与魔法开始融入居民生活。";
        var modern = page.Create("era", 0)!; modern.Name = "新港时代"; doc.SetDates(modern, 0, 20); modern.Description = "海港新城开放，商人与冒险者在此相聚。"; modern.Color = "9bd5b4";
        var point = page.Create("point", -5)!; point.Name = "第一座灯塔"; point.Description = "灯塔在海岸点亮，船队第一次安全穿过迷雾。";
        var period = page.Create("period", -2)!; period.Name = "新城建设"; doc.SetDates(period, -2, 6); period.Description = "石板主路与港口商铺逐步完工，居民迁入新城。"; period.CardOffset = 280;
        canvas.CommitEdit();
        Require(doc.Year(-5) == "纪年前 5.00 年" && doc.EraYear(-5) == "潮汐时代 6.00 年" && doc.EraYear(0) == "新港时代 1.00 年" && doc.EraYear(20) == "未划分时代", "负年、时代首年与相邻时代边界");
        Require(doc.Dates(period).Contains("潮汐时代") && doc.Dates(period).Contains("新港时代"), "跨时代时间段显示两端纪年");
        Reject(() => doc.SetDates(modern, -1, 10), "拒绝重叠时代"); Reject(() => doc.SetDates(period, 6, -2), "拒绝反向区间");
        Require(period.Start == -2 && modern.Start == 0, "非法编辑保留原日期");
        canvas.Home(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // 原生卡片控件直接修改名称和日期，并保留稳定标识。
        var card = canvas.GetChildren().OfType<TimelineCard>().Single(c => c.EntryId == point.Id);
        var fields = card.GetChild<VBoxContainer>(0); var name = fields.GetChildren().OfType<LineEdit>().Single(); name.Text = "灯塔启明"; name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text); name.EmitSignal(Control.SignalName.FocusExited);
        var date = fields.GetChildren().OfType<HBoxContainer>().First().GetChildren().OfType<SpinBox>().Single(); date.Value = -4;
        Require(point.Name == "灯塔启明" && point.Start == -4 && point.End == -4, "卡片名称与年份回写文档");
        // 通过原生输入路径拖动日期，不依赖桌面屏幕控制。
        void Drag(Vector2 from, Vector2 to, bool cancel = false)
        {
            canvas._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from });
            canvas._Input(new InputEventMouseMotion { Position = canvas.GetGlobalTransformWithCanvas() * to });
            if (cancel) canvas._Input(new InputEventKey { Pressed = true, Keycode = Key.Escape });
            else canvas._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
        }
        var atZero = page.Create("point", 0)!; canvas.Home(); Drag(new Vector2(canvas.X(0), 358), new Vector2(canvas.X(0) + 56, 358));
        Require(atZero.Start == 2 && doc.ZeroYear == 0, "位于零年的事件箭头与零点手柄可分别拖动"); doc.Entries.Remove(atZero); canvas.CommitEdit();
        Drag(new Vector2(canvas.X(point.Start), 358), new Vector2(canvas.X(point.Start) + 56, 358));
        Require(point.Start == -2 && point.End == -2, $"拖动箭头按基本刻度调整年份（实际 {point.Start}, {point.End}；比例 {canvas.X(1) - canvas.X(0)}）");
        page.History(false); Require(session.Document!.Entries.Single(e => e.Id == point.Id).Start == -4, "一次拖动只需一次撤销"); page.History(true);
        doc = session.Document!; point = doc.Entries.Single(e => e.Id == point.Id); period = doc.Entries.Single(e => e.Id == period.Id);
        Drag(new Vector2(canvas.X(period.End), 395), new Vector2(canvas.X(period.End) + 56, 395)); Require(period.End == 8, "拖动括号右端修改结束年份");
        Drag(new Vector2(canvas.X(period.Start), 395), new Vector2(canvas.X(period.Start) - 28, 395)); Require(period.Start == -3, "拖动括号左端修改开始年份");
        double x = canvas.X(point.Start); Drag(new Vector2(canvas.X(0), 346), new Vector2(canvas.X(0) + 84, 346));
        Require(doc.ZeroYear == 3 && Math.Abs(canvas.X(point.Start) - x) < .01 && doc.Year(point.Start) == "纪年前 5.00 年", "拖动零点只改变纪年标注，事件位置间隔保持");
        Drag(new Vector2(canvas.X(doc.ZeroYear), 346), new Vector2(canvas.X(doc.ZeroYear) + 56, 346), true); Require(doc.ZeroYear == 3, "Esc 完整取消拖动");
        var era = doc.Entries.Single(e => e.Id == modern.Id); Drag(new Vector2(canvas.X(era.End), 318), new Vector2(canvas.X(era.End) + 28, 318)); Require(era.End == 21, "时代轴端点可拖动");
        double before = point.Start; Drag(new Vector2(25, 70), new Vector2(80, 85)); Require(point.Start == before, "左键平移不修改日期");
        canvas.Home(); double anchorYear = canvas.YearAt(300); canvas.Zoom(1.2, 300); Require(Math.Abs(canvas.YearAt(300) - anchorYear) < .000001, "缩放保持指针日期不动");
        // 卡片拖动只改变排版，稳定标识及事件日期保持不变。
        double offset = point.CardOffset, oldDate = point.Start; var pointer = canvas.GetLocalMousePosition(); canvas.BeginCardDrag(point.Id);
        canvas._Input(new InputEventMouseMotion { Position = canvas.GetGlobalTransformWithCanvas() * (pointer + new Vector2(50, 25)) }); canvas.FinishDrag();
        Require(point.CardOffset == offset + 50 && point.Start == oldDate && canvas.GetChildren().OfType<TimelineCard>().Single(c => c.EntryId == point.Id) == card, "拖动卡片复用控件且不改变日期");
        // 原生年份输入仍在编辑状态时保存，也必须写入刚键入的内容。
        canvas.Select(point.Id, true); date.GetLineEdit().GrabFocus(); date.GetLineEdit().Text = "-7.25";
        Require(page.Save() && !session.Dirty, "原子保存完成");
        Require(point.Start == -4.25 && point.End == -4.25, "保存时提交尚未失焦的小数年份");
        using (var locked = new TimelineSession()) Reject(() => locked.Open(_game!), "时间线侧车锁阻止重复编辑");
        File.AppendAllText(session.Path, "\n"); Reject(session.Save, "外部修改拒绝覆盖"); session.Discard();
        doc = session.Document!; doc.Entries[0].Description += "未保存"; session.Commit(); ShowPage("layout");
        var guard = page.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title == "保存时间线修改？"); Require(guard.Visible && _page == "timeline", "切页保护未保存修改"); guard.Hide(); guard.EmitSignal(ConfirmationDialog.SignalName.Canceled); session.Discard();
        OpenGame(second); Require(page.Session.Document!.Entries.Count == 0, "切换项目不带入其他项目的时间线");
        OpenGame(first); ShowPage("timeline"); doc = page.Session.Document!; Require(doc.Entries.Count == 4 && doc.ZeroYear == 3 && doc.Entries.Any(e => e.Id == point.Id && e.Name == "灯塔启明"), "重新打开恢复稳定标识、日期和文本");
        if (visual)
        {
            // 使用宽屏原生布局同时检查上下两类卡片与独立时代轴。
            GetWindow().Size = new Vector2I(1680, 1050); page.Canvas.Fit();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); page.Canvas.Fit();
            Require(page.Canvas.Size.X > 500 && page.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "页面在工作区内正确布局");
            var eraCard = page.Canvas.GetChildren().OfType<TimelineCard>().First(c => page.Canvas.Entry(c.EntryId)!.Kind == "era");
            Require(eraCard.Position.Y + eraCard.Size.Y < 350 - 44, "时代卡片不遮挡彩色轴线和手柄");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); using var screenshot = GetViewport().GetTexture().GetImage(); screenshot.SavePng(Path.Combine(output, "时间线.png"));
        }
        GD.Print("PASS：时间线 / 原生卡片 / 零点与点段时代拖动 / 纪年前与跨时代纪年 / 历史 / 锁与外部冲突 / 保存重开 / 切页保护 / 项目隔离。临时目录：" + parent);
    }
}
