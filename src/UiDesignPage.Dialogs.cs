using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>UI 设计的文件选择、保护弹窗和无辅助线导出。</summary>
public partial class UiDesignPage
{
    /// <summary>建立项目内素材导入、PNG 导出与未保存保护。</summary>
    private void BuildDialogs()
    {
        _imageDialog = Picker("选择 UI 图片（复制到项目）", FileDialog.FileModeEnum.OpenFile, new[] { "*.png,*.jpg,*.jpeg,*.webp,*.svg,*.bmp ; 图片" });
        _fontDialog = Picker("选择字体（复制到项目）", FileDialog.FileModeEnum.OpenFile, new[] { "*.ttf,*.otf ; 字体文件" });
        _imageDialog.FileSelected += path => ImportChosenAsset(path, false); _fontDialog.FileSelected += path => ImportChosenAsset(path, true);
        _imageDialog.Canceled += () => _assetChosen = null; _fontDialog.Canceled += () => _assetChosen = null;
        _exportDialog = Picker("导出 UI 图片", FileDialog.FileModeEnum.SaveFile, new[] { "*.png ; PNG 图片" });
        _exportDialog.FileSelected += async path => { try { await ExportPng(path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path : path + ".png"); Report("已导出 UI 图片，不含网格和编辑手柄。"); } catch (Exception error) { Report(error.Message); } };
        _unsaved = new ConfirmationDialog { Title = "保存 UI 设计修改？", DialogText = "当前项目的界面、控件或预设有尚未保存的修改。", OkButtonText = "保存并继续", CancelButtonText = "取消", DialogHideOnOk = false }; AddChild(_unsaved); _unsaved.AddButton("不保存", false, "discard");
        _unsaved.Confirmed += () => { if (Save()) { _unsaved.Hide(); ContinueGuard(); } };
        _unsaved.CustomAction += _ => Try(() => { Canvas.Cancel(); Session.Discard(); Refresh(); _unsaved.Hide(); ContinueGuard(); }); _unsaved.Canceled += () => _afterGuard = null;
    }
    /// <summary>创建中文文件选择器。</summary>
    private FileDialog Picker(string title, FileDialog.FileModeEnum mode, string[] filters)
    { var dialog = new FileDialog { Title = title, FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, Filters = filters, UseNativeDialog = true }; AddChild(dialog); return dialog; }
    /// <summary>保存素材写入目标后打开相应选择器。</summary>
    private void ChooseAsset(bool font, Action<string> chosen) { _assetChosen = chosen; (font ? _fontDialog : _imageDialog).PopupCenteredRatio(.7f); }
    /// <summary>确认素材可解码后复制到项目，将属性修改登记为一次操作。</summary>
    private void ImportChosenAsset(string path, bool font)
    {
        var chosen = _assetChosen; _assetChosen = null; if (chosen == null) return;
        Try(() =>
        {
            if (font) { using var candidate = new FontFile { Data = File.ReadAllBytes(path) }; if (candidate.GetFontName() == "") throw new IOException("无法读取此字体，请选择有效的 TTF 或 OTF。"); }
            else { using var candidate = Image.LoadFromFile(path); if (candidate == null || candidate.IsEmpty()) throw new IOException("无法解码此图片。"); }
            string relative = Session.ImportAsset(path, font); chosen(relative); Report(font ? "已导入字体，可设置字号、颜色、对齐与文字描边。" : "已导入图片，可调整图像适应方式、尺寸、调色与透明度。");
        });
    }
    /// <summary>中文名称输入；校验失败保留输入值。</summary>
    private void AskName(string title, string initial, Action<string> accept)
    {
        var dialog = new ConfirmationDialog { Title = title, OkButtonText = "确定", CancelButtonText = "取消", DialogHideOnOk = false }; var input = new LineEdit { Text = initial, CustomMinimumSize = new Vector2(330, 38) }; dialog.AddChild(input); AddChild(dialog);
        dialog.Confirmed += () => { try { string name = GameProject.ValidName(input.Text); accept(name); dialog.Hide(); dialog.QueueFree(); } catch (Exception error) { Report(error.Message); } };
        dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(); input.GrabFocus(); input.SelectAll();
    }
    /// <summary>确认可撤销的删除操作。</summary>
    private void Confirm(string message, Action action)
    {
        var dialog = new ConfirmationDialog { Title = "确认删除", DialogText = message, OkButtonText = "删除", CancelButtonText = "取消" }; AddChild(dialog);
        dialog.Confirmed += () => { Try(action); dialog.QueueFree(); }; dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(new Vector2I(500, 170));
    }
    /// <summary>导出设计分辨率 PNG，保留透明背景并复用素材缓存。</summary>
    public async Task ExportPng(string path)
    {
        Flush(); if (Canvas.Screen is not { } s) throw new InvalidOperationException("请先打开 UI 界面。");
        int width = Math.Max(1, (int)Math.Round(s.Width * 100)), height = Math.Max(1, (int)Math.Round(s.Height * 100));
        if (width > 16384 || height > 16384 || (long)width * height > 64000000) throw new InvalidOperationException("导出图片过大，请将设计分辨率控制在 16384 边长和 6400 万像素以内。");
        var viewport = new SubViewport { Size = new Vector2I(width, height), TransparentBg = true, Disable3D = true, Msaa2D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always }; AddChild(viewport);
        var root = new Node2D { Scale = Vector2.One * 100 }; viewport.AddChild(root); root.AddChild(new UiDesignExportBackground { Screen = s, Assets = Canvas.Assets });
        try
        {
            foreach (var n in UiDesignCanvas.PaintOrder(s.Nodes))
            {
                var visual = new UiDesignVisual(); root.AddChild(visual); visual.Transform = UiDesignEditing.World(s.Nodes, n); bool visible = n.Visible; double alpha = n.Opacity;
                for (var p = s.Nodes.FirstOrDefault(p => p.Id == n.ParentId); p != null; p = s.Nodes.FirstOrDefault(a => a.Id == p.ParentId)) { visible &= p.Visible; alpha *= p.Opacity; }
                visual.Visible = visible; visual.Modulate = new Color(1, 1, 1, (float)alpha); visual.Configure(n, Canvas.Assets, s.Font);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // 空闲降耗模式下没有持续帧，主动提交导出视口，避免无限等待绘制信号。
            RenderingServer.ForceDraw();
            using var image = viewport.GetTexture().GetImage(); if (image == null || image.IsEmpty()) throw new IOException("无法获取 PNG，请在图形模式下导出。");
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { if (image.SavePng(temporary) != Error.Ok) throw new IOException("PNG 文件写入失败。"); if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path); } finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { viewport.QueueFree(); }
    }
}

/// <summary>PNG 导出的正式画布背景，不含编辑辅助。</summary>
public partial class UiDesignExportBackground : Node2D
{
    /// <summary>导出界面。</summary>
    public UiDesignScreen Screen { get; set; } = null!;
    /// <summary>当前项目共享素材。</summary>
    public UiDesignAssets Assets { get; set; } = null!;
    /// <summary>绘制背景颜色和图片。</summary>
    public override void _Draw() { var rect = new Rect2(0, 0, (float)Screen.Width, (float)Screen.Height); DrawRect(rect, new Color(Screen.BackgroundColor)); if (Assets.Texture(Screen.BackgroundImage) is { } image) UiDesignVisual.PaintImage(this, image, rect, Screen.BackgroundFit, Colors.White); }
}
