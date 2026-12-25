using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GameDevTools;

/// <summary>时间线专用会话，提供项目隔离、历史、Qt 侧车锁及外部冲突保护。</summary>
public sealed partial class TimelineSession : IDisposable
{
    /// <summary>当前时间线草稿。</summary>
    public TimelineDocument? Document { get; private set; }
    /// <summary>当前文件绝对路径。</summary>
    public string Path { get; private set; } = "";
    /// <summary>是否存在未保存的修改。</summary>
    public bool Dirty => Document != null && Document.Json() != _saved;
    /// <summary>是否可以撤销。</summary>
    public bool CanUndo => _cursor > 0;
    /// <summary>是否可以重做。</summary>
    public bool CanRedo => _cursor + 1 < _history.Count;
    /// <summary>当前文件持有的侧车锁。</summary>
    private FileStream? _lock;
    /// <summary>最近磁盘内容，用于检测外部修改。</summary>
    private byte[] _disk = Array.Empty<byte>();
    /// <summary>最近保存点的文档内容。</summary>
    private string _saved = "";
    /// <summary>最近一百次已完成编辑的快照。</summary>
    private readonly List<string> _history = new();
    /// <summary>当前历史快照位置。</summary>
    private int _cursor;

    /// <summary>读取候选项目的时间线并取得锁，失败时保留已有会话。</summary>
    public void Open(GameProject project)
    {
        string directory = System.IO.Path.Combine(project.DirectoryPath, "时间线");
        string path = System.IO.Path.Combine(directory, "背景故事.timeline.json");
        if ((Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) || (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) throw new IOException("时间线目录和文件不能是链接。");
        Directory.CreateDirectory(directory); FileStream candidate;
        candidate = SidecarLock.Acquire(path + ".lock", "时间线仍被其他进程占用，或锁信息无法确认。");
        try
        {
            candidate.Write(Encoding.UTF8.GetBytes($"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{Environment.MachineName}\n")); candidate.Flush(true);
            if (!File.Exists(path)) LevelDocument.AtomicWrite(path, new TimelineDocument().Json());
            byte[] disk = File.ReadAllBytes(path); var doc = TimelineDocument.Parse(Encoding.UTF8.GetString(disk));
            Reset(); _lock = candidate; candidate = null!; Path = path; Document = doc; _disk = disk; _saved = doc.Json(); _history.Add(_saved);
        }
        finally { if (candidate != null) { candidate.Dispose(); File.Delete(path + ".lock"); } }
    }

    /// <summary>仅在一次编辑完成后提交历史。</summary>
    public void Commit()
    {
        if (Document == null) return; string json = Document.Json(); if (_history[_cursor] == json) return;
        _history.RemoveRange(_cursor + 1, _history.Count - _cursor - 1); _history.Add(json);
        if (_history.Count > 101) _history.RemoveAt(0); _cursor = _history.Count - 1;
    }

    /// <summary>恢复撤销或重做快照，磁盘保存点保持不变。</summary>
    public void History(bool redo)
    { if (Document == null || (redo ? !CanRedo : !CanUndo)) return; _cursor += redo ? 1 : -1; Document = TimelineDocument.Parse(_history[_cursor]); }

    /// <summary>校验后原子保存，检测到外部修改时保留当前草稿。</summary>
    public void Save()
    {
        if (Document == null) return;
        if (!File.Exists(Path) || !File.ReadAllBytes(Path).SequenceEqual(_disk)) throw new IOException("时间线已被外部修改或移除，未覆盖磁盘。当前草稿仍保留，可另存副本。");
        string json = Document.Json(); TimelineDocument.Parse(json); LevelDocument.AtomicWrite(Path, json); _disk = File.ReadAllBytes(Path); _saved = json;
    }

    /// <summary>恢复已保存内容，失败时不移除内存草稿。</summary>
    public void Discard()
    {
        if (Document == null) return; byte[] disk = File.ReadAllBytes(Path); var doc = TimelineDocument.Parse(Encoding.UTF8.GetString(disk));
        Document = doc; _disk = disk; _saved = doc.Json(); _history.Clear(); _history.Add(_saved); _cursor = 0;
    }

    /// <summary>释放本实例持有的文件锁与快照。</summary>
    public void Reset()
    {
        if (_lock != null) { _lock.Dispose(); _lock = null; try { File.Delete(Path + ".lock"); } catch (IOException) { } }
        Document = null; Path = ""; _disk = Array.Empty<byte>(); _saved = ""; _history.Clear(); _cursor = 0;
    }

    /// <summary>关闭页面时释放会话。</summary>
    public void Dispose() => Reset();
}
