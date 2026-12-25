using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace GameDevTools;

/// <summary>取得 Qt 兼容侧车锁，只回收本机已失效且没有活动句柄的锁，兼容重启后的进程编号复用。</summary>
public static class SidecarLock
{
    /// <summary>独占写入新锁或已确认失效的旧锁；无法确认所有者时保留原文件并拒绝打开。</summary>
    public static FileStream Acquire(string path, string busyMessage, bool recoverEmpty = false)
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
                // 项目锁的所有版本都持有写入句柄，能独占写入的空锁可直接接管。
                if (recoverEmpty && candidate.Length == 0) return candidate;
                if (candidate.Length is < 1 or > 4096) throw new IOException("无法确认锁文件的所有者。");
                using var reader = new StreamReader(candidate, Encoding.UTF8, true, 1024, leaveOpen: true);
                string? pid = reader.ReadLine(), processName = reader.ReadLine(), machine = reader.ReadLine();
                if (!int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out int owner) || owner <= 0 || string.IsNullOrWhiteSpace(processName) ||
                    !string.Equals(machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) throw new IOException("无法确认锁是否属于已退出的本机进程。");
                Process? process = null;
                try { process = Process.GetProcessById(owner); }
                catch (ArgumentException) { /* 指定进程已不存在，允许回收其遗留锁。 */ }
                using (process)
                {
                    if (process != null && !process.HasExited && IsSameOwner(process, processName, candidate))
                        throw new IOException($"锁对应的进程 {owner}（{processName}）仍在运行。");
                }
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

    /// <summary>核对进程身份及时间，识别其他程序或重启后的同名程序复用了旧进程编号。</summary>
    private static bool IsSameOwner(Process process, string recordedName, FileStream candidate)
    {
        if (!string.Equals(NormalizeProcessName(recordedName), NormalizeProcessName(process.ProcessName), StringComparison.OrdinalIgnoreCase))
            return false;
        // 旧锁没有进程启动时间，使用受保护文件句柄读取写入时间，无需改变 Qt 兼容格式。
        // 为低精度文件系统保留两秒余量；身份或时间无法确认时继续保守拒绝打开。
        DateTime writtenUtc = File.GetLastWriteTimeUtc(candidate.SafeFileHandle);
        if (writtenUtc <= DateTime.UnixEpoch) throw new IOException("无法确认锁文件的写入时间。");
        return process.StartTime.ToUniversalTime() <= writtenUtc.AddSeconds(2.00);
    }

    /// <summary>统一 Windows 可执行文件名与进程名称，仅移除可执行扩展名以保留名称中的版本号。</summary>
    private static string NormalizeProcessName(string name)
    {
        string fileName = Path.GetFileName(name);
        return fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;
    }
}
