using Godot;
using System;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>验证启动时实际创建的数值控件，防止后续手动赋值掩盖初始值被截断的问题。</summary>
public partial class MainUI
{
    /// <summary>核对初始端口、范围、步进及配置，并在图形模式保存已隐藏密钥的页面。</summary>
    internal async Task CheckMcpStartupControls()
    {
        int expected = (int)_preferences.GetValue("mcp", "port", McpServer.DefaultPort);
        if (expected < 1024 || expected > 65535 || expected == 24680) expected = McpServer.DefaultPort;
        if (_mcpPort.Value != expected || !_mcpConfig.Text.Contains($"127.0.0.1:{expected}/mcp"))
            throw new InvalidOperationException("启动验证失败：端口控件初始值或连接配置与已保存设置不一致。");
        var large = Number(38471, 1024, 65535, "");
        var fraction = Number(.25, .01, 1000);
        var negative = Number(-350.25, -1e7, 1e7);
        bool invalid = large.Value != 38471 || Math.Abs(fraction.Value - .25) > 1e-9 || Math.Abs(negative.Value + 350.25) > 1e-9 || _exportWidth.Value != 2048;
        large.Free(); fraction.Free(); negative.Free();
        if (invalid)
            throw new InvalidOperationException("启动验证失败：数值控件必须先设置范围和步进，再赋予初始值。");
        // 先核对保存的端口配置；已有软件占用端口时，仅为本次协议验证使用空闲端口。
        try { StartMcp(expected, false); }
        catch (System.Net.HttpListenerException error) when (error.ErrorCode == 183)
        {
            var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            int port;
            try { probe.Start(); port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port; }
            finally { probe.Stop(); }
            StartMcp(port, false);
            GD.Print($"MCP 验证：配置端口 {expected} 已被占用，本次使用临时端口 {port}，不保存到设置。");
        }
        try
        {
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _mcpToken);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
            using var body = new System.Net.Http.StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", System.Text.Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(_mcp!.Url, body);
            using var message = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!response.IsSuccessStatusCode || !message.RootElement.TryGetProperty("result", out _))
                throw new InvalidOperationException("启动验证失败：实际配置端口无法完成带鉴权的 MCP 请求。");
            if (DisplayServer.GetName() != "headless")
            {
                ShowPage("mcp"); string configuration = _mcpConfig.Text;
                try
                {
                    _mcpConfig.Text = configuration.Replace(_mcpToken, "<本机访问密钥>");
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var preview = GetViewport().GetTexture().GetImage(); preview.SavePng(ProjectSettings.GlobalizePath("user://MCP默认端口验证.png"));
                }
                finally { _mcpConfig.Text = configuration; }
            }
        }
        finally { StopMcp(); }
        GD.Print("PASS 启动：实际端口初始值 / 配置初始值与实际监听端口鉴权请求 / 连接配置一致 / 大数值与负数 / 两位小数 / 图片导出尺寸");
    }
}
