using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>通过真实视口事件验证关卡画布，覆盖控件遮挡、捕获和属性同步。</summary>
public partial class MainUI
{
    /// <summary>只操作验证进程的内存文档，不打开或改写用户关卡。</summary>
    internal async Task CheckLevelInteractions(bool visual)
    {
        // 使用真实事件分发，避免直接调用 _GuiInput 绕过浮层遮挡。
        // 断言失败时报告具体交互，便于定位事件分发问题。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("画布交互验证失败：" + message); }
        // 等待容器完成原生布局。
        async Task Settle() { for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        MouseButtonMask mask = 0;
        // 将画布局部坐标转换到真实视口并维护鼠标按键组合。
        void MouseButtonAt(Vector2 local, MouseButton button, bool pressed, bool doubleClick = false)
        {
            var flag = button == MouseButton.Left ? MouseButtonMask.Left : button == MouseButton.Middle ? MouseButtonMask.Middle : button == MouseButton.Right ? MouseButtonMask.Right : (MouseButtonMask)0;
            mask = pressed ? mask | flag : mask & ~flag;
            var at = _canvas.GetGlobalTransformWithCanvas() * local;
            GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, ButtonMask = mask, Pressed = pressed, DoubleClick = doubleClick }, true);
        }
        // 发送一次完整点击，允许模拟操作系统识别的快速双击。
        void Click(Vector2 local, MouseButton button = MouseButton.Left, bool doubleClick = false)
        { MouseButtonAt(local, button, true, doubleClick); MouseButtonAt(local, button, false); }
        // 发送视口移动，覆盖画布外松键和跨控件拖动。
        void Move(Vector2 local, Vector2 relative)
        {
            var at = _canvas.GetGlobalTransformWithCanvas() * local;
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = relative, ButtonMask = mask }, true);
        }
        // 重置本验证进程中的内存文档，不产生磁盘业务数据。
        void ResetDocument()
        { _canvas.Cancel(); _canvas.Select(-1); _session.Reset(new LevelDocument()); _canvas.Sync(); _canvas.Fit(); Refresh(); }

        ShowPage("layout"); _layoutEditor.Visible = true; await Settle(); ResetDocument();
        var overlays = _canvas.GetParent().GetChildren().OfType<HBoxContainer>().Single();
        var spacer = overlays.GetChildren().OfType<Control>().Single(control => control.GetType() == typeof(Control));
        Require(spacer.Size.X > 10, "浮层空白区域没有完成布局");
        var gap = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * spacer.GetGlobalRect().GetCenter();
        _canvas.SetTool("polygon");
        Click(gap); Click(gap + new Vector2(24, 6), doubleClick: true); Click(new Vector2(gap.X + 10, _canvas.Size.Y * .5f));
        Require(_canvas.Draft.Points.Count == 3 && _session.Document.Objects.Count == 0, "浮层空白应透传点击，快速第二次点击也必须落点");
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Enter, Pressed = true }, true);
        Require(!_canvas.HasDraft && _canvas.Selected == 0 && _objects.IsSelected(0) && _selectionTitle.Text.StartsWith("对象属性"), "完成后立即选中新对象并刷新细节");
        _name.Text = "刚绘制的多边形"; _name.EmitSignal(LineEdit.SignalName.TextSubmitted, _name.Text);
        _width.Value = .47;
        Require(_session.Document.Objects[0].Name == "刚绘制的多边形" && Math.Abs(_session.Document.Objects[0].Width - .47) < 1e-8 && Math.Abs(_canvas.Style.Width - .47) > 1e-8, "细节修改必须作用于刚画好的对象");

        var originBefore = _canvas.Screen(Vector2.Zero); var pan = new Vector2(32, -100);
        MouseButtonAt(gap, MouseButton.Middle, true); Move(gap + pan, pan); MouseButtonAt(gap + pan, MouseButton.Middle, false);
        Require(!_canvas.IsInteracting && _canvas.Screen(Vector2.Zero).DistanceTo(originBefore + pan) < .01f, "从浮层空白中键平移并在画布外松键");
        Move(gap, -pan); Require(_canvas.Screen(Vector2.Zero).DistanceTo(originBefore + pan) < .01f, "松键后移动不能继续拖动画布");
        MouseButtonAt(gap, MouseButton.Middle, true); GetWindow().EmitSignal(Window.SignalName.FocusExited);
        Require(!_canvas.IsInteracting, "窗口失焦必须清除中键状态"); MouseButtonAt(gap, MouseButton.Middle, false);

        _canvas.SetTool("select");
        var polygon = _session.Document.Objects[0];
        var center = polygon.Points.Select(p => _canvas.Screen(new Vector2((float)p[0], (float)p[1]))).Aggregate(Vector2.Zero, (sum, point) => sum + point) / polygon.Points.Count;
        Click(center); Require(_canvas.Selected == 0 && !_canvas.IsInteracting, "多边形内部应能选中，单击后结束捕获");
        var beforeMove = _session.Document.Json(); var first = polygon.Points[0].ToArray();
        var outside = new Vector2(_canvas.Size.X + 35, center.Y + 40); var delta = outside - center;
        MouseButtonAt(center, MouseButton.Left, true); Move(outside, delta); MouseButtonAt(outside, MouseButton.Left, false);
        Require(!_canvas.IsInteracting && Math.Abs(_session.Document.Objects[0].Points[0][0] - first[0] - delta.X / _canvas.Zoom) < .001, "跨入细节面板的对象拖动与松键");
        _canvas.History(false); Require(_session.Document.Json() == beforeMove, "完整拖动只占一次撤销");
        _canvas.History(true); _canvas.Select(0);
        var moved = _session.Document.Json(); Move(center, -delta); Require(_session.Document.Json() == moved, "对象松键后不能继续移动");

        // 展开设置后，中间空白区域仍然允许绘制；实际输入控件保持可交互。
        var gridCard = overlays.GetChildren().OfType<PanelContainer>().Last();
        var expand = gridCard.GetChild<VBoxContainer>(0).GetChild<HBoxContainer>(0).GetChildren().OfType<Button>().Single();
        var expandAt = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * expand.GetGlobalRect().GetCenter();
        Click(expandAt); await Settle(); Require(_gridStep.IsVisibleInTree(), "网格设置展开按钮必须响应点击");
        ResetDocument(); _canvas.SetTool("polygon");
        gap = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * spacer.GetGlobalRect().GetCenter();
        Click(gap); Require(_canvas.Draft.Points.Count == 1, "展开设置后的空白区域应允许落点"); _canvas.Cancel();
        var gridToggle = _checks[0].Check; bool gridBefore = _session.Document.Settings.Grid;
        var toggleAt = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * gridToggle.GetGlobalRect().GetCenter();
        Click(toggleAt); Require(_session.Document.Settings.Grid != gridBefore && !_canvas.HasDraft, "网格开关接收点击且不向下误画节点"); Click(toggleAt);
        _gridStep.Value = 1.37; Require(Math.Abs(_session.Document.Settings.GridStep - 1.37) < 1e-8, "网格间距控件立即写入文档");
        Click(expandAt); await Settle();
        var sample = _canvas.Size / 2;
        MouseButtonAt(sample, MouseButton.Middle, true); Move(sample + new Vector2(.37f, .63f), new Vector2(.37f, .63f)); MouseButtonAt(sample, MouseButton.Middle, false);
        Click(sample, MouseButton.WheelDown); await Settle();
        var grid = _canvas.GetChildren().OfType<LevelGrid>().Single(); var material = (ShaderMaterial)grid.Material;
        float spacing = material.GetShaderParameter("spacing_px").AsSingle();
        Require(Math.Abs(spacing - _canvas.Zoom * 1.37) < .0001, "缩放必须保留设置的网格间距，不得乘十替换");

        if (visual)
        {
            // 低功耗模式静止后不再提交帧，显式绘制一次再读取像素。
            RenderingServer.ForceDraw();
            using var screen = GetViewport().GetTexture().GetImage();
            var transform = _canvas.GetGlobalTransformWithCanvas(); var origin = _canvas.Screen(Vector2.Zero);
            int line = (int)Math.Round((_canvas.Size.X / 2 - origin.X) / spacing);
            float x = origin.X + line * spacing; int visibleRows = 0, totalRows = 0;
            for (int y = 120; y < _canvas.Size.Y - 20; y++)
            {
                var at = transform * new Vector2(x, y); var background = UiTheme.Color("input"); float contrast = 0;
                for (int offset = 0; offset <= 1; offset++)
                {
                    var pixel = screen.GetPixel((int)Math.Floor(at.X) + offset, (int)at.Y);
                    contrast = Math.Max(contrast, Math.Abs(pixel.R - background.R) + Math.Abs(pixel.G - background.G) + Math.Abs(pixel.B - background.B));
                }
                if (contrast > .03f) visibleRows++; totalRows++;
            }
            Require(totalRows > 100 && visibleRows > totalRows * .98, "亚像素平移和缩放后的网格线应连续可见");
            string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); screen.SavePng(Path.Combine(output, "关卡网格与交互.png"));
        }
        ResetDocument();
        GD.Print("PASS：真实视口浮层穿透 / 快速多边形落点 / 新对象细节编辑 / 中键跨边界与失焦 / 对象跨控件拖动及一次撤销 / 网格设置与固定间距" + (visual ? " / 连续网格像素检查" : ""));
    }
}
