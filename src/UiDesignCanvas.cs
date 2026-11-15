using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>独立 UI 绘制画布，复用控件节点，辅助选择和草稿与正式图像分开绘制。</summary>
public partial class UiDesignCanvas : Control
{
    /// <summary>项目 UI 会话。</summary>
    public UiDesignSession Session { get; set; } = null!;
    /// <summary>当前界面标识。</summary>
    public string ScreenId { get; set; } = "";
    /// <summary>当前界面。</summary>
    public UiDesignScreen? Screen => Session.Document?.Screens.FirstOrDefault(s => s.Id == ScreenId);
    /// <summary>选中控件稳定标识，可按 Shift 多选。</summary>
    public HashSet<string> Selection { get; } = new();
    /// <summary>当前绘制工具。</summary>
    public string Tool { get; private set; } = "select";
    /// <summary>是否显示网格。</summary>
    public bool Grid { get; set; } = true;
    /// <summary>是否按十分之一米吸附。</summary>
    public bool Snap { get; set; } = true;
    /// <summary>预览时隐藏编辑辅助。</summary>
    public bool Preview { get; set; }
    /// <summary>是否有未完成图形或拖动。</summary>
    public bool Interacting => _operation != "" || _polygon.Count > 0;
    /// <summary>文档提交后的刷新事件。</summary>
    public event Action? Changed;
    /// <summary>选中集合改变后的刷新事件。</summary>
    public event Action? SelectionChanged;
    /// <summary>状态和素材错误提示。</summary>
    public event Action<string>? Message;
    /// <summary>画布每米对应的屏幕像素数。</summary>
    public float Zoom { get; private set; } = 40;
    /// <summary>图像共享缓存。</summary>
    public UiDesignAssets Assets { get; } = new();
    /// <summary>画布原点。</summary>
    private Vector2 _origin = new(40, 40);
    /// <summary>所有正式控件的容器。</summary>
    private Node2D _visualRoot = null!;
    /// <summary>按稳定标识复用的图像节点。</summary>
    private readonly Dictionary<string, UiDesignVisual> _visuals = new();
    /// <summary>覆盖在正式图像上方的辅助绘制层。</summary>
    private UiDesignOverlay _overlay = null!;
    /// <summary>当前交互类型。</summary>
    private string _operation = "";
    /// <summary>交互起点屏幕坐标。</summary>
    private Vector2 _start;
    /// <summary>绘制起点米制坐标。</summary>
    private Vector2 _anchor;
    /// <summary>最近的米制指针坐标。</summary>
    private Vector2 _pointer;
    /// <summary>交互前的控件快照，仅在松键时登记一次历史。</summary>
    private readonly Dictionary<string, UiDesignNode> _before = new();
    /// <summary>当前矩形拖画草稿。</summary>
    private Rect2 _draft;
    /// <summary>多边形草稿顶点。</summary>
    private readonly List<Vector2> _polygon = new();
    /// <summary>正在拖动的角点或多边形顶点。</summary>
    private int _handle = -1;

