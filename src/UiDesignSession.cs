using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GameDevTools;

/// <summary>UI 资料库会话，提供原子保存、项目隔离、历史及文件冲突保护。</summary>
public sealed partial class UiDesignSession : IDisposable
{
    /// <summary>当前项目 UI 文档。</summary>
    public UiDesignDocument? Document { get; private set; }
    /// <summary>UI 数据文件绝对路径。</summary>
    public string Path { get; private set; } = "";
    /// <summary>UI 文件及素材的根目录。</summary>
    public string DirectoryPath => System.IO.Path.GetDirectoryName(Path) ?? "";
    /// <summary>是否有未保存内容。</summary>
    public bool Dirty => Document != null && Document.Json() != _saved;
    /// <summary>是否有可撤销编辑。</summary>
    public bool CanUndo => _cursor > 0;
    /// <summary>是否有可重做编辑。</summary>
    public bool CanRedo => _cursor + 1 < _history.Count;
    /// <summary>本会话持有的侧车锁。</summary>
    private FileStream? _lock;
    /// <summary>最近读取或保存的磁盘内容。</summary>
    private byte[] _disk = Array.Empty<byte>();
    /// <summary>最近保存点。</summary>
    private string _saved = "";
    /// <summary>已完成操作的历史快照。</summary>
    private readonly List<string> _history = new();
    /// <summary>当前历史位置。</summary>
    private int _cursor;
    /// <summary>打开项目内 UI 资料库，失败时不影响原会话。</summary>
    public void Open(GameProject project)
    {
        string directory = System.IO.Path.Combine(project.DirectoryPath, "UI设计");
        if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("UI 目录不能是链接。");
        Directory.CreateDirectory(directory); string path = System.IO.Path.Combine(directory, "界面.ui.json");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("UI 文件不能是链接。");
        var candidate = SidecarLock.Acquire(path + ".lock", "UI 设计资料库正由其他进程编辑。");
        try
        {
            candidate.Write(Encoding.UTF8.GetBytes($"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{Environment.MachineName}\n")); candidate.Flush(true);
            if (!File.Exists(path)) LevelDocument.AtomicWrite(path, new UiDesignDocument().Json());
            var disk = File.ReadAllBytes(path); var doc = UiDesignDocument.Parse(Encoding.UTF8.GetString(disk));
            Dispose(); _lock = candidate; candidate = null!; Path = path; Document = doc; _disk = disk; _saved = doc.Json(); _history.Add(_saved); _cursor = 0;
        }
        finally { if (candidate != null) { candidate.Dispose(); File.Delete(path + ".lock"); } }
    }
    /// <summary>在一次编辑完成时登记历史，不记录鼠标移动中间帧。</summary>
    public void Commit()
    {
        if (Document == null) return; string json = Document.Json(); if (_history[_cursor] == json) return;
        _history.RemoveRange(_cursor + 1, _history.Count - _cursor - 1); _history.Add(json); if (_history.Count > 101) _history.RemoveAt(0); _cursor = _history.Count - 1;
    }
    /// <summary>撤销或重做整个 UI 库的已完成编辑。</summary>
    public void History(bool redo) { if (Document == null || (redo ? !CanRedo : !CanUndo)) return; _cursor += redo ? 1 : -1; Document = UiDesignDocument.Parse(_history[_cursor]); }
    /// <summary>检查外部修改后原子保存，失败时保留草稿。</summary>
    public void Save()
    {
        if (Document == null) return;
        if (!File.Exists(Path) || !File.ReadAllBytes(Path).SequenceEqual(_disk)) throw new IOException("UI 文件已被外部修改或删除；当前草稿保留，未覆盖磁盘。");
        string json = Document.Json(); UiDesignDocument.Parse(json); LevelDocument.AtomicWrite(Path, json); _saved = json; _disk = File.ReadAllBytes(Path);
    }
    /// <summary>重新读取磁盘保存点，失败时保留草稿。</summary>
    public void Discard()
    {
        if (Document == null) return; var disk = File.ReadAllBytes(Path); var doc = UiDesignDocument.Parse(Encoding.UTF8.GetString(disk));
        Document = doc; _disk = disk; _saved = doc.Json(); _history.Clear(); _history.Add(_saved); _cursor = 0;
    }
    /// <summary>将素材复制到 UI 项目内并按内容去重；不依赖原图片或字体所在位置。</summary>
    public string ImportAsset(string source, bool font)
    {
        if (Document == null) throw new InvalidOperationException("请先打开游戏项目。");
        string extension = System.IO.Path.GetExtension(source).ToLowerInvariant();
        if (!(font ? new[] { ".ttf", ".otf" } : new[] { ".png", ".jpg", ".jpeg", ".webp", ".svg", ".bmp" }).Contains(extension)) throw new InvalidDataException(font ? "请选择 TTF 或 OTF 字体。" : "请选择支持的图片格式。");
        var bytes = File.ReadAllBytes(source); if (bytes.Length > 64 * 1024 * 1024) throw new IOException("单个 UI 素材不能超过 64 MB。");
        string relative = "素材/" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() + extension; string path = ResolveAsset(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, bytes); File.Move(temp, path); } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        return relative;
    }
    /// <summary>解析素材相对路径并拒绝外部路径和链接。</summary>
    public string ResolveAsset(string relative)
    {
        if (relative == "") return "";
        string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(DirectoryPath, relative));
        if (!full.StartsWith(DirectoryPath + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("素材路径超出 UI 项目目录。");
        for (string? p = full; p != null && p.Length > DirectoryPath.Length; p = System.IO.Path.GetDirectoryName(p))
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("UI 素材不能使用链接。");
        return full;
    }
    /// <summary>释放本实例持有的文件锁。</summary>
    public void Dispose()
    {
        if (_lock != null) { _lock.Dispose(); _lock = null; try { File.Delete(Path + ".lock"); } catch (IOException) { } }
        Document = null; Path = ""; _history.Clear(); _cursor = 0; _saved = ""; _disk = Array.Empty<byte>();
    }
}
