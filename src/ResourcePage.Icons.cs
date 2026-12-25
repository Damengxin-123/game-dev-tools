using Godot;
using System;
using System.Linq;

namespace GameDevTools;

/// <summary>项目资源中的图标集合工作区，共享稳定图标索引而不复制旧引用。</summary>
public partial class ResourcePage
{
    /// <summary>图标集合的独立成员编辑器。</summary>
    internal ItemStudioPage IconEditor { get; private set; } = null!;
    /// <summary>普通资源的界面内容，与图标集合编辑器互斥显示。</summary>
    private VBoxContainer _regularResources = null!;
    /// <summary>当前工作区是否显示图标集合。</summary>
    internal bool IconsVisible => IconEditor != null && IconEditor.Visible;
    /// <summary>完成普通资源布局后创建图标编辑视图。</summary>
    private void BuildIconEditor()
    {
        var controls = GetChildren().OfType<Control>().ToArray();
        _regularResources = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; AddChild(_regularResources);
        foreach (var control in controls) { RemoveChild(control); _regularResources.AddChild(control); }
        IconEditor = new ItemStudioPage { SharedStore = true, Visible = false }; AddChild(IconEditor);
        UseAsItemIcon = ChooseIconCollection;
    }
    /// <summary>项目切换时将图标编辑器绑定到当前统一索引，不另取锁。</summary>
    internal void BindIcons(ItemStore store) { IconEditor.BindStore(store); ShowIconEditor(false); }
    /// <summary>按工作区文件切换普通资源和图标编辑器。</summary>
    private void ShowIconEditor(bool show) { IconEditor.Visible = show; _regularResources.Visible = !show; }
    /// <summary>在项目资源目录中创建一个图标集合。</summary>
    private void NewIconCollection() => Guard(() => { ShowIconEditor(true); IconEditor.CollectionDialog(kind: "assets"); });
    /// <summary>图标集合右键命令复用成员仓库，并确保创建时显示对应工作区。</summary>
    private System.Collections.Generic.List<ExplorerContextCommand> IconCommands(ExplorerEntry target)
    {
        return IconEditor.ContextCommands(target).Select(command => command with { Run = () => Guard(() => { ShowIconEditor(true); command.Run(); }) }).ToList();
    }
    /// <summary>普通项目图片可添加到指定图标集合，取消选择时不写入任何记录。</summary>
    private void ChooseIconCollection(string path, string name)
    {
        var store = IconEditor.Store; if (store == null) return;
        var collections = store.CollectionsOf("assets").ToArray();
        if (collections.Length == 0) { Report("请先在项目资源的图标目录中右键新建图标集合。"); return; }
        var dialog = new ConfirmationDialog { Title = "添加到图标集合", OkButtonText = "添加", CancelButtonText = "取消", DialogHideOnOk = false };
        var choice = new OptionButton { CustomMinimumSize = new Vector2(360, 40) };
        foreach (var collection in collections) choice.AddItem("图标 / " + ItemStore.Text(collection, "name"));
        dialog.AddChild(choice); AddChild(dialog);
        dialog.Confirmed += () => Try(() =>
        {
            var target = collections[choice.Selected]; store.ImportImages([path], ItemStore.Text(target, "category"), name, ItemStore.Text(target, "id"));
            Report("已添加到图标集合：" + ItemStore.Text(target, "name")); dialog.Hide(); dialog.QueueFree();
        });
        dialog.Canceled += dialog.QueueFree; dialog.PopupCentered();
    }
    /// <summary>刷新 MCP 保存后的图标资料，未保存的输入保持不变。</summary>
    internal void ReloadIcons() => IconEditor.ReloadSavedSelection();
}
