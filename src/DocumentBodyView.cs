using Godot;
using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>页面中的富文本正文控件，仅承载正文；所有工具栏和对话框由 Godot 绘制。</summary>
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
    /// <summary>正文是否有文档。</summary>
    internal bool Editing { get; set; }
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
        int font = Math.Max(16, _surface.GetThemeDefaultFontSize());
        string layout = $"{bounds}:{visible}:{background}:{ink}:{border}:{font}:{scaleX}";
        if (layout == _layout) return; _layout = layout;
        _work.Enqueue(async () => {
            if (_controller == null || _stopping) return;
            try {
            _controller.Bounds = bounds; _controller.IsVisible = visible; _controller.NotifyParentWindowPositionChanged();
            double pixels = font * scaleX / _controller.RasterizationScale;
            await _controller.CoreWebView2.ExecuteScriptAsync("theme(" + JsonSerializer.Serialize(new { background, ink, border, pixels }) + ")");
            } catch (Exception error) { Events.Enqueue(JsonSerializer.Serialize(new { kind = "error", message = error.Message })); }
        });
    }
    /// <summary>关闭正文控制器及其会话，不触及文档文件。</summary>
    public void Dispose() { Editing = false; _stopping = true; }
    /// <summary>只包含正文的编辑页面，格式操作由外层原生菜单调用。</summary>
    private const string Page = """
<!doctype html><html><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'nonce-document-body';"><style>
:root{--paper:#fff;--ink:#333;--line:#ddd;font-size:16px}*{box-sizing:border-box}html,body{margin:0;min-height:100%;background:var(--paper);color:var(--ink);font-family:'Microsoft YaHei UI','Microsoft YaHei',sans-serif}body{padding:28px 36px}#body{outline:none;min-height:calc(100vh - 56px);line-height:1.85;overflow-wrap:anywhere}#body:empty:before{content:'在此开始编写文档…';opacity:.4;pointer-events:none}p{margin:.45em 0}h1,h2,h3{line-height:1.4;margin:.8em 0 .4em}h1{font-size:1.8em}h2{font-size:1.45em}h3{font-size:1.2em}table{border-collapse:collapse;max-width:100%;margin:1em 0}td,th{border:1px solid var(--line);padding:8px 12px;min-width:72px}img{max-width:100%;height:auto}blockquote{border-left:3px solid var(--line);margin-left:0;padding-left:16px}a{color:inherit}::selection{background:#99bde377}::-webkit-scrollbar{width:10px}::-webkit-scrollbar-thumb{background:var(--line);border-radius:8px}
</style></head><body><div id="body" contenteditable="true" spellcheck="false"></div><script nonce="document-body">
const body=document.getElementById('body');let version=0,range=null;
// 向原生页面发送正文变更及当前格式状态。
// 提取正文标题及层级，为右侧常驻导航提供数据。
function outline(){return [...body.querySelectorAll('h1,h2,h3')].map(n=>({text:n.textContent,level:Number(n.tagName[1])}));}
function changed(){window.chrome.webview.postMessage({headings:outline(),kind:'change',version,html:body.innerHTML,text:body.innerText.length});}
// 保留工具栏获得焦点前的选区。
document.addEventListener('selectionchange',()=>{const s=getSelection();if(s.rangeCount&&body.contains(s.anchorNode)){range=s.getRangeAt(0).cloneRange();window.chrome.webview.postMessage({kind:'selection',bold:document.queryCommandState('bold'),italic:document.queryCommandState('italic'),underline:document.queryCommandState('underline')});}});
// 恢复正文选区，允许鼠标点击原生按钮后继续格式化。
function restore(){body.focus();if(range){const s=getSelection();s.removeAllRanges();s.addRange(range);}}
// 加载已校验正文，重置浏览器的撤销历史与选区。
function load(value){version=value.version;range=null;body.innerHTML=value.html;body.blur();return body.innerHTML;}
// 同步主程序语义主题和界面字号。
function theme(value){const style=document.documentElement.style;style.setProperty('--paper',value.background);style.setProperty('--ink',value.ink);style.setProperty('--line',value.border);style.fontSize=value.pixels+'px';}
// 执行原生工具栏的格式指令，使用编辑器撤销栈。
function command(name,value){restore();document.execCommand('styleWithCSS',false,true);document.execCommand(name,false,value??null);changed();}
// 给当前选区设置准确字号。
function size(value){restore();document.execCommand('fontSize',false,'7');body.querySelectorAll('font[size="7"]').forEach(n=>{n.removeAttribute('size');n.style.fontSize=value+'px'});changed();}
// 在当前表格增删行列，删除最后一个单元时移除空表。
function table(action){restore();let n=getSelection().anchorNode;if(n?.nodeType===3)n=n.parentElement;const cell=n?.closest('td,th'),original=cell?.closest('table');if(!original)return;const table=original.cloneNode(true),row=table.rows[cell.parentElement.rowIndex],index=cell.cellIndex;if(action==='row'){const copy=row.cloneNode(true);copy.querySelectorAll('td,th').forEach(c=>c.innerHTML='<br>');row.after(copy);}if(action==='column')for(const r of table.rows){const c=r.insertCell(Math.min(index+1,r.cells.length));c.innerHTML='<br>';}if(action==='deleteRow')row.remove();if(action==='deleteColumn')for(const r of [...table.rows])r.cells[index]?.remove();const output=action==='deleteTable'||!table.rows.length||!table.rows[0].cells.length?'<p><br></p>':table.outerHTML;const selection=getSelection(),r=document.createRange();r.selectNode(original);selection.removeAllRanges();selection.addRange(r);document.execCommand('insertHTML',false,output);changed();}
// 粘贴只接收文本和受支持图片，避免外部资源或脚本进入正文。
body.addEventListener('paste',event=>{event.preventDefault();const image=[...event.clipboardData.items].find(i=>i.type.startsWith('image/'));if(image){const file=image.getAsFile();if(file.size>12*1024*1024)return;const reader=new FileReader();reader.onload=()=>command('insertImage',reader.result);reader.readAsDataURL(file);}else {const html=event.clipboardData.getData('text/html');if(html){const doc=new DOMParser().parseFromString(html,'text/html');doc.querySelectorAll('script,style,link,meta,base,iframe,object,embed,form,input,button,svg,math,video,audio').forEach(n=>n.remove());doc.querySelectorAll('*').forEach(n=>[...n.attributes].forEach(a=>{if(a.name.startsWith('on')||['srcdoc','srcset','background','contenteditable'].includes(a.name)||(a.name==='src'&&!/^data:image\/(png|jpeg|gif|webp|bmp);base64,/.test(a.value))||(a.name==='style'&&/url\s*\(|expression|@import|position\s*:\s*(fixed|absolute)/i.test(a.value)))n.removeAttribute(a.name)}));command('insertHTML',doc.body.innerHTML);}else command('insertText',event.clipboardData.getData('text/plain'));}});
body.addEventListener('drop',event=>event.preventDefault());body.addEventListener('input',changed);body.addEventListener('click',event=>{if(event.target.closest('a'))event.preventDefault();});
body.addEventListener('keydown',event=>{if((event.ctrlKey||event.metaKey)&&event.key.toLowerCase()==='s'){event.preventDefault();window.chrome.webview.postMessage({kind:'save'});}});
</script></body></html>
""";
}
