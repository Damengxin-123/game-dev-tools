using Godot;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在引擎主线程执行项目创建、关卡切换和保存，复用原有页面与文件会话。</summary>
public partial class MainUI
{
    /// <summary>默认 AI 绘图项目父目录，允许无需用户选择路径即可开始创作。</summary>
    private static string DefaultMcpProjectParent()
    {
        string documents = OS.GetSystemDir(OS.SystemDir.Documents);
        return Path.Combine(string.IsNullOrWhiteSpace(documents) ? ProjectSettings.GlobalizePath("user://") : documents, "游戏设计项目");
    }

    /// <summary>收集各功能页待保护的修改，供 AI 查询及切换前检查。</summary>
    private string[] McpUnsavedAreas() => new[] {
        (_uiDesignStudio.Dirty, "UI 设计"), (_session.Dirty || _canvas.HasDraft, "关卡布局"), (_itemStudio.Dirty, "物品配置"), (_interactableStudio.Dirty, "可交互单位"),
        (_documentsStudio.Dirty, "文档"), (_resourceStudio.Dirty, "资源管理"), (_characterStudio.Dirty, "人物设计"), (_backgroundStudio.Dirty, "背景设定"),
        (_timelineStudio.Dirty, "时间线"), (_graphStudio.Dirty, "节点图")
    }.Where(p => p.Item1).Select(p => p.Item2).Concat(_workspaceDocuments.Where(WorkspaceDirty).Select(t => PageTitle(t.Page))).Distinct().ToArray();

