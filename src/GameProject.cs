using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>游戏设计项目，统一限定关卡、物品和节点图的存储边界并持有项目锁。</summary>
public sealed class GameProject : IDisposable
{
    /// <summary>项目描述文件名。</summary>
    public const string Manifest = "游戏项目.game.json";
    /// <summary>项目目录。</summary>
    public string DirectoryPath { get; }
    /// <summary>项目显示名称。</summary>
    public string Name { get; }
    /// <summary>关卡及分类根目录。</summary>
    public string LevelsPath => Path.Combine(DirectoryPath, "关卡布局");
    /// <summary>项目专属物品数据目录。</summary>
    public string ItemsPath => Path.Combine(DirectoryPath, "物品配置");
    /// <summary>当前游戏项目专属的文档库目录。</summary>
    public string DocumentsPath => Path.Combine(DirectoryPath, "文档");
    /// <summary>本实例持有的项目锁。</summary>
    private FileStream? _lock;
    /// <summary>锁文件路径。</summary>
    private readonly string _lockPath;

    /// <summary>打开已有项目，验证结构后取得独占编辑权。</summary>
    public GameProject(string directory)
    {
        DirectoryPath = Path.GetFullPath(directory);
        var data = JsonNode.Parse(File.ReadAllText(Path.Combine(DirectoryPath, Manifest)))?.AsObject();
        if (data?["format"]?.GetValue<string>() != "GameDevTools.GameProject" || data["version"]?.GetValue<int>() != 1)
            throw new InvalidDataException("不是受支持的游戏设计项目。");
        Name = data["name"]?.GetValue<string>() ?? throw new InvalidDataException("项目缺少名称。");
        if (!Directory.Exists(LevelsPath) || !File.Exists(Path.Combine(ItemsPath, "配置.json"))) throw new InvalidDataException("游戏项目的关卡或物品目录缺失。");
        _lockPath = Path.Combine(DirectoryPath, Manifest + ".lock");
        _lock = SidecarLock.Acquire(_lockPath, "游戏项目仍被其他进程占用，或锁信息无法确认。", recoverEmpty: true);
        try { _lock.Write(Encoding.UTF8.GetBytes($"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{Environment.MachineName}\n")); _lock.Flush(true); }
        catch { Dispose(); throw; }
    }

    /// <summary>在所选父目录创建全新项目，不复制任何旧项目记录。</summary>
    public static string Create(string parent, string name)
    {
        name = ValidName(name); string root = Path.Combine(Path.GetFullPath(parent), name);
        if (Directory.Exists(root) || File.Exists(root)) throw new IOException("同名目录已存在，请使用其他项目名称。");
        Directory.CreateDirectory(root); Directory.CreateDirectory(Path.Combine(root, "关卡布局"));
        ItemStore.CreateEmpty(Path.Combine(root, "物品配置"));
        Directory.CreateDirectory(Path.Combine(root, "文档"));
        Directory.CreateDirectory(Path.Combine(root, "时间线")); Directory.CreateDirectory(Path.Combine(root, "资源管理"));
        Directory.CreateDirectory(Path.Combine(root, "人物设计")); Directory.CreateDirectory(Path.Combine(root, "背景设定"));
        Directory.CreateDirectory(Path.Combine(root, "节点图"));
        LevelDocument.AtomicWrite(Path.Combine(root, Manifest), new JsonObject { ["format"] = "GameDevTools.GameProject", ["version"] = 1, ["name"] = name }.ToJsonString(LevelDocument.Options));
        return root;
    }

    /// <summary>检查适合 Windows 目录和资产使用的简短中文名称。</summary>
    public static string ValidName(string name)
    {
        name = name.Trim(); string stem = name.Split('.')[0].ToUpperInvariant();
        if (name.Length is 0 or > 80 || name is "." or ".." || name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(stem))
            throw new InvalidDataException("名称不能为空、超过 80 字或包含无效文件名字符。");
        return name;
    }

    /// <summary>确认文件属于当前游戏项目的关卡目录，拒绝路径逃逸和链接目录。</summary>
    public bool ContainsLevel(string path)
    {
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(LevelsPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        for (string? dir = Path.GetDirectoryName(full); dir != null && dir.Length >= LevelsPath.Length; dir = Path.GetDirectoryName(dir))
            if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
        return !File.Exists(full) || (File.GetAttributes(full) & FileAttributes.ReparsePoint) == 0;
    }

    /// <summary>从当前项目读取全部关卡和空分类，跳过符号链接。</summary>
    public string[] Entries(bool directories)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return (directories ? Directory.EnumerateDirectories(LevelsPath, "*", options) : Directory.EnumerateFiles(LevelsPath, "*.level.json", options)).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    /// <summary>在指定项目分类内生成不会覆盖现有文件的关卡路径。</summary>
    public string NewLevelPath(string category, string title)
    {
        string path = Path.Combine(category, ValidName(title) + ".level.json");
        if (!ContainsLevel(path) || !Directory.Exists(category)) throw new IOException("请选择当前项目内的分类。");
        string stem = path[..^11]; int suffix = 2;
        while (File.Exists(path)) path = stem + " " + suffix++ + ".level.json";
        return path;
    }

    /// <summary>关闭时只删除本实例持有的项目锁。</summary>
    public void Dispose()
    {
        if (_lock == null) return; _lock.Dispose(); _lock = null;
        try { File.Delete(_lockPath); } catch (IOException) { }
    }
}
