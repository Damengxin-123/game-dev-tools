using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace GameDevTools;

/// <summary>取得 Qt 兼容侧车锁，只回收本机已退出进程留下且没有活动句柄的锁。</summary>
public static class SidecarLock
{
    /// <summary>独占写入新锁或已确认失效的旧锁；无法确认所有者时保留原文件并拒绝打开。</summary>
    public static FileStream Acquire(string path, string busyMessage)
    {
        try { return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read); }
        catch (IOException error) when (File.Exists(path))
        {
            FileStream? candidate = null;
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("锁文件不能是链接。");
                // 先取得不共享写入和删除的句柄；仍被本工具或其他编辑器持有时会在这里失败。
                candidate = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                if (candidate.Length is < 1 or > 4096) throw new IOException("无法确认锁文件的所有者。");
                using var reader = new StreamReader(candidate, Encoding.UTF8, true, 1024, leaveOpen: true);
                string? pid = reader.ReadLine(), processName = reader.ReadLine(), machine = reader.ReadLine();
                if (!int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out int owner) || owner <= 0 || string.IsNullOrWhiteSpace(processName) ||
                    !string.Equals(machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) throw new IOException("无法确认锁是否属于已退出的本机进程。");
                try
                {
                    using var process = Process.GetProcessById(owner);
                    if (!process.HasExited) throw new IOException($"锁对应的进程 {owner} 仍在运行。");
                }
                catch (ArgumentException) { /* 指定进程已不存在，允许回收其遗留锁。 */ }
                // 在同一受保护句柄内回收，避免先删除再新建时被另一个窗口抢占。
                candidate.Position = 0; candidate.SetLength(0);
                return candidate;
            }
            catch (Exception failure)
            {
                candidate?.Dispose();
                throw new IOException(busyMessage + " " + failure.Message, error);
            }
        }
    }
}
