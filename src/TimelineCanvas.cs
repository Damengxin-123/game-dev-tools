using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>背景故事时间轴，复用原生卡片并分离拖动预览与历史提交。</summary>
public partial class TimelineCanvas : Control
{
    /// <summary>当前编辑会话。</summary>
    public TimelineSession Session { get; set; } = null!;
    /// <summary>当前文档。</summary>
    public TimelineDocument? Document => Session.Document;
    /// <summary>当前选中条目。</summary>
    public string Selected { get; private set; } = "";
    /// <summary>提交完成通知。</summary>
    public event Action? Changed;
    /// <summary>只更新未保存提示，不重建列表。</summary>
    public event Action? DraftChanged;
    /// <summary>选择变化通知。</summary>
    public event Action<string>? SelectionChanged;
    /// <summary>画布右键创建请求，参数为绝对故事年及画布位置。</summary>
    public event Action<double, Vector2>? ContextRequested;
    /// <summary>向页面报告操作提示。</summary>
    public event Action<string>? Message;
    /// <summary>复用的原生内容卡片。</summary>
    private readonly Dictionary<string, TimelineCard> _cards = new();
    /// <summary>视口中绝对故事零年的横坐标。</summary>
    private double _panX = 160;
    /// <summary>基础轴线的视口纵坐标。</summary>
    private float _axisY = 350;
    /// <summary>每个故事年的像素数。</summary>
    private double _scale = 28;
    /// <summary>当前拖动类型。</summary>
    private string _drag = "";
    /// <summary>当前拖动条目标识。</summary>
    private string _dragId = "";
    /// <summary>开始拖动的指针位置。</summary>
    private Vector2 _dragMouse;
    /// <summary>拖动前的卡片与日期数据。</summary>
    private double _oldStart, _oldEnd, _oldOffset, _oldY, _oldZero, _oldPan;
    /// <summary>拖动前的轴线高度。</summary>
    private float _oldAxis;
    /// <summary>本次拖动的约束提示。</summary>
    private string _dragError = "";
    /// <summary>显眼的红色交互控制柄。</summary>
    private static readonly Color HandleColor = new("ef343f");

    /// <summary>初始化原生画布，不启用逐帧处理。</summary>
    public override void _Ready()
    { ClipContents = true; MouseFilter = MouseFilterEnum.Stop; CustomMinimumSize = new Vector2(320, 350); Resized += LayoutCards; }

    /// <summary>根据稳定标识读取最新条目，避免历史恢复后的悬空引用。</summary>
    public TimelineEntry? Entry(string id) => Document?.Entries.FirstOrDefault(e => e.Id == id);
    /// <summary>将绝对故事年映射为局部横坐标。</summary>
    public float X(double year) => (float)(_panX + year * _scale);
    /// <summary>将局部横坐标映射为绝对故事年。</summary>
    public double YearAt(float x) => (x - _panX) / _scale;
    /// <summary>按当前基本刻度吸附，不改变手工输入的精确日期。</summary>
    private double Snap(double year) => Math.Clamp(Math.Round((year - Document!.ZeroYear) / Document.BasicStep) * Document.BasicStep + Document.ZeroYear, -TimelineDocument.Limit, TimelineDocument.Limit);
    /// <summary>返回时间段的几何中心日期。</summary>
    private static double Center(TimelineEntry e) => e.Start + (e.End - e.Start) / 2;
    /// <summary>将草稿变化传递给页面标题。</summary>
    public void NotifyDraft() => DraftChanged?.Invoke();
    /// <summary>显示操作结果。</summary>
    public void ShowMessage(string text) => Message?.Invoke(text);

    /// <summary>同步正式对象增删及内容，鼠标移动不创建或销毁卡片。</summary>
    public void RefreshVisuals(string? changedId = null)
    {
        var ids = Document?.Entries.Select(e => e.Id).ToHashSet() ?? new();
        foreach (string id in _cards.Keys.Where(id => !ids.Contains(id)).ToArray()) { RemoveChild(_cards[id]); _cards[id].QueueFree(); _cards.Remove(id); }
        foreach (string id in ids)
        {
            if (!_cards.ContainsKey(id)) { var card = new TimelineCard { Canvas = this, EntryId = id }; _cards[id] = card; card.Resized += LayoutCards; AddChild(card); }
            if (changedId == null || changedId == id) _cards[id].Sync();
        }
        LayoutCards();
    }

    /// <summary>平移缩放只更新缓存卡片位置；卡片字号保持可读。</summary>
    private void LayoutCards()
    {
        foreach (var (id, card) in _cards)
            if (Entry(id) is { } e) { card.Position = new Vector2(X(Center(e)) + (float)e.CardOffset - 135, _axisY + (e.Kind == "era" ? Math.Min((float)e.CardY, -card.Size.Y - 65) : (float)e.CardY)); }
        QueueRedraw();
    }

