using Godot;
using System.Collections.Generic;

namespace GameDevTools;

/// <summary>为运行时原生弹窗、文件选择器和颜色选择器提供中文翻译。</summary>
public static class UiLocalization
{
    /// <summary>原生控件运行时的完整中文文本映射。</summary>
    private static readonly Dictionary<string, string> Messages = new()
    {
        ["OK"] = "确定", ["Cancel"] = "取消", ["Close"] = "关闭", ["Open"] = "打开", ["Save"] = "保存", ["Select"] = "选择", ["Yes"] = "是", ["No"] = "否",
        ["Open a File"] = "打开文件", ["Open File(s)"] = "打开文件", ["Open Files"] = "打开多个文件", ["Open a Directory"] = "打开目录", ["Select a Directory"] = "选择目录", ["Save a File"] = "保存文件", ["Warning!"] = "提示", ["Error!"] = "错误", ["Please Confirm..."] = "请确认",
        ["Copy"] = "复制", ["Cut"] = "剪切", ["Paste"] = "粘贴", ["Select All"] = "全选", ["Clear"] = "清空", ["Undo"] = "撤销", ["Redo"] = "重做",
        ["Path:"] = "路径：", ["File:"] = "文件名：", ["Name:"] = "名称：", ["Filter:"] = "筛选：", ["Favorites:"] = "收藏目录：", ["Recent:"] = "最近访问：", ["Directories & Files:"] = "文件与目录：",
        ["All Files (*.*)"] = "全部文件 (*.*)", ["All Files (*)"] = "全部文件 (*)", ["All Recognized"] = "全部支持的文件", ["Select Current Folder"] = "选择当前文件夹",
        ["Go to previous folder."] = "返回上一个文件夹", ["Go to next folder."] = "前进到下一个文件夹", ["Go to parent folder."] = "返回上一级文件夹",
        ["Refresh files."] = "刷新文件列表", ["(Un)favorite current folder."] = "收藏 / 取消收藏当前文件夹", ["Create a new folder."] = "新建文件夹", ["Create Folder"] = "新建文件夹",
        ["Toggle the visibility of hidden files."] = "显示 / 隐藏隐藏文件", ["View items as a grid of thumbnails."] = "以缩略图显示", ["View items as a list."] = "以列表显示", ["Toggle the visibility of the filter for file names."] = "显示 / 隐藏文件名筛选", ["Sort files"] = "文件排序",
        ["Sort by Name (Ascending)"] = "名称升序", ["Sort by Name (Descending)"] = "名称降序", ["Sort by Type (Ascending)"] = "类型升序", ["Sort by Type (Descending)"] = "类型降序", ["Sort by Modified Time (Newest First)"] = "修改时间（最新优先）", ["Sort by Modified Time (Oldest First)"] = "修改时间（最早优先）",
        ["Could not create folder."] = "无法创建文件夹。", ["Invalid extension, or empty filename."] = "扩展名无效或文件名为空。", ["File exists, overwrite?"] = "文件已存在，是否覆盖？", ["Please select a file."] = "请选择文件。",
        ["Delete the selected file?\nDepending on your filesystem configuration, the files will either be moved to the system trash or deleted permanently."] = "删除选中的文件？\n文件将根据系统设置移入回收站或永久删除。",
        ["Select a picker shape."] = "选择取色面板形状", ["Select a picker mode."] = "选择颜色模式", ["RGB"] = "红绿蓝", ["HSV"] = "色相 / 饱和 / 明度", ["Linear"] = "线性", ["OKHSL"] = "感知色彩",
        ["R"] = "红", ["G"] = "绿", ["B"] = "蓝", ["A"] = "透明", ["H"] = "色相", ["S"] = "饱和", ["V"] = "明度", ["L"] = "亮度", ["I"] = "强度",
        ["Hex"] = "色值", ["Swatches"] = "预设颜色", ["Recent Colors"] = "最近使用的颜色", ["Colorized Sliders"] = "显示彩色滑块", ["Show all options available."] = "显示全部颜色选项", ["Add current color as a preset."] = "将当前颜色添加到预设",
        ["Enter a hex code (\"#ff0000\") or named color (\"red\")."] = "输入十六进制色值（如 #ff0000）或颜色英文名（如 red）。",
        ["HSV Rectangle"] = "色相饱和度矩形", ["HSV Wheel"] = "色相环", ["VHS Circle"] = "明度色相圆盘", ["OKHSL Circle"] = "感知色彩圆盘", ["OK HS Rectangle"] = "感知色相饱和度矩形", ["OK HL Rectangle"] = "感知色相亮度矩形",
        ["Pick a color from the screen."] = "从屏幕取色", ["Pick a color from the application window."] = "从软件窗口取色", ["Screen Recording permission missing!"] = "缺少屏幕录制权限",
        ["Screen Recording permission is required to pick colors from the other application windows.\nClick here to request access..."] = "从其他软件窗口取色需要屏幕录制权限。\n点击此处申请权限。",
        ["Revert to the old color."] = "恢复原来的颜色", ["Edit Alpha"] = "编辑透明度", ["Raw Mode"] = "原始数值模式", ["Delete"] = "删除", ["Remove"] = "移除",
    };

    /// <summary>在创建界面之前注册运行时翻译，同时覆盖 Godot 原生控件文案。</summary>
    public static void Initialize()
    {
        var translation = new Translation { Locale = "zh_CN" };
        foreach (var (source, chinese) in Messages) translation.AddMessage(source, chinese);
        TranslationServer.AddTranslation(translation); TranslationServer.SetLocale("zh_CN");
    }

    /// <summary>枚举颜色选择器的内部控件，不影响颜色数值或预设数据。</summary>
    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (Node child in node.GetChildren(true)) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }

    /// <summary>原生颜色通道标签禁用了自动翻译，因此在更新模式后直接替换显示文案。</summary>
    public static void RefreshColorChannels(ColorPicker picker)
    {
        foreach (var node in Descendants(picker))
            if (node is Label label && label.Text.Length == 1 && Messages.TryGetValue(label.Text, out string? chinese))
            {
                label.Text = chinese; label.TooltipText = chinese; label.AutowrapMode = TextServer.AutowrapMode.Off; label.CustomMinimumSize = new Vector2(42, 0);
            }
    }

    /// <summary>绑定颜色与模式切换事件，确保红绿蓝、透明度及 HSV 通道始终使用中文。</summary>
    public static void ConfigureColorPicker(ColorPickerButton button)
    {
        var picker = button.GetPicker();
        // 延迟到原生控件完成模式切换后再更新通道标签。
        void RefreshLater() => Callable.From(() => RefreshColorChannels(picker)).CallDeferred();
        picker.ColorChanged += _ => RefreshLater(); picker.VisibilityChanged += RefreshLater;
        foreach (var node in Descendants(picker))
        {
            if (node is OptionButton choice) choice.ItemSelected += _ => RefreshLater();
            else if (node is BaseButton action) action.Pressed += RefreshLater;
        }
        RefreshColorChannels(picker);
    }
}
