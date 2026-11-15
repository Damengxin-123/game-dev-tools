using Godot;
using System;
using System.Collections.Generic;

namespace GameDevTools;

/// <summary>主窗口导航与关卡工作区的自适应布局。</summary>
public partial class MainUI
{
    /// <summary>验证模式使用临时项目，不改写最近游戏项目偏好。</summary>
    private bool _checking;
    /// <summary>功能导航容器。</summary>
    private VBoxContainer _sidebar = null!;
    /// <summary>导航展开时显示的文字。</summary>
    private readonly List<Control> _sidebarLabels = new();
    /// <summary>导航按钮的完整标题。</summary>
    private readonly Dictionary<Button, string> _navigationTitles = new();
    /// <summary>导航收起开关。</summary>
    private Button _sidebarToggle = null!;
    /// <summary>导航折叠状态。</summary>
    private bool _sidebarCollapsed;
    /// <summary>当前关卡编辑区。</summary>
    private VBoxContainer _layoutEditor = null!;
    /// <summary>当前游戏项目名称。</summary>
    private Label _gameHeading = null!;
    /// <summary>图标纹理缓存。</summary>
    private readonly Dictionary<string, Texture2D> _uiIcons = new();

    /// <summary>生成线性矢量图标，避免依赖字体中的特殊符号。</summary>
    private Texture2D UiIcon(string id, int size = 22)
    {
        string cacheKey = id + ":" + size;
        if (_uiIcons.TryGetValue(cacheKey, out var cached)) return cached;
        string shape = id switch
        {
            "projects" or "folder" => "<path d='M3 7V5h7l2 2h9v13H3z'/>",
            "layout" or "polygon" => "<path d='m4 9 8-6 9 8-5 10-13-3z'/>",
            "ui_design" => "<rect x='2' y='3' width='20' height='18' rx='2'/><path d='M2 8h20M8 8v13M11 12h8m-8 4h6'/>",
            "resources" => "<rect x='3' y='3' width='18' height='18' rx='2'/><circle cx='8' cy='8' r='2'/><path d='m3 18 6-6 4 4 3-3 5 5'/>",
            "items" => "<path d='m12 3 9 5v9l-9 5-9-5V8zm-9 5 9 5 9-5M12 13v9'/>",
            "behavior" => "<path d='M12 3v6M5 9h14M5 9v6m14-6v6M12 9v6'/><rect x='2' y='15' width='6' height='5' rx='1'/><rect x='9' y='15' width='6' height='5' rx='1'/><rect x='16' y='15' width='6' height='5' rx='1'/>",
            "interaction" => "<path d='M3 4h14v10H9l-4 4v-4H3zM17 8h4v12l-4-3h-5v-3'/>",
            "timeline" => "<path d='M2 12h20M5 8v8m7-12v16m7-12v8'/><circle cx='5' cy='18' r='2'/><circle cx='19' cy='5' r='2'/>",
            "mcp" => "<path d='m8 7-5 5 5 5m8-10 5 5-5 5M14 4l-4 16'/>",
            "documents" or "background" => "<path d='M3 4h7l2 2 2-2h7v16h-7l-2 2-2-2H3zM12 6v16M5 8h4m-4 4h4m6-4h4m-4 4h4'/>",
            "help" => "<circle cx='12' cy='12' r='9'/><path d='M9 8a3 3 0 0 1 6 1c0 2-3 2-3 5m0 3h.01'/>",
            "settings" => "<path d='M3 7h18M3 17h18'/><circle cx='8' cy='7' r='3' fill='white'/><circle cx='16' cy='17' r='3' fill='white'/>",
            "collapse" => "<path d='m14 6-6 6 6 6'/>",
            "expand" => "<path d='m9 6 6 6-6 6'/>",
            "select" => "<path d='m5 3 14 10-7 1-3 7z'/>",
            "points" => "<circle cx='6' cy='16' r='2'/><circle cx='12' cy='6' r='2'/><circle cx='19' cy='16' r='2'/>",
            "polyline" or "移动路线" => "<path d='m3 18 6-12 7 12 5-10'/><circle cx='9' cy='6' r='2' fill='white'/>",
            "绿化" or "森林" => "<path d='M12 22v-5M12 2 4 13h4l-4 5h16l-4-5h4z'/>",
            "农田" => "<path d='M3 6h18M3 12h18M3 18h18M8 3v18M16 3v18'/>",
            "山地" => "<path d='m2 20 8-16 6 12 3-6 4 10zM7 10l3 2 3-2'/>",
            "沙漠" => "<path d='M2 17q5-12 10-2 5-6 10 2M2 21h20'/><circle cx='18' cy='5' r='3'/>",
            "普通平原" => "<path d='M2 18q7-9 12-2 4-4 8 2M2 21h20'/>",
            "道路" => "<path d='m7 2-4 20M17 2l4 20M12 3v4m0 3v4m0 3v4'/>",
            "家具" => "<path d='M5 3v12h15M5 10h14v5M7 15v7M18 15v7'/>",
            "水域" => "<path d='M2 7q3-4 7 0t7 0 6 0M2 13q3-4 7 0t7 0 6 0M2 19q3-4 7 0t7 0 6 0'/>",
            "建筑" => "<path d='m2 11 10-8 10 8M5 9v12h14V9M10 21v-7h4v7'/>",
            "characters" or "NPC" => "<circle cx='12' cy='6' r='4'/><path d='M4 22v-3a8 8 0 0 1 16 0v3'/>",
            "刷怪点" => "<path d='m5 4 5 4h4l5-4v14l-7 4-7-4zM8 13h1m6 0h1m-7 4h6'/>",
            "undo" => "<path d='m8 4-5 5 5 5M3 9h11a7 7 0 0 1 0 14'/>",
            "redo" => "<path d='m16 4 5 5-5 5m5-5H10a7 7 0 0 0 0 14'/>",
            "fit" => "<path d='M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6'/>",
            "save" => "<path d='M3 3h15l3 3v15H3zM7 3v7h10V3M7 21v-7h10v7'/>",
            "done" => "<path d='m4 12 5 5L21 5'/>",
            "cancel" or "delete" => "<path d='m5 5 14 14M5 19 19 5'/>",
            "add" => "<path d='M12 3v18M3 12h18'/>",
            "grid" => "<path d='M3 3h18v18H3zM9 3v18M15 3v18M3 9h18M3 15h18'/>",
            "names" => "<path d='m4 21 8-18 8 18M7 14h10'/>",
            "ruler" => "<path d='m2 16 14-14 6 6L8 22zM6 12l3 3m1-7 3 3m1-7 3 3'/>",
            "crosshair" => "<circle cx='12' cy='12' r='7'/><path d='M12 1v22M1 12h22'/>",
            "angles" => "<path d='M3 3v18h18M3 21 19 5M3 13a8 8 0 0 1 6 2'/>",
            "quantize" => "<path d='m3 21 18-18M3 12v9h9M7 17l3 3m2-8 3 3m2-8 3 3'/>",
            _ => "<path d='M4 4h16v16H4z'/>",
        };
        using var image = new Image(); image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}' viewBox='0 0 24 24'><g fill='none' stroke='#ffffff' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'>{shape}</g></svg>");
        return _uiIcons[cacheKey] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>构造带中文悬停提示的纯图标按钮。</summary>
    private Button IconButton(string icon, string title, Action action)
    {
        var button = Button("", action); button.Icon = UiIcon(icon); button.TooltipText = title;
        button.CustomMinimumSize = new Vector2(36, 34); button.IconAlignment = HorizontalAlignment.Center;
        button.ThemeTypeVariation = "IconButton";
        button.AddThemeConstantOverride("h_separation", 0); return button;
    }