    /// <summary>切换项目时清除选择与视口状态。</summary>
    public void ResetView() { CancelDrag(); Selected = ""; _panX = 160; _axisY = 350; _scale = 28; RefreshVisuals(); }

    /// <summary>聚焦列表中的条目，卡片和日期手柄同时进入视口。</summary>
    public void Select(string id, bool focus = false)
    {
        Selected = id;
        if (focus && Entry(id) is { } e)
        {
            _panX = Size.X * .5 - (Center(e) * _scale + e.CardOffset);
            _axisY = e.Kind == "era" ? Math.Max(470, (float)-e.CardY + 20) : 90;
        }
        if (_cards.TryGetValue(id, out var card)) MoveChild(card, GetChildCount() - 1);
        RefreshVisuals(); SelectionChanged?.Invoke(id);
    }

    /// <summary>返回纪年零点并恢复默认比例。</summary>
    public void Home() { FinishDrag(); _scale = 28; _panX = 160 - (Document?.ZeroYear ?? 0) * _scale; _axisY = HomeHeight(); LayoutCards(); }

    /// <summary>为展开中的时代卡片预留高度，避免返回零点后盖住时代轴。</summary>
    private float HomeHeight() => Math.Max(350, _cards.Where(p => Entry(p.Key)?.Kind == "era").Select(p => p.Value.Size.Y + 85).DefaultIfEmpty(350).Max());

    /// <summary>以给定指针为中心缩放时间，不改写日期和卡片尺寸。</summary>
    public void Zoom(double factor, float anchor)
    { double year = YearAt(anchor); _scale = Math.Clamp(_scale * factor, .00001, 2000); _panX = anchor - year * _scale; LayoutCards(); }

    /// <summary>显示全部条目及纪年零点，纵向内容可用左键继续平移。</summary>
    public void Fit()
    {
        if (Document == null) return; FinishDrag();
        double min = Document.Entries.Select(e => e.Start).Append(Document.ZeroYear).Min(), max = Document.Entries.Select(e => e.End).Append(Document.ZeroYear).Max();
        _scale = Math.Clamp((Size.X - 340) / Math.Max(20, max - min), .00001, 100); _panX = 170 - min * _scale; _axisY = HomeHeight(); LayoutCards();
    }

    /// <summary>刷新预览并在操作结束后提交一次历史。</summary>
    public void CommitEdit() { Session.Commit(); RefreshVisuals(); Changed?.Invoke(); }

    /// <summary>保存和切页前先提交原生控件内的输入。</summary>
    public void Flush()
    { FinishDrag(); foreach (var card in _cards.Values.ToArray()) card.Flush(); GetViewport().GuiGetFocusOwner()?.ReleaseFocus(); Session.Commit(); }

    /// <summary>开始拖动卡片标题，不改变事件日期。</summary>
    public void BeginCardDrag(string id) { Flush(); Select(id); BeginDrag("card", id, GetLocalMousePosition()); }

    /// <summary>记录拖动基线，直到释放鼠标才写入历史。</summary>
    private void BeginDrag(string kind, string id, Vector2 position)
    {
        _drag = kind; _dragId = id; _dragMouse = position; _oldZero = Document!.ZeroYear; _oldPan = _panX; _oldAxis = _axisY; _dragError = "";
        if (Entry(id) is { } e) { _oldStart = e.Start; _oldEnd = e.End; _oldOffset = e.CardOffset; _oldY = e.CardY; }
    }

    /// <summary>优先命中零点和选中对象，随后命中其他可拖动的红色手柄。</summary>
    private (string Kind, string Id) Hit(Vector2 p)
    {
        if (Math.Abs(p.X - X(Document!.ZeroYear)) < 12 && Math.Abs(p.Y - (_axisY - 4)) < 9) return ("zero", "");
        foreach (var e in Document.Entries.OrderByDescending(e => e.Id == Selected))
        {
            float y = e.Kind == "era" ? _axisY - 32 : e.Kind == "period" ? BracketY(e) : _axisY + 8;
            if (e.Kind != "point" && Math.Abs(p.Y - y) < 11)
            {
                if (Math.Abs(p.X - X(e.Start)) < 10) return ("start", e.Id);
                if (Math.Abs(p.X - X(e.End)) < 10) return ("end", e.Id);
            }
            if (Math.Abs(p.X - X(Center(e))) < 12 && (Math.Abs(p.Y - y) < 12 || e.Kind == "period" && Math.Abs(p.Y - y - 19) < 10)) return ("date", e.Id);
            if (e.Kind == "era" && p.Y > _axisY - 44 && p.Y < _axisY - 20 && p.X >= X(e.Start) && p.X <= X(e.End)) return ("date", e.Id);
        }
        return ("pan", "");
    }

