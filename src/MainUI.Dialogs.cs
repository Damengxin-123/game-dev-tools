using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>弹窗使用独立的可读字号与表单布局，不继承工作区的紧凑密度。</summary>
public partial class MainUI
{
    /// <summary>当前弹窗主题及其来源，按配色和字号复用。</summary>
    private Theme? _dialogTheme, _dialogThemeSource;
    /// <summary>当前弹窗主题字号。</summary>
    private int _dialogFontSize;
    /// <summary>合并同一帧的布局更新，避免原生窗口反复调整。</summary>
    private readonly HashSet<ulong> _pendingDialogLayouts = new();

    /// <summary>登记所有动态业务弹窗，等待原生控件完成初始化后再应用尺寸。</summary>
    private void PolishNativeDialog(Node node)
    {
        if (node is not AcceptDialog dialog || dialog is FileDialog { UseNativeDialog: true }) return;
        dialog.GetOkButton().ThemeTypeVariation = "DialogPrimaryButton";
        dialog.AboutToPopup += () => { ApplyDialogAppearance(dialog); NormalizeDialogContent(dialog); QueueDialogLayout(dialog); };
        dialog.ThemeChanged += () => QueueDialogLayout(dialog);
        dialog.ChildEnteredTree += _ => QueueDialogLayout(dialog);
        ApplyDialogAppearance(dialog); QueueDialogLayout(dialog);
    }

    /// <summary>创建弹窗主题，保留当前配色，输入和按钮默认至少使用十六像素字号。</summary>
    private Theme DialogTheme()
    {
        int fontSize = Math.Max(16, Theme.DefaultFontSize);
        if (_dialogTheme != null && _dialogThemeSource == Theme && _dialogFontSize == fontSize) return _dialogTheme;
        var theme = (Theme)Theme.Duplicate(); theme.DefaultFontSize = fontSize;
        theme.SetTypeVariation("DialogButton", "Button");
        // 仅克隆要调整的样式，不修改主工作区共享的样式资源。
        void Padding(string kind, string state, float horizontal, float vertical)
        {
            // 主题资源的直接查询不解析类型变体继承，缺失状态明确采用按钮基础样式。
            var source = theme.HasStylebox(state, kind) ? theme.GetStylebox(state, kind) : theme.GetStylebox(state, "Button");
            var box = (StyleBoxFlat)source.Duplicate();
            box.ContentMarginLeft = box.ContentMarginRight = horizontal; box.ContentMarginTop = box.ContentMarginBottom = vertical;
            theme.SetStylebox(state, kind, box);
        }
        Padding("AcceptDialog", "panel", 16, 16);
        foreach (string kind in new[] { "LineEdit", "TextEdit", "CodeEdit" })
            foreach (string state in new[] { "normal", "read_only", "focus" }) Padding(kind, state, 10, 7);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
        {
            Padding("Button", state, 12, 7);
            Padding("OptionButton", state, 10, 7);
            Padding("DialogPrimaryButton", state, 26, 7);
            var secondary = (StyleBoxFlat)theme.GetStylebox(state, "Button").Duplicate(); secondary.ContentMarginLeft = secondary.ContentMarginRight = 26;
            theme.SetStylebox(state, "DialogButton", secondary);
        }
        theme.SetConstant("buttons_separation", "AcceptDialog", 12);
        theme.SetConstant("separation", "VBoxContainer", 10); theme.SetConstant("separation", "HBoxContainer", 8);
        theme.SetConstant("h_separation", "GridContainer", 10); theme.SetConstant("v_separation", "GridContainer", 10);
        theme.SetFontSize("title_font_size", "Window", Math.Max(18, fontSize + 1));
        _dialogThemeSource = Theme; _dialogFontSize = fontSize; return _dialogTheme = theme;
    }

