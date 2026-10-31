using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FileAccess = System.IO.FileAccess;
using Environment = System.Environment;

namespace GameDevTools;

/// <summary>独立项目资源库，提供原件导入、分类、回收站、原子索引和文件锁。</summary>
public sealed class ResourceStore : IDisposable
{
    /// <summary>支持缩略图和图片预览的文件格式。</summary>
    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga", ".svg"];
    /// <summary>资源库根目录。</summary>
    public string Root { get; }
    /// <summary>索引绝对路径。</summary>
    public string IndexPath => Path.Combine(Root, "资源库.resources.json");
    /// <summary>最近成功提交的资源库快照。</summary>
    public ResourceDocument Document { get; private set; } = new();
    /// <summary>当前资源库的 Qt 兼容侧车锁。</summary>
    private FileStream? _lock;
    /// <summary>磁盘基线，用于防止覆盖外部修改。</summary>
    private byte[] _disk = Array.Empty<byte>();

    /// <summary>为当前游戏项目读取或创建空白资源库，失败时释放候选锁。</summary>
    public ResourceStore(GameProject project)
    {
        Root = Path.Combine(project.DirectoryPath, "资源管理");
        if (File.Exists(Root) || Directory.Exists(Root) && (File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0) throw new IOException("资源管理目录无效或是链接目录。");
        Directory.CreateDirectory(Root); Resolve("资源库.resources.json");
        _lock = SidecarLock.Acquire(IndexPath + ".lock", "资源库仍被其他进程占用，或锁信息无法确认。");
        try
        {
            _lock.Write(Encoding.UTF8.GetBytes($"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{Environment.MachineName}\n")); _lock.Flush(true);
            if (!File.Exists(IndexPath)) LevelDocument.AtomicWrite(IndexPath, Document.Json());
            _disk = File.ReadAllBytes(IndexPath); Document = ResourceDocument.Parse(Encoding.UTF8.GetString(_disk));
        }
        catch { Dispose(); throw; }
    }
    /// <summary>解析库内相对路径，拒绝目录逃逸和任何链接重定向。</summary>
    public string Resolve(string relative)
    {
        string full = Path.GetFullPath(Path.Combine(Root, relative));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("资源路径超出当前项目。");
        for (string? entry = full; entry != null && entry.Length >= Root.Length; entry = Path.GetDirectoryName(entry))
            if ((File.Exists(entry) || Directory.Exists(entry)) && (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) throw new IOException("资源路径不能使用链接目录或链接文件。");
        return full;
    }
    /// <summary>校验候选快照并原子提交，失败时保留上次成功的数据。</summary>
    private void Commit(ResourceDocument next)
    {
        if (_lock == null) throw new IOException("资源库已经关闭。"); Resolve("资源库.resources.json");
        if (!File.Exists(IndexPath) || !File.ReadAllBytes(IndexPath).SequenceEqual(_disk)) throw new IOException("资源库已被外部修改或移除，未覆盖磁盘。请保留当前编辑后重新打开项目。");
        string json = next.Json(); ResourceDocument.Parse(json); LevelDocument.AtomicWrite(IndexPath, json); Document = next; _disk = File.ReadAllBytes(IndexPath);
    }
    /// <summary>复制当前索引，所有修改先作用于候选快照。</summary>
    private ResourceDocument Copy() => ResourceDocument.Parse(Document.Json());
    /// <summary>校验目标分类仍然存在。</summary>
    private void CheckCategory(string category) { if (category != "" && !Document.Categories.Any(c => c.Id == category)) throw new IOException("目标资源分类不存在。"); }
    /// <summary>新增或重命名、移动分类；操作后保留资源的分类标识。</summary>
    public string SaveCategory(string id, string name, string parent)
    {
        CheckCategory(parent); name = GameProject.ValidName(name); var next = Copy();
        if (id != "" && !next.Categories.Any(c => c.Id == id)) throw new IOException("资源分类不存在。");
        if (id != "" && next.Within(parent, id)) throw new IOException("不能将分类移动到自身或子分类。");
        if (next.Categories.Any(c => c.Id != id && c.Parent == parent && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new IOException("目标位置已有同名分类。");
        var category = next.Categories.FirstOrDefault(c => c.Id == id); if (category == null) { category = new ResourceCategory(); next.Categories.Add(category); }
        category.Name = name; category.Parent = parent; Commit(next); return category.Id;
    }
    /// <summary>只删除空分类；回收站资源仍保留原分类关系。</summary>
    public void DeleteCategory(string id)
    {
        var next = Copy(); var category = next.Categories.FirstOrDefault(c => c.Id == id) ?? throw new IOException("请选择要删除的分类。");
        if (next.Categories.Any(c => c.Parent == id) || next.Entries.Any(e => e.Category == id)) throw new IOException("分类不为空，请先移动其中的资源、回收站资源和子分类。");
        next.Categories.Remove(category); Commit(next);
    }
    /// <summary>仅更新可编辑元数据，保留文件路径、内容和稳定标识。</summary>
    public void SaveMetadata(string id, string name, string category, string tags, string description)
    {
        CheckCategory(category); name = GameProject.ValidName(name); var next = Copy();
        var entry = next.Entries.FirstOrDefault(e => e.Id == id) ?? throw new IOException("资源不存在。");
        entry.Name = name; entry.Category = category; entry.Tags = tags; entry.Description = description; Commit(next);
    }
    /// <summary>移入或恢复回收站，只修改索引，不删除原始文件。</summary>
    public void SetDeleted(string id, bool deleted)
    {
        var next = Copy(); var entry = next.Entries.FirstOrDefault(e => e.Id == id) ?? throw new IOException("资源不存在。"); entry.Deleted = deleted; Commit(next);
    }
    /// <summary>从原始字节解码图片；不重编码导入的原文件。</summary>
    public static Image Decode(byte[] bytes, string extension)
    {
        var image = new Image();
        Error error = extension.ToLowerInvariant() switch
        {
            ".png" => image.LoadPngFromBuffer(bytes), ".jpg" or ".jpeg" => image.LoadJpgFromBuffer(bytes), ".webp" => image.LoadWebpFromBuffer(bytes),
            ".bmp" => image.LoadBmpFromBuffer(bytes), ".tga" => image.LoadTgaFromBuffer(bytes), ".svg" => image.LoadSvgFromBuffer(bytes), _ => Error.FileUnrecognized
        };
        if (error != Error.Ok || image.IsEmpty() || image.GetWidth() > 16384 || image.GetHeight() > 16384 || (long)image.GetWidth() * image.GetHeight() > 32000000)
        { image.Dispose(); throw new InvalidDataException("图像无法预览或超过限制：每边不超过 16384 像素，总计不超过 3200 万像素。"); }
        return image;
    }
    /// <summary>复制导入最多二百个文件，按内容和分类去重，整批成功才发布索引。</summary>
    public string[] Import(IEnumerable<string> sources, string category)
    {
        CheckCategory(category); var paths = sources.ToArray();
        if (paths.Length is < 1 or > 200) throw new IOException("每批请选择 1 至 200 个文件。");
        var next = Copy(); var selected = new List<string>(); var created = new List<string>();
        try
        {
            foreach (var source in paths)
            {
                var info = new FileInfo(source); if (!info.Exists) throw new IOException("文件不存在：" + source);
                string ext = info.Extension.ToLowerInvariant(); bool picture = ImageExtensions.Contains(ext);
                if (info.Length > (picture ? 64L : 256L) * 1024 * 1024) throw new IOException("图片不能超过 64 MiB，其他文件不能超过 256 MiB：" + info.Name);
                byte[] bytes = File.ReadAllBytes(source); string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var existing = next.Entries.FirstOrDefault(e => !e.Deleted && e.Hash == hash && e.Category == category);
                if (existing != null)
                {
                    // 相同内容再次导入时补回缺失的原件与缩略图，保持资源标识不变。
                    WriteFile(existing.File, bytes, created);
                    if (existing.Thumbnail != "" && !File.Exists(Resolve(existing.Thumbnail)))
                    {
                        using var restored = Decode(bytes, Path.GetExtension(existing.File)); double scale = Math.Min(1, 128d / Math.Max(restored.GetWidth(), restored.GetHeight()));
                        restored.Resize(Math.Max(1, (int)(restored.GetWidth() * scale)), Math.Max(1, (int)(restored.GetHeight() * scale)), Image.Interpolation.Lanczos); WriteFile(existing.Thumbnail, restored.SavePngToBuffer(), created);
                    }
                    selected.Add(existing.Id); continue;
                }
                if (!Regex.IsMatch(ext, "^\\.[a-z0-9]{1,12}$")) ext = ".bin";
                var entry = new ResourceEntry { Name = Path.GetFileNameWithoutExtension(source), Category = category, OriginalName = info.Name, File = "文件/" + hash + ext, Hash = hash, Bytes = bytes.LongLength };
                if (entry.Name.Length > 80) entry.Name = entry.Name[..80]; if (string.IsNullOrWhiteSpace(entry.Name)) entry.Name = "未命名资源";
                string stem = entry.Name; int suffix = 2;
                while (next.Entries.Any(e => !e.Deleted && e.Category == category && e.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))) entry.Name = stem[..Math.Min(stem.Length, 70)] + " " + suffix++;
                if (picture)
                {
                    using var image = Decode(bytes, ext); entry.Width = image.GetWidth(); entry.Height = image.GetHeight();
                    double scale = Math.Min(1, 128d / Math.Max(entry.Width, entry.Height)); image.Resize(Math.Max(1, (int)(entry.Width * scale)), Math.Max(1, (int)(entry.Height * scale)), Image.Interpolation.Lanczos);
                    entry.Thumbnail = "缩略图/" + hash + ".png"; WriteFile(entry.Thumbnail, image.SavePngToBuffer(), created);
                }
                WriteFile(entry.File, bytes, created); next.Entries.Add(entry); selected.Add(entry.Id);
            }
            Commit(next); return selected.ToArray();
        }
        catch
        {
            // 只清理本批新建且未发布的文件，不碰已有资源和用户源文件。
            foreach (string path in created) { try { File.Delete(path); } catch (IOException) { } }
            throw;
        }
    }
    /// <summary>按内容地址原子发布资源；记录本批创建文件供失败回滚。</summary>
    private void WriteFile(string relative, byte[] bytes, List<string> created)
    {
        string path = Resolve(relative); if (File.Exists(path))
        {
            if (!SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(SHA256.HashData(bytes))) throw new IOException("已导入文件被外部修改：" + relative);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); Resolve(relative); string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var stream = new FileStream(temp, FileMode.CreateNew)) { stream.Write(bytes); stream.Flush(true); } File.Move(temp, path); created.Add(path); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    /// <summary>重新读取外部索引，失败时保留当前已加载快照。</summary>
    public void Reload()
    { Resolve("资源库.resources.json"); byte[] disk = File.ReadAllBytes(IndexPath); var document = ResourceDocument.Parse(Encoding.UTF8.GetString(disk)); Document = document; _disk = disk; }
    /// <summary>将所选原文件原子导出到资源库之外，保持原始字节不变。</summary>
    public void Export(string id, string destination)
    {
        var entry = Document.Entries.FirstOrDefault(e => e.Id == id) ?? throw new IOException("资源不存在。");
        string target = Path.GetFullPath(destination);
        if (target.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || string.Equals(target, Root, StringComparison.OrdinalIgnoreCase)) throw new IOException("导出位置不能覆盖资源库内的受管文件。");
        if (File.Exists(target + ".lock")) throw new IOException("目标文件正在编辑，不能覆盖。");
        byte[] bytes = File.ReadAllBytes(Resolve(entry.File));
        if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != entry.Hash) throw new IOException("资源原文件被外部修改，请检查后重新导入。");
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var stream = new FileStream(temp, FileMode.CreateNew)) { stream.Write(bytes); stream.Flush(true); } if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    /// <summary>仅释放本实例持有的资源库锁。</summary>
    public void Dispose() { if (_lock == null) return; _lock.Dispose(); _lock = null; try { File.Delete(IndexPath + ".lock"); } catch (IOException) { } }
}