    /// <summary>对项目、关卡、修订号及未保存状态生成工作空间令牌，防止排队请求切换过期目标。</summary>
    private string McpWorkspaceRevision() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {
        project = _game?.DirectoryPath, level = _session.Path, revision = _levelMcp.Revision,
        itemRevision = _itemStudio.Store?.Revision, charactersRevision = _characterStudio.Session.Revision, backgroundRevision = _backgroundStudio.Session.Revision, unsaved = McpUnsavedAreas(), hasDraft = _canvas.HasDraft, interacting = _canvas.IsInteracting
    }, McpServer.Json))));

    /// <summary>将项目操作结果包装为标准 MCP 内容。</summary>
    private static object McpProjectResult(object data) => new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(data, McpServer.Json) } }, structuredContent = data, isError = false };

    /// <summary>读取必填或可选的文本参数，拒绝错误数据类型与空白必填值。</summary>
    private static string McpProjectText(JsonElement args, string key, bool required = false)
    {
        if (!args.TryGetProperty(key, out var value)) { if (required) throw new ArgumentException("缺少参数：" + key); return ""; }
        if (value.ValueKind != JsonValueKind.String) throw new ArgumentException(key + " 必须是字符串。");
        string text = value.GetString()!.Trim();
        if (required && text.Length == 0) throw new ArgumentException(key + " 不能为空。");
        return text;
    }

    /// <summary>返回当前项目和正式关卡状态，所有路径由服务端确定。</summary>
    private object McpWorkspaceState() => new {
        workspaceRevision = McpWorkspaceRevision(), defaultProjectParent = DefaultMcpProjectParent(),
        project = _game == null ? null : new { name = _game.Name, path = _game.DirectoryPath, levelsPath = _game.LevelsPath, documentsPath = _game.DocumentsPath },
        currentLevel = _session.Path == "" ? null : new { path = _session.Path, title = _session.Document.Title, revision = _levelMcp.Revision, dirty = _session.Dirty, objectCount = _session.Document.Objects.Count },
        unsavedAreas = McpUnsavedAreas(), hasDraft = _canvas.HasDraft, interacting = _canvas.IsInteracting,
        levels = _game?.Entries(false).Select(p => new { path = p, relativePath = Path.GetRelativePath(_game.LevelsPath, p), title = Path.GetFileName(p)[..^11] }).ToArray(),
        recentProjects = _preferences.GetValue("games", "recent", Array.Empty<string>()).AsStringArray(),
        nextStep = "无项目时 project.create 或 project.open；有项目后 level.create 或 level.open；读取版本与预设后 level.apply 绘图，level.view 定位，level.capture 检查，最后 level.save 保存。每次切换前重新读取工作空间版本。"
    };

    /// <summary>创建或切换前核对工作空间，拒绝隐式保存、丢弃和等待交互式弹窗。</summary>
    private void CheckMcpWorkspaceSwitch(JsonElement args)
    {
        CheckMcpFileInteraction();
        if (McpProjectText(args, "expectedWorkspaceRevision", true) != McpWorkspaceRevision()) throw new InvalidOperationException("工作空间已变化，请重新调用 project.get_workspace 后重试。");
        var unsaved = McpUnsavedAreas();
        if (unsaved.Length > 0) throw new InvalidOperationException("以下页面有未保存内容：" + string.Join("、", unsaved) + "。请先保存或由用户处理，不会自动丢弃。关卡正式修改可在核对版本后调用 level.save。");
    }

    /// <summary>保护正在拖动、文件确认及尚未失焦的数值输入，不自动完成绘图草稿。</summary>
    private void CheckMcpFileInteraction()
    {
        if (_mcpEditorExportBusy || _workspaceBatchClosing || _workspaceTabQueue.CurrentCount == 0 || _workspaceCloseDialog != null || _uiDesignStudio.HasModalInteraction || _canvas.HasDraft || _canvas.IsInteracting || Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Middle) ||
            _afterGuard != null || _afterSave != null || GetChildren().OfType<Window>().Any(w => w.Visible && w.Exclusive))
            throw new InvalidOperationException("用户正在绘制、拖动或处理弹窗，请完成当前操作后重试。");
        // 与原生保存的失焦行为保持一致，先提交数字框中的原始文本，再校验文档版本。
        if (GetViewport().GuiGetFocusOwner() is LineEdit input && input.GetParent() is SpinBox number) number.Apply();
    }

    /// <summary>校验当前项目内的关卡文件路径，拒绝外部旧工程与链接。</summary>
    private string McpLevelPath(string path)
    {
        if (_game == null) throw new InvalidOperationException("请先通过 project.create 或 project.open 打开游戏项目。");
        string full = Path.GetFullPath(Path.IsPathFullyQualified(path) ? path : Path.Combine(_game.LevelsPath, path));
        if (!full.EndsWith(".level.json", StringComparison.OrdinalIgnoreCase) || !_game.ContainsLevel(full)) throw new IOException("关卡必须位于当前项目的关卡布局目录内，且不能使用链接或外部旧工程。");
        return full;
    }

    /// <summary>执行生命周期接口，错误直接返回给 AI，不弹出阻塞对话框。</summary>
    private async Task<object> ExecuteProjectMcp(string name, JsonElement args)
    {
        var tool = JsonSerializer.SerializeToElement(ProjectMcpTools.Catalog(), McpServer.Json).EnumerateArray().First(t => t.GetProperty("name").GetString() == name);
        if (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Any(p => !tool.GetProperty("inputSchema").GetProperty("properties").TryGetProperty(p.Name, out _)))
            throw new ArgumentException("arguments 必须是对象，且不能包含说明之外的参数。");
        if (name == "project.get_workspace") return McpProjectResult(McpWorkspaceState());
        if (name == "level.save")
        {
            CheckMcpFileInteraction();
            string path = McpLevelPath(McpProjectText(args, "path", true));
            if (!SamePath(path, _session.Path) || McpProjectText(args, "expectedRevision", true) != _levelMcp.Revision)
                throw new InvalidOperationException("当前关卡或版本已变化，请重新读取 level.get_document 后保存。");
            _session.Save(path); Refresh(); RefreshLevelTree(true); Status("AI 已保存关卡：" + path);
            return McpProjectResult(new { path, revision = _levelMcp.Revision, dirty = _session.Dirty, saved = true, workspaceRevision = McpWorkspaceRevision() });
        }
        CheckMcpWorkspaceSwitch(args);
        if (name == "project.create")
        {
            string title = GameProject.ValidName(McpProjectText(args, "name", true)), parent = McpProjectText(args, "parent");
            if (parent.Length == 0) { parent = DefaultMcpProjectParent(); Directory.CreateDirectory(parent); }
            else if (!Path.IsPathFullyQualified(parent) || !Directory.Exists(parent)) throw new IOException("parent 必须是本机已存在父目录的绝对路径。");
            OpenGame(GameProject.Create(parent, title), false);
        }
        else if (name == "project.open")
        {
            string path = McpProjectText(args, "path", true);
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("项目 path 必须是本机绝对路径。");
            OpenGame(path, false);
        }
        else if (name == "level.create")
        {
            if (_game == null) throw new InvalidOperationException("请先通过 project.create 或 project.open 打开游戏项目。");
            string title = GameProject.ValidName(McpProjectText(args, "title", true)), category = McpProjectText(args, "category");
            if (Path.IsPathRooted(category)) throw new ArgumentException("category 必须是相对关卡根目录的分类。");
            var parts = category.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(GameProject.ValidName).ToArray();
            string folder = Path.Combine(new[] { _game.LevelsPath }.Concat(parts).ToArray());
            McpLevelPath(Path.Combine(folder, title + ".level.json")); Directory.CreateDirectory(folder);
            string path = _game.NewLevelPath(folder, title);
            LevelDocument.AtomicWrite(path, new LevelDocument { Title = title }.Json());
            await OpenWorkspaceResourceAsync("layout", new ExplorerEntry { Key = path, ResourceId = path, Title = title }); RefreshLevelTree(true);
        }
        else if (name == "level.open")
        {
            string path = McpLevelPath(McpProjectText(args, "path", true));
            if (!File.Exists(path)) throw new FileNotFoundException("关卡不存在，请从 project.get_workspace 返回的关卡列表选择。", path);
            await OpenWorkspaceResourceAsync("layout", new ExplorerEntry { Key = path, ResourceId = path, Title = Path.GetFileName(path)[..^11] }); RefreshLevelTree(true);
        }
        else throw new ArgumentException("未知的项目操作。");
        return McpProjectResult(McpWorkspaceState());
    }
}
