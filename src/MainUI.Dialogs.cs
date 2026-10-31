using Godot;

namespace GameDevTools;

/// <summary>统一新建、确认、错误和文件窗口的操作按钮与文本排版。</summary>
public partial class MainUI
{
    /// <summary>对所有动态创建的原生弹窗应用统一的确认按钮和中文文本布局。</summary>
    private void PolishNativeDialog(Node node)
    {
        if (node is not AcceptDialog dialog) return;
        var accept = dialog.GetOkButton(); accept.ThemeTypeVariation = "DialogPrimaryButton"; accept.CustomMinimumSize = new Vector2(84, 36);
        if (dialog is ConfirmationDialog confirmation) confirmation.GetCancelButton().CustomMinimumSize = new Vector2(84, 36);
        dialog.GetLabel().AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }
}
