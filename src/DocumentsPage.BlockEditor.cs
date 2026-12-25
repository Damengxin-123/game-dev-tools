using Godot;
using System;
using System.Text.Json;

namespace GameDevTools;

/// <summary>内容块编辑器的原生入口，正文交互与项目保存共用已有会话。</summary>
public partial class DocumentsPage
{
    /// <summary>可折叠的目录与样式侧栏。</summary>
    private VSplitContainer _documentSidebar = null!;

    /// <summary>创建正文快捷插入菜单和内容块管理入口。</summary>
    private void BuildBlockTools(HFlowContainer toolbar)
    {
        var insert = new MenuButton { Text = "插入", Flat = false }; toolbar.AddChild(insert);
        var blocks = new (string Title, string Kind)[] { ("正文", "p"), ("待办清单", "task"), ("无序列表", "bullet"), ("有序列表", "ordered"),
            ("引用", "quote"), ("高亮块", "callout"), ("代码块", "code"), ("分割线", "divider"), ("表格（3 × 3）", "table"), ("两栏布局", "columns2"), ("三栏布局", "columns3") };
        foreach (var item in blocks) insert.GetPopup().AddItem(item.Title);
        insert.GetPopup().IdPressed += index => Run(async () => { await BodyScript("block(" + JsonSerializer.Serialize(blocks[(int)index].Kind) + ")"); await CaptureBody(); });
        var manage = new MenuButton { Text = "内容块", Flat = false }; toolbar.AddChild(manage);
        foreach (string label in new[] { "上移当前块", "下移当前块", "复制当前块", "删除当前块", "折叠 / 展开章节" }) manage.GetPopup().AddItem(label);
        manage.GetPopup().IdPressed += index => Run(async () => { await BodyScript("blockAction(" + JsonSerializer.Serialize(new[] { "up", "down", "duplicate", "delete", "fold" }[(int)index]) + ",currentBlock()?.dataset.blockId)"); await CaptureBody(); });
        EditorButton(toolbar, "链接", LinkDialog, "插入或修改链接（Ctrl+K）");
        EditorButton(toolbar, "查找", () => Run(() => BodyScript("showFind()")), "查找与替换（Ctrl+F）");
        var sidebar = new Button { Text = "侧栏", TooltipText = "显示 / 隐藏目录与样式", FocusMode = FocusModeEnum.None }; toolbar.AddChild(sidebar);
        sidebar.Pressed += () => _documentSidebar.Visible = !_documentSidebar.Visible;
    }

    /// <summary>链接对话框通过 JSON 传参，保留正文选区并校验地址类型。</summary>
    private void LinkDialog() => Run(async () =>
    {
        string current = JsonSerializer.Deserialize<string>(await BodyScript("selectedLink()")) ?? "";
        var input = new LineEdit { Text = current.Length > 0 ? current : "https://", PlaceholderText = "https://… 或 #文档内锚点" };
        var dialog = new ConfirmationDialog { ForceNative = true, Title = "插入链接", OkButtonText = "应用", CancelButtonText = "取消", DialogHideOnOk = false };
        AddChild(dialog); dialog.AddChild(input);
        dialog.Confirmed += () =>
        {
            string url = input.Text.Trim();
            if (!url.StartsWith('#') && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))) { ShowNotice("请输入 http、https 或文档内锚点链接。"); return; }
            dialog.Hide(); dialog.QueueFree(); Run(async () => { await BodyScript("setLink(" + JsonSerializer.Serialize(url) + ")"); await CaptureBody(); });
        };
        dialog.Canceled += dialog.QueueFree; dialog.PopupCentered(new Vector2I(460, 140)); input.GrabFocus(); input.SelectAll();
    });

    /// <summary>处理正文发起的本地原生对话框请求，不替换当前文档。</summary>
    private void HandleBlockEditorAction(string action)
    {
        if (_busy || _document == null) return;
        switch (action)
        {
            case "image": ImageDialog(); break; case "link": LinkDialog(); break;
            case "save": Run(SaveDocument); break; case "rename": RenameDocument(); break;
        }
    }
}