    /// <summary>创建可收起为单列图标的全局功能栏。</summary>
    private void BuildSidebar(HBoxContainer shell)
    {
        _sidebar = new VBoxContainer(); var sidebarPanel = Card(_sidebar); sidebarPanel.ThemeTypeVariation = "SidebarPanel"; shell.AddChild(sidebarPanel);
        _sidebarToggle = IconButton("collapse", "收起功能导航", () => SetSidebarCollapsed(!_sidebarCollapsed)); _sidebar.AddChild(_sidebarToggle);
        foreach (var label in new[] { Text("开发工具", 23, "315ee7"), Text("工作空间", 11, "98a2b3") }) { _sidebar.AddChild(label); _sidebarLabels.Add(label); }
        _sidebar.AddChild(new HSeparator());
        foreach (var (id, title) in new[] { ("projects", "项目管理"), ("layout", "关卡布局"), ("ui_design", "UI 设计"), ("items", "物品配置"), ("resources", "资源管理"), ("documents", "文档"), ("characters", "人物设计"), ("background", "背景设定"), ("behavior", "行为树"), ("interaction", "交互树"), ("timeline", "时间线"), ("mcp", "MCP 服务"), ("help", "使用指南"), ("settings", "设置") })
        {
            if (id == "settings") _sidebar.AddChild(Spacer(true));
            var button = IconButton(id, title, () => ShowPage(id)); button.ToggleMode = true; button.ThemeTypeVariation = "NavigationButton"; _sidebar.AddChild(button);
            _navigation[id] = button; _navigationTitles[button] = title;
            if (id is "ui_design" or "layout" or "items" or "resources" or "characters" or "background" or "timeline")
            {
                var badge = new Label { Text = "—", ThemeTypeVariation = "BadgeLabel", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, TooltipText = "当前已载入内容的数量" };
                button.AddChild(badge); badge.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight);
                badge.OffsetLeft = -50; badge.OffsetRight = -8; badge.OffsetTop = -12; badge.OffsetBottom = 12;
                _navigationBadges[id] = badge;
            }
        }
        var footer = Text("本地工作空间", 12, "31a27a"); _sidebar.AddChild(footer); _sidebarLabels.Add(footer);
        SetSidebarCollapsed((bool)_preferences.GetValue("ui", "sidebar_collapsed", false), false);
    }

    /// <summary>切换导航宽度并记住用户偏好。</summary>
    private void SetSidebarCollapsed(bool collapsed, bool persist = true)
    {
        _sidebarCollapsed = collapsed; _sidebar.CustomMinimumSize = new Vector2(collapsed ? 34 : 204, 0);
        _sidebar.AddThemeConstantOverride("separation", collapsed ? 0 : 8);
        ((PanelContainer)_sidebar.GetParent()).ThemeTypeVariation = collapsed ? "CompactSidebarPanel" : "SidebarPanel";
        _sidebarToggle.CustomMinimumSize = new Vector2(collapsed ? 34 : 36, 34);
        foreach (var label in _sidebarLabels) label.Visible = !collapsed;
        foreach (var badge in _navigationBadges.Values) badge.Visible = !collapsed;
        foreach (var (button, title) in _navigationTitles) { button.ThemeTypeVariation = collapsed ? "CompactNavigationButton" : "NavigationButton"; button.CustomMinimumSize = new Vector2(collapsed ? 34 : 36, 34); button.Text = collapsed ? "" : title; button.Alignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left; button.IconAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left; button.AddThemeConstantOverride("h_separation", collapsed ? 0 : 10); }
        _sidebarToggle.Icon = UiIcon(collapsed ? "expand" : "collapse"); _sidebarToggle.TooltipText = collapsed ? "展开功能导航" : "收起功能导航";
        if (persist) { _preferences.SetValue("ui", "sidebar_collapsed", collapsed); SavePreferences(); }
    }

    /// <summary>创建项目树、顶部绘图工具、画布浮动辅助工具及右侧属性。</summary>
    private void BuildLayout()
    {
        var page = Page("layout"); var header = new HBoxContainer(); page.AddChild(header);
        _gameHeading = Text("请先创建或打开游戏设计项目", 14, "7d8798"); header.AddChild(_gameHeading); header.AddChild(Spacer());
        _title = Text("关卡布局", 19); _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; _title.SizeFlagsHorizontal = SizeFlags.ExpandFill; header.AddChild(_title);
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; page.AddChild(body); BuildLevelBrowser(body);
        _layoutEditor = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(_layoutEditor);
        var toolbar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _layoutEditor.AddChild(Card(toolbar));
        AddToolGroup(toolbar, new[] { ("select", "选择 / 编辑"), ("points", "点集"), ("polyline", "连续折线"), ("polygon", "多边形") });
        AddToolGroup(toolbar, new[] { ("绿化", "绿化"), ("农田", "农田"), ("山地", "山地"), ("沙漠", "沙漠"), ("森林", "森林"), ("普通平原", "普通平原"), ("水域", "水域") }, true);
        AddToolGroup(toolbar, new[] { ("道路", "道路"), ("家具", "家具"), ("建筑", "建筑"), ("刷怪点", "刷怪点"), ("NPC", "NPC"), ("移动路线", "移动路线") }, true);
        var actions = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(100, 0) }; toolbar.AddChild(new VSeparator()); toolbar.AddChild(actions);
        foreach (var (icon, title, action) in new (string, string, Action)[] { ("undo", "撤销（Ctrl+Z）", () => _canvas.History(false)), ("redo", "重做（Ctrl+Y）", () => _canvas.History(true)), ("fit", "查看全部", () => _canvas.Fit()), ("done", "完成图形（Enter）", () => _canvas.Finish()), ("cancel", "取消绘制（Esc）", () => _canvas.Cancel()), ("save", "保存关卡（Ctrl+S）", () => Save(false)) }) actions.AddChild(IconButton(icon, title, action));
        var drawing = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; _layoutEditor.AddChild(drawing);
        var surface = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(350, 300) }; drawing.AddChild(surface);
        _canvas = new LevelCanvas { Session = _session }; surface.AddChild(_canvas); _canvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _canvas.Changed += Refresh; _canvas.SelectionChanged += RefreshInspector; _canvas.Message += Status; _canvas.PointerInfo += value => _coordinates.Text = value;
        var overlays = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }; surface.AddChild(overlays); overlays.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide); overlays.OffsetLeft = 8; overlays.OffsetTop = 8; overlays.OffsetRight = -8;
        var helpers = new HBoxContainer(); helpers.AddThemeConstantOverride("separation", 2); overlays.AddChild(CompactCard(helpers));
        // 辅助开关保留文档内原有字段，只缩小显示和调整位置。
        void Toggle(string icon, string title, Func<DrawingSettings, bool> read, Action<DrawingSettings, bool> write)
        {
            var c = new CheckBox { Icon = UiIcon(icon), TooltipText = title, CustomMinimumSize = new Vector2(30, 30) }; c.AddThemeIconOverride("checked", new ImageTexture()); c.AddThemeIconOverride("unchecked", new ImageTexture());
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" }) c.AddThemeStyleboxOverride(state, UiTheme.Track(new StyleBoxFlat { BgColor = new Color(state.Contains("pressed") ? "e1e9ff" : "ffffff"), ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 }));
            c.Toggled += value => { if (_refreshing) return; write(_session.Document.Settings, value); _canvas.Commit(); }; helpers.AddChild(c); _checks.Add((c, read));
        }
        Toggle("grid", "显示网格", s => s.Grid, (s, v) => s.Grid = v); Toggle("names", "显示对象名称", s => s.ShowNames, (s, v) => s.ShowNames = v); Toggle("ruler", "显示标尺", s => s.Ruler, (s, v) => s.Ruler = v); Toggle("crosshair", "十字辅助线", s => s.Crosshair, (s, v) => s.Crosshair = v); Toggle("angles", "常用角吸附", s => s.Angles, (s, v) => s.Angles = v); Toggle("quantize", "角度倍数吸附", s => s.Quantize, (s, v) => s.Quantize = v);
        overlays.AddChild(Spacer()); var grid = new VBoxContainer(); overlays.AddChild(CompactCard(grid)); var gridHeader = new HBoxContainer(); grid.AddChild(gridHeader);
        var gridFields = new VBoxContainer { Visible = false }; grid.AddChild(gridFields); gridHeader.AddChild(IconButton("settings", "展开 / 收起网格与吸附设置", () => gridFields.Visible = !gridFields.Visible)); gridHeader.AddChild(Text("网格设置", 12));
        _gridStep = Number(1, .01, 10000); _angleStep = Number(10, .01, 180, " °"); Field(gridFields, "网格间距", _gridStep); Field(gridFields, "角度步长", _angleStep);
        _gridStep.ValueChanged += v => { if (!_refreshing) { _session.Document.Settings.GridStep = v; _canvas.Commit(); } }; _angleStep.ValueChanged += v => { if (!_refreshing) { _session.Document.Settings.AngleStep = v; _canvas.Commit(); } };
        MakeCanvasOverlayTransparent(overlays);
        BuildInspector(drawing);
        var footer = new HBoxContainer(); page.AddChild(footer); _status = Text("中键平移 · 滚轮缩放 · 左键绘制 · Enter 完成", 12, "7d8798"); _status.SizeFlagsHorizontal = SizeFlags.ExpandFill; _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; footer.AddChild(_status); _coordinates = Text("单位：米", 11, "7d8798"); footer.AddChild(_coordinates);
    }

    /// <summary>浮层仅由按钮和输入框接收鼠标，容器、标签及伸缩空白不遮挡画布。</summary>
    private static void MakeCanvasOverlayTransparent(Control control)
    {
        if (control is not BaseButton && control is not SpinBox && control is not LineEdit)
            control.MouseFilter = MouseFilterEnum.Ignore;
        foreach (var child in control.GetChildren())
            if (child is Control nested) MakeCanvasOverlayTransparent(nested);
    }

    /// <summary>创建紧凑的画布浮层卡片，空白处不截获画布事件。</summary>
    private static PanelContainer CompactCard(Control content)
    {
        var panel = Card(content); panel.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        panel.ThemeTypeVariation = "CompactPanel"; return panel;
    }

    /// <summary>添加可以在同一分类内换行的图标工具组。</summary>
    private void AddToolGroup(HBoxContainer parent, (string Id, string Title)[] tools, bool presets = false)
    {
        if (presets) parent.AddChild(new VSeparator { CustomMinimumSize = new Vector2(1, 32) });
        var group = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(100, 0) }; parent.AddChild(group);
        foreach (var (id, title) in tools) { string key = presets ? "preset:" + id : id; var button = IconButton(id, title, () => { _canvas.SetTool(key); Refresh(); }); button.ToggleMode = true; group.AddChild(button); _tools[key] = button; }
    }
}
