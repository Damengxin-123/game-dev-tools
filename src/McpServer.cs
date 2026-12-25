using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>本机无状态 Streamable HTTP MCP 服务，网络处理不访问引擎对象。</summary>
public sealed class McpServer : IDisposable
{
    /// <summary>默认本机监听端口，避开旧版常用端口并保持客户端连接地址稳定。</summary>
    public const int DefaultPort = 38471;
    /// <summary>协议与工具输出统一编码。</summary>
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    /// <summary>HTTP 监听器。</summary>
    private readonly HttpListener _listener = new();
    /// <summary>关闭时取消等待和排队操作。</summary>
    private readonly CancellationTokenSource _stop = new();
    /// <summary>串行化整个工具事务，包含异步截图。</summary>
    private readonly SemaphoreSlim _serial = new(1, 1);
    /// <summary>调度到主线程的业务入口。</summary>
    private readonly Func<string, JsonElement, CancellationToken, Task<object>> _call;
    /// <summary>服务地址。</summary>
    public string Url { get; }
    /// <summary>是否开放关卡设计分类。</summary>
    public volatile bool LevelEnabled = true;
    /// <summary>是否开放物品配置分类。</summary>
    public volatile bool ItemEnabled = true;
    /// <summary>是否开放可交互单位分类。</summary>
    public volatile bool InteractablesEnabled = true;
    /// <summary>是否开放人物设计分类。</summary>
    public volatile bool CharactersEnabled = true;
    /// <summary>是否开放背景设定分类。</summary>
    public volatile bool BackgroundEnabled = true;
    /// <summary>是否开放项目文档库分类。</summary>
    public volatile bool DocumentsEnabled = true;
    /// <summary>独立设计编辑器及通用资源分类开关。</summary>
    public volatile bool EditorsEnabled = true;
    /// <summary>配置监听地址并立即启动，端口冲突时向界面报告。</summary>
    public McpServer(int port, Func<string, JsonElement, CancellationToken, Task<object>> call)
    { _call = call; Url = $"http://127.0.0.1:{port}/mcp"; _listener.Prefixes.Add($"http://127.0.0.1:{port}/"); _listener.Start(); _ = Task.Run(Listen); }
    /// <summary>接收连接，单连接故障不影响后续请求。</summary>
    private async Task Listen()
    { while (!_stop.IsCancellationRequested) { try { var context = await _listener.GetContextAsync(); _ = Handle(context); } catch (Exception) when (_stop.IsCancellationRequested) { break; } } }
    /// <summary>检查路径和消息大小，再执行 JSON-RPC。</summary>
    private async Task Handle(HttpListenerContext context)
    {
        var request = context.Request; var response = context.Response;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            if (request.Url?.AbsolutePath != "/mcp") { response.StatusCode = 404; return; }
            if (request.HttpMethod == "GET" || request.HttpMethod == "DELETE") { response.StatusCode = 405; response.Headers["Allow"] = "POST"; return; }
            if (request.HttpMethod != "POST") { response.StatusCode = 405; return; }
            if (request.ContentType?.Split(';')[0].Trim() != "application/json") { response.StatusCode = 415; return; }
            if (!(request.Headers["Accept"]?.Contains("application/json") == true && request.Headers["Accept"]?.Contains("text/event-stream") == true)) { response.StatusCode = 406; return; }
            if (request.Headers["MCP-Protocol-Version"] is string version && version is not ("2025-11-25" or "2025-06-18" or "2025-03-26")) { response.StatusCode = 400; return; }
            using var buffer = new MemoryStream(); var chunk = new byte[8192]; int read;
            while ((read = await request.InputStream.ReadAsync(chunk, timeout.Token)) > 0) { if (buffer.Length + read > 2 * 1024 * 1024) { response.StatusCode = 413; return; } buffer.Write(chunk, 0, read); }
            JsonDocument message;
            try { message = JsonDocument.Parse(buffer.ToArray()); } catch (JsonException) { await Write(response, Error(null, -32700, "JSON 解析失败。")); return; }
            using (message)
            {
                var root = message.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("jsonrpc", out var rpc) || rpc.ValueKind != JsonValueKind.String || rpc.GetString() != "2.0" || !root.TryGetProperty("method", out var method) || method.ValueKind != JsonValueKind.String)
                { await Write(response, Error(null, -32600, "无效的 JSON-RPC 请求。")); return; }
                bool hasId = root.TryGetProperty("id", out var id); object? requestId = hasId ? id.Clone() : null;
                if (hasId && id.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) { await Write(response, Error(null, -32600, "无效的请求标识。")); return; }
                string name = method.GetString()!;
                if (!hasId) { if (name is "notifications/initialized" or "notifications/cancelled") response.StatusCode = 202; else response.StatusCode = 400; return; }
                var args = root.TryGetProperty("params", out var p) ? p : default;
                object result;
                if (name == "initialize")
                {
                    var requested = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("protocolVersion", out var pv) ? pv.GetString() : "";
                    result = new { protocolVersion = requested is "2025-06-18" or "2025-03-26" ? requested : "2025-11-25", capabilities = new { tools = new { listChanged = false } }, serverInfo = new { name = "game-dev-tools", version = "0.4.0" }, instructions = "先调用 help.query 按中文功能名或接口名查询使用说明；空参数返回功能索引，包含参数模式、前提条件与示例。说明查询无需打开项目且不受业务分类开关影响。关卡设计工具使用米制世界坐标，X 向右、Y 向下。先读取文档版本，再用 level.apply 批量绘图；一次批量编辑对应一次撤销。先调用 project.get_workspace；可通过 project.create/open 创建或打开项目，level.create/open 新建或打开关卡。绘图后用 level.view 展示并用 level.capture 检查；level.apply 仅修改内存，通过 level.save 显式保存。创建或切换前需要最新 expectedWorkspaceRevision，有未保存内容时拒绝切换。graph.* 编辑通用节点图。先用 graph.get_document 查询版本与目录，再用 graph.manage 打开或创建文件。graph.apply 的 patch 按字段合并，数组完整替换，连线使用节点 ID 和从 0 起算的引脚下标，成功立即保存。interactables.* 管理可交互单位集合与单位，先 get_document 读取整数 revision、集合及图片 ID；save_unit 局部修改五个属性，import_image 返回效果图 ID，写入立即保存并保护共享库草稿。item.* 操作物品工作区，写入需要 expectedRevision，成功后立即保存；人工物品草稿未保存时拒绝写入。characters.* 和 background.* 分别管理当前项目的人物设计与背景设定分类和条目，不要求打开关卡；先 get_document 读取版本，写入立即保存，人工未保存修改时拒绝写入。documents.* 管理当前游戏项目目录内的专属文档库，需要先创建或打开项目；先 get_library 取得 revision，写入传 expectedRevision 并立即保存。读取仅包含已保存内容；文档处于编辑状态时拒绝写入，锁定文档不接收密码。" };
                }
                else if (name == "ping") result = new { };
                else if (name == "tools/list") result = new { tools = McpHelpTools.Catalog().Concat(EditorsEnabled ? EditorMcpTools.Catalog() : Array.Empty<object>()).Concat(LevelEnabled ? ProjectMcpTools.Catalog().Concat(LevelMcpTools.Catalog()).ToArray() : Array.Empty<object>()).Concat(InteractablesEnabled ? InteractableMcpTools.Catalog() : Array.Empty<object>()).Concat(ItemEnabled ? ItemMcpTools.Catalog() : Array.Empty<object>()).Concat(CharactersEnabled ? LoreMcpTools.Catalog("characters") : Array.Empty<object>()).Concat(BackgroundEnabled ? LoreMcpTools.Catalog("background") : Array.Empty<object>()).Concat(DocumentsEnabled ? DocumentMcpTools.Catalog() : Array.Empty<object>()).ToArray() };
                else if (name == "tools/call")
                {
                    if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty("name", out var tool) || tool.ValueKind != JsonValueKind.String) { await Write(response, Error(requestId, -32602, "缺少工具名称。")); return; }
                    string toolName = tool.GetString()!;
                    if (toolName != McpHelpTools.Name && !(EditorsEnabled && EditorMcpTools.Names.Contains(toolName)) && !(LevelEnabled && (LevelMcpTools.Names.Contains(toolName) || ProjectMcpTools.Names.Contains(toolName))) && !(InteractablesEnabled && InteractableMcpTools.Names.Contains(toolName)) && !(ItemEnabled && ItemMcpTools.Names.Contains(toolName)) && !(CharactersEnabled && LoreMcpTools.Names("characters").Contains(toolName)) && !(BackgroundEnabled && LoreMcpTools.Names("background").Contains(toolName)) && !(DocumentsEnabled && DocumentMcpTools.Names.Contains(toolName))) { await Write(response, Error(requestId, -32602, "工具不存在或分类已停用。")); return; }
                    var input = args.TryGetProperty("arguments", out var a) ? a.Clone() : JsonSerializer.SerializeToElement(new { });
                    await _serial.WaitAsync(timeout.Token);
                    try { result = toolName == McpHelpTools.Name ? McpHelpTools.Execute(input, LevelEnabled, ItemEnabled, CharactersEnabled, BackgroundEnabled, DocumentsEnabled, EditorsEnabled, InteractablesEnabled) : await _call(toolName, input, timeout.Token); }
                    catch (Exception e) { result = new { content = new[] { new { type = "text", text = e is OperationCanceledException ? "请求已取消，尚未执行的操作已丢弃。" : e.Message } }, isError = true }; }
                    finally { _serial.Release(); }
                }
                else { await Write(response, Error(requestId, -32601, "不支持的方法。")); return; }
                await Write(response, new { jsonrpc = "2.0", id = requestId, result });
            }
        }
        catch (OperationCanceledException) { response.StatusCode = 503; }
        catch (Exception) { try { response.StatusCode = 500; } catch (ObjectDisposedException) { } }
        finally { try { response.Close(); } catch (Exception) { } }
    }
    /// <summary>构造协议层错误。</summary>
    private static object Error(object? id, int code, string message) => new { jsonrpc = "2.0", id, error = new { code, message } };
    /// <summary>发送 UTF-8 JSON 响应。</summary>
    private static async Task Write(HttpListenerResponse response, object value)
    { var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json); response.ContentType = "application/json"; response.ContentEncoding = Encoding.UTF8; response.ContentLength64 = bytes.Length; await response.OutputStream.WriteAsync(bytes); }
    /// <summary>立即停止接收并取消排队请求。</summary>
    public void Dispose() { _stop.Cancel(); _listener.Close(); }
}
