using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>主程序内的文档库服务，兼容原有索引、DaDocH 包和 Qt 侧车锁。</summary>
internal sealed class DocumentBackend : IDisposable
{
    /// <summary>文档库根目录、索引及独占锁。</summary>
    private string _root = "", _index = "", _lockPath = "";
    /// <summary>持有锁直至页面释放。</summary>
    private FileStream? _lock;
    /// <summary>已验证的目录快照。</summary>
    private JsonObject _catalog = new();
    /// <summary>解锁密码只存于当前会话内存。</summary>
    private readonly Dictionary<string, string> _passwords = new();
    /// <summary>通知页面刷新目录。</summary>
    internal readonly ConcurrentQueue<string> Events = new();
    /// <summary>由页面报告尚未关闭的编辑会话。</summary>
    internal Func<bool>? EmbeddedEditorOpen { get; set; }
    /// <summary>当前是否存在编辑会话。</summary>
    internal bool EditorOpen => EmbeddedEditorOpen?.Invoke() == true;
    /// <summary>文档库是否已取得独占锁。</summary>
    internal bool Online => _lock != null;
    /// <summary>读取字符串字段。</summary>
    private static string Text(JsonNode? node, string key, string fallback = "") => node?[key]?.GetValue<string>() ?? fallback;
    /// <summary>获取目录中的文档数组。</summary>
    private JsonArray Items => _catalog["items"]!.AsArray();
    /// <summary>获取目录中的分类数组。</summary>
    private JsonArray Categories => _catalog["categories"]!.AsArray();

    /// <summary>兼容异步调用入口，实际库读取在主进程中同步完成。</summary>
    internal Task Start(string executable, string directory) { Open(directory); return Task.CompletedTask; }

