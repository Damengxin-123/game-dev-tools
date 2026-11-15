using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameDevTools;

/// <summary>设置页的主题选择、持久化及全局工作区布局。</summary>
public partial class MainUI
{
    /// <summary>当前主题的稳定配置标识。</summary>
    private string _themeId = "champagne";
    /// <summary>主题选项控件。</summary>
    private OptionButton _themeChoice = null!;
    /// <summary>当前配色说明。</summary>
    private Label _themeDescription = null!;
    /// <summary>全局底色。</summary>
    private ColorRect _background = null!;
    /// <summary>全局状态栏。</summary>
    private Label _workbenchStatus = null!;
    /// <summary>显示已载入内容数量的导航徽章。</summary>
    private readonly Dictionary<string, Label> _navigationBadges = new();

    /// <summary>校验配置中的主题标识，未知配置回退至亮色主题。</summary>
    private static string NormalizeTheme(string id) => id == "midnight" ? id : "champagne";

    /// <summary>原子保存本机偏好，保留其他设置字段。</summary>
    private void SavePreferences(string? verificationPath = null)
    {
        if (_checking && verificationPath == null) return;
        LevelDocument.AtomicWrite(verificationPath ?? ProjectSettings.GlobalizePath("user://settings.cfg"), _preferences.EncodeToText());
    }

    /// <summary>即时切换主题，保留文档、输入焦点、页面及撤销历史。</summary>
    private void SetTheme(string id, bool persist = true)
    {
        _themeId = NormalizeTheme(id);
        Theme = UiTheme.Load(_themeId, Theme?.DefaultFontSize ?? (int)_preferences.GetValue("ui", "font_size", 14));
        UpdateThemeDecorations();
        if (_themeChoice != null) _themeChoice.Select(_themeId == "midnight" ? 0 : 1);
        if (_themeDescription != null) _themeDescription.Text = _themeId == "midnight"
            ? "深蓝黑底色 · 蓝紫高亮 · 青色点缀，适合专注创作。"
            : "暖白与象牙色 · 香槟金强调，明亮、温暖、整洁。";
        RedrawThemeCanvases(this);
        if (persist) { _preferences.SetValue("ui", "theme", _themeId); SavePreferences(); }
    }

    /// <summary>只重绘画布外观，不更新几何缓存或提交编辑历史。</summary>
    private static void RedrawThemeCanvases(Node node)
    {
        if (node is CanvasItem item) item.QueueRedraw();
        foreach (var child in node.GetChildren()) RedrawThemeCanvases(child);
    }

    /// <summary>更新主窗口及子窗口的主题底色。</summary>
    private void UpdateThemeDecorations()
    {
        // 子窗口圆角外的清屏色也跟随主题，避免暗色弹窗露出浅色边角。
        RenderingServer.SetDefaultClearColor(UiTheme.Color("card"));
        if (_background != null) _background.Color = UiTheme.Color("background");
    }

    /// <summary>创建设置中的即时主题选择及配色预览。</summary>
    private void BuildThemeSettings(VBoxContainer fields)
    {
        fields.AddChild(Text("外观主题", 18));
        fields.AddChild(Text("选择后立即应用到所有页面和弹窗，并自动记住。", 14, "7d8798"));
        _themeChoice = new OptionButton { CustomMinimumSize = new Vector2(360, 38), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _themeChoice.AddItem("暗色主题 · 蓝紫科技工作台");
        _themeChoice.AddItem("亮色主题 · 香槟金桌面工作台");
        _themeChoice.Select(_themeId == "midnight" ? 0 : 1);
        fields.AddChild(_themeChoice);
        _themeDescription = Text("", 14, "7d8798"); fields.AddChild(_themeDescription);
        var previews = new HBoxContainer(); fields.AddChild(previews);
        foreach (var (id, title, background, surface, accent) in new[] {
            ("midnight", "蓝紫科技工作台", "0B0E17", "121C30", "4A50D4"),
            ("champagne", "香槟金桌面工作台", "F7F1E6", "FFFDF7", "DCAD52") })
        {
            var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var swatches = new HBoxContainer(); column.AddChild(swatches);
            foreach (var color in new[] { background, surface, accent }) swatches.AddChild(new ColorRect { Color = new Color(color), CustomMinimumSize = new Vector2(52, 32), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            column.AddChild(Button("应用「" + title + "」", () => SetTheme(id)));
            previews.AddChild(Card(column));
        }
        fields.AddChild(new HSeparator());
        _themeChoice.ItemSelected += index => SetTheme(index == 0 ? "midnight" : "champagne");
        SetTheme(_themeId, false);
    }

    /// <summary>创建直接承载功能页面的工作区和底部状态栏。</summary>
    private VBoxContainer BuildWorkbench(HBoxContainer shell)
    {
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 0); shell.AddChild(right);
        var margin = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        foreach (string edge in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + edge, 6);
        right.AddChild(margin);
        var content = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; content.AddThemeConstantOverride("separation", 16); margin.AddChild(content);
        var bottom = new HBoxContainer(); _workbenchStatus = Text("就绪", 12, "7d8798"); bottom.AddChild(_workbenchStatus); bottom.AddChild(Spacer()); bottom.AddChild(Text("本地工作空间  ·  米 / 秒", 12, "7d8798"));
        var bottomPanel = Card(bottom); bottomPanel.ThemeTypeVariation = "BarPanel"; right.AddChild(bottomPanel);
        UpdateThemeDecorations(); return content;
    }

    /// <summary>展示当前已载入的内容数量；切页及关卡编辑刷新时同步。</summary>
    private void UpdateNavigationBadges()
    {
        foreach (var (id, badge) in _navigationBadges)
        {
            int? count = id switch {
                "ui_design" => _uiDesignStudio?.Session.Document?.Screens.Count,
                "layout" => _session.Document.Objects.Count,
                "items" => _itemStudio?.Store?.Rows("items").Count(),
                "resources" => _resourceStudio?.Store?.Document.Entries.Count(entry => !entry.Deleted),
                "characters" => _characterStudio?.Session.Document?.Entries.Count,
                "background" => _backgroundStudio?.Session.Document?.Entries.Count,
                "timeline" => _timelineStudio?.Session.Document?.Entries.Count,
                _ => null
            };
            badge.Text = count == null ? "—" : count > 999 ? "999+" : count.Value.ToString();
        }
    }

}
