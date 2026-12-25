using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
namespace GameDevTools;
/// <summary>复用现有编辑页面与会话的 MCP 业务调度。</summary>
public partial class MainUI
{
    /// <summary>新增编辑器分类的统一启用控件。</summary>
    private CheckBox _mcpEditors = null!;
    /// <summary>导出等待渲染期间阻止其他请求切换或修改项目。</summary>
    private bool _mcpEditorExportBusy;
    /// <summary>读取可选字符串；缺省字段保留原值。</summary>
    private static string EditorText(JsonElement args, string key, string fallback = "") => args.TryGetProperty(key, out var value) ? value.GetString()! : fallback;
    /// <summary>递归检查页面弹窗及输入焦点，避免覆盖尚未提交的人工字段。</summary>
    private static bool EditorBusy(Node node) => node is Window { Visible: true, Exclusive: true } || node.GetChildren().Any(EditorBusy);
    /// <summary>在主线程读取或编辑扩展分类；所有修改先核对完整文档版本。</summary>
    internal async System.Threading.Tasks.Task<object> ExecuteEditorMcp(string name, JsonElement args)
    {
        EditorMcpTools.Validate(name, args);
        if (name.StartsWith("app.")) return ExecuteAppMcp(name, args);
        if (_game == null) throw new InvalidOperationException("请先创建或打开游戏项目。");
        string group = name.Split('.')[0], operation = name.Split('.')[1];
        var graph = _graphStudio;
        string path, json; bool dirty; Control page;
        if (group == "graph") { path = graph.Session.Path; json = graph.Session.Document?.Json() ?? "null"; dirty = graph.Dirty; page = graph; }
        else if (group == "timeline") { path = _timelineStudio.Session.Path; json = _timelineStudio.Session.Document?.Json() ?? "null"; dirty = _timelineStudio.Dirty; page = _timelineStudio; }
        else if (group == "ui") { path = _uiDesignStudio.Session.Path; json = _uiDesignStudio.Session.Document?.Json() ?? "null"; dirty = _uiDesignStudio.Dirty; page = _uiDesignStudio; }
        else
        {
            path = _resourceStudio.Store?.IndexPath ?? "";
            json = _resourceStudio.Store?.Document.Json() ?? "null";
            // 图标集合由物品仓库保护，普通资源的后台草稿也要阻止资源接口写入。
            dirty = (!_resourceStudio.IconsVisible && _resourceStudio.Dirty) ||
                _workspaceDocuments.Any(tab => tab.Page == "resources" && !tab.Resource.StartsWith("icons:") && tab.Parked?.Dirty() == true);
            page = _resourceStudio;
        }
        // 目录快照同时用于版本计算和响应，防止两次扫描得到不同的文件列表。
        var catalog = group == "graph" ? new { root = graph.Library!.Root, files = graph.Library.Entries(false), categories = graph.Library.Entries(true) } : null;
        string revision = EditorMcpTools.Revision(_game.DirectoryPath + "|" + path, json + (catalog == null ? "" : JsonSerializer.Serialize(catalog)));
        if (operation == "get_document")
        {
            object? example = group switch { "graph" => EditorMcpTools.GraphExample(), "timeline" => new TimelineDocument { Entries = { new TimelineEntry { Name = "新事件" } } }, "ui" => new UiDesignDocument { Screens = { new UiDesignScreen { Nodes = { new UiDesignNode { Kind = "text" } } } } }, _ => null };
            string note = "apply.patch 对象递归合并，数组整段替换。保留未涉及成员和稳定 ID。" +
                (group == "graph" ? EditorMcpTools.GraphUsage : "时间线沿用故事纪年单位（年）。UI 米制，颜色 #RRGGBBAA。");
            return EditorMcpTools.Result(new { revision, path, dirty, document = JsonSerializer.Deserialize<JsonElement>(json), catalog, example, diagnostics = group == "graph" && graph.Session.Document != null ? DesignTreeRules.Validate(graph.Session.Document).ToArray() : Array.Empty<string>(), note });
        }
        if (EditorText(args, "expectedRevision") != revision) throw new InvalidOperationException("版本已变化，请重新读取本分类 get_document。");
        CheckMcpFileInteraction();
        var focus = GetViewport().GuiGetFocusOwner();
        if (dirty || EditorBusy(page) || focus != null && page.IsAncestorOf(focus) && (focus is LineEdit || focus is TextEdit)) throw new InvalidOperationException("页面存在人工草稿、输入焦点或弹窗，请先完成编辑。");
        if (group == "graph")
        {
            if (operation == "manage") await ManageGraphMcp(graph, args);
            else { if (graph.Session.Document == null) throw new InvalidOperationException("请先创建或打开节点图。"); if (operation == "apply") graph.Session.ApplyMcp(EditorMcpTools.Merge(json, args.GetProperty("patch"))); else graph.Session.HistoryMcp(EditorText(args, "action") == "redo"); }
            graph.RefreshMcp();
        }
        else if (group == "timeline")
        {
            if (operation == "apply") _timelineStudio.Session.ApplyMcp(EditorMcpTools.Merge(json, args.GetProperty("patch"))); else _timelineStudio.Session.HistoryMcp(EditorText(args, "action") == "redo");
            _timelineStudio.RefreshMcp();
        }
        else if (group == "ui")
        {
            if (operation == "import_asset")
            {
                string source = EditorText(args, "path"); if (!Path.IsPathFullyQualified(source)) throw new ArgumentException("素材必须使用绝对路径。");
                string asset = _uiDesignStudio.Session.ImportAsset(source, args.TryGetProperty("font", out var font) && font.GetBoolean());
                return EditorMcpTools.Result(new { revision, asset });
            }
            if (operation == "apply") _uiDesignStudio.Session.ApplyMcp(EditorMcpTools.Merge(json, args.GetProperty("patch"))); else _uiDesignStudio.Session.HistoryMcp(EditorText(args, "action") == "redo");
            if (_uiDesignStudio.Canvas.Screen == null) _uiDesignStudio.Canvas.ScreenId = _uiDesignStudio.Session.Document?.Screens.FirstOrDefault()?.Id ?? "";
            _uiDesignStudio.Refresh();
        }
        else { ManageResourcesMcp(args); _resourceStudio.RefreshMcp(); }
        RefreshExplorer(true);
        return await ExecuteEditorMcp(group + ".get_document", JsonSerializer.SerializeToElement(new { }));
    }
    /// <summary>调用节点图目录管理能力，使用真实项目路径和既有独占会话。</summary>
    private async System.Threading.Tasks.Task ManageGraphMcp(DesignTreePage page, JsonElement args)
    {
        var library = page.Library!; string action = EditorText(args, "action"), path = EditorText(args, "path"), parent = EditorText(args, "parent", library.Root), title = EditorText(args, "title");
        if (!library.Contains(parent, true) || !Directory.Exists(parent)) throw new ArgumentException("目标分类不属于当前项目。");
        if (action is not ("create" or "add_category") && (!library.Contains(path) || (!File.Exists(path) && !Directory.Exists(path)))) throw new ArgumentException("源路径不属于当前节点图目录或不存在。");
        if (action is "open" or "copy" or "move" or "delete" && (!File.Exists(path) || !path.EndsWith(library.Extension, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("源文件类型不匹配。");
        if (action == "create" || action == "open")
        {
            string target = action == "create" ? library.Create(parent, title) : path;
            await OpenWorkspaceResourceAsync(page.Kind, new ExplorerEntry { Key = target, ResourceId = target, Title = Path.GetFileName(target)[..^library.Extension.Length] });
        }
        else if (action == "copy") library.Copy(parent, DesignTreeDocument.Parse(File.ReadAllText(path), page.Kind), title);
        else if (action == "add_category") library.AddCategory(parent, title);
        else if (action == "move_category") library.MoveCategory(path, parent, title);
        else if (action == "delete_category") { if (!Directory.Exists(path)) throw new ArgumentException("请选择分类。"); library.Delete(path); }
        else if (action == "delete")
        {
            var tab = _workspaceDocuments.FirstOrDefault(t => t.Page == page.Kind && SamePath(t.Resource, path));
            if (tab != null && WorkspaceDirty(tab)) throw new InvalidOperationException("目标标签有未保存修改。");
            if (tab != null) await RemoveWorkspaceTab(tab);
            else if (DesignTreeLibrary.Same(path, page.Session.Path)) page.Session.Reset();
            library.Delete(path);
        }
        else if (action == "move")
        {
            string target = Path.Combine(parent, GameProject.ValidName(title) + library.Extension);
            if (DesignTreeLibrary.Same(path, page.Session.Path)) { page.Session.Relocate(target); await AdoptCurrentWorkspaceAsync(); }
            else { using var session = new DesignTreeSession(); session.Open(path, page.Kind); session.Relocate(target); }
        }
    }
    /// <summary>复用资源库原子写入、引用及回收站规则，局部更新保留省略字段。</summary>
    private void ManageResourcesMcp(JsonElement args)
    {
        var store = _resourceStudio.Store ?? throw new InvalidOperationException("资源库未打开。");
        string action = EditorText(args, "action"), id = EditorText(args, "id");
        if (action == "import")
        {
            var paths = args.GetProperty("paths").EnumerateArray().Select(p => p.GetString()!).ToArray();
            if (paths.Length is < 1 or > 200 || paths.Any(p => !Path.IsPathFullyQualified(p))) throw new ArgumentException("导入需要 1 至 200 个绝对路径。");
            store.Import(paths, EditorText(args, "category"));
        }
        else if (action == "save_category")
        {
            var existing = store.Document.Categories.FirstOrDefault(c => c.Id == id);
            store.SaveCategory(id, EditorText(args, "name", existing?.Name ?? ""), EditorText(args, "parent", existing?.Parent ?? ""));
        }
        else if (action == "delete_category") store.DeleteCategory(id);
        else
        {
            var entry = store.Document.Entries.FirstOrDefault(e => e.Id == id) ?? throw new ArgumentException("资源不存在。");
            if (action == "update") store.SaveMetadata(id, EditorText(args, "name", entry.Name), EditorText(args, "category", entry.Category), EditorText(args, "tags", entry.Tags), EditorText(args, "description", entry.Description));
            else if (action == "trash" || action == "restore") store.SetDeleted(id, action == "trash");
            else if (action == "export") { string destination = EditorText(args, "destination"); if (!Path.IsPathFullyQualified(destination) || File.Exists(destination) || Directory.Exists(destination)) throw new ArgumentException("导出需要尚不存在的绝对文件路径。"); store.Export(id, destination); }
        }
    }
    /// <summary>读取或修改真实软件偏好，不要求打开游戏项目。</summary>
    private object ExecuteAppMcp(string name, JsonElement args)
    {
        var document = new { theme = _themeId, fontSize = Theme.DefaultFontSize, lowProcessor = OS.LowProcessorUsageMode };
        string revision = EditorMcpTools.Revision("app", JsonSerializer.Serialize(document));
        if (name == "app.get_document") return EditorMcpTools.Result(new { revision, document, themes = new[] { new { id = "champagne", name = "浅色主题" }, new { id = "midnight", name = "暗色主题" } } });
        if (EditorText(args, "expectedRevision") != revision) throw new InvalidOperationException("软件设置已改变，请重新读取。");
        int size = args.TryGetProperty("fontSize", out var value) ? value.GetInt32() : Theme.DefaultFontSize;
        if (size is < 12 or > 20) throw new ArgumentException("文字大小必须为 12 至 20 的整数。");
        CheckMcpFileInteraction();
        if (args.TryGetProperty("theme", out var theme)) SetTheme(theme.GetString()!);
        Theme.DefaultFontSize = size; _preferences.SetValue("ui", "font_size", size); RefreshDialogThemes();
        if (args.TryGetProperty("lowProcessor", out var low)) { OS.LowProcessorUsageMode = low.GetBoolean(); _preferences.SetValue("ui", "low_processor", low.GetBoolean()); }
        if (FindChild("默认文字大小设置", true, false) is SpinBox sizeField) sizeField.SetValueNoSignal(size);
        if (FindChild("空闲降耗设置", true, false) is CheckBox idleField) idleField.SetPressedNoSignal(OS.LowProcessorUsageMode);
        SavePreferences();
        return ExecuteAppMcp("app.get_document", JsonSerializer.SerializeToElement(new { }));
    }
    /// <summary>复用正式 UI 渲染器导出图片，拒绝覆盖文件并恢复原来的界面选择。</summary>
    private async System.Threading.Tasks.Task<object> ExportUiMcp(JsonElement args)
    {
        EditorMcpTools.Validate("ui.export_png", args);
        if (_game == null || _uiDesignStudio.Session.Document == null) throw new InvalidOperationException("请先打开项目。");
        var session = _uiDesignStudio.Session;
        string revision = EditorMcpTools.Revision(_game.DirectoryPath + "|" + session.Path, session.Document.Json());
        if (EditorText(args, "expectedRevision") != revision) throw new InvalidOperationException("UI 文档已改变，请重新读取。");
        CheckMcpFileInteraction();
        if (_uiDesignStudio.Dirty || EditorBusy(_uiDesignStudio)) throw new InvalidOperationException("请先完成 UI 编辑。");
        string id = EditorText(args, "screenId"), destination = EditorText(args, "destination");
        if (!session.Document.Screens.Any(s => s.Id == id)) throw new ArgumentException("界面不存在。");
        if (!Path.IsPathFullyQualified(destination) || !destination.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || File.Exists(destination) || Directory.Exists(destination)) throw new ArgumentException("导出路径必须是尚不存在的绝对 PNG 文件路径。");
        if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("PNG 导出需要图形模式。");
        string previous = _uiDesignStudio.Canvas.ScreenId;
        _mcpEditorExportBusy = true;
        try { _uiDesignStudio.Canvas.ScreenId = id; await _uiDesignStudio.ExportPng(destination); }
        finally { _mcpEditorExportBusy = false; _uiDesignStudio.Canvas.ScreenId = previous; _uiDesignStudio.Refresh(); }
        return EditorMcpTools.Result(new { revision, path = destination });
    }
}
