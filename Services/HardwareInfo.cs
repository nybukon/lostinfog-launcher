using System.Management;

namespace ProjectLauncher.Services;

/// <summary>
/// Сведения о железе ПК, нужные для автоподбора объёма ОЗУ под игру и диагностики.
/// Запросы к WMI дорогие, поэтому общий объём памяти кэшируется на процесс.
/// </summary>
internal static class HardwareInfo
{
    private static long _totalRamMb = -1;
    private static readonly object Gate = new();

    /// <summary>Всего физической оперативной памяти, МБ (0 — если определить не удалось).</summary>
    public static long TotalRamMb
    {
        get
        {
            lock (Gate)
            {
                if (_totalRamMb < 0)
                    _totalRamMb = QueryTotalRam();
                return _totalRamMb;
            }
        }
    }

    /// <summary>Доступная оперативной памяти, МБ (оценка CLR).</summary>
    public static long AvailableRamMb =>
        Math.Max(0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024));

    /// <summary>
    /// Безопасный объём ОЗУ под игру: 50% доступной памяти, но не меньше 2 ГБ и не больше 8 ГБ,
    /// чтобы слабый ПК не завис, а мощный не простаивал.
    /// </summary>
    public static int AutoRamMb() => (int)Math.Clamp(AvailableRamMb / 2, 2048, 8192);

    private static string? _cpuName;
    private static string? _gpuName;

    /// <summary>Имя процессора (WMI), кэшируется; "Unknown" — если определить не удалось.</summary>
    public static string CpuName
    {
        get
        {
            lock (Gate)
            {
                _cpuName ??= QuerySingle("SELECT Name FROM Win32_Processor") ?? "Unknown";
                return _cpuName;
            }
        }
    }

    /// <summary>Имя видеокарты (WMI), кэшируется; "Unknown" — если определить не удалось.</summary>
    public static string GpuName
    {
        get
        {
            lock (Gate)
            {
                _gpuName ??= QuerySingle("SELECT Name FROM Win32_VideoController") ?? "Unknown";
                return _gpuName;
            }
        }
    }

    private static string? QuerySingle(string query)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    var value = item.Properties["Name"]?.Value?.ToString();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value.Trim();
                }
            }
        }
        catch
        {
            // WMI недоступен — вернём null, вызывающий подставит "Unknown".
        }
        return null;
    }

    private static long QueryTotalRam()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    var value = item["TotalPhysicalMemory"];
                    if (value is not null)
                        return Convert.ToInt64(value) / (1024 * 1024);
                }
            }
        }
        catch
        {
            // WMI недоступен — вернём 0; тогда предупреждение считается по доступной памяти.
        }
        return 0;
    }
}
