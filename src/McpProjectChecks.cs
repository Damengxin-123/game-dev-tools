using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>通过真实 HTTP 在临时目录验证从创建项目到绘图保存和重新打开的流程。</summary>
public static class McpProjectChecks
{
    /// <summary>检查流程条件，保留具体业务错误。</summary>
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException("MCP 项目验证失败：" + message); }

    /// <summary>调用实际 MCP 接口并要求成功。</summary>
    private static async Task<JsonElement> Call(HttpClient client, string url, string name, object arguments, bool success = true)
    {
        using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name, arguments } }), Encoding.UTF8, "application/json"));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Check(response.IsSuccessStatusCode && !json.RootElement.TryGetProperty("error", out _), name + " 协议错误：" + json.RootElement);
        var result = json.RootElement.GetProperty("result");
        Check(result.GetProperty("isError").GetBoolean() != success, name + "：" + result);
        return success ? result.GetProperty("structuredContent").Clone() : result.Clone();
    }

    /// <summary>验证活动句柄、仍在运行的进程及无法确认来源的锁不会被错误回收。</summary>
    private static void CheckLockSafety(string parent)
    {
        string path = Path.Combine(parent, "锁安全验证.lock");
        // 每次拒绝后核对文件原文，确保检查没有破坏仍需保护的锁。
        void Reject(string metadata)
        {
            File.WriteAllText(path, metadata);
            bool rejected = false;
            try { using var unexpected = SidecarLock.Acquire(path, "锁被占用"); } catch (IOException) { rejected = true; }
            Check(rejected && File.ReadAllText(path) == metadata, "无法确认失效的锁保持原样");
        }
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        string live = $"{Environment.ProcessId}\n{current.ProcessName}\n{Environment.MachineName}\n";
        Reject(live);
        Reject($"{Environment.ProcessId}\n{current.ProcessName.ToUpperInvariant()}.EXE\n{Environment.MachineName}\n");
        // 模拟断电后编号被不同程序复用，并确认仍持有文件句柄时不会误回收。
        string reused = $"{Environment.ProcessId}\n断电前的其他编辑器\n{Environment.MachineName}\n";
        File.WriteAllText(path, reused);
        using (var active = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            bool rejected = false;
            try { using var unexpected = SidecarLock.Acquire(path, "锁被占用"); } catch (IOException) { rejected = true; }
            Check(rejected, "编号及名称不匹配也必须保护活动句柄");
        }
        Check(File.ReadAllText(path) == reused, "拒绝回收活动锁时保留文件原文");
        using (var recovered = SidecarLock.Acquire(path, "锁被占用"))
            Check(recovered.Length == 0, "回收被其他程序复用编号的旧锁");
        // 同名程序也可能取得旧编号；进程启动前的锁文件不属于当前进程。
        File.WriteAllText(path, live);
        File.SetLastWriteTimeUtc(path, current.StartTime.ToUniversalTime().AddMinutes(-1));
        using (var recovered = SidecarLock.Acquire(path, "锁被占用"))
            Check(recovered.Length == 0, "回收重启后同名程序复用编号的旧锁");
        Reject("2147483647\n旧进程\n其他电脑\n");
        Reject("无法识别的锁格式");
        string stale = $"2147483647\n已结束进程\n{Environment.MachineName}\n";
        File.WriteAllText(path, stale);
        using (var active = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            bool rejected = false;
            try { using var unexpected = SidecarLock.Acquire(path, "锁被占用"); } catch (IOException) { rejected = true; }
            Check(rejected, "活动文件句柄阻止回收，即使锁中的 PID 已退出");
        }
        Check(File.ReadAllText(path) == stale, "活动句柄保护失败时不改写原锁");
        using var exitedOwnerLock = SidecarLock.Acquire(path, "锁被占用");
        Check(exitedOwnerLock.Length == 0 && File.Exists(path), "仅回收确认已退出且无活动句柄的本机锁");
    }

    /// <summary>验证空项目创建、批量绘图、保存保护、锁、版本、目录边界和重新打开。</summary>
    public static async Task Run(HttpClient client, string url)
    {
        string parent = Path.Combine(Path.GetTempPath(), "McpDrawing-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent); CheckLockSafety(parent);
        var workspace = await Call(client, url, "project.get_workspace", new { });
        Check(workspace.GetProperty("project").ValueKind == JsonValueKind.Null && Path.IsPathFullyQualified(workspace.GetProperty("defaultProjectParent").GetString()!), "空工作空间及默认目录");
        string initial = workspace.GetProperty("workspaceRevision").GetString()!;
        await Call(client, url, "project.create", new { name = "错误目录", parent = "相对目录", expectedWorkspaceRevision = initial }, false);
        workspace = await Call(client, url, "project.create", new { name = "构想项目", parent, expectedWorkspaceRevision = initial });
        string project = workspace.GetProperty("project").GetProperty("path").GetString()!;
        await EditorMcpChecks.Run(client, url, parent);
        Check(File.Exists(Path.Combine(project, GameProject.Manifest)) && workspace.GetProperty("levels").GetArrayLength() == 0, "无需预先打开关卡即可创建空项目");
        await Call(client, url, "project.create", new { name = "构想项目", parent, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        await Call(client, url, "level.create", new { title = "过期请求", expectedWorkspaceRevision = initial }, false);
        workspace = await Call(client, url, "level.create", new { title = "海滨构想", category = "方案/初稿", expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        var level = workspace.GetProperty("currentLevel"); string path = level.GetProperty("path").GetString()!, revision = level.GetProperty("revision").GetString()!;
        var drawing = await Call(client, url, "level.apply", new { expectedRevision = revision, operations = new object[] {
            new { action = "create", @object = new { preset = "道路", name = "滨海步道", points = new[] { new[] { 0d, 25d }, new[] { 70d, 25d } }, width = 6.00 } },
            new { action = "create", @object = new { preset = "建筑", name = "海风茶馆", points = new[] { new[] { 10d, 0d }, new[] { 30d, 0d }, new[] { 30d, 15d }, new[] { 10d, 15d } } } },
            new { action = "create", @object = new { preset = "绿化", name = "观海花园", points = new[] { new[] { 40d, 0d }, new[] { 65d, 0d }, new[] { 65d, 18d }, new[] { 40d, 18d } } } },
            new { action = "create", @object = new { preset = "NPC", name = "接待员", points = new[] { new[] { 20d, 19d } } } }
        } });
        string drawnRevision = drawing.GetProperty("revision").GetString()!;
        workspace = await Call(client, url, "project.get_workspace", new { });
        await Call(client, url, "level.create", new { title = "不应丢弃原图", expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        Check(LevelDocument.Parse(File.ReadAllText(path)).Objects.Count == 0, "切换失败不隐式保存或丢弃图形");
        await Call(client, url, "level.save", new { path, expectedRevision = revision }, false);
        await Call(client, url, "level.view", new { fit = true });
        var saved = await Call(client, url, "level.save", new { path, expectedRevision = drawnRevision });
        Check(saved.GetProperty("saved").GetBoolean() && !saved.GetProperty("dirty").GetBoolean() && LevelDocument.Parse(File.ReadAllText(path)).Objects.Count == 4 && File.Exists(path + ".lock"), "原子保存正式图形并保留锁");
        await Call(client, url, "level.history", new { expectedRevision = drawnRevision, action = "undo" });
        var undone = await Call(client, url, "level.get_document", new { });
        Check(undone.GetProperty("objectCount").GetInt32() == 0 && undone.GetProperty("dirty").GetBoolean(), "保存后可整批撤销");
        await Call(client, url, "level.history", new { expectedRevision = undone.GetProperty("revision").GetString(), action = "redo" });
        workspace = await Call(client, url, "project.get_workspace", new { });
        workspace = await Call(client, url, "level.create", new { title = "海滨构想", category = "方案/初稿", expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        string secondPath = workspace.GetProperty("currentLevel").GetProperty("path").GetString()!;
        Check(secondPath != path && LevelDocument.Parse(File.ReadAllText(path)).Objects.Count == 4 && workspace.GetProperty("levels").GetArrayLength() == 2, "同名关卡自动加序号不覆盖");
        await Call(client, url, "level.save", new { path, expectedRevision = workspace.GetProperty("currentLevel").GetProperty("revision").GetString() }, false);
        await Call(client, url, "level.open", new { path = "../外部.level.json", expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        await Call(client, url, "level.create", new { title = "不应创建", category = "../外部", expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        Check(!Directory.Exists(Path.Combine(project, "外部")), "越界分类不创建目录");
        string lockedPath = Path.Combine(project, "关卡布局", "其他窗口.level.json"); LevelDocument.AtomicWrite(lockedPath, new LevelDocument { Title = "其他窗口" }.Json());
        using (var locked = new DocumentSession())
        {
            locked.Open(lockedPath);
            await Call(client, url, "level.open", new { path = lockedPath, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        }
        await Call(client, url, "project.open", new { path = Path.Combine(parent, "不存在"), expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() }, false);
        workspace = await Call(client, url, "project.create", new { name = "独立方案", parent, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        Check(!File.Exists(secondPath + ".lock"), "切换项目释放原关卡锁");
        string staleLock = $"2147483647\n已结束进程\n{Environment.MachineName}\n";
        foreach (string lockFile in new[] {
            Path.Combine(project, GameProject.Manifest + ".lock"), Path.Combine(project, "物品配置", ".工作区锁"),
            Path.Combine(project, "时间线", "背景故事.timeline.json.lock"), Path.Combine(project, "人物设计", "人物.characters.json.lock"),
            Path.Combine(project, "背景设定", "背景.background.json.lock"), Path.Combine(project, "资源管理", "资源库.resources.json.lock"), path + ".lock"
        })
        {
            Check(!File.Exists(lockFile), "测试项目的原会话已正常释放锁"); File.WriteAllText(lockFile, staleLock);
        }
        workspace = await Call(client, url, "project.open", new { path = project, expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        workspace = await Call(client, url, "level.open", new { path = Path.GetRelativePath(Path.Combine(project, "关卡布局"), path), expectedWorkspaceRevision = workspace.GetProperty("workspaceRevision").GetString() });
        Check(workspace.GetProperty("currentLevel").GetProperty("objectCount").GetInt32() == 4, "自动回收项目与各页面遗留锁，重新打开恢复已保存图形");
    }
}
