using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>关卡标签之间交换完整会话，固定主会话对象以兼容 MCP 引用。</summary>
public sealed partial class DocumentSession
{
    /// <summary>交换文档、撤销历史、保存点和文件锁，不重新读盘。</summary>
    internal void SwapWorkspace(DocumentSession other)
    {
        (Document, other.Document) = (other.Document, Document); (Path, other.Path) = (other.Path, Path);
        (_saved, other._saved) = (other._saved, _saved); (_history, other._history) = (other._history, _history);
        (_position, other._position) = (other._position, _position); (_lock, other._lock) = (other._lock, _lock);
        (_lockPath, other._lockPath) = (other._lockPath, _lockPath);
    }
}

/// <summary>节点图标签之间交换独立的文件历史与锁。</summary>
public sealed partial class DesignTreeSession
{
    /// <summary>交换文件会话，保留页面和业务接口引用。</summary>
    internal void SwapWorkspace(DesignTreeSession other)
    {
        (Document, other.Document) = (other.Document, Document); (Path, other.Path) = (other.Path, Path);
        (_saved, other._saved) = (other._saved, _saved); (_disk, other._disk) = (other._disk, _disk);
        (_history, other._history) = (other._history, _history); (_cursor, other._cursor) = (other._cursor, _cursor);
        (_lock, other._lock) = (other._lock, _lock);
    }
}

/// <summary>保存关卡标签的视口和未完成绘图。</summary>
public partial class LevelCanvas
{
    /// <summary>捕获可恢复的画布状态，先结束已完成的拖动。</summary>
    internal Action CaptureWorkspaceView()
    {
        EndInteraction(); int selected = Selected, vertex = Vertex; float zoom = Zoom; var origin = _origin;
        string tool = Tool; var style = Style.Clone(); var draft = Draft.Clone();
        return () => { Selected = selected; Vertex = vertex; Zoom = zoom; _origin = origin; Tool = tool; Style = style; Draft = draft; Sync(); UpdatePreview(); SelectionChanged?.Invoke(); };
    }
}

/// <summary>保存 UI 标签的画布位置、选择和绘图草稿。</summary>
public partial class UiDesignCanvas
{
    /// <summary>捕获视口状态；多边形草稿独立于项目共享数据。</summary>
    internal Action CaptureWorkspaceView()
    {
        string screen = ScreenId, tool = Tool; string[] selected = Selection.ToArray(); float zoom = Zoom;
        var origin = _origin; var points = _polygon.ToArray(); bool grid = Grid, snap = Snap, preview = Preview;
        return () => { ScreenId = screen; Tool = tool; Zoom = zoom; _origin = origin; Grid = grid; Snap = snap; Preview = preview; Select(selected); _polygon.Clear(); _polygon.AddRange(points); Sync(); Redraw(); };
    }
}

/// <summary>保存时间线标签的视口位置。</summary>
public partial class TimelineCanvas
{
    /// <summary>结束拖动并捕获当前条目与视口。</summary>
    internal Action CaptureWorkspaceView()
    {
        Flush(); string selected = Selected; double pan = _panX, scale = _scale; float axis = _axisY;
        return () => { _panX = pan; _scale = scale; _axisY = axis; Select(selected); RefreshVisuals(); };
    }
}

/// <summary>物品标签保留独立草稿，共享同一个项目仓库。</summary>
public partial class ItemStudioPage
{
    /// <summary>当前草稿的记录身份，新建但未保存的记录也拥有稳定标识。</summary>
    internal string WorkspaceResourceId => _collection;
    /// <summary>当前记录所属类型。</summary>
    internal string WorkspaceKind => _kind;
    /// <summary>当前记录显示名称。</summary>
    internal string WorkspaceTitle => ItemStore.Text(Store?.FindCollection(_collection), "name");
    /// <summary>向 MCP 报告其他标签中的物品草稿。</summary>
    internal Func<bool>? WorkspaceHasDrafts { get; set; }
    /// <summary>暂存当前草稿并返回恢复动作，不保存到磁盘。</summary>
    internal (Action Restore, Func<bool> Dirty, string Title) ParkWorkspace()
    {
        string kind = _kind, category = _category, selected = _selected, collection = _collection, search = _search.Text, title = WorkspaceTitle; JsonObject? draft = _draft; bool dirty = Dirty;
        _draft = null; _selected = ""; _collection = ""; Dirty = false;
        return (() =>
        {
            if (Store?.FindCollection(collection) == null && collection.Length > 0) throw new InvalidOperationException("集合已被删除。");
            _kind = kind; _category = category; _collection = collection; _search.Text = search; _selected = selected;
            _draft = dirty ? draft : Store?.Find(kind, selected)?.DeepClone() as JsonObject;
            if (!dirty && ItemStore.Text(_draft, "collectionId") != collection) { _draft = null; _selected = ""; }
            Dirty = dirty; Refresh(); RenderForm();
        }, () => dirty, title);
    }
    /// <summary>直接打开标签目标，旧草稿已由工作区暂存。</summary>
    internal void OpenWorkspace(string kind, string id) { if (!WorkspaceExists(kind, id)) throw new InvalidOperationException("集合不存在或类型不匹配。"); OpenCollection(id); }
    /// <summary>放弃当前标签的独立草稿。</summary>
    internal void DiscardWorkspace() => SelectRecord(_selected);
}

