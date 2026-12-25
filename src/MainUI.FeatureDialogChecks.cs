using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>逐个调用其他功能的真实弹窗工厂，检查统一样式是否完整覆盖。</summary>
public partial class MainUI
{
    /// <summary>只使用临时项目，并取消所有窗口，不执行导出、删除或资料修改。</summary>
    private async Task CheckFeatureDialogLayout(bool visual)
    {
        // 查找业务窗口，原生文件选择器不属于自绘样式的验证范围。
        IEnumerable<AcceptDialog> Windows(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is AcceptDialog dialog) yield return dialog;
                foreach (var nested in Windows(child)) yield return nested;
            }
        }
        // 读取实际控件和嵌套表单，不进入下拉菜单等子窗口。
        IEnumerable<Control> Controls(Node node)
        {
            foreach (var child in node.GetChildren(true))
            {
                if (child is Window) continue;
                if (child is Control control) yield return control;
                foreach (var nested in Controls(child)) yield return nested;
            }
        }
        // 留出原生窗口、容器和字体的布局帧。
        async Task Settle() { for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // 报告真实窗口名称和异常尺寸，避免仅验证主题属性。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("全功能弹窗检查失败：" + message); }
        string temporary = Path.Combine(Path.GetTempPath(), "FeatureDialogs-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        OpenGame(GameProject.Create(temporary, "弹窗布局验证"), false);
        string level = _game!.NewLevelPath(_game.LevelsPath, "布局检查"); LevelDocument.AtomicWrite(level, new LevelDocument { Title = "布局检查" }.Json()); RefreshLevelTree();
        var cases = new List<(string Name, Action Show)> {
            ("关卡_命名", () => AskName("关卡命名检查", "布局检查", _ => { })),
            ("关卡_移动", () => MoveLevel(level)),
            ("关卡_删除确认", () => DeleteLevelEntry(level)),
            ("关卡_PNG导出选项", () => BeginExport(false)),
            ("关卡_SVG导出选项", () => BeginExport(true)),
            ("关卡_保存确认", () => _unsaved.PopupCentered(new Vector2I(500, 180)))
        };
        cases.AddRange(_uiDesignStudio.DialogAuditCases()); cases.AddRange(_itemStudio.DialogAuditCases()); cases.AddRange(_resourceStudio.DialogAuditCases());
        cases.AddRange(_characterStudio.DialogAuditCases()); cases.AddRange(_backgroundStudio.DialogAuditCases());
        cases.AddRange(_graphStudio.DialogAuditCases()); cases.AddRange(_timelineStudio.DialogAuditCases());
        var results = new List<string>(); string output = ProjectSettings.GlobalizePath("res://build/验证/弹窗/各功能"); if (visual) Directory.CreateDirectory(output);
        foreach (var (name, show) in cases)
        {
            show(); await Settle();
            var popup = Windows(this).Single(d => d.Visible && d is not FileDialog { UseNativeDialog: true });
            var controls = Controls(popup).Where(c => c.IsVisibleInTree()).ToArray(); int font = Math.Max(16, Theme.DefaultFontSize);
            foreach (var control in controls)
            {
                if (control is Label or BaseButton or LineEdit or ItemList or Tree)
                    Require(control.GetThemeFontSize("font_size") >= font, name + "字号过小：" + control.GetClass());
                if (control is LineEdit or OptionButton or SpinBox)
                    Require(control.Size.Y >= 36 && control.Size.Y <= font + 30, name + "单行输入高度异常：" + control.Size);
            }
            foreach (var button in popup.GetOkButton().GetParent().GetChildren().OfType<Button>().Where(b => b.Visible))
            {
                if (button.Disabled) Require(((StyleBoxFlat)button.GetThemeStylebox("disabled")).BorderColor == UiTheme.Color("border"), name + "禁用按钮没有使用当前主题");
                Require(((StyleBoxFlat)button.GetThemeStylebox("focus")).BorderColor == UiTheme.Color("accent"), name + "按钮聚焦边框不统一");
                Require(button.Size.X >= 84 && button.Size.Y >= 36, name + "操作按钮过小：" + button.Text + " " + button.Size);
                Require(button.GetGlobalRect().End.X <= popup.GetVisibleRect().End.X + 1 && button.GetGlobalRect().End.Y <= popup.GetVisibleRect().End.Y + 1, name + "按钮越过窗口边界");
            }
            if (popup == _exportOptions)
            {
                var form = popup.GetChildren().OfType<VBoxContainer>().Single();
                float last = form.GetChildren().OfType<Control>().Where(c => c.Visible).Max(c => c.GetGlobalRect().End.Y);
                Require(popup.GetOkButton().GetGlobalRect().Position.Y - last <= 36, name + "保留了多余的固定表单高度");
            }
            foreach (var list in controls.OfType<ItemList>()) Require(list.Size.Y >= 100, name + "选择列表被压缩");
            var panel = (StyleBoxFlat)popup.GetThemeStylebox("panel", "AcceptDialog"); Require(panel.ContentMarginLeft == 16 && panel.ContentMarginTop == 16, name + "窗口留白未统一");
            if (visual) { RenderingServer.ForceDraw(); using var image = popup.GetTexture().GetImage(); image.SavePng(Path.Combine(output, name + ".png")); }
            results.Add(name + "：通过，窗口 " + popup.Size + "，字号 " + font);
            popup.Hide(); popup.EmitSignal(AcceptDialog.SignalName.Canceled); await Settle();
        }
        Require(File.Exists(level), "取消删除后保留验证文件");
        if (visual) File.WriteAllLines(Path.Combine(output, "检查结果.txt"), results);
        GD.Print($"PASS 全功能弹窗：{cases.Count} 个真实弹窗 / 关卡与导出选项 / UI 设计 / 物品与图标选择器 / 资源 / 人物与背景 / 节点图 / 时间线 / 字号、行高、按钮与留白 / 取消不修改资料");
    }
}

