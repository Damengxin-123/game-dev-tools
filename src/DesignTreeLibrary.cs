using System;
using System.IO;
using System.Linq;

namespace GameDevTools;

/// <summary>单个游戏项目中的树和目录分类，限制所有操作在专属根目录内。</summary>
public sealed class DesignTreeLibrary
{
    /// <summary>行为树或交互树标识。</summary>
    public string Kind { get; }
    /// <summary>树文件的专用扩展名。</summary>
    public string Extension => Kind == "behavior" ? ".behavior.json" : ".interaction.json";
    /// <summary>项目内本功能的根目录。</summary>
    public string Root { get; }
    /// <summary>显示给用户的功能名称。</summary>
    public string Label => Kind == "behavior" ? "行为树" : "交互树";
    /// <summary>绑定已锁定的游戏项目；旧版项目按需增加空目录。</summary>
    public DesignTreeLibrary(GameProject game, string kind)
    {
        if (kind is not ("behavior" or "interaction")) throw new ArgumentException("无效的树功能。");
        Kind = kind; Root = Path.Combine(game.DirectoryPath, Label);
        if (File.Exists(Root) || Directory.Exists(Root) && (File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0) throw new IOException(Label + "目录无效或是链接目录。");
        Directory.CreateDirectory(Root);
    }
    /// <summary>检查项目边界、路径逃逸和符号链接；可用于文件与分类。</summary>
    public bool Contains(string path, bool allowRoot = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return false; string full = Path.GetFullPath(path);
        if (!(allowRoot && Same(full, Root)) && !full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        for (string? entry = full; entry != null && entry.Length >= Root.Length; entry = Path.GetDirectoryName(entry))
            if ((File.Exists(entry) || Directory.Exists(entry)) && (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }
    /// <summary>返回全部分类或树文件，忽略链接和锁文件。</summary>
    public string[] Entries(bool directories)
    {
        if (!Contains(Root, true)) throw new IOException("树目录已改变，请重新打开游戏项目。");
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return (directories ? Directory.EnumerateDirectories(Root, "*", options) : Directory.EnumerateFiles(Root, "*" + Extension, options)).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    /// <summary>检查分类并创建不会覆盖已有文件的命名。</summary>
    public string NewPath(string category, string title)
    {
        if (!Contains(category, true) || !Directory.Exists(category)) throw new IOException("请选择当前项目中的分类。");
        string name = GameProject.ValidName(title), path = Path.Combine(category, name + Extension); int i = 2;
        while (File.Exists(path) || Directory.Exists(path)) path = Path.Combine(category, name + " " + i++ + Extension);
        return path;
    }
    /// <summary>新建树文件；新树使用独立持久标识。</summary>
    public string Create(string category, string title)
    {
        string path = NewPath(category, title); string actual = Path.GetFileName(path)[..^Extension.Length];
        LevelDocument.AtomicWrite(path, DesignTreeDocument.Create(Kind, actual).Json()); return path;
    }
    /// <summary>复制文档为新树，更新全部节点标识，保持内部连接和参数。</summary>
    public string Copy(string category, DesignTreeDocument source, string title)
    {
        string path = NewPath(category, title); var doc = DesignTreeDocument.Parse(source.Json(), Kind); doc.Id = Guid.NewGuid().ToString("N"); doc.Title = Path.GetFileName(path)[..^Extension.Length];
        var ids = doc.Nodes.ToDictionary(n => n.Id, _ => Guid.NewGuid().ToString("N")); foreach (var n in doc.Nodes) { n.Id = ids[n.Id]; n.Children = n.Children.Select(id => ids[id]).ToList(); }
        LevelDocument.AtomicWrite(path, doc.Json()); return path;
    }
    /// <summary>新增真实嵌套目录分类，禁止复用同名条目。</summary>
    public string AddCategory(string parent, string name)
    {
        if (!Contains(parent, true) || !Directory.Exists(parent)) throw new IOException("分类不在当前项目中。");
        string path = Path.Combine(parent, GameProject.ValidName(name));
        if (Directory.Exists(path) || File.Exists(path)) throw new IOException("该分类已存在。"); Directory.CreateDirectory(path); return path;
    }
    /// <summary>分类内存在任何锁时拒绝移动或删除。</summary>
    public void EnsureUnlocked(string path)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        if (!Contains(path) || Directory.Exists(path) && Directory.EnumerateFiles(path, "*.lock", options).Any() || File.Exists(path + ".lock")) throw new IOException("该条目超出项目边界或仍有树文件正在编辑。");
    }
    /// <summary>移动或重命名分类，保留其中全部树和未知文件。</summary>
    public string MoveCategory(string source, string parent, string name)
    {
        EnsureUnlocked(source); if (!Directory.Exists(source) || !Contains(parent, true)) throw new IOException("分类路径无效。");
        string target = Path.Combine(parent, GameProject.ValidName(name));
        if (Same(source, target)) return source;
        if (target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("不能将分类移动到自身子目录。");
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("目标分类已存在。"); Directory.Move(source, target); return target;
    }
    /// <summary>仅删除未锁定的树文件或空分类，不递归删除用户内容。</summary>
    public void Delete(string path)
    {
        EnsureUnlocked(path); if (Directory.Exists(path)) { if (Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException("分类不为空，请先移动或删除其中的树。"); Directory.Delete(path); }
        else { if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) throw new IOException("不是当前功能的树文件。"); File.Delete(path); }
    }
    /// <summary>比较 Windows 文件路径。</summary>
    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
