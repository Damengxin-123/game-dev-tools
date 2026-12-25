using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GameDevTools;

/// <summary>节点图的独占会话、撤销历史和原子保存，保存失败时保留草稿。</summary>
public sealed partial class DesignTreeSession : IDisposable
{
    /// <summary>当前编辑文档。</summary>
    public DesignTreeDocument? Document { get; private set; }
    /// <summary>当前项目内的绝对文件路径。</summary>
    public string Path { get; private set; } = "";
    /// <summary>文档是否不同于保存点。</summary>
    public bool Dirty => Document != null && Document.Json() != _saved;
    /// <summary>是否可以撤销。</summary>
    public bool CanUndo => _cursor > 0;
    /// <summary>是否可以重做。</summary>
    public bool CanRedo => _cursor + 1 < _history.Count;
    /// <summary>保存点序列化结果。</summary>
    private string _saved = "";
    /// <summary>用于检测外部修改的磁盘基线。</summary>
    private byte[] _disk = Array.Empty<byte>();
    /// <summary>最近一百次操作的文档快照。</summary>
    private List<string> _history = new();
    /// <summary>当前历史位置。</summary>
    private int _cursor;
    /// <summary>当前实例创建的侧车锁。</summary>
    private FileStream? _lock;
    /// <summary>创建与 Qt 兼容的锁内容，不自动清除其他实例的遗留锁。</summary>
    private static FileStream Acquire(string path)
    {
        FileStream handle;
        handle = SidecarLock.Acquire(path + ".lock", "节点图仍被其他进程占用，或锁信息无法确认。");
        try { handle.Write(Encoding.UTF8.GetBytes($"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{Environment.MachineName}\n")); handle.Flush(true); return handle; }
        catch { handle.Dispose(); File.Delete(path + ".lock"); throw; }
    }
    /// <summary>锁定后读取文件，失败时保持原会话。</summary>
    public void Open(string path, string kind)
    {
        path = System.IO.Path.GetFullPath(path); if (string.Equals(path, Path, StringComparison.OrdinalIgnoreCase)) return;
        var candidate = Acquire(path);
        try
        {
            byte[] disk = File.ReadAllBytes(path); var doc = DesignTreeDocument.Parse(Encoding.UTF8.GetString(disk).TrimStart('\uFEFF'), kind);
            Reset(); _lock = candidate; candidate = null!; Document = doc; Path = path; _disk = disk; _saved = doc.Json(); _history.Add(_saved);
        }
        finally { if (candidate != null) { candidate.Dispose(); File.Delete(path + ".lock"); } }
    }
    /// <summary>提交一次已完成的属性、连线或拖动操作。</summary>
    public void Commit()
    {
        if (Document == null) return; string json = Document.Json(); if (_history[_cursor] == json) return;
        _history.RemoveRange(_cursor + 1, _history.Count - _cursor - 1); _history.Add(json);
        if (_history.Count > 101) _history.RemoveAt(0); _cursor = _history.Count - 1;
    }
    /// <summary>撤销或重做一次编辑，保留磁盘保存点。</summary>
    public void History(bool redo)
    { if (Document == null || (redo ? !CanRedo : !CanUndo)) return; _cursor += redo ? 1 : -1; Document = DesignTreeDocument.Parse(_history[_cursor], Document.Kind); }
    /// <summary>原子保存本地草稿，外部文件改变时拒绝覆盖。</summary>
    public void Save()
    {
        if (Document == null || Path == "") return;
        if (!File.Exists(Path) || !File.ReadAllBytes(Path).SequenceEqual(_disk)) throw new IOException("节点图文件已被外部修改或移除，未覆盖磁盘。当前草稿仍保留，请先备份草稿或另存副本。");
        string json = Document.Json(); DesignTreeDocument.Parse(json, Document.Kind);
        LevelDocument.AtomicWrite(Path, json); _disk = File.ReadAllBytes(Path); _saved = json;
    }
    /// <summary>丢弃内存草稿并重新打开已保存版本，失败仍保留草稿。</summary>
    public void Discard()
    {
        if (Document == null) return; byte[] disk = File.ReadAllBytes(Path); var doc = DesignTreeDocument.Parse(Encoding.UTF8.GetString(disk).TrimStart('\uFEFF'), Document.Kind);
        Document = doc; _disk = disk; _saved = doc.Json(); _history.Clear(); _history.Add(_saved); _cursor = 0;
    }
    /// <summary>重命名或移动已保存的节点图，目标存在时拒绝覆盖，保留节点标识。</summary>
    public void Relocate(string target)
    {
        if (Document == null) return; Save(); target = System.IO.Path.GetFullPath(target);
        if (string.Equals(target, Path, StringComparison.OrdinalIgnoreCase)) return;
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("目标分类已有同名文件。");
        var handle = Acquire(target);
        try { File.Move(Path, target); }
        catch { handle.Dispose(); File.Delete(target + ".lock"); throw; }
        string previous = Path; _lock?.Dispose(); _lock = handle; Path = target; File.Delete(previous + ".lock");
    }
    /// <summary>释放当前节点图的锁和编辑历史。</summary>
    public void Reset()
    {
        if (_lock != null) { _lock.Dispose(); _lock = null; try { File.Delete(Path + ".lock"); } catch (IOException) { } }
        Document = null; Path = ""; _saved = ""; _disk = Array.Empty<byte>(); _history.Clear(); _cursor = 0;
    }
    /// <summary>退出页面时释放文件句柄。</summary>
    public void Dispose() => Reset();
}
