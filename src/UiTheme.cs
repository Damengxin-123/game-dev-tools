using Godot;
using System;
using System.Collections.Generic;

namespace GameDevTools;

/// <summary>管理工作台配色及旧页面的局部样式绑定，不改动文档中的业务颜色。</summary>
internal static class UiTheme
{
    /// <summary>当前原生控件主题。</summary>
    private static Theme _theme = null!;
    /// <summary>按原生实例标识更新局部样式，释放页面后不会保留控件。</summary>
    private static readonly List<Func<bool>> Bindings = new();

    /// <summary>读取统一语义颜色。</summary>
    internal static Color Color(string role) => _theme.GetColor(role, "Workbench");

    /// <summary>载入主题并更新已创建的局部样式。</summary>
    internal static Theme Load(string id, int fontSize)
    {
        using var factory = GD.Load<GDScript>("res://scripts/界面主题.gd").New().AsGodotObject();
        _theme = factory.Call("create_theme", id).As<Theme>();
        _theme.DefaultFontSize = fontSize;
        Bindings.RemoveAll(update => !update());
        return _theme;
    }

    /// <summary>将旧版固定界面色映射为语义颜色，红色编辑手柄保持醒目。</summary>
    internal static Color Legacy(Color source, bool surface = false)
    {
        if (source.A == 0) return source;
        string hex = source.ToHtml(false).ToLowerInvariant();
        if (hex is "ef343f" or "ed3544" or "ef4444") return source;
        string role;
        if (surface)
            role = source.R > .86f && source.G > .86f && source.B > .86f
                ? (source.B - source.R > .035f ? "selected" : "card") : "border";
        else if (hex is "315ee7" or "426eef" or "6287d8" or "365b85" or "345778" or "183653") role = "accent";
        else if (source.G > source.R * 1.5f && source.G > source.B) role = "success";
        else if (source.R > .6f && source.R > source.G * 1.5f) role = "error";
        else role = Math.Max(source.R, Math.Max(source.G, source.B)) > .4f ? "muted" : "text";
        var result = Color(role); result.A = source.A; return result;
    }

    /// <summary>登记并立即应用文字或网格覆盖色，后续切换不丢失原始语义。</summary>
    internal static void SetColor(Control control, string name, Color source)
    {
        ulong instance = control.GetInstanceId();
        // 按原生实例标识查找，避免托管包装被回收后漏掉仍显示的控件。
        bool Update()
        {
            if (GodotObject.InstanceFromId(instance) is not Control target) return false;
            target.AddThemeColorOverride(name, name.StartsWith("grid_") ? Color(name == "grid_major" ? "border" : "input") : Legacy(source)); return true;
        }
        Bindings.Add(Update); Update();
    }

    /// <summary>登记复用的局部背景资源，直接更新资源而不重建编辑对象。</summary>
    internal static StyleBoxFlat Track(StyleBoxFlat box)
    {
        var fill = box.BgColor; var border = box.BorderColor;
        ulong instance = box.GetInstanceId();
        // 原始配色只保存一次，反复切换不会累积颜色偏移。
        bool Update()
        {
            if (GodotObject.InstanceFromId(instance) is not StyleBoxFlat target) return false;
            target.BgColor = Legacy(fill, true);
            target.BorderColor = border.ToHtml(false) is "ef343f" or "ed3544" ? border : Color("border");
            return true;
        }
        Bindings.Add(Update); Update(); return box;
    }
}
