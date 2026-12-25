using System;
using System.IO;

namespace GameDevTools;

/// <summary>文档库的项目绑定与隔离，候选库验证成功后才替换当前连接。</summary>
public partial class DocumentsPage
{
    /// <summary>文档所属游戏项目的绝对目录。</summary>
    internal string ProjectDirectory { get; private set; } = "";
    /// <summary>文档所属游戏项目的名称。</summary>
    internal string ProjectName { get; private set; } = "";
    /// <summary>当前绑定的项目文档目录；未打开项目时为空。</summary>
    internal string DataDirectory { get; private set; } = "";
    /// <summary>是否已绑定游戏项目。</summary>
    internal bool HasProject => ProjectDirectory.Length > 0;
    /// <summary>文档事务或保存确认尚未结束时，禁止更换项目连接。</summary>
    internal bool ProjectSwitchBlocked => _busy || _guarding;

    /// <summary>接收已读取并锁定的候选库，清理旧项目目录与编辑状态。</summary>
    internal void BindProject(DocumentBackend backend, GameProject project)
    {
        var catalog = backend.Catalog();
        ClearWorkspace(); _backend?.Dispose(); _backend = backend;
        ProjectDirectory = project.DirectoryPath; ProjectName = project.Name;
        DataDirectory = project.DocumentsPath; _libraryDirectory = DataDirectory;
        _backend.EmbeddedEditorOpen = () => _document != null || WorkspaceHasDocuments?.Invoke() == true;
        _category = ""; _refreshPending = false; _catalog = catalog; _ids.Clear(); _tree.Clear(); _search.Text = "";
        _empty.Text = "项目文档 · " + project.Name + "\n\n双击左侧文档打开编辑器，或右键新建文档。";
        DrawList(); UpdateActions();
    }

    /// <summary>文档入口必须绑定当前项目，不能回退到全局文档目录。</summary>
    private void RequireProjectLibrary()
    {
        if (!HasProject || DataDirectory.Length == 0) throw new InvalidOperationException("请先创建或打开游戏项目，再使用该项目的文档库。");
    }

    /// <summary>校验连接目标与当前项目一致，重连不能绕过项目隔离。</summary>
    private string ProjectLibraryPath(string directory)
    {
        RequireProjectLibrary(); string path = Path.GetFullPath(directory);
        if (!string.Equals(path, DataDirectory, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("文档库路径不属于当前游戏项目，请通过项目管理切换项目。");
        return path;
    }
}
