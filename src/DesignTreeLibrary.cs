using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>单个项目的节点图和分类，所有写入限制在专属目录内。</summary>
public sealed class DesignTreeLibrary
{
    /// <summary>节点图功能标识。</summary>
    public string Kind { get; }
    /// <summary>节点图文件的专用扩展名。</summary>
    public string Extension => ".graph.json";
    /// <summary>项目内本功能的根目录。</summary>
    public string Root { get; }
    /// <summary>显示给用户的功能名称。</summary>
    public string Label => "节点图";
    /// <summary>绑定已锁定的游戏项目；旧版项目按需增加空目录。</summary>
    public DesignTreeLibrary(GameProject game, string kind)
    {
        if (kind != "graph") throw new ArgumentException("无效的节点图类型。");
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
    /// <summary>返回全部分类或节点图，忽略链接和锁文件。</summary>
    public string[] Entries(bool directories)
    {
        if (!Contains(Root, true)) throw new IOException("节点图目录已改变，请重新打开游戏项目。");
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
    /// <summary>新建具有独立持久标识的节点图。</summary>
    public string Create(string category, string title)
    {
        string path = NewPath(category, title); string actual = Path.GetFileName(path)[..^Extension.Length];
        LevelDocument.AtomicWrite(path, DesignTreeDocument.Create(Kind, actual).Json()); return path;
    }
    /// <summary>复制整张图，更换节点标识并保持连线、引脚和扩展字段。</summary>
    public string Copy(string category, DesignTreeDocument source, string title)
    {
        string path = NewPath(category, title);
        var errors = DesignTreeRules.Validate(source);
        if (errors.Count > 0) throw new InvalidDataException(errors[0]);
        var doc = new DesignTreeDocument { Title = Path.GetFileName(path)[..^Extension.Length], Description = source.Description, Extensions = source.Extensions };
        doc.Paste(source, source.Nodes.Select(n => n.Id), 0, 0);
        LevelDocument.AtomicWrite(path, doc.Json()); return path;
    }
    /// <summary>按用户选择将旧版设计树导入为独立节点图，保留原文件、节点标识与旧业务配置。</summary>
    public string ImportLegacy(string category, string sourcePath)
    {
        var root = JsonNode.Parse(File.ReadAllText(sourcePath)) as JsonObject;
        if (root == null || (string?)root["format"] != "GameDevTools.DesignTree" || (int?)root["version"] != 1 ||
            (string?)root["kind"] is not ("behavior" or "interaction") || root["nodes"] is not JsonArray nodes ||
            nodes.Count > DesignTreeRules.MaxNodes || string.IsNullOrWhiteSpace((string?)root["id"]))
            throw new InvalidDataException("请选择本工具旧版保存的行为树或交互树文件。");

        // 旧画布的全部连接都使用首个端口；没有连线的入口和终点可以省去未使用的一侧。
        var edges = new JsonArray();
        var incoming = new HashSet<string>();
        foreach (var node in nodes)
        {
            if (node is not JsonObject item || item["children"] is not JsonArray children)
                throw new InvalidDataException("旧文件缺少节点或连线信息。");
            foreach (var child in children)
            {
                string to = (string?)child ?? throw new InvalidDataException("旧文件包含空的连接目标。");
                incoming.Add(to);
                edges.Add(new JsonObject { ["from"] = (string?)item["id"], ["output"] = 0, ["to"] = to, ["input"] = 0 });
            }
        }
        foreach (var item in nodes.OfType<JsonObject>())
        {
            string type = (string?)item["type"] ?? "";
            bool first = type == "start" || type.StartsWith("entry.", StringComparison.Ordinal);
            bool last = type == "exit" || type.StartsWith("action.", StringComparison.Ordinal);
            item["inputs"] = first && !incoming.Contains((string?)item["id"] ?? "") ? new JsonArray() : new JsonArray("输入 1");
            item["outputs"] = last && item["children"]!.AsArray().Count == 0 ? new JsonArray() : new JsonArray("输出 1");
            item["color"] = first ? "#447BD5" : type.StartsWith("state.", StringComparison.Ordinal) ? "#258366" :
                type.StartsWith("phase.", StringComparison.Ordinal) ? "#7D58AC" : "#546D8E";
            item.Remove("children");
        }
        root["legacyId"] = (string?)root["id"];
        root["legacyKind"] = (string?)root["kind"];
        root["id"] = Guid.NewGuid().ToString("N");
        root["format"] = "GameDevTools.NodeGraph";
        root["kind"] = Kind;
        root["edges"] = edges;
        var doc = DesignTreeDocument.Parse(root.ToJsonString(), Kind);
        // 旧标题可以与文件名不同，含非法字符时仍保留标题，另取安全的文件名。
        string name;
        try { name = GameProject.ValidName(doc.Title); }
        catch (InvalidDataException) { name = "导入节点图"; }
        string path = NewPath(category, name);
        if (doc.Title == name) doc.Title = Path.GetFileName(path)[..^Extension.Length];
        LevelDocument.AtomicWrite(path, doc.Json());
        return path;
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
        if (!Contains(path) || Directory.Exists(path) && Directory.EnumerateFiles(path, "*.lock", options).Any() || File.Exists(path + ".lock")) throw new IOException("该条目超出项目边界或仍有节点图正在编辑。");
    }
    /// <summary>移动或重命名分类，保留其中全部节点图和未知文件。</summary>
    public string MoveCategory(string source, string parent, string name)
    {
        EnsureUnlocked(source); if (!Directory.Exists(source) || !Contains(parent, true)) throw new IOException("分类路径无效。");
        string target = Path.Combine(parent, GameProject.ValidName(name));
        if (Same(source, target)) return source;
        if (target.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("不能将分类移动到自身子目录。");
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("目标分类已存在。"); Directory.Move(source, target); return target;
    }
    /// <summary>仅删除未锁定的节点图或空分类，不递归删除用户内容。</summary>
    public void Delete(string path)
    {
        EnsureUnlocked(path); if (Directory.Exists(path)) { if (Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException("分类不为空，请先移动或删除其中的节点图。"); Directory.Delete(path); }
        else { if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) throw new IOException("不是节点图文件。"); File.Delete(path); }
    }
    /// <summary>比较 Windows 文件路径。</summary>
    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