    /// <summary>读取并锁定候选项目文档库，失败时只释放候选资源。</summary>
    internal void Open(string directory)
    {
        try
        {
            _root = Path.GetFullPath(directory);
            if (Directory.Exists(_root) && (File.GetAttributes(_root) & FileAttributes.ReparsePoint) != 0) throw new IOException("项目文档目录不能是链接。");
            Directory.CreateDirectory(_root);
            _lockPath = Path.Combine(_root, ".godot-backend.lock");
            _lock = SidecarLock.Acquire(_lockPath, "文档库正在被其他实例使用。");
            byte[] owner = Encoding.UTF8.GetBytes($"{Environment.ProcessId}\nGameDevTools\n{Environment.MachineName}\n"); _lock.Write(owner); _lock.Flush(true);
            _index = SafePath("note/notes.v2.json"); Directory.CreateDirectory(Path.GetDirectoryName(_index)!);
            _catalog = File.Exists(_index) ? JsonNode.Parse(File.ReadAllText(_index))!.AsObject() : new JsonObject { ["version"] = 2, ["categories"] = new JsonArray(new JsonObject { ["id"] = "default", ["name"] = "默认分类" }), ["items"] = new JsonArray() };
            if (_catalog["version"]?.GetValue<int>() != 2 || _catalog["items"] is not JsonArray || _catalog["categories"] is not JsonArray) throw new IOException("文档索引格式不受支持。");
            var categoryIds = Categories.Select(x => Text(x, "id")).ToHashSet();
            if (!categoryIds.Contains("default") || categoryIds.Count != Categories.Count) throw new IOException("文档分类索引损坏。");
            var ids = new HashSet<string>(); var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Items)
            {
                string folder = Text(item, "directory");
                if (!ids.Add(Text(item, "id")) || Text(item, "id").Length == 0 || !directories.Add(folder) || !categoryIds.Contains(Text(item, "categoryId")) || folder.Length == 0 || folder.StartsWith('.') || folder.IndexOfAny(['/','\\',':']) >= 0) throw new IOException("文档索引包含重复或无效条目。");
                SafePath("note/" + folder + "/document.DaDocH");
            }
            return;
        }
        catch { Dispose(); throw; }
    }

    /// <summary>校验文件路径位于独立库中，拒绝符号链接。</summary>
    private string SafePath(string relative)
    {
        string path = Path.GetFullPath(Path.Combine(_root, relative));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("文档路径越界。");
        for (string? part = path; part != null && part.Length >= _root.Length; part = Path.GetDirectoryName(part))
            if ((File.Exists(part) || Directory.Exists(part)) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException("文档库不允许链接路径。");
        return path;
    }
    /// <summary>查找有效文档条目。</summary>
    private JsonObject Find(string id) => Items.OfType<JsonObject>().FirstOrDefault(x => Text(x, "id") == id) ?? throw new IOException("文档不存在。");
    /// <summary>解析条目对应的兼容包路径。</summary>
    private string Package(JsonNode item) => SafePath("note/" + Text(item, "directory") + "/document.DaDocH");
    /// <summary>生成不含目录内部信息的文档摘要。</summary>
    private static JsonObject Summary(JsonNode item) { var result = item.DeepClone().AsObject(); result.Remove("directory"); return result; }
    /// <summary>原子替换单个文件，异常时清理本次临时文件。</summary>
    internal static void AtomicBytes(string path, byte[] bytes)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(bytes); stream.Flush(true); } File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    /// <summary>提交索引并通知列表更新。</summary>
    private void Commit(JsonObject next) { AtomicBytes(_index, Encoding.UTF8.GetBytes(next.ToJsonString())); _catalog = next; Events.Enqueue("notes"); }
    /// <summary>读取已解锁文档；可显式提供密码，错误密码不进入缓存。</summary>
    internal JsonObject Read(string id, string? password = null)
    {
        var item = Find(id); string path = Package(item), secret = password ?? _passwords.GetValueOrDefault(id, "");
        JsonObject data;
        if (File.Exists(path)) data = DocumentPackage.Read(path, secret);
        else { string legacy = SafePath("note/" + Text(item, "directory") + "/index.html"); data = new JsonObject { ["html"] = DocumentPackage.CleanHtml(File.ReadAllText(legacy)), ["styles"] = new JsonArray(), ["locked"] = false }; }
        if (password != null) _passwords[id] = password;
        var result = Summary(item); foreach (string key in new[] { "html", "styles", "locked" }) result[key] = data[key]?.DeepClone(); result["packagePath"] = path; return result;
    }
    /// <summary>保存文档及密码，索引提交失败时恢复正文。</summary>
    private JsonObject Save(JsonObject input)
    {
        string id = Text(input, "id"), title = Text(input, "title").Trim(); bool creating = id.Length == 0;
        if (title.Length is < 1 or > 200) throw new IOException("文档标题须为 1 至 200 个字符。");
        JsonObject? previous = creating ? null : Read(id);
        string category = Text(input, "categoryId", previous == null ? "default" : Text(previous, "categoryId"));
        if (!Categories.Any(x => Text(x, "id") == category)) throw new IOException("分类不存在。");
        if (creating) id = Guid.NewGuid().ToString("N");
        string folder = creating ? id : Text(Find(id), "directory");
        string path = SafePath("note/" + folder + "/document.DaDocH");
        string secret = input.ContainsKey("password") ? Text(input, "password") : _passwords.GetValueOrDefault(id, "");
        if (Encoding.UTF8.GetByteCount(secret) > 1024 || secret.Contains('\0')) throw new IOException("密码过长或包含无效字符。");
        string html = DocumentPackage.CleanHtml(Text(input, "html"));
        var styles = input["styles"]?.DeepClone() ?? previous?["styles"]?.DeepClone() ?? new JsonArray();
        byte[] bytes = DocumentPackage.Encode(html, new JsonObject { ["title"] = title, ["styles"] = styles }, secret);
        var next = _catalog.DeepClone().AsObject(); var items = next["items"]!.AsArray();
        var record = new JsonObject { ["id"] = id, ["title"] = title, ["categoryId"] = category, ["updatedAt"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ"), ["directory"] = folder };
        int position = Items.ToList().FindIndex(x => Text(x, "id") == id); if (position < 0) items.Add(record); else items[position] = record;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); byte[]? old = File.Exists(path) ? File.ReadAllBytes(path) : null;
        AtomicBytes(path, bytes);
        try { Commit(next); } catch { if (old != null) AtomicBytes(path, old); else File.Delete(path); throw; }
        _passwords[id] = secret;
        // 只在用户保存成功后清理该条目的旧明文正文，避免密码文档保留明文副本。
        string legacy = SafePath("note/" + folder + "/index.html"); if (File.Exists(legacy)) File.Delete(legacy);
        return Read(id);
    }
    /// <summary>读取目录快照，供项目事务在提交绑定前验证候选库。</summary>
    internal JsonElement Catalog()
    {
        if (!Online) throw new IOException("文档库尚未连接。");
        return JsonSerializer.SerializeToElement(new JsonObject { ["categories"] = Categories.DeepClone(), ["items"] = new JsonArray(Items.Select(x => (JsonNode)Summary(x!)).ToArray()) });
    }

    /// <summary>兼容页面与 MCP 的业务请求，全部在主进程内完成。</summary>
    internal Task<JsonElement> Request(string method, params object[] arguments)
    {
        if (!Online) throw new IOException("文档库尚未连接。");
        var args = JsonSerializer.SerializeToNode(arguments)!.AsArray(); JsonNode result;
        string Arg(int n) => args[n]!.GetValue<string>(); // 读取字符串位置参数。
        if (method == "getNotes") result = new JsonObject { ["categories"] = Categories.DeepClone(), ["items"] = new JsonArray(Items.Select(x => (JsonNode)Summary(x!)).ToArray()) };
        else if (method == "getNote") result = Read(Arg(0));
        else if (method == "saveNote") result = Save(args[0]!.AsObject());
        else
        {
            var next = _catalog.DeepClone().AsObject(); var items = next["items"]!.AsArray(); var categories = next["categories"]!.AsArray();
            if (method == "saveNoteCategory")
            {
                string id = Arg(0), name = Arg(1).Trim(); if (name.Length is < 1 or > 100) throw new IOException("分类名称须为 1 至 100 个字符。");
                if (categories.Any(x => Text(x, "name") == name && Text(x, "id") != id)) throw new IOException("已有同名分类。");
                if (id.Length == 0) categories.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["name"] = name });
                else { if (id == "default") throw new IOException("默认分类不能重命名。"); (categories.FirstOrDefault(x => Text(x, "id") == id) ?? throw new IOException("分类不存在。"))["name"] = name; }
            }
            else if (method == "deleteNoteCategory")
            {
                string id = Arg(0); if (id == "default") throw new IOException("默认分类不能删除。"); var category = categories.FirstOrDefault(x => Text(x, "id") == id) ?? throw new IOException("分类不存在。"); categories.Remove(category);
                foreach (var item in items.Where(x => Text(x, "categoryId") == id)) item!["categoryId"] = "default";
            }
            else if (method == "moveNote")
            {
                string id = Arg(0), category = Arg(1), before = Arg(2); Find(id);
                if (!categories.Any(x => Text(x, "id") == category)) throw new IOException("分类不存在。");
                var item = items.First(x => Text(x, "id") == id)!; items.Remove(item); item["categoryId"] = category;
                int position = before.Length == 0 ? items.Count : items.ToList().FindIndex(x => Text(x, "id") == before && Text(x, "categoryId") == category);
                if (position < 0) throw new IOException("目标排序位置不存在。"); items.Insert(position, item);
            }
            else if (method == "deleteNotes")
            {
                var ids = args[0]!.AsArray().Select(x => x!.GetValue<string>()).Distinct().ToArray(); foreach (string id in ids) Find(id);
                foreach (string id in ids) items.Remove(items.First(x => Text(x, "id") == id));
                // 先提交索引，再仅删除已知包文件；不递归删除用户目录。
                var paths = ids.Select(id => Package(Find(id))).ToArray(); Commit(next);
                foreach (string path in paths) if (File.Exists(path)) File.Delete(path);
                foreach (string id in ids) _passwords.Remove(id);
                return Task.FromResult(JsonSerializer.SerializeToElement(new { }));
            }
            else throw new InvalidOperationException("不支持的文档操作。");
            Commit(next); result = new JsonObject();
        }
        return Task.FromResult(JsonSerializer.SerializeToElement(result));
    }
    /// <summary>释放本实例持有的锁及内存密码，不影响其他库。</summary>
    public void Dispose() { if (_lock != null) { _lock.Dispose(); _lock = null; File.Delete(_lockPath); } _passwords.Clear(); }
}
