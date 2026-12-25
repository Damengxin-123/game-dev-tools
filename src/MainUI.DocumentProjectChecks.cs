using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>验证项目文档的实际存储、版本隔离和失败切换保护。</summary>
public partial class MainUI
{
    /// <summary>复用真实 HTTP 调用，所有数据只写入本次验证的两个临时项目。</summary>
    private async Task CheckDocumentProjectIsolation(string projectA, string projectB, Func<string, object, bool, Task<JsonElement>> call)
    {
        // 失败时报告具体的项目隔离条件。
        void Require(bool valid, string detail) { if (!valid) throw new InvalidOperationException("项目文档验证失败：" + detail); }
        var library = await call("documents.get_library", new { }, true);
        var ownA = await call("documents.save_document", new { document = new { title = "项目说明", html = "<p>仅属于项目甲</p>" }, expectedRevision = library.GetProperty("revision").GetString() }, true);
        string idA = ownA.GetProperty("id").GetString()!, revisionA = ownA.GetProperty("revision").GetString()!;
        var aContent = await call("documents.get_document", new { id = idA }, true);
        Require(aContent.GetProperty("document").GetProperty("packagePath").GetString()!.StartsWith(_game!.DocumentsPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "文档包实际位于项目内");
        OpenGame(projectB, false); library = await call("documents.get_library", new { }, true);
        Require(Directory.Exists(_game!.DocumentsPath) && library.GetProperty("documentCount").GetInt32() == 0 && library.GetProperty("projectPath").GetString() == projectB, "旧项目补建目录且没有项目甲资料");
        await call("documents.get_document", new { id = idA }, false);
        await call("documents.save_document", new { document = new { title = "不能跨项目写入", html = "" }, expectedRevision = revisionA }, false);
        var ownB = await call("documents.save_document", new { document = new { title = "项目说明", html = "<p>仅属于项目乙</p>" }, expectedRevision = library.GetProperty("revision").GetString() }, true);
        string idB = ownB.GetProperty("id").GetString()!;
        OpenGame(projectA, false); library = await call("documents.get_library", new { }, true);
        Require(library.GetProperty("documentCount").GetInt32() == 1 && (await call("documents.get_document", new { id = idA }, true)).GetProperty("document").GetProperty("html").GetString()!.Contains("仅属于项目甲"), "切回项目恢复原文档");
        await call("documents.get_document", new { id = idB }, false);
        bool wrongPath = false;
        try { await _documentsStudio.ConnectLibrary(Path.Combine(projectB, "文档")); } catch (InvalidOperationException) { wrongPath = true; }
        Require(wrongPath && _documentsStudio.DataDirectory == Path.Combine(projectA, "文档"), "连接目标不能绕过项目归属");
        RefreshExplorer(true);
        await OpenWorkspaceResourceAsync("documents", _explorerEntries.Values.Single(e => e.Page == "documents" && e.Entry.ResourceId == "d:" + idA).Entry);
        using (var occupied = new DocumentBackend())
        {
            occupied.Open(Path.Combine(projectB, "文档")); bool refused = false;
            try { OpenGame(projectB, false); } catch (IOException) { refused = true; }
            Require(refused && _game!.DirectoryPath == projectA && _documentsStudio.WorkspaceId == idA && _workspaceDocuments.Count == 1, "目标库被占用时保留原项目和标签");
        }
        ClearWorkspaceTabs();
        await CheckDocumentContextMenus(idA);
        Godot.GD.Print("PASS 项目文档：项目内存储 / 缺失目录补建 / 项目间隔离 / 跨项目版本拒绝 / 重开恢复 / 错误连接拒绝 / 失败切换保留原标签");
    }
}
