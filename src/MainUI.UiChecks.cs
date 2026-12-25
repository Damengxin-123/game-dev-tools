using Godot;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GameDevTools;

/// <summary>验证统一弹窗主题、中文取色面板和一键 AI 读取入口。</summary>
public partial class MainUI
{
    /// <summary>在临时项目中验证自动启动 MCP、目标关卡读取与实际弹窗渲染。</summary>
    private async Task CheckUiImprovements(bool visual)
    {
        // 失败时保留具体的功能名称，避免笼统的验证错误。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("界面验证失败：" + message); }
        Require(TranslationServer.Translate("Swatches").ToString() == "预设颜色" && TranslationServer.Translate("Cancel").ToString() == "取消", "原生取色和弹窗中文翻译");
        Require(((StyleBoxFlat)GetThemeStylebox("embedded_border", "Window")).BgColor == UiTheme.Color("bar"), "原生标题栏使用当前主题");
        int previousPort = (int)_mcpPort.Value; bool previousEnabled = _mcpCategory.ButtonPressed;
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop(); _mcpPort.Value = port;
        try
        {
            _mcpCategory.SetPressedNoSignal(false); string prompt = EnableAiLevelRead(false); string url = McpUrl();
            Require(_mcpCategory.ButtonPressed && url.Length > 0 && prompt.Contains("level.get_document") && prompt.Contains("includeObjects") && prompt.Contains(JsonSerializer.Serialize(_session.Path, LevelDocument.Options)), "自动启用关卡 MCP 并生成目标读取提示词");
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) }; client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
            using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "level.get_document", arguments = new { includeObjects = true } } }), Encoding.UTF8, "application/json"));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); var data = json.RootElement.GetProperty("result").GetProperty("structuredContent");
            Require(data.GetProperty("path").GetString() == _session.Path && data.GetProperty("objects").GetArrayLength() == _session.Document.Objects.Count, "通过提示词中的方法读取到指定关卡的完整对象");
        }
        finally { StopMcp(); _mcpPort.Value = previousPort; _mcpCategory.SetPressedNoSignal(previousEnabled); }
        if (visual)
        {
            string directory = ProjectSettings.GlobalizePath("res://build/验证");
            // 等待原生子窗口完成布局后保存画面。
            async Task Capture(string name)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var screen = GetViewport().GetTexture().GetImage(); screen.SavePng(Path.Combine(directory, name + ".png"));
            }
            AskName("新建游戏设计项目", "我们的世界", _ => { }); var naming = GetChildren().OfType<ConfirmationDialog>().Last(dialog => dialog.Title == "新建游戏设计项目");
            await Capture("弹窗_项目名称"); naming.Hide(); naming.QueueFree();
            if (!_openDialog.UseNativeDialog) { _openDialog.PopupCenteredRatio(.7f); await Capture("弹窗_文件选择"); _openDialog.Hide(); }
            var picker = _fill.GetPicker(); var popup = _fill.GetPopup(); popup.PopupCentered(); await Capture("弹窗_颜色选择");
            picker.ColorMode = ColorPicker.ColorModeType.Hsv; UiLocalization.RefreshColorChannels(picker); await Capture("弹窗_颜色选择HSV"); popup.Hide();
            await CheckListHoverAndMenu("普通窗口");
        }
        GD.Print("PASS：主题弹窗标题 / 原生中文颜色与文件选择器 / 一键启动 MCP / 目标关卡完整数据读取");
    }

    /// <summary>通过实际视口输入检查悬停选中项和右键菜单的点击位置，保存渲染截图。</summary>
    private async Task CheckListHoverAndMenu(string mode)
    {
        RefreshExplorer(true); CollapseExplorer(false);
        _explorerSelection = _explorerEntries.FirstOrDefault(pair => pair.Value.Page == "layout" && pair.Value.Entry.Key.EndsWith("/" + _session.Path)).Key ?? "";
        _explorer.DeselectAll(); RefreshExplorer(true);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var selected = _explorer.GetSelected() ?? _explorer.GetRoot()!.GetFirstChild();
        var itemRect = _explorer.GetItemAreaRect(selected); var local = new Vector2(itemRect.Position.X + 48, itemRect.GetCenter().Y);
        Vector2 position = _explorer.GetGlobalTransformWithCanvas() * local;
        Vector2I previousPointer = DisplayServer.MouseGetPosition();
        try
        {
            GetViewport().WarpMouse(position); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position }, true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            foreach (string kind in new[] { "Tree", "ItemList" })
            {
                var text = GetThemeColor("font_hovered_selected_color", kind);
                if (text != UiTheme.Color("accent")) throw new InvalidOperationException("悬停选中文字未使用当前主题的强调色：" + kind);
            }
            string directory = ProjectSettings.GlobalizePath("res://build/验证");
            using (var screen = GetViewport().GetTexture().GetImage()) screen.SavePng(Path.Combine(directory, "列表悬停_" + mode + ".png"));
            GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, ButtonMask = MouseButtonMask.Right, Pressed = true }, true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!_explorerMenu.Visible || ((Vector2)_explorerMenu.Position).DistanceTo(DisplayServer.MouseGetPosition()) > 2)
                throw new InvalidOperationException($"{mode}右键菜单偏离点击位置：点击 {position}，菜单 {_explorerMenu.Position}。");
            using (var screen = GetViewport().GetTexture().GetImage()) screen.SavePng(Path.Combine(directory, "右键菜单_" + mode + ".png"));
            _explorerMenu.Hide(); GetViewport().PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, Pressed = false }, true);
            GD.Print("PASS：" + mode + "悬停文字可见 / 实际右键点击与菜单位置一致");
        }
        finally { _explorerMenu.Hide(); DisplayServer.WarpMouse(previousPointer); }
    }
}