    /// <summary>建立正式与辅助绘制层，并监听窗口失焦。</summary>
    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All; MouseDefaultCursorShape = CursorShape.Cross; ClipContents = true; CustomMinimumSize = new Vector2(300, 240);
        _visualRoot = new Node2D(); AddChild(_visualRoot); _overlay = new UiDesignOverlay { Canvas = this }; AddChild(_overlay);
        GetWindow().FocusExited += LoseFocus; Assets.Session = Session; Assets.Message = text => Message?.Invoke(text);
        Resized += Redraw; Sync();
    }
    /// <summary>移除窗口监听。</summary>
    public override void _ExitTree() { GetWindow().FocusExited -= LoseFocus; }
    /// <summary>失焦时取消尚未完成的交互，避免鼠标状态残留。</summary>
    private void LoseFocus() { if (_operation != "") Cancel(); }
    /// <summary>世界米制坐标转换为画布局部屏幕坐标。</summary>
    public Vector2 ToScreen(Vector2 world) => _origin + world * Zoom;
    /// <summary>画布局部屏幕坐标转换为米制坐标。</summary>
    public Vector2 ToWorld(Vector2 screen) => (screen - _origin) / Zoom;
    /// <summary>按当前设置执行两位小数和网格吸附。</summary>
    private Vector2 Snapped(Vector2 point) => new((float)Math.Round(point.X / (Snap ? .1 : .01)) * (Snap ? .1f : .01f), (float)Math.Round(point.Y / (Snap ? .1 : .01)) * (Snap ? .1f : .01f));
    /// <summary>重绘背景和辅助层，正式图像保持绘制缓存。</summary>
    public void Redraw() { if (_visualRoot != null) { _visualRoot.Position = _origin; _visualRoot.Scale = Vector2.One * Zoom; } QueueRedraw(); _overlay?.QueueRedraw(); }
    /// <summary>按父子顺序遍历绘制，整个子树位于其父级相同的层次。</summary>
    public static IEnumerable<UiDesignNode> PaintOrder(List<UiDesignNode> nodes, string parent = "")
    { foreach (var node in nodes.Where(n => n.ParentId == parent)) { yield return node; foreach (var child in PaintOrder(nodes, node.Id)) yield return child; } }
    /// <summary>同步变更的节点和世界变换，鼠标移动不销毁重建正式图像。</summary>
    public void Sync()
    {
        if (_visualRoot == null) return; Assets.Session = Session; var nodes = Screen?.Nodes ?? new(); var valid = nodes.Select(n => n.Id).ToHashSet(); Selection.RemoveWhere(id => !valid.Contains(id));
        foreach (string id in _visuals.Keys.Where(id => !valid.Contains(id)).ToArray()) { var visual = _visuals[id]; _visualRoot.RemoveChild(visual); visual.QueueFree(); _visuals.Remove(id); }
        int index = 0;
        foreach (var node in PaintOrder(nodes))
        {
            if (!_visuals.TryGetValue(node.Id, out var visual)) { visual = new UiDesignVisual(); _visuals[node.Id] = visual; _visualRoot.AddChild(visual); }
            _visualRoot.MoveChild(visual, index++); visual.Transform = UiDesignEditing.World(nodes, node);
            double alpha = node.Opacity; bool visible = node.Visible;
            for (var parent = nodes.FirstOrDefault(n => n.Id == node.ParentId); parent != null; parent = nodes.FirstOrDefault(n => n.Id == parent.ParentId)) { alpha *= parent.Opacity; visible &= parent.Visible; }
            visual.Visible = visible; visual.Modulate = new Color(1, 1, 1, (float)alpha); visual.Configure(node, Assets, Screen?.Font ?? "");
        }
        Redraw();
    }
    /// <summary>切换工具前取消临时绘制。</summary>
    public void SetTool(string tool) { Cancel(); Tool = tool; GrabFocus(); Redraw(); }
    /// <summary>通过层级树选择控件。</summary>
    public void Select(IEnumerable<string> ids) { Cancel(); Selection.Clear(); Selection.UnionWith(ids); SelectionChanged?.Invoke(); Redraw(); }
    /// <summary>适配当前界面画布。</summary>
    public void Fit()
    {
        if (Screen is not { } screen) { Redraw(); return; }
        Zoom = Math.Clamp(Math.Min((Size.X - 60) / (float)screen.Width, (Size.Y - 60) / (float)screen.Height), .1f, 2000);
        _origin = (Size - new Vector2((float)screen.Width, (float)screen.Height) * Zoom) / 2; Redraw();
    }
    /// <summary>以指定屏幕位置为中心缩放。</summary>
    public void ZoomAt(float factor, Vector2 at) { var world = ToWorld(at); Zoom = Math.Clamp(Zoom * factor, .1f, 2000); _origin = at - world * Zoom; Redraw(); }
    /// <summary>绘制背景及网格，网格密度随缩放调整。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("dce5f0")); if (Screen is not { } s) return;
        var rect = new Rect2(ToScreen(Vector2.Zero), new Vector2((float)s.Width, (float)s.Height) * Zoom);
        DrawRect(rect, new Color(s.BackgroundColor)); if (Assets.Texture(s.BackgroundImage) is { } texture) UiDesignVisual.PaintImage(this, texture, rect, s.BackgroundFit, Colors.White);
        if (Grid && !Preview)
        {
            double step = .1; while (step * Zoom < 16) step *= 10;
            double x0 = Math.Max(0, Math.Ceiling(ToWorld(Vector2.Zero).X / step) * step), x1 = Math.Min(s.Width, ToWorld(Size).X);
            double y0 = Math.Max(0, Math.Ceiling(ToWorld(Vector2.Zero).Y / step) * step), y1 = Math.Min(s.Height, ToWorld(Size).Y);
            var color = new Color(.3f, .5f, .7f, .17f);
            for (double x = x0; x <= x1; x += step) DrawLine(ToScreen(new Vector2((float)x, 0)), ToScreen(new Vector2((float)x, (float)s.Height)), color);
            for (double y = y0; y <= y1; y += step) DrawLine(ToScreen(new Vector2(0, (float)y)), ToScreen(new Vector2((float)s.Width, (float)y)), color);
        }
        DrawRect(rect, new Color("8babc8"), false, 1);
    }
    /// <summary>绘制显眼红色手柄、选框及未提交草稿。</summary>
    public void DrawOverlay(CanvasItem overlay)
    {
        if (Preview || Screen is not { } screen) return;
        foreach (var n in screen.Nodes.Where(n => Selection.Contains(n.Id)))
        {
            var corners = UiDesignEditing.Corners(screen.Nodes, n).Select(ToScreen).ToArray(); overlay.DrawPolyline(corners.Concat(new[] { corners[0] }).ToArray(), new Color("ed3c47"), 1.5f, true);
            foreach (var p in Handles(n)) overlay.DrawRect(new Rect2(p - Vector2.One * 4, Vector2.One * 8), new Color("ff2639"));
        }
        if (_operation == "draw") overlay.DrawRect(new Rect2(ToScreen(_draft.Position), _draft.Size * Zoom), new Color("ed3c47"), false, 2);
        if (_polygon.Count > 0)
        {
            overlay.DrawPolyline(_polygon.Concat(new[] { _pointer }).Select(ToScreen).ToArray(), new Color("ed3c47"), 2, true);
            foreach (var p in _polygon) overlay.DrawCircle(ToScreen(p), 4, new Color("ff2639"));
        }
    }
    /// <summary>返回选中对象的可拖动屏幕手柄。</summary>
    private Vector2[] Handles(UiDesignNode node)
    {
        if (Screen == null) return Array.Empty<Vector2>(); var t = UiDesignEditing.World(Screen.Nodes, node);
        return node.Kind == "polygon" ? node.Points.Select(p => ToScreen(t * new Vector2((float)(p[0] * node.Width), (float)(p[1] * node.Height)))).ToArray() : UiDesignEditing.Corners(Screen.Nodes, node).Select(ToScreen).ToArray();
    }
    /// <summary>按实际形状和层级从顶向下拾取，不选择隐藏或锁定的子树。</summary>
    private UiDesignNode? Hit(Vector2 world)
    {
        if (Screen == null) return null;
        foreach (var n in PaintOrder(Screen.Nodes).Reverse())
        {
            if (!Available(n)) continue;
            var point = UiDesignEditing.World(Screen.Nodes, n).AffineInverse() * world; var size = new Vector2((float)n.Width, (float)n.Height);
            bool hit = new Rect2(Vector2.Zero, size).HasPoint(point);
            if (n.Kind == "ellipse") hit = ((point - size / 2) / (size / 2)).LengthSquared() <= 1;
            if (n.Kind == "polygon") hit = Geometry2D.IsPointInPolygon(point, n.Points.Select(p => new Vector2((float)(p[0] * n.Width), (float)(p[1] * n.Height))).ToArray());
            if (n.Kind == "line") hit = Geometry2D.GetClosestPointToSegment(point, Vector2.Zero, size).DistanceTo(point) <= Math.Max((float)n.StrokeWidth / 2, 6 / Zoom);
            if (hit) return n;
        }
        return null;
    }
    /// <summary>父级的隐藏和锁定同样限制子控件画布操作。</summary>
    private bool Available(UiDesignNode node)
    {
        if (Screen == null) return false;
        for (UiDesignNode? n = node; n != null; n = Screen.Nodes.FirstOrDefault(p => p.Id == n.ParentId)) if (!n.Visible || n.Locked) return false;
        return true;
    }
    /// <summary>处理画布内开始的绘制、选择、缩放和平移。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (Screen == null || input is not InputEventMouseButton mouse || !mouse.Pressed) return;
        if (mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) { ZoomAt(mouse.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1 / 1.15f, mouse.Position); AcceptEvent(); return; }
        if (mouse.ButtonIndex == MouseButton.Middle) { _operation = "pan"; _start = mouse.Position; GrabFocus(); AcceptEvent(); return; }
        if (Preview) return;
        if (mouse.ButtonIndex == MouseButton.Right) { Cancel(); AcceptEvent(); return; }
        if (mouse.ButtonIndex != MouseButton.Left) return;
        GrabFocus(); _start = mouse.Position; _anchor = Snapped(ToWorld(mouse.Position)); _pointer = _anchor;
        if (Tool == "polygon")
        {
            if (mouse.DoubleClick) { FinishPolygon(); AcceptEvent(); return; }
            if (_polygon.Count == 0 || _polygon[^1].DistanceTo(_anchor) >= .01f) _polygon.Add(_anchor); Redraw(); AcceptEvent(); return;
        }
        if (Tool != "select") { _operation = "draw"; _draft = new Rect2(_anchor, Vector2.Zero); AcceptEvent(); return; }
        var selected = Selection.Count == 1 ? Screen.Nodes.FirstOrDefault(n => Selection.Contains(n.Id)) : null;
        _handle = selected != null && Available(selected) ? Array.FindIndex(Handles(selected), p => p.DistanceTo(mouse.Position) <= 8) : -1;
        var hit = _handle >= 0 ? selected : Hit(ToWorld(mouse.Position));
        if (hit == null) { Selection.Clear(); SelectionChanged?.Invoke(); Redraw(); return; }
        if (_handle < 0)
        {
            if (mouse.ShiftPressed) { if (!Selection.Add(hit.Id)) Selection.Remove(hit.Id); SelectionChanged?.Invoke(); Redraw(); return; }
            if (!Selection.Contains(hit.Id)) { Selection.Clear(); Selection.Add(hit.Id); SelectionChanged?.Invoke(); }
        }
        _before.Clear(); foreach (var n in UiDesignEditing.Roots(Screen.Nodes, Selection).Where(Available)) _before[n.Id] = n.Clone();
        if (_before.Count > 0) _operation = _handle >= 0 ? "resize" : "move"; Redraw(); AcceptEvent();
    }
    /// <summary>跨越画布边界仍跟踪拖动与松键，保证一次操作只提交一次历史。</summary>
    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree()) return;
        if (input is InputEventKey { Pressed: true, Echo: false } key && HasFocus())
        {
            if (key.Keycode == Key.Escape) { Cancel(); GetViewport().SetInputAsHandled(); }
            else if (key.Keycode == Key.Enter && _polygon.Count > 0) { FinishPolygon(); GetViewport().SetInputAsHandled(); }
        }
        if (input is InputEventMouseMotion motion)
        {
            var at = GetGlobalTransformWithCanvas().AffineInverse() * motion.Position; _pointer = Snapped(ToWorld(at));
            if (_operation == "pan") { _origin += at - _start; _start = at; Redraw(); GetViewport().SetInputAsHandled(); }
            else if (_operation != "") { UpdateDrag(at); GetViewport().SetInputAsHandled(); }
            else if (_polygon.Count > 0) Redraw();
        }
        if (input is InputEventMouseButton { Pressed: false } button && _operation != "" && ((button.ButtonIndex == MouseButton.Middle && _operation == "pan") || (button.ButtonIndex == MouseButton.Left && _operation != "pan")))
        {
            var at = GetGlobalTransformWithCanvas().AffineInverse() * button.Position; if (_operation != "pan") UpdateDrag(at);
            Finish(); GetViewport().SetInputAsHandled();
        }
    }
    /// <summary>只修改受拖动控件的变换或几何属性，不提交中间历史。</summary>
    private void UpdateDrag(Vector2 at)
    {
        if (Screen == null) return;
        var point = Snapped(ToWorld(at)); _pointer = point;
        if (_operation == "draw") { _draft = new Rect2(_anchor.Min(point), (_anchor - point).Abs()); Redraw(); return; }
        foreach (var pair in _before)
        {
            var n = Screen.Nodes.FirstOrDefault(n => n.Id == pair.Key); if (n == null) continue; var old = pair.Value;
            if (_operation == "move")
            {
                var delta = point - _anchor; var parent = Screen.Nodes.FirstOrDefault(n => n.Id == old.ParentId);
                if (parent != null) delta = UiDesignEditing.World(Screen.Nodes, parent).BasisXformInv(delta);
                n.X = old.X + delta.X; n.Y = old.Y + delta.Y;
            }
            else if (_operation == "resize")
            {
                var oldWorld = UiDesignEditing.World(Screen.Nodes, old); var local = oldWorld.AffineInverse() * point;
                if (n.Kind == "polygon")
                {
                    n.Points[_handle] = new[] { Math.Clamp(local.X / old.Width, 0, 1), Math.Clamp(local.Y / old.Height, 0, 1) };
                }
                else
                {
                    float left = _handle is 0 or 3 ? Math.Min(local.X, (float)old.Width - .01f) : 0;
                    float top = _handle is 0 or 1 ? Math.Min(local.Y, (float)old.Height - .01f) : 0;
                    float right = _handle is 1 or 2 ? Math.Max(.01f, local.X) : (float)old.Width;
                    float bottom = _handle is 2 or 3 ? Math.Max(.01f, local.Y) : (float)old.Height;
                    var offset = new Transform2D(Mathf.DegToRad((float)old.Rotation), Vector2.Zero).BasisXform(new Vector2(left, top));
                    n.X = old.X + offset.X; n.Y = old.Y + offset.Y; n.Width = Math.Max(.01, right - left); n.Height = Math.Max(.01, bottom - top);
                }
            }
        }
        Sync();
    }
    /// <summary>完成当前拖画或变换，随后刷新属性和历史。</summary>
    public void Finish()
    {
        if (_operation == "draw" && Screen != null)
        {
            var size = _draft.Size; if (size.Length() < .01) size = Tool == "text" ? new Vector2(3.2f, .6f) : Tool == "line" ? new Vector2(3.2f, .01f) : new Vector2(3.2f, 1.2f);
            size = size.Max(Vector2.One * .01f);
            var node = new UiDesignNode { Kind = Tool, Name = UiDesignEditing.KindName(Tool), X = _draft.Position.X, Y = _draft.Position.Y, Width = size.X, Height = size.Y, Fill = Tool == "image" ? "#ffffffff" : "#dbeaffff", Text = Tool == "button" ? "按钮" : "文字" };
            // 反向绘制直线时以旋转保留起点和方向。
            if (Tool == "line") { var delta = _pointer - _anchor; node.X = _anchor.X; node.Y = _anchor.Y; if (delta.Length() > .01f) { node.Width = delta.Length(); node.Height = .01; node.Rotation = Mathf.RadToDeg(delta.Angle() - new Vector2((float)node.Width, .01f).Angle()); } }
            Screen.Nodes.Add(node); Selection.Clear(); Selection.Add(node.Id); Tool = "select";
        }
        bool commit = _operation is "draw" or "move" or "resize"; _operation = ""; _before.Clear(); _handle = -1;
        if (commit) { Session.Commit(); Sync(); Changed?.Invoke(); SelectionChanged?.Invoke(); } Redraw();
    }
    /// <summary>将多边形草稿转换为一个可缩放控件。</summary>
    public void FinishPolygon()
    {
        if (Screen == null || _polygon.Count < 3) { Message?.Invoke("多边形至少需要三个顶点；Enter 完成，Esc 取消。"); return; }
        if (Geometry2D.TriangulatePolygon(_polygon.ToArray()).Length == 0) { Message?.Invoke("多边形无法填充，请避免自交或共线顶点。"); return; }
        var min = _polygon.Aggregate((a, b) => a.Min(b)); var max = _polygon.Aggregate((a, b) => a.Max(b)); var size = (max - min).Max(Vector2.One * .01f);
        var node = new UiDesignNode { Kind = "polygon", Name = "多边形", X = min.X, Y = min.Y, Width = size.X, Height = size.Y, Points = _polygon.Select(p => new[] { (double)((p.X - min.X) / size.X), (double)((p.Y - min.Y) / size.Y) }).ToList() };
        Screen.Nodes.Add(node); _polygon.Clear(); Selection.Clear(); Selection.Add(node.Id); Tool = "select"; Session.Commit(); Sync(); Changed?.Invoke(); SelectionChanged?.Invoke();
    }
    /// <summary>取消临时图形或恢复拖动前数据，不影响已完成编辑。</summary>
    public void Cancel()
    {
        if (Screen != null) foreach (var pair in _before)
        {
            var node = Screen.Nodes.FirstOrDefault(n => n.Id == pair.Key); if (node == null) continue; var old = pair.Value;
            node.X = old.X; node.Y = old.Y; node.Width = old.Width; node.Height = old.Height; node.Points = old.Points.Select(p => p.ToArray()).ToList();
        }
        _operation = ""; _before.Clear(); _polygon.Clear(); _handle = -1; Sync();
    }
}

/// <summary>正式控件上方的选择辅助层。</summary>
public partial class UiDesignOverlay : Node2D
{
    /// <summary>所属 UI 画布。</summary>
    public UiDesignCanvas Canvas { get; set; } = null!;
    /// <summary>重绘不写入文档的临时辅助。</summary>
    public override void _Draw() => Canvas.DrawOverlay(this);
}
