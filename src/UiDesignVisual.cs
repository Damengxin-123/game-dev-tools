using Godot;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameDevTools;

/// <summary>UI 画布共享素材缓存，避免平移、拖动和重绘时重复读取图片与字体。</summary>
public sealed class UiDesignAssets
{
    /// <summary>当前项目素材会话。</summary>
    public UiDesignSession Session { get; set; } = null!;
    /// <summary>已读取图片，缺失项同样缓存。</summary>
    private readonly Dictionary<string, Texture2D?> _images = new();
    /// <summary>已读取字体。</summary>
    private readonly Dictionary<string, Font> _fonts = new();
    /// <summary>素材读取失败时的中文提示。</summary>
    public Action<string>? Message { get; set; }
    /// <summary>缓存代数，用于素材重载后刷新现有图像节点。</summary>
    public int Generation { get; private set; }
    /// <summary>清空项目缓存，允许重新加载已修复素材。</summary>
    public void Clear() { _images.Clear(); _fonts.Clear(); Generation++; }
    /// <summary>读取并缓存项目内图片。</summary>
    public Texture2D? Texture(string relative)
    {
        if (relative == "") return null; if (_images.TryGetValue(relative, out var cached)) return cached;
        try
        {
            string path = Session.ResolveAsset(relative); if (!File.Exists(path)) throw new IOException("文件不存在。");
            using var image = Image.LoadFromFile(path); if (image == null || image.IsEmpty()) throw new IOException("无法解码图片。");
            return _images[relative] = ImageTexture.CreateFromImage(image);
        }
        catch (Exception e) { Message?.Invoke("图片无法读取：" + relative + "；" + e.Message); return _images[relative] = null; }
    }
    /// <summary>读取外部字体字节，避免依赖 Godot 导入目录。</summary>
    public Font Font(string relative)
    {
        if (relative == "") return ThemeDB.FallbackFont; if (_fonts.TryGetValue(relative, out var cached)) return cached;
        try
        {
            var font = new FontFile { Data = File.ReadAllBytes(Session.ResolveAsset(relative)) };
            if (font.GetFontName().Length == 0) throw new IOException("字体数据无效。");
            return _fonts[relative] = font;
        }
        catch (Exception e) { Message?.Invoke("字体无法读取，使用默认字体：" + relative + "；" + e.Message); return _fonts[relative] = ThemeDB.FallbackFont; }
    }
}

