using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace ProjectLauncher.Services;

/// <summary>
/// Оптимизации перед запуском игры: игровой буст (приоритет + очистка standby-памяти),
/// отключение телеметрии Mojang, проверка свободной ОЗУ.
/// Все методы, использующие P/Invoke, обёрнуты в try/catch и НИКОГДА не выбрасывают
/// исключения наружу — при любой ошибке возвращается нейтральное значение.
/// </summary>
internal static class OptimizationService
{
    // ===== п.32: «Игровой буст» =====

    /// <summary>
    /// п.32: поднять приоритет игрового процесса (обычно javaw) до AboveNormal.
    /// Возвращает true при успехе, false при любой ошибке (процесс не найден, нет прав и т.п.).
    /// </summary>
    public static bool ApplyGameBoost(int processId)
    {
        try
        {
            using var proc = Process.GetProcessById(processId);
            proc.PriorityClass = ProcessPriorityClass.AboveNormal;
            return true;
        }
        catch
        {
            // Нет доступа / процесс завершился / неверный id — тихо сообщаем о неудаче.
            return false;
        }
    }

    /// <summary>
    /// п.32: best-effort очистка standby-кэша памяти через
    /// NtSetSystemInformation(SystemMemoryListInformation=80, purge standby).
    /// Включает привилегию SeProfileSingleProcessPrivilege. При любой ошибке — no-op.
    /// </summary>
    public static void ClearStandbyRam()
    {
        try
        {
            // Без привилегии операцию выполнить нельзя — тихо выходим.
            if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
            {
                return;
            }

            var command = new MemoryListCommand { Command = MemoryPurgeStandbyList };

            // best-effort: код возврата игнорируем, падать не должны.
            _ = NtSetSystemInformation(
                SystemMemoryListInformation,
                ref command,
                Marshal.SizeOf<MemoryListCommand>());
        }
        catch
        {
            // no-op: очистка standby — необязательная оптимизация.
        }
    }

    // ===== п.37: отключение телеметрии Mojang =====

    // Флаги носят защитный/декларативный характер: часть из них игра может игнорировать,
    // но они безопасны и сигнализируют о намерении отключить фоновую аналитику.
    private static readonly string[] _telemetryJvmFlags =
    {
        "-Dminecraft.telemetry=false",
        "-Dcom.mojang.telemetry.enabled=false",
        "-Dfml.telemetry.disabled=true",
        "-Dmojang.telemetry.block=true",
    };

    /// <summary>
    /// п.37: набор JVM-флагов, отключающих лишнюю фоновую телеметрию/аналитику игры.
    /// Реальные флаги могут различаться между версиями/лоадерами — список декларативный.
    /// </summary>
    public static IReadOnlyList<string> TelemetryJvmFlags => _telemetryJvmFlags;

    // ===== п.38: предупреждение о нехватке ОЗУ =====

    /// <summary>
    /// п.38: свободная оперативная память в МБ (берётся из HardwareInfo.AvailableRamMb).
    /// </summary>
    public static long FreeRamMb
    {
        get
        {
            try
            {
                return HardwareInfo.AvailableRamMb;
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>
    /// п.38: true, если свободной ОЗУ перед запуском меньше, чем выделено под игру.
    /// </summary>
    public static bool IsLowRamBeforeLaunch(int allocatedRamMb)
    {
        try
        {
            return FreeRamMb < allocatedRamMb;
        }
        catch
        {
            return false;
        }
    }

    // ===== P/Invoke для п.32 (очистка standby-памяти) =====

    private const int SystemMemoryListInformation = 80; // SystemMemoryListInformation
    private const int MemoryPurgeStandbyList = 4;        // нужно освободить standby-список

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryListCommand
    {
        public int Command;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(
        int systemInformationClass,
        ref MemoryListCommand systemInformation,
        int systemInformationLength);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(
        IntPtr processHandle,
        uint desiredAccess,
        out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(
        string? systemName,
        string name,
        out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr tokenHandle,
        bool disableAllPrivileges,
        ref TokenPrivileges newState,
        uint bufferLength,
        IntPtr previousState,
        IntPtr returnLength);

    /// <summary>
    /// Включить привилегию текущего процесса. Возвращает false при любой ошибке.
    /// </summary>
    private static bool EnablePrivilege(string privilegeName)
    {
        const uint TokenAdjustPrivileges = 0x0020;
        const uint TokenQuery = 0x0008;
        const uint SePrivilegeEnabled = 0x0002;

        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out token))
            {
                return false;
            }

            if (!LookupPrivilegeValue(null, privilegeName, out Luid luid))
            {
                return false;
            }

            var tp = new TokenPrivileges
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled,
            };

            if (!AdjustTokenPrivileges(
                    token,
                    false,
                    ref tp,
                    (uint)Marshal.SizeOf<TokenPrivileges>(),
                    IntPtr.Zero,
                    IntPtr.Zero))
            {
                return false;
            }

            // AdjustTokenPrivileges может вернуть true, но привилегию не применить.
            return Marshal.GetLastWin32Error() == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero)
            {
                _ = CloseHandle(token);
            }
        }
    }
}

/// <summary>
/// п.35: параллельное хеширование файлов (SHA-256) с кэшем в памяти.
/// Ключ кэша: полный путь | размер | LastWriteTimeUtc.Ticks — инвалидация автоматическая
/// при изменении размера или даты изменения файла.
/// </summary>
internal static class FileHashCache
{
    private static readonly ConcurrentDictionary<string, string> _cache = new();

    /// <summary>
    /// п.35: SHA-256 файла в hex (lowercase). Результат кэшируется.
    /// "missing" — файл не найден, "unreadable" — ошибка чтения/доступа.
    /// </summary>
    public static string Sha256(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return "missing";
            }

            string key = BuildKey(info);
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            string hash = ComputeSha256(path);
            _cache[key] = hash;
            return hash;
        }
        catch
        {
            return "unreadable";
        }
    }

    /// <summary>
    /// п.35: параллельно посчитать SHA-256 для набора файлов.
    /// Возвращает словарь путь → hex. Ошибка отдельного файла → "missing"/"unreadable".
    /// Степень параллелизма ограничена значением maxParallel (не более 4).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Sha256Many(
        IEnumerable<string> paths,
        int maxParallel = 4)
    {
        var result = new ConcurrentDictionary<string, string>();
        if (paths is null)
        {
            return result;
        }

        int degree = Math.Clamp(maxParallel, 1, 4);

        Parallel.ForEach(
            paths,
            new ParallelOptions { MaxDegreeOfParallelism = degree },
            path =>
            {
                if (!string.IsNullOrEmpty(path))
                {
                    result[path] = Sha256(path);
                }
            });

        return result;
    }

    private static string BuildKey(FileInfo info)
    {
        // Полный путь + размер + метка времени изменения (UTC, в тиках).
        return info.FullName + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
    }

    private static string ComputeSha256(string path)
    {
        // FileShare.ReadWrite — не мешаем игре/другим процессам держать файл открытым.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
