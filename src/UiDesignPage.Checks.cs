using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>以临时 UI 数据验证关键编辑流程，不运行无关功能测试。</summary>
public partial class UiDesignPage
{
    /// <summary>验证绘制、图像属性、层级世界变换、预设独立性和持久化。</summary>
    public async Task CheckUiDesign(bool visual, string output, GameProject project)
    {
        // 仅在关键行为失败时抛出明确中文原因。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("UI 设计验证失败：" + message); }
        var doc = Session.Document!; var screen = new UiDesignScreen { Name = "冒险者资料" }; doc.Screens.Add(screen); Canvas.ScreenId = screen.Id; Session.Commit(); Refresh(); Canvas.Fit();
        // 通过真实视口输入走完整的拖画与松键捕获流程。
        void Mouse(Vector2 local, bool pressed, MouseButton button = MouseButton.Left, bool shift = false)
        {
            var at = Canvas.GetGlobalTransformWithCanvas() * local;
            GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0, ShiftPressed = shift }, true);
        }
        void Motion(Vector2 local)
        {
            var at = Canvas.GetGlobalTransformWithCanvas() * local;
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, true);
        }
        Canvas.SetTool("rect"); Mouse(Canvas.ToScreen(new Vector2(5.4f, 1.7f)), true); Motion(Canvas.ToScreen(new Vector2(13.8f, 8.7f))); Mouse(Canvas.ToScreen(new Vector2(13.8f, 8.7f)), false);
        Require(screen.Nodes.Count == 1 && Canvas.Selection.Count == 1 && !Canvas.Interacting, "拖画后自动选择并结束鼠标捕获");
        var panel = screen.Nodes.Single(); Require(Math.Abs(panel.Width - 8.4) < .02, "矩形拖画尺寸");
        _name.Text = "资料底板"; _name.EmitSignal(LineEdit.SignalName.TextSubmitted, _name.Text); _numbers["opacity"].Value = .96;
        Require(panel.Name == "资料底板" && Math.Abs(panel.Opacity - .96) < .001, "新画控件的属性立即可编辑");
        var visualNode = Canvas.GetChild<Node2D>(0).GetChild(0);
        var before = UiDesignEditing.World(screen.Nodes, panel).Origin; var atCenter = Canvas.ToScreen(before + new Vector2(2, 2));
        Canvas.SetTool("select"); Mouse(atCenter, true); Motion(atCenter + new Vector2(16, 10)); Mouse(atCenter + new Vector2(16, 10), false);
        Require(ReferenceEquals(visualNode, Canvas.GetChild<Node2D>(0).GetChild(0)), "拖动复用正式图像节点");
        Require(UiDesignEditing.World(screen.Nodes, panel).Origin.DistanceTo(before) > .1f, "实际输入可移动控件");
        History(false); screen = Canvas.Screen!; panel = screen.Nodes.Single(); Require(UiDesignEditing.World(screen.Nodes, panel).Origin.DistanceTo(before) < .01f, "一次撤销恢复整个拖动");
        History(true); screen = Canvas.Screen!; panel = screen.Nodes.Single(); Require(UiDesignEditing.World(screen.Nodes, panel).Origin.DistanceTo(before) > .1f, "重做恢复拖动");
        Canvas.SetTool("polygon");
        foreach (var p in new[] { new Vector2(1, 1), new Vector2(3, 1), new Vector2(2, 3) }) { Mouse(Canvas.ToScreen(p), true); Mouse(Canvas.ToScreen(p), false); }
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Enter, Pressed = true }, true);
        Require(SelectedNode() is { Kind: "polygon", Points.Count: 3 } && !Canvas.Interacting, "多边形逐点绘制与 Enter 完成");
        var polygon = SelectedNode()!; _pointIndex.Select(0); LoadPoint(); _pointX.Value = .30;
        Require(Math.Abs(polygon.Points[0][0] * polygon.Width - .30) < .001, "多边形顶点米制属性编辑"); DeleteSelection();
        // 生成透明图片并复制到临时项目；源文件删除后仍可读取。
        string imagePath = Path.Combine(output, "临时头像.png");
        using (var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8)) { image.Fill(new Color("5aa8db")); image.SavePng(imagePath); }
        string relative = Session.ImportAsset(imagePath, false); File.Delete(imagePath); Require(File.Exists(Session.ResolveAsset(relative)) && Canvas.Assets.Texture(relative) != null, "图片素材复制进项目，不依赖源文件");
        string fontPath = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Fonts), "arial.ttf");
        if (File.Exists(fontPath)) { screen.Font = Session.ImportAsset(fontPath, true); Require(Canvas.Assets.Font(screen.Font).GetFontName().Length > 0, "项目内字体可直接读取"); }
        panel.X = 5.4; panel.Y = 1.7; panel.Fill = "#ffffffff";
        var portrait = new UiDesignNode { Kind = "image", Name = "角色头像", X = 6, Y = 2.4, Width = 2.1, Height = 2.1, Image = relative, Fill = "#ffffffff" };
        var title = new UiDesignNode { Kind = "text", Name = "角色姓名", X = 8.5, Y = 2.5, Width = 4.5, Height = .6, Text = "ADVENTURER", Alignment = 0, FontSize = 32, TextColor = "#246aa0ff", Rotation = 8 };
        var detail = new UiDesignNode { Kind = "text", Name = "角色介绍", X = 6, Y = 5.1, Width = 7.1, Height = 1.4, Text = "LEVEL 24  /  WIND MAGE\nHealth  850   ·   Mana  240", FontSize = 24, Alignment = 0 };
        var button = new UiDesignNode { Kind = "button", Name = "确认按钮", X = 6, Y = 7, Width = 7.1, Height = .9, Text = "CONFIRM", FontSize = 26, Fill = "#398fd2ff", TextColor = "#ffffffff" };
        screen.Nodes.AddRange(new[] { portrait, title, detail, button });
        var titleWorld = UiDesignEditing.World(screen.Nodes, title); UiDesignEditing.Reparent(screen.Nodes, title, panel.Id);
        Require(UiDesignEditing.World(screen.Nodes, title).Origin.DistanceTo(titleWorld.Origin) < .001f && Math.Abs(UiDesignEditing.World(screen.Nodes, title).Rotation - titleWorld.Rotation) < .001f, "设置父级保留位置和旋转");
        bool cycle = false; try { UiDesignEditing.Reparent(screen.Nodes, panel, title.Id); } catch (InvalidOperationException) { cycle = true; } Require(cycle, "禁止循环父子层级");
        Session.Commit(); Canvas.Select(new[] { panel.Id, portrait.Id, detail.Id, button.Id }); GroupSelection(); var group = SelectedNode()!;
        Require(group.Kind == "group" && UiDesignEditing.Subtree(screen.Nodes, group.Id).Count == 6, "组合包含选中根和原有嵌套子控件");
        var childBefore = UiDesignEditing.World(screen.Nodes, title).Origin; double groupX = group.X, childX = title.X; _numbers["x"].Value = groupX + .50;
        Require(UiDesignEditing.World(screen.Nodes, title).Origin.DistanceTo(childBefore + new Vector2(.50f, 0)) < .001 && title.X == childX, "移动组合时子控件随动且不改局部坐标"); _numbers["x"].Value = groupX;
        var preset = UiDesignEditing.MakePreset(screen, group, "角色资料卡"); doc = Session.Document!; doc.Presets.Add(preset); Session.Commit();
        var second = new UiDesignScreen { Name = "队伍界面" }; doc.Screens.Add(second); var firstInstance = UiDesignEditing.Instantiate(second, preset, new Vector2(1, 1)); var secondInstance = UiDesignEditing.Instantiate(second, preset, new Vector2(10, 1));
        var firstText = UiDesignEditing.Subtree(second.Nodes, firstInstance.Id).First(n => n.Kind == "text"); firstText.Text = "Independent";
        Require(second.Nodes.Select(n => n.Id).Distinct().Count() == second.Nodes.Count && preset.Nodes.All(n => n.Text != "Independent") && UiDesignEditing.Subtree(second.Nodes, secondInstance.Id).All(n => n.Text != "Independent"), "跨界面插入预设生成独立标识和样式");
        Require(preset.Nodes.Where(n => n.Kind == "text").All(n => n.Font == screen.Font), "预设固化继承字体");
        Session.Commit(); Refresh(); Canvas.Fit(); Require(Save() && !Session.Dirty, "保存全部界面和共享预设");
        string saved = Session.Document!.Json(); UiDesignDocument.Parse(saved); using (var conflict = new UiDesignSession()) { bool locked = false; try { conflict.Open(project); } catch (IOException) { locked = true; } Require(locked, "UI 侧车锁禁止重复编辑"); }
        panel.Name = "未保存变更"; Session.Commit(); bool continued = false; Guard(() => continued = true); Require(_unsaved.Visible && !continued, "切页保护未保存修改");
        _unsaved.EmitSignal(ConfirmationDialog.SignalName.CustomAction, "discard"); Require(continued && !Session.Dirty && Session.Document!.Json() == saved, "丢弃确认恢复完整保存点");
        File.AppendAllText(Session.Path, " "); bool external = false; try { Session.Save(); } catch (IOException) { external = true; } Require(external, "检测外部修改，不覆盖磁盘"); Session.Discard();
        var reopened = new UiDesignSession(); Session.Dispose(); reopened.Open(project); Bind(reopened, project.Name);
        Require(Session.Document!.Json() == saved && Session.Document.Screens.Count == 2 && Session.Document.Presets.Count == 1, "保存重开保持所有层级、素材与预设");
        Canvas.ScreenId = Session.Document.Screens[0].Id; Refresh(); Canvas.Fit();
        Canvas.Select(new[] { Canvas.Screen!.Nodes.First(n => n.Kind == "image").Id });
        if (visual)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); RenderingServer.ForceDraw();
            using (var screenshot = GetViewport().GetTexture().GetImage()) screenshot.SavePng(Path.Combine(output, "UI设计页面.png"));
            string exported = Path.Combine(output, "UI设计导出.png"); await ExportPng(exported);
            using var png = Image.LoadFromFile(exported); Require(png.GetWidth() == 1920 && png.GetHeight() == 1080, "PNG 设计分辨率");
            Require(png.GetPixel(600, 300).B > .5, "PNG 包含控件图像");
            GD.Print("PASS：UI 原生页面渲染 / 正式图片与字体 / 1920 × 1080 PNG 导出");
        }
    }
}