/// <summary>可复用控件图像节点；变换直接更新，仅样式变化时重新生成绘制指令。</summary>
public partial class UiDesignVisual : Node2D
{
    /// <summary>当前控件数据。</summary>
    private UiDesignNode _node = new();
    /// <summary>共享素材缓存。</summary>
    private UiDesignAssets _assets = null!;
    /// <summary>画布继承字体。</summary>
    private string _font = "";
    /// <summary>样式缓存签名，位置改变时不重绘图像。</summary>
    private string _signature = "";
    /// <summary>应用当前控件样式并按需更新缓存。</summary>
    public void Configure(UiDesignNode node, UiDesignAssets assets, string font)
    {
        _node = node; _assets = assets; _font = font;
        string signature = $"{assets.Generation}|{node.Kind}|{node.Width:R}|{node.Height:R}|{node.Fill}|{node.Stroke}|{node.StrokeWidth:R}|{node.Image}|{node.ImageFit}|{node.Text}|{node.Font}|{font}|{node.FontSize}|{node.TextColor}|{node.OutlineColor}|{node.OutlineSize}|{node.Alignment}|" + string.Join(';', node.Points.ConvertAll(p => $"{p[0]:R},{p[1]:R}"));
        if (signature == _signature) return; _signature = signature; QueueRedraw();
    }
    /// <summary>绘制图像、基础图形及字体样式；设计字体按每米一百像素换算。</summary>
    public override void _Draw()
    {
        var n = _node; var rect = new Rect2(0, 0, (float)n.Width, (float)n.Height); var fill = new Color(n.Fill); var stroke = new Color(n.Stroke); float width = (float)n.StrokeWidth;
        if (n.Kind == "group") return;
        if (n.Kind == "ellipse")
        {
            var points = new Vector2[65]; for (int i = 0; i < 65; i++) { float angle = Mathf.Tau * i / 64; points[i] = rect.Size / 2 + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * rect.Size / 2; }
            DrawColoredPolygon(points, fill); if (width > 0) DrawPolyline(points, stroke, width, true);
        }
        else if (n.Kind == "polygon")
        {
            var points = n.Points.ConvertAll(p => new Vector2((float)(p[0] * n.Width), (float)(p[1] * n.Height))).ToArray();
            // 凹多边形由 Godot 三角化；无效自交图形仍保留轮廓。
            if (points.Length >= 3 && Geometry2D.TriangulatePolygon(points).Length > 0) DrawColoredPolygon(points, fill);
            if (width > 0 && points.Length > 1) { var closed = new Vector2[points.Length + 1]; points.CopyTo(closed, 0); closed[^1] = points[0]; DrawPolyline(closed, stroke, width, true); }
        }
        else if (n.Kind == "line") DrawLine(Vector2.Zero, rect.Size, stroke, Math.Max(.001f, width), true);
        else if (n.Kind == "image")
        {
            if (_assets.Texture(n.Image) is { } texture) PaintImage(this, texture, rect, n.ImageFit, fill);
            else
            {
                DrawRect(rect, new Color("dce8f3")); DrawLine(Vector2.Zero, rect.Size, stroke, .02f, true); DrawLine(new Vector2(rect.Size.X, 0), new Vector2(0, rect.Size.Y), stroke, .02f, true);
            }
            if (width > 0) DrawRect(rect, stroke, false, width);
        }
        else if (n.Kind != "text") { DrawRect(rect, fill); if (width > 0) DrawRect(rect, stroke, false, width); }
        if (n.Kind is "text" or "button")
        {
            var font = _assets.Font(n.Font == "" ? _font : n.Font); DrawSetTransform(Vector2.Zero, 0, Vector2.One * .01f);
            var text = new TextParagraph();
            try
            {
                text.Width = (float)n.Width * 100; text.Alignment = (HorizontalAlignment)n.Alignment; text.BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound;
                text.AddString(n.Text, font, n.FontSize); float y = n.Kind == "button" ? Math.Max(0, ((float)n.Height * 100 - text.GetSize().Y) / 2) : 0;
                // 字体绘制限定在控件高度内，不影响独立子控件。
                text.MaxLinesVisible = Math.Max(1, (int)(n.Height * 100 / Math.Max(1, font.GetHeight(n.FontSize))));
                if (n.OutlineSize > 0) text.DrawOutline(GetCanvasItem(), new Vector2(0, y), n.OutlineSize, new Color(n.OutlineColor));
                text.Draw(GetCanvasItem(), new Vector2(0, y), new Color(n.TextColor));
            }
            finally { text.Dispose(); }
            DrawSetTransform(Vector2.Zero);
        }
    }
    /// <summary>按适应、居中裁切或拉伸方式绘制图片，保留图片透明通道。</summary>
    public static void PaintImage(CanvasItem canvas, Texture2D texture, Rect2 target, string fit, Color color)
    {
        var size = texture.GetSize(); if (size.X <= 0 || size.Y <= 0) return;
        if (fit == "stretch") { canvas.DrawTextureRect(texture, target, false, color); return; }
        if (fit == "cover")
        {
            float scale = Math.Max(target.Size.X / size.X, target.Size.Y / size.Y); var crop = target.Size / scale;
            canvas.DrawTextureRectRegion(texture, target, new Rect2((size - crop) / 2, crop), color); return;
        }
        float factor = Math.Min(target.Size.X / size.X, target.Size.Y / size.Y); var fitted = size * factor;
        canvas.DrawTextureRect(texture, new Rect2(target.Position + (target.Size - fitted) / 2, fitted), false, color);
    }
}