/// <summary>资源标签保留各文件的资料输入。</summary>
public partial class ResourcePage
{
    /// <summary>当前资源标识。</summary>
    internal string WorkspaceResourceId => IconsVisible ? (IconEditor.WorkspaceResourceId.Length > 0 ? "icons:" + IconEditor.WorkspaceResourceId : "") : _selected;
    /// <summary>当前资料名称。</summary>
    internal string WorkspaceTitle => IconsVisible ? IconEditor.WorkspaceTitle : _name.Text;
    /// <summary>暂存资料字段和比较基线，恢复时不覆盖用户输入。</summary>
    internal (Action Restore, Func<bool> Dirty, string Title) ParkWorkspace()
    {
        if (IconsVisible)
        {
            var state = IconEditor.ParkWorkspace();
            return (() => { ShowIconEditor(true); state.Restore(); }, state.Dirty, state.Title);
        }
        string id = _selected, filter = _filter, name = _name.Text, tags = _tags.Text, description = _description.Text, category = DraftCategory(), baseline = _baseline; bool dirty = Dirty;
        _selected = ""; _baseline = "";
        return (() =>
        {
            _filter = filter;
            Select(id);
            // 没有草稿时保留最新资料，避免把停放期间保存的新内容覆盖回旧值。
            if (!dirty) return;
            _syncing = true;
            try
            {
                _name.Text = name;
                _tags.Text = tags;
                _description.Text = description;
                for (int i = 0; i < _category.ItemCount; i++)
                    if (_category.GetItemMetadata(i).AsString() == category) { _category.Select(i); break; }
                _baseline = baseline;
            }
            finally { _syncing = false; }
            RefreshState();
        }, () => dirty, name);
    }
    /// <summary>放弃当前文件的资料草稿。</summary>
    internal void DiscardWorkspace() { if (IconsVisible) IconEditor.DiscardWorkspace(); else Select(_selected); }
}

/// <summary>节点图标签保留会话和图形视口。</summary>
public partial class DesignTreePage
{
    /// <summary>将当前文件停放到独立会话中，保留图节点选择和撤销历史。</summary>
    internal (Action Restore, Func<bool> Dirty, Action Dispose, string Title) ParkWorkspace()
    {
        CommitMove(); var parked = new DesignTreeSession(); string selected = _selected, title = Session.Document?.Title ?? ""; var offset = _graph.ScrollOffset; float zoom = _graph.Zoom;
        Session.SwapWorkspace(parked);
        return (() => { Session.SwapWorkspace(parked); _selected = selected; SyncGraph(); RenderInspector(); RefreshState(); _graph.Zoom = zoom; _graph.ScrollOffset = offset; }, () => parked.Dirty, parked.Dispose, title);
    }
    /// <summary>清理关闭标签后留在编辑器中的旧图。</summary>
    internal void ClearWorkspace() { Session.Reset(); SyncGraph(); RenderInspector(); RefreshState(); }
}

/// <summary>共享 UI 资料库中的每个界面拥有独立的标签视口。</summary>
public partial class UiDesignPage
{
    /// <summary>捕获画布状态而不要求保存共享资料库。</summary>
    internal Action ParkWorkspace()
    {
        var restore = Canvas.CaptureWorkspaceView(); return () => { restore(); Refresh(); };
    }
    /// <summary>打开目标界面并可选定位其中控件。</summary>
    internal void OpenWorkspace(string screen, string node) { Canvas.ScreenId = screen; Canvas.Select(node.Length == 0 ? Array.Empty<string>() : new[] { node }); Refresh(); Canvas.Fit(); }
}

/// <summary>设定资料标签共享同一份库内数据，选择切换不丢弃编辑。</summary>
public partial class LorePage
{
    /// <summary>仅返回可编辑条目的身份，分类不产生标签。</summary>
    internal string WorkspaceResourceId => Entry()?.Id ?? "";
    /// <summary>当前条目名称。</summary>
    internal string WorkspaceTitle => Entry()?.Name ?? "";
    /// <summary>先提交文本历史，再记住当前记录。</summary>
    internal Action ParkWorkspace() { Flush(); string id = _selected; return () => Select(id); }
}