/// <summary>UI 命名、删除和保存窗口的真实检查入口。</summary>
public partial class UiDesignPage
{
    /// <summary>返回本页面各类业务弹窗，仅显示后取消。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases() => new (string, Action)[] {
        ("UI设计_命名", () => AskName("UI 名称检查", "界面名称", _ => { })),
        ("UI设计_删除确认", () => Confirm("确定删除这个界面？此处仅检查弹窗布局。", () => { })),
        ("UI设计_保存确认", () => _unsaved.PopupCentered(new Vector2I(500, 180))) };
}

/// <summary>物品的命名、搜索列表、保存和错误窗口检查入口。</summary>
public partial class ItemStudioPage
{
    /// <summary>覆盖带搜索的复杂选择器和动态创建的确认窗口。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases() => new (string, Action)[] {
        ("物品_集合命名", () => CollectionDialog()),
        ("物品_记录选择", () => PickRecord("items", "选择物品检查", _ => { })),
        ("物品_图标选择", () => PickRecord("assets", "选择图标检查", _ => { }, true)),
        ("物品_分类选择", () => PickCategory("items", "选择分类检查", "物品.材料", _ => { })),
        ("物品_保存确认", () => { Dirty = true; Guard(() => { }); Dirty = false; }),
        ("物品_错误提示", () => Report("检查中文错误提示的字体、换行与操作按钮。", true)) };
}

/// <summary>资源命名、分类移动和保存窗口检查入口。</summary>
public partial class ResourcePage
{
    /// <summary>在临时资源库准备分类并覆盖实际窗口。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases()
    {
        string category = Store!.SaveCategory("", "检查分类", "");
        return new (string, Action)[] {
            ("资源_命名", () => AskName("资源命名检查", "资源名称", _ => { })),
            ("资源_移动分类", () => { _filter = category; MoveCategory(); }),
            ("资源_保存确认", () => _unsaved.PopupCentered(new Vector2I(500, 180))) };
    }
}

/// <summary>人物和背景的命名、移动、保存窗口检查入口。</summary>
public partial class LorePage
{
    /// <summary>覆盖两个独立页面共用的弹窗工厂。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases()
    {
        string category = CreateCategory("检查分类", "")!.Id; Save();
        return new (string, Action)[] {
            (Label + "_命名", () => AskName(Label + "命名检查", "条目名称", _ => { })),
            (Label + "_移动分类", () => ContextMoveCategory(category)),
            (Label + "_保存确认", () => _unsaved.PopupCentered(new Vector2I(500, 180))) };
    }
}

/// <summary>节点图的命名、移动、保存及错误窗口检查入口。</summary>
public partial class DesignTreePage
{
    /// <summary>操作均在确认之前取消，不创建或移动节点图文件。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases() => new (string, Action)[] {
        (Title + "_命名", () => AskName(Title + "命名检查", "节点图名称", _ => { })),
        (Title + "_移动分类", () => ChooseCategory(Path.Combine(Library!.Root, "布局检查" + Library.Extension), false)),
        (Title + "_保存确认", () => _unsaved.PopupCentered(new Vector2I(490, 180))),
        (Title + "_错误提示", () => Report("检查" + Title + "的错误说明与可读按钮，不修改当前设计数据。", true)) };
}

/// <summary>时间线保存窗口检查入口。</summary>
public partial class TimelinePage
{
    /// <summary>时间线的创建与编辑在画布内，另存为使用系统文件选择器。</summary>
    internal IEnumerable<(string Name, Action Show)> DialogAuditCases() => new (string, Action)[] {
        ("时间线_保存确认", () => _unsaved.PopupCentered(new Vector2I(500, 180))) };
}