    /// <summary>给业务弹窗应用主题，系统原生文件选择器仍使用系统布局。</summary>
    private void ApplyDialogAppearance(AcceptDialog dialog)
    {
        var theme = DialogTheme(); if (dialog.Theme != theme) dialog.Theme = theme;
        dialog.WrapControls = true;
        dialog.MinSize = new Vector2I(Math.Max(dialog.MinSize.X, 360), dialog.MinSize.Y);
        dialog.GetLabel().AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    /// <summary>直接挂在窗口下的单行控件放入表单容器，防止被窗口强制拉高。</summary>
    private static void NormalizeDialogContent(AcceptDialog dialog)
    {
        var fields = dialog.GetChildren().OfType<Control>().Where(c => c is LineEdit or OptionButton or SpinBox).ToArray();
        if (fields.Length == 0) return;
        var form = dialog.GetNodeOrNull<VBoxContainer>("弹窗表单");
        if (form == null) { form = new VBoxContainer { Name = "弹窗表单", SizeFlagsHorizontal = SizeFlags.ExpandFill }; dialog.AddChild(form); }
        foreach (var field in fields)
        {
            field.Reparent(form, false); field.SizeFlagsHorizontal = SizeFlags.ExpandFill; field.SizeFlagsVertical = SizeFlags.Fill;
            field.CustomMinimumSize = new Vector2(Math.Max(field.CustomMinimumSize.X, 320), field.CustomMinimumSize.Y);
        }
    }

    /// <summary>在原生弹窗主题重置完成后统一字号和按钮尺寸。</summary>
    private void QueueDialogLayout(AcceptDialog dialog)
    {
        ulong id = dialog.GetInstanceId(); if (!_pendingDialogLayouts.Add(id)) return;
        Callable.From(() =>
        {
            _pendingDialogLayouts.Remove(id);
            if (!GodotObject.IsInstanceValid(dialog) || dialog.IsQueuedForDeletion()) return;
            NormalizeDialogContent(dialog); ApplyDialogControls(dialog);
        }).CallDeferred();
    }

    /// <summary>统一弹窗控件字号，保留多行编辑区、列表和复杂表单的伸缩能力。</summary>
    private void ApplyDialogControls(AcceptDialog dialog)
    {
        int fontSize = Math.Max(16, Theme.DefaultFontSize); float height = Math.Max(36, fontSize + 18);
        // 窗口内部的原生标签与按钮同样需要字号，子弹出窗口由其自身处理。
        void Visit(Node node)
        {
            foreach (var child in node.GetChildren(true))
            {
                if (child is Window) continue;
                if (child is Control control)
                {
                    if (control is RichTextLabel)
                        foreach (string key in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size", "mono_font_size" })
                            if (control.GetThemeFontSize(key) != fontSize) control.AddThemeFontSizeOverride(key, fontSize);
                    if (control is Label or BaseButton or LineEdit or TextEdit or Tree or ItemList)
                        if (control.GetThemeFontSize("font_size") != fontSize) control.AddThemeFontSizeOverride("font_size", fontSize);
                    if (control is LineEdit or OptionButton or SpinBox)
                        control.CustomMinimumSize = new Vector2(control.CustomMinimumSize.X, height);
                }
                Visit(child);
            }
        }
        Visit(dialog);
        var ok = dialog.GetOkButton();
        if (ok.GetParent() is HBoxContainer buttons)
        {
            buttons.Alignment = BoxContainer.AlignmentMode.End;
            foreach (var child in buttons.GetChildren())
            {
                if (child is Button button)
                {
                    button.ThemeTypeVariation = button == ok ? "DialogPrimaryButton" : "DialogButton";
                    button.CustomMinimumSize = new Vector2(Math.Max(84, button.CustomMinimumSize.X), height);
                }
                else if (child is Control spacer) spacer.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            }
        }
    }

    /// <summary>切换配色或字号时同步已创建的弹窗，不重建业务控件和输入内容。</summary>
    private void RefreshDialogThemes()
    {
        // 仅访问已经登记的窗口，不干预系统文件选择器。
        void Visit(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is AcceptDialog dialog && dialog is not FileDialog { UseNativeDialog: true })
                { ApplyDialogAppearance(dialog); QueueDialogLayout(dialog); }
                Visit(child);
            }
        }
        Visit(this);
    }
}
