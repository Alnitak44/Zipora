using System.Management;
using System.Security.Cryptography;
using System.Text;

namespace Zipora.Services;

/// <summary>
/// 设备指纹：CPU 序列号 + 主板序列号 + 系统盘卷标序列号 → SHA256（64位十六进制）。
/// 任一组件获取失败或为空时使用固定占位符 "NA"，保证任何一次启动指纹都稳定一致
/// （组件缺失会导致指纹变化 → 该设备会获得新的本地配额桶）。
/// </summary>
public static class DeviceFingerprint
{
    private const string Placeholder = "NA";

    /// <summary>
    /// 进程内缓存。三次 WMI 查询实测约 400ms，且普通版在 config.json 写入
    /// deviceFp 之前每次 AuthStore.Load() 都会重算（设置窗一次要 Load 多次），
    /// 那是肉眼可见的 UI 线程卡顿。指纹本身在一次运行中不会变化，缓存安全。
    /// </summary>
    private static string? _cached;
    private static readonly object CacheLock = new();

    public static string Compute()
    {
        lock (CacheLock)
        {
            if (_cached != null) return _cached;
            _cached = ComputeCore();
            return _cached;
        }
    }

    private static string ComputeCore()
    {
        string cpu = Collect("SELECT ProcessorId FROM Win32_Processor", "ProcessorId");
        string board = Collect("SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber");
        string disk = Collect("SELECT VolumeSerialNumber FROM Win32_LogicalDisk WHERE DeviceID='C:'", "VolumeSerialNumber");

        // 极端情况：WMI 完全不可用（如精简系统）→ 用机器名+用户名兜底，同样保证稳定
        if (cpu == Placeholder && board == Placeholder && disk == Placeholder)
        {
            cpu = Environment.MachineName;
            board = Environment.UserName;
            disk = Placeholder;
        }

        string joined = $"{cpu}|{board}|{disk}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(joined));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>查询单个 WMI 字段；失败或为空返回固定占位符（保证指纹跨启动稳定）。</summary>
    private static string Collect(string query, string field)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (var obj in searcher.Get())
            {
                using (obj)
                {
                    var v = obj[field]?.ToString();
                    if (!string.IsNullOrWhiteSpace(v))
                        return v.Trim();
                }
            }
        }
        catch
        {
            // WMI 偶发失败（系统繁忙/受限）不改变指纹组成
        }
        return Placeholder;
    }
}
