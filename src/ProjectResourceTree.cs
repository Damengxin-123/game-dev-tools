using Godot;
using System;

namespace GameDevTools;

/// <summary>统一资源树中的拖放交互，仍交由功能页校验和提交。</summary>
public partial class ProjectResourceTree : Tree
{
    /// <summary>由统一管理器解析节点对应的资源。</summary>
    internal Func<string, ExplorerEntry?>? Resolve { get; set; }

    /// <summary>从资源树记录开始拖动，显示名称作为预览。</summary>
    public override Variant _GetDragData(Vector2 atPosition)
    {
        var item = GetItemAtPosition(atPosition); var entry = Resolve?.Invoke(item?.GetMetadata(0).AsString() ?? "");
        if (entry == null || entry.DragKey.Length == 0) return default;
        SetDragPreview(new Label { Text = entry.Title });
        return new Godot.Collections.Dictionary { ["projectResource"] = entry.DragKey };
    }

    /// <summary>仅允许业务适配器明确支持的记录移动。</summary>
    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        DropModeFlags = (int)DropModeFlagsEnum.OnItem;
        if (data.VariantType != Variant.Type.Dictionary) return false;
        var map = data.AsGodotDictionary(); if (!map.ContainsKey("projectResource")) return false;
        var entry = Resolve?.Invoke(GetItemAtPosition(atPosition)?.GetMetadata(0).AsString() ?? "");
        return entry?.CanDrop?.Invoke(map["projectResource"].AsString()) == true;
    }

    /// <summary>在原业务草稿保护之后提交一次移动。</summary>
    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (!_CanDropData(atPosition, data)) return;
        Resolve?.Invoke(GetItemAtPosition(atPosition)!.GetMetadata(0).AsString())?.Drop?.Invoke(data.AsGodotDictionary()["projectResource"].AsString());
    }
}