    /// <summary>在空白画布左键平移、右键创建，滚轮以指针位置缩放。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (Document == null || input is not InputEventMouseButton button || !button.Pressed) return;
        if (button.ButtonIndex == MouseButton.Right) { Flush(); ContextRequested?.Invoke(Snap(YearAt(button.Position.X)), button.Position); AcceptEvent(); }
        else if (button.ButtonIndex == MouseButton.Left) { Flush(); var hit = Hit(button.Position); if (hit.Id != "") Select(hit.Id); else if (hit.Kind == "pan") Select(""); BeginDrag(hit.Kind, hit.Id, button.Position); AcceptEvent(); }
        else if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) { Zoom(button.ButtonIndex == MouseButton.WheelUp ? 1.2 : 1 / 1.2, button.Position.X); AcceptEvent(); }
    }

    /// <summary>捕获拖动后的移动和释放，指针跨过卡片也保持操作连续。</summary>
    public override void _Input(InputEvent input)
    {
        if (_drag == "") return;
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape }) { CancelDrag(); GetViewport().SetInputAsHandled(); }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }) { FinishDrag(); GetViewport().SetInputAsHandled(); }
        else if (input is InputEventMouseMotion motion) { MoveDrag(GetGlobalTransformWithCanvas().AffineInverse() * motion.Position); GetViewport().SetInputAsHandled(); }
    }

    /// <summary>计算拖动预览，仅更新日期、位置与缓存内容，不提交历史。</summary>
    private void MoveDrag(Vector2 p)
    {
        if (Document == null) return; var delta = p - _dragMouse;
        if (_drag == "pan") { _panX = _oldPan + delta.X; _axisY = _oldAxis + delta.Y; LayoutCards(); return; }
        if (_drag == "zero") { Document.ZeroYear = Math.Clamp(Math.Round((_oldZero + delta.X / _scale) / Document.BasicStep) * Document.BasicStep, -TimelineDocument.Limit, TimelineDocument.Limit); }
        else if (Entry(_dragId) is { } e)
        {
            if (_drag == "card") { e.CardOffset = Math.Clamp(_oldOffset + delta.X, -10000000, 10000000); e.CardY = e.Kind == "era" ? Math.Clamp(_oldY + delta.Y, -10000000, -_cards[e.Id].Size.Y - 65) : Math.Clamp(_oldY + delta.Y, 95, 10000000); LayoutCards(); return; }
            double change = Math.Round(delta.X / _scale / Document.BasicStep) * Document.BasicStep;
            try
            {
                Document.SetDates(e, _drag == "end" ? _oldStart : _oldStart + change, _drag == "start" ? _oldEnd : _oldEnd + change); _dragError = "";
            }
            catch (Exception error) { _dragError = error.Message; }
        }
        RefreshVisuals(_drag == "zero" || Entry(_dragId)?.Kind == "era" ? null : _dragId); NotifyDraft();
    }

    /// <summary>结束拖动后只提交一个历史快照。</summary>
    public void FinishDrag()
    {
        if (_drag == "") return; string kind = _drag; _drag = "";
        if (kind != "pan") CommitEdit(); if (_dragError != "") ShowMessage(_dragError); _dragError = "";
    }

    /// <summary>取消拖动时完整恢复开始前的日期、纪年与卡片布局。</summary>
    private void CancelDrag()
    {
        if (_drag == "" || Document == null) return;
        Document.ZeroYear = _oldZero; _panX = _oldPan; _axisY = _oldAxis;
        if (Entry(_dragId) is { } e) { e.Start = _oldStart; e.End = _oldEnd; e.CardOffset = _oldOffset; e.CardY = _oldY; }
        _drag = ""; RefreshVisuals(); NotifyDraft();
    }

    /// <summary>为不同时间段分配括号高度，减少重叠后仍能独立命中。</summary>
    private float BracketY(TimelineEntry e) => _axisY + 45 + (Document!.Entries.Where(n => n.Kind == "period").ToList().IndexOf(e) % 4) * 14;

    /// <summary>绘制横置大括号，中心向下连接内容卡片。</summary>
    private void DrawBrace(float left, float right, float y, Color color)
    {
        float mid = (left + right) / 2, bend = Math.Min(12, Math.Abs(right - left) / 6);
        var points = new[] { new Vector2(left, y), new Vector2(left, y + 5), new Vector2(left + bend, y + 10), new Vector2(mid - bend, y + 10), new Vector2(mid, y + 19), new Vector2(mid + bend, y + 10), new Vector2(right - bend, y + 10), new Vector2(right, y + 5), new Vector2(right, y) };
        DrawPolyline(points, color, 2, true);
    }

    /// <summary>绘制指向日期的箭头与红色拖动手柄。</summary>
    private void Arrow(Vector2 card, Vector2 target, Color color)
    {
        DrawLine(card, target, color, 1.5f, true); Vector2 dir = (card - target).Normalized(), side = dir.Orthogonal();
        DrawColoredPolygon(new[] { target, target + dir * 10 + side * 4, target + dir * 10 - side * 4 }, color); DrawCircle(target, 5, HandleColor);
    }

    /// <summary>绘制可见范围刻度、独立时代窄轴和点段连接线，自动抑制过密刻度。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), UiTheme.Color("background")); if (Document == null) return;
        var font = GetThemeDefaultFont(); var ink = UiTheme.Color("text");
        // 基本刻度、十倍与百倍刻度逐级增强；缩远后只省略无法分辨的细线。
        double step = Document.BasicStep; while (step * _scale < 7) step *= 10;
        double first = Math.Floor((YearAt(0) - Document.ZeroYear) / step), last = Math.Ceiling((YearAt(Size.X) - Document.ZeroYear) / step);
        double labelRight = -1000;
        for (double i = first; i <= last && i - first < 2000; i++)
        {
            double relative = i * step; float x = X(relative + Document.ZeroYear); bool hundred = Math.Abs(relative / (Document.BasicStep * 100) - Math.Round(relative / (Document.BasicStep * 100))) < .000001, ten = Math.Abs(relative / (Document.BasicStep * 10) - Math.Round(relative / (Document.BasicStep * 10))) < .000001;
            float length = hundred ? 24 : ten ? 16 : 8; var color = UiTheme.Color(hundred ? "text" : "muted");
            DrawLine(new Vector2(x, _axisY), new Vector2(x, _axisY - length), color, hundred ? 3 : ten ? 2 : 1);
            DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), UiTheme.Color(hundred ? "border" : "input"));
            string label = TimelineDocument.Number(relative); float width = font.GetStringSize(label, HorizontalAlignment.Left, -1, 12).X;
            if ((ten || step * _scale > 70 || step > Document.BasicStep) && x - width / 2 > labelRight + 10) { DrawString(font, new Vector2(x - width / 2, _axisY + 28), label, fontSize: 12, modulate: ink); labelRight = x + width / 2; }
        }
        DrawLine(new Vector2(0, _axisY), new Vector2(Size.X, _axisY), ink, 10);
        foreach (var e in Document.Entries)
        {
            float start = X(e.Start), end = X(e.End), center = X(Center(e)); var color = e.Kind == "era" ? new Color(e.Color) : UiTheme.Color("muted");
            if (!_cards.TryGetValue(e.Id, out var card)) continue;
            var anchor = new Vector2(card.Position.X + card.Size.X / 2, e.Kind == "era" ? card.Position.Y + card.Size.Y : card.Position.Y);
            if (e.Kind == "era")
            {
                // 限制绘制坐标，远离视口的长时代不会产生巨大图元。
                float left = Math.Max(-20, start), right = Math.Min(Size.X + 20, end);
                if (right >= left) { DrawRect(new Rect2(left, _axisY - 36, right - left, 8), color); DrawString(font, new Vector2(left + 6, _axisY - 42), e.Name, width: Math.Max(0, right - left - 12), fontSize: 12, modulate: UiTheme.Color("text")); }
                Arrow(anchor, new Vector2(center, _axisY - 32), color);
                DrawCircle(new Vector2(start, _axisY - 32), 6, HandleColor); DrawCircle(new Vector2(end, _axisY - 32), 6, HandleColor);
            }
            else if (e.Kind == "period")
            {
                float y = BracketY(e); DrawBrace(start, end, y, color); DrawLine(new Vector2(start, _axisY + 3), new Vector2(start, y), color); DrawLine(new Vector2(end, _axisY + 3), new Vector2(end, y), color);
                Arrow(anchor, new Vector2(center, y + 19), color); DrawCircle(new Vector2(center, y), 5, HandleColor); DrawCircle(new Vector2(start, y), 6, HandleColor); DrawCircle(new Vector2(end, y), 6, HandleColor);
            }
            else Arrow(anchor, new Vector2(start, _axisY + 8), color);
        }
        float zero = X(Document.ZeroYear); DrawLine(new Vector2(zero, _axisY - 52), new Vector2(zero, _axisY + 10), HandleColor, 2);
        DrawColoredPolygon(new[] { new Vector2(zero - 8, _axisY - 9), new Vector2(zero + 8, _axisY - 9), new Vector2(zero, _axisY + 3) }, HandleColor);
        if (zero > -80 && zero < Size.X + 80) DrawString(font, new Vector2(zero + 10, _axisY - 51), "0.00 · 拖动纪年零点", fontSize: 12, modulate: HandleColor);
    }
}
