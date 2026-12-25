using Godot;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>页面中的富文本正文控件，承载正文与贴近选区的内容块工具；外层工具栏和对话框由 Godot 绘制。</summary>
internal sealed class DocumentBodyView : IDisposable
{
    /// <summary>正文占位区域。</summary>
    private readonly Control _surface;
    /// <summary>专用 STA 消息线程，避免改变 Godot 主线程的 COM 模式。</summary>
    private readonly Thread _thread;
    /// <summary>发往正文线程的工作队列。</summary>
    private readonly ConcurrentQueue<Action> _work = new();
    /// <summary>发回 Godot 主线程的编辑事件。</summary>
    internal readonly ConcurrentQueue<string> Events = new();
    /// <summary>正文初始化完成信号。</summary>
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>内部浏览器控制器，不创建独立编辑窗口。</summary>
    private CoreWebView2Controller? _controller;
    /// <summary>结束消息循环的标识。</summary>
    private volatile bool _stopping;
    /// <summary>最近提交的布局和主题，避免逐帧重复执行脚本。</summary>
    private string _layout = "";
    /// <summary>正文当前是否参与显示，由主线程设置、正文线程读取。</summary>
    private volatile bool _editing;
    /// <summary>停放标签立即隐藏原生视图，不能等待已经不再调用的逐帧更新。</summary>
    internal bool Editing
    {
        get => _editing;
        set
        {
            if (_editing == value) return;
            _editing = value; _layout = "";
            if (value) return;
            _work.Enqueue(() =>
            {
                if (_controller == null || _stopping) return;
                try { _controller.IsVisible = false; }
                catch (Exception error) { Events.Enqueue(JsonSerializer.Serialize(new { kind = "error", message = error.Message })); }
            });
        }
    }
    /// <summary>窗口消息结构。</summary>
    [StructLayout(LayoutKind.Sequential)] private struct Message
    {
        /// <summary>目标窗口。</summary>
        public IntPtr Window;
        /// <summary>消息编号。</summary>
        public uint Id;
        /// <summary>消息参数。</summary>
        public UIntPtr WParam;
        /// <summary>消息参数。</summary>
        public IntPtr LParam;
        /// <summary>消息时间。</summary>
        public uint Time;
        /// <summary>鼠标位置。</summary>
        public int X, Y;
        /// <summary>系统保留值。</summary>
        public uint Private;
    }
    /// <summary>读取窗口客户区。</summary>
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rectangle);
    /// <summary>原生矩形。</summary>
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect
    {
        /// <summary>四条边的像素位置。</summary>
        public int Left, Top, Right, Bottom;
    }
    /// <summary>取出线程消息并移除队列项。</summary>
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message message, IntPtr window, uint first, uint last, uint remove);
    /// <summary>翻译键盘消息。</summary>
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
    /// <summary>分发窗口消息。</summary>
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Message message);
    /// <summary>等待消息时释放处理器。</summary>
    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint timeout, uint mask, uint flags);
    /// <summary>将异步延续调度到同一个 STA 线程。</summary>
    private sealed class BodyContext(ConcurrentQueue<Action> queue) : SynchronizationContext
    {
        /// <summary>异步回调加入消息队列。</summary>
        public override void Post(SendOrPostCallback callback, object? state) => queue.Enqueue(() => callback(state));
    }
    /// <summary>为主窗口内正文创建控制器。</summary>
    internal DocumentBodyView(Control surface, string cache)
    {
        _surface = surface; IntPtr parent = new(DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle));
        _thread = new Thread(() => {
            SynchronizationContext.SetSynchronizationContext(new BodyContext(_work)); Initialize(parent, cache);
            while (!_stopping)
            {
                while (_work.TryDequeue(out var action)) action();
                while (PeekMessageW(out var message, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref message); DispatchMessageW(ref message); }
                MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, 10, 0x04FF, 4);
            }
            _controller?.Close();
        }) { IsBackground = true, Name = "文档正文" };
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("富文本正文需要 Windows。");
        _thread.SetApartmentState(ApartmentState.STA); _thread.Start();
    }
    /// <summary>初始化本地正文运行环境，禁止网络、下载和新窗口。</summary>
    private async void Initialize(IntPtr parent, string cache)
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, cache);
            _controller = await environment.CreateCoreWebView2ControllerAsync(parent); _controller.IsVisible = false;
            var web = _controller.CoreWebView2; web.Settings.AreDefaultContextMenusEnabled = false; web.Settings.AreDevToolsEnabled = false; web.Settings.IsStatusBarEnabled = false; web.Settings.IsZoomControlEnabled = false; web.Settings.AreBrowserAcceleratorKeysEnabled = false;
            web.NewWindowRequested += (_, args) => args.Handled = true;
            web.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            web.DownloadStarting += (_, args) => args.Cancel = true;
            bool loaded = false;
            web.NavigationStarting += (_, args) => { if (loaded) args.Cancel = true; };
            web.WebMessageReceived += (_, args) => Events.Enqueue(args.WebMessageAsJson);
            _controller.AcceleratorKeyPressed += (_, args) => { if (args.VirtualKey == 83 && (args.KeyEventKind is CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown) && (GetKeyState(0x11) & 0x8000) != 0) { args.Handled = true; Events.Enqueue("{\"kind\":\"save\"}"); } };
            web.NavigationCompleted += (_, args) => { if (args.IsSuccess) { loaded = true; _ready.TrySetResult(); } else _ready.TrySetException(new InvalidOperationException("正文控件加载失败：" + args.WebErrorStatus)); };
            web.NavigateToString(Page);
        }
        catch (Exception error) { _ready.TrySetException(error); }
    }
    /// <summary>获取快捷键修饰状态。</summary>
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    /// <summary>在正文线程中执行脚本并将结果返回主页面。</summary>
    internal async Task<string> Script(string code)
    {
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(25));
        if (_stopping) throw new ObjectDisposedException(nameof(DocumentBodyView));
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(async () => { try { result.TrySetResult(await _controller!.CoreWebView2.ExecuteScriptAsync(code)); } catch (Exception error) { result.TrySetException(error); } });
        return await result.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
    /// <summary>截取实际正文控件，用于检查原生子窗口中的编辑器渲染。</summary>
    internal async Task<byte[]> Capture()
    {
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(25));
        var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(async () =>
        {
            try { using var stream = new System.IO.MemoryStream(); await _controller!.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream); result.TrySetResult(stream.ToArray()); }
            catch (Exception error) { result.TrySetException(error); }
        });
        return await result.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
    /// <summary>读取正文控制器的实际显示状态，用于验证停放标签不会遮挡当前文件。</summary>
    internal async Task<bool> NativeVisible()
    {
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(25)); if (_stopping) return false;
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() => { try { result.TrySetResult(!_stopping && _controller?.IsVisible == true); } catch (Exception error) { result.TrySetException(error); } });
        return await result.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
    /// <summary>根据主页面布局和主题调整正文，弹窗时让出覆盖层。</summary>
    internal void Update(bool popup)
    {
        if (!_ready.Task.IsCompletedSuccessfully || _stopping) return;
        IntPtr parent = new(DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle)); GetClientRect(parent, out var client);
        Vector2 viewport = _surface.GetViewportRect().Size; var rect = _surface.GetGlobalRect();
        double scaleX = (client.Right - client.Left) / Math.Max(1, viewport.X), scaleY = (client.Bottom - client.Top) / Math.Max(1, viewport.Y);
        var bounds = new System.Drawing.Rectangle((int)(rect.Position.X * scaleX), (int)(rect.Position.Y * scaleY), Math.Max(1, (int)(rect.Size.X * scaleX)), Math.Max(1, (int)(rect.Size.Y * scaleY)));
        bool visible = Editing && _surface.IsVisibleInTree() && !popup;
        string background = "#" + UiTheme.Color("card").ToHtml(false), ink = "#" + UiTheme.Color("text").ToHtml(false), border = "#" + UiTheme.Color("border").ToHtml(false);
        string canvas = "#" + UiTheme.Color("background").ToHtml(false);
        int font = Math.Max(16, _surface.GetThemeDefaultFontSize());
        string layout = $"{bounds}:{visible}:{background}:{ink}:{border}:{font}:{scaleX}";
        if (layout == _layout) return; _layout = layout;
        _work.Enqueue(async () => {
            if (_controller == null || _stopping) return;
            try {
            _controller.Bounds = bounds; _controller.IsVisible = visible; _controller.NotifyParentWindowPositionChanged();
            double pixels = font * scaleX / _controller.RasterizationScale;
            await _controller.CoreWebView2.ExecuteScriptAsync("theme(" + JsonSerializer.Serialize(new { background, ink, border, pixels, canvas }) + ")");
            } catch (Exception error) { Events.Enqueue(JsonSerializer.Serialize(new { kind = "error", message = error.Message })); }
        });
    }
    /// <summary>关闭正文控制器及其会话，不触及文档文件。</summary>
    public void Dispose() { Editing = false; _stopping = true; }
    /// <summary>本地内容块编辑器资源，外层文档工具栏保持原生控件。</summary>
    private static string Page => DocumentEditorAssets.Page;
}
