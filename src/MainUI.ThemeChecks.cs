using Godot;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>只验证主题切换、原生弹窗和独立配置往返，不运行无关业务流程。</summary>
public partial class MainUI
{
    /// <summary>用真实下拉框信号切换两套主题，并检查编辑状态和配置恢复。</summary>
    private async Task CheckThemes(bool visual)
    {
        string originalTheme = _themeId; int fontSize = Theme.DefaultFontSize;
        _session.Reset(Presets.Demo()); _session.Document.Title = "主题切换草稿"; _session.Commit(); _canvas.Sync(); Refresh(); _canvas.Select(0); _canvas.Fit();
        string document = _session.Document.Json(); bool dirty = _session.Dirty;
        var canvas = _canvas; var studio = _itemStudio;
        string directory = ProjectSettings.GlobalizePath("res://build/验证/主题"); Directory.CreateDirectory(directory);
        // 所有偏好验证在独立文件完成，不改写用户设置。
        string settings = Path.Combine(directory, "临时设置.cfg");
        // 失败时报告具体受影响的主题行为。
        void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("主题验证失败：" + message); }
        // 空闲模式下强制绘制一帧，避免等待没有变化的帧信号。
        async Task Capture(string name)
        {
            if (!visual) return;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw();
            using var screen = GetViewport().GetTexture().GetImage(); screen.SavePng(Path.Combine(directory, name + ".png"));
        }
        try
        {
            ShowPage("settings");
            foreach (string id in new[] { "midnight", "champagne" })
            {
                int index = id == "midnight" ? 0 : 1;
                _themeChoice.Select(index); _themeChoice.EmitSignal(OptionButton.SignalName.ItemSelected, index);
                Require(_themeId == id && _themeChoice.Selected == index, "下拉框实时切换");
                Require(_preferences.GetValue("ui", "theme", "").AsString() == id, "选择写入配置对象");
                Require(_gameHeading.GetThemeColor("font_color") == UiTheme.Color("muted"), "局部文字覆盖色同步切换");
                Require(RenderingServer.GetDefaultClearColor() == UiTheme.Color("card"), "子窗口清屏色同步切换");
                Require(_background.Color == new Color(id == "midnight" ? "0B0E17" : "F7F1E6"), "主背景使用指定核心配色");
                Require(Theme.DefaultFontSize == fontSize && _session.Document.Json() == document && _session.Dirty == dirty && _canvas == canvas && _canvas.Selected == 0 && _itemStudio == studio, "字体与编辑会话保持不变");
                Require(((StyleBoxFlat)_openDialog.GetThemeStylebox("panel", "AcceptDialog")).BgColor == UiTheme.Color("card"), "文件窗口的内嵌回退样式继承主题");
                var dynamicDialog = new ConfirmationDialog { Title = "主题验证", DialogText = "确认框和编辑表单使用工作台外观，文件选择器使用系统原生窗口。", OkButtonText = "确认", CancelButtonText = "取消" };
                AddChild(dynamicDialog);
                Require(dynamicDialog.GetThemeColor("title_color", "Window") == UiTheme.Color("text"), "动态弹窗继承主题");
                Require(dynamicDialog.GetOkButton().ThemeTypeVariation == "DialogPrimaryButton", "弹窗主操作统一");
                SavePreferences(settings);
                using var restored = new ConfigFile(); Require(restored.Load(settings) == Godot.Error.Ok && NormalizeTheme(restored.GetValue("ui", "theme", "").AsString()) == id, "原子保存并重新载入选择");
                await Capture(id + "_设置");
                if (visual)
                {
                    dynamicDialog.PopupCentered(new Vector2I(560, 180)); await Capture(id + "_确认框"); dynamicDialog.Hide();
                    if (!_openDialog.UseNativeDialog) { _openDialog.PopupCenteredRatio(.7f); await Capture(id + "_文件选择"); _openDialog.Hide(); }
                    ShowPage("layout"); await Capture(id + "_关卡"); ShowPage("settings");
                    var window = GetWindow(); var previousSize = window.Size;
                    window.Size = new Vector2I(1180, 760); await Capture(id + "_小窗口");
                    Require(_themeChoice.GetGlobalRect().End.X < GetViewportRect().Size.X, "小窗口主题选择保持可见");
                    window.Size = previousSize;
                }
                dynamicDialog.QueueFree();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            _session.Undo(); Require(_session.Document.Title != "主题切换草稿", "切换后仍可撤销"); _session.Redo(); Require(_session.Document.Json() == document, "切换后仍可重做");
            Require(NormalizeTheme("unknown") == "champagne", "未知主题安全回退");
            SetSidebarCollapsed(true, false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_sidebar.GetParent<PanelContainer>().Size.X <= 44 && _sidebar.GetThemeConstant("separation") == 0, "折叠导航仅保留图标宽度，按钮紧邻");
            SetSidebarCollapsed(false, false);
            GD.Print("PASS：两套主题 / 实际选择信号 / 配置保存恢复 / 未知配置回退 / 字号保留 / 编辑会话不变 / 已有与动态弹窗 / 导航折叠" + (visual ? " / 实际渲染截图" : ""));
        }
        finally
        {
            SetTheme(originalTheme, false);
            if (File.Exists(settings)) File.Delete(settings);
        }
    }
}
