using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>检查实际弹窗的字体和控件尺寸，不读取或修改用户文档。</summary>
public partial class MainUI
{
    /// <summary>覆盖文档命名窗口以及统一弹窗的布局。</summary>
    private async Task CheckDialogLayout(bool visual)
    {
        // 使用真实布局尺寸检查，避免只检查会被引擎重置的最小尺寸属性。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("弹窗布局验证失败：" + message); }
        // 等待原生窗口、容器和字体完成尺寸计算。
        async Task Settle() { for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 保存弹窗自身的视口，包括 ForceNative 窗口的实际内容。
        async Task Capture(AcceptDialog popup, string name)
        {
            if (!visual) return;
            await Settle();
            string folder = ProjectSettings.GlobalizePath("res://build/验证/弹窗"); Directory.CreateDirectory(folder);
            RenderingServer.ForceDraw(); using var screenshot = popup.GetTexture().GetImage(); screenshot.SavePng(Path.Combine(folder, name + ".png"));
        }
        int originalSize = Theme.DefaultFontSize; string originalTheme = _themeId;
        var dialog = _documentsStudio.RenameDialogFixture(); await Settle();
        try
        {
            var input = dialog.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single(); var ok = dialog.GetOkButton();
            Require(input.GetThemeFontSize("font_size") >= 16 && ok.GetThemeFontSize("font_size") == input.GetThemeFontSize("font_size"), "原生重命名弹窗字号一致且可读");
            Require(input.Size.Y >= 36 && input.Size.Y <= 44 && input.GetParent() is VBoxContainer, "单行输入不再被拉成多行高度");
            Require(ok.Size.X >= 84 && ok.Size.Y >= 36 && dialog.GetCancelButton().Size.X >= 84, "确认和取消按钮实际尺寸");
            Require(input.Position.Y >= 0 && input.GetGlobalRect().End.Y < ok.GetGlobalRect().Position.Y, "内容与按钮不重叠");
            Require(dialog.DialogHideOnOk && input.Text == "未命名文档", "输入值和原确认行为保留");
            await Capture(dialog, "重命名文档");
            Theme.DefaultFontSize = 20; RefreshDialogThemes(); await Settle();
            Require(input.GetThemeFontSize("font_size") == 20 && ok.GetThemeFontSize("font_size") == 20 && input.Text == "未命名文档", "修改字号后同步且保留输入");
            SetTheme("midnight", false); await Settle();
            Require(input.GetThemeColor("font_color") == UiTheme.Color("text"), "已经打开的原生弹窗同步暗色主题");
            await Capture(dialog, "重命名文档_暗色大字"); dialog.Hide(); dialog.EmitSignal(ConfirmationDialog.SignalName.Canceled);
            Theme.DefaultFontSize = originalSize; SetTheme(originalTheme, false);

            AskName("新建项目布局验证", "项目名称", _ => { });
            var naming = GetChildren().OfType<ConfirmationDialog>().Last(d => d.Title == "新建项目布局验证"); await Settle();
            var name = naming.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single();
            Require(name.Size.Y <= 44 && name.GetThemeFontSize("font_size") >= 16, "先添加输入再添加窗口的命名弹窗同样规范");
            await Capture(naming, "新建项目"); naming.Hide(); naming.EmitSignal(ConfirmationDialog.SignalName.Canceled);

            var confirm = new ConfirmationDialog { ForceNative = true, Title = "保存修改", DialogText = "当前文件还有未保存的修改，是否保存后继续？", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(confirm);
            var discard = confirm.AddButton("不保存", false, "discard"); confirm.PopupCentered(new Vector2I(500, 180)); await Settle();
            foreach (var button in new[] { confirm.GetOkButton(), confirm.GetCancelButton(), discard }) Require(button.Size.Y >= 36 && button.GetThemeFontSize("font_size") >= 16 && button.GetGlobalRect().End.X <= confirm.Size.X, "三按钮确认框不缩小或越界");
            await Capture(confirm, "保存确认"); confirm.Hide(); confirm.QueueFree();

            var table = _documentsStudio.TableDialogFixture(); await Settle();
            var numbers = table.FindChildren("*", "SpinBox", true, false).OfType<SpinBox>().ToArray();
            Require(numbers.Length == 2 && numbers.All(n => n.Size.Y >= 36 && n.Value == 3), "多字段数字弹窗保留输入值与正常行高");
            await Capture(table, "表格选项"); table.Hide(); table.EmitSignal(ConfirmationDialog.SignalName.Canceled);
            await CheckFeatureDialogLayout(visual);
            GD.Print("PASS 弹窗：原生重命名 / 输入行高 / 实际按钮尺寸 / 新建命名 / 三按钮确认 / 多字段数字选项 / 字号设置 / 亮暗主题同步 / 输入与确认行为保留");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(dialog) && !dialog.IsQueuedForDeletion()) { dialog.Hide(); dialog.QueueFree(); }
            Theme.DefaultFontSize = originalSize; SetTheme(originalTheme, false);
        }
    }
}

/// <summary>复用真实文档重命名弹窗作为布局验证入口。</summary>
public partial class DocumentsPage
{
    /// <summary>只显示输入弹窗，验证中取消，不执行文档保存。</summary>
    internal ConfirmationDialog RenameDialogFixture()
    {
        _title.Text = "未命名文档"; RenameDocument();
        return GetChildren().OfType<ConfirmationDialog>().Last(d => d.Title == "重命名文档");
    }
    /// <summary>显示真实的表格行列选项，验证中取消，不插入正文。</summary>
    internal ConfirmationDialog TableDialogFixture()
    {
        TableDialog(); return GetChildren().OfType<ConfirmationDialog>().Last(d => d.Title == "插入表格");
    }
}
