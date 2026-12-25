using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>使用真实画布和属性控件检查节点图的主要操作。</summary>
public partial class DesignTreePage
{
    /// <summary>检查面板贴边、引脚索引和连线恢复，按需截取实际工作区。</summary>
    internal async Task CheckNativeInteraction(bool visual)
    {
        // 统一报告具体失败步骤。
        void Require(bool value, string step) { if (!value) throw new InvalidOperationException("节点图验证失败：" + step); }
        // 输入中文并提交一次历史。
        void Rename(string hint, string text)
        {
            var edit = _fields.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single(e => e.PlaceholderText == hint);
            edit.Text = text; edit.EmitSignal(LineEdit.SignalName.TextChanged, text); edit.EmitSignal(LineEdit.SignalName.TextSubmitted, text);
        }
        // 读写两侧的实际数量框。
        SpinBox Count(int side) => _fields.GetChildren().OfType<HBoxContainer>().SelectMany(row => row.GetChildren().OfType<SpinBox>()).ElementAt(side);
        // 向工作区发送左键按下或释放。
        void Mouse(Vector2 pos, bool pressed) => GetViewport().PushInput(new InputEventMouseButton { Position = pos, GlobalPosition = pos, ButtonIndex = MouseButton.Left, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, true);
        // 等待原生容器重新计算节点和引脚位置。
        async Task Layout()
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Layout();
        var doc = Session.Document!; var a = doc.Nodes.Single(); var first = _visuals[a.Id];
        var point = first.GlobalPosition + new Vector2(40, 16) * _graph.Zoom;
        Mouse(point, true); Mouse(point, false);
        Require(_selected == a.Id && first.Selected, "点击选中节点");
        Rename("节点名称", "检查通行证");
        Count(1).Value = 2;
        Rename("输入引脚 1 名称", "到达城门"); Rename("输出引脚 1 名称", "有效"); Rename("输出引脚 2 名称", "无效");
        var color = _fields.FindChildren("*", "ColorPickerButton", true, false).OfType<ColorPickerButton>().Single();
        color.Color = new Color("354fa9"); color.EmitSignal(ColorPickerButton.SignalName.ColorChanged, color.Color); color.EmitSignal(ColorPickerButton.SignalName.PopupClosed);
        Require(first.Title == a.Title && a.Color == "#354FA9" && first.GetOutputPortCount() == 2, "面板更名、选色和引脚数量");
        var b = doc.Add(360, 40); b.Title = "进入海港"; b.Color = "#197A65"; b.Inputs[0] = "放行"; b.Outputs.Clear();
        var c = doc.Add(360, 190); c.Title = "补办通行证"; c.Color = "#AD5720"; c.Inputs = ["主动申请", "检查未通过"]; c.Outputs.Clear();
        doc.Connect(a.Id, 0, b.Id, 0); Edited(); Arrange(); await Layout();
        var target = _visuals[c.Id];
        var from = first.GlobalPosition + first.GetOutputPortPosition(1);
        var to = target.GlobalPosition + target.GetInputPortPosition(1);
        Mouse(from, true);
        GetViewport().PushInput(new InputEventMouseMotion { Position = to, GlobalPosition = to, Relative = to - from, ButtonMask = MouseButtonMask.Left }, true);
        Mouse(to, false);
        var edge = new DesignTreeEdge(a.Id, 1, c.Id, 1);
        Require(doc.Edges.Contains(edge), "从第二个输出拖到第二个输入");
        SelectNode(a.Id); Rename("输出引脚 2 名称", "已过期");
        Count(1).Value = 1;
        Require(first.GetOutputPortCount() == 1 && doc.Edges.Single().To == b.Id, "仅移除末尾引脚的连线");
        History(false); doc = Session.Document!;
        Require(doc.Edges.Contains(edge) && doc.Nodes[0].Outputs[1] == "已过期", "撤销同时恢复引脚名称与连线");
        target.Selected = true; CopyNodes(); PasteNodes();
        Require(doc.Nodes.Count == 5 && doc.Edges.Count == 3 && doc.Edges.Last().Input == 1, "复制所选节点和内部连线");
        DeleteSelected(); SelectNode(a.Id); Arrange(); await Layout();
        Require(doc.Nodes.Count == 3 && doc.Edges.Count == 2, "多选删除");
        var inspector = _details.GetParent<Control>();
        Require(Math.Abs(_graph.GetGlobalRect().End.X - inspector.GlobalPosition.X) <= 1 && inspector.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "属性面板紧贴画布右侧");
        if (visual)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output);
            using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, "节点图.png"));
        }
    }
}
