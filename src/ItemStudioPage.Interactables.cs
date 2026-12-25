using Godot;
using System;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>可交互单位仅配置外观和交互设定，复用集合成员的保存与草稿管理。</summary>
public partial class ItemStudioPage
{
    /// <summary>绘制单位的文字功能、设定、破坏开关及效果图。</summary>
    private void RenderInteractable()
    {
        var draft = _draft!;
        TextField(draft, "function", "功能", true);
        TextField(draft, "description", "设定", true);
        var destructible = new CheckBox { Text = "是否可破坏", ButtonPressed = draft["destructible"]!.GetValue<bool>() };
        destructible.Toggled += value => { draft["destructible"] = value; Changed(); }; _form.AddChild(destructible);
        _form.AddChild(Label("效果图"));
        string id = ItemStore.Text(draft, "iconId");
        var asset = Store!.Find("assets", id);
        var preview = new TextureRect { CustomMinimumSize = new Vector2(280, 240), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        if (asset != null)
        {
            using var image = Image.LoadFromFile(Store.AssetPath(ItemStore.Text(asset, "file")));
            if (image != null && !image.IsEmpty())
            {
                var texture = ImageTexture.CreateFromImage(image); preview.Texture = texture;
                preview.TreeExited += texture.Dispose;
            }
        }
        _form.AddChild(preview);
        if (asset == null) _form.AddChild(Label("尚未添加效果图"));
        var actions = new HFlowContainer(); _form.AddChild(actions);
        actions.AddChild(Button("导入效果图", () => ImportInteractableImage(draft)));
        actions.AddChild(Button("选择已有图片", () => PickRecord("assets", "选择效果图", selected => { draft["iconId"] = selected; Changed(); RenderForm(); })));
        actions.AddChild(Button("移除效果图", () => { draft["iconId"] = ""; Changed(); RenderForm(); }));
        if (asset != null) actions.AddChild(Button("查看原图", () => Try(() => OS.ShellOpen(Store.AssetPath(ItemStore.Text(asset, "file"))))));
    }

    /// <summary>导入项目内图片并绑定到发起操作的草稿，取消选择不改变记录。</summary>
    private void ImportInteractableImage(JsonObject draft)
    {
        var store = Store!;
        var dialog = new FileDialog { Title = "导入可交互单位效果图", FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; 效果图片"], UseNativeDialog = true };
        dialog.Title = "导入可交互单位效果图"; AddChild(dialog);
        dialog.FileSelected += path =>
        {
            Try(() =>
            {
                if (Store != store || _draft != draft) throw new InvalidOperationException("当前单位已切换，请重新选择效果图。");
                draft["iconId"] = store.ImportImages([path], "通用").Single();
                Changed(); RenderForm();
            });
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree; dialog.PopupCenteredRatio(.7f);
    }
}
