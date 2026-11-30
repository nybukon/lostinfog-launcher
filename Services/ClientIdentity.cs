using System.Management;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace ProjectLauncher.Services;

/// <summary>
/// Отпечаток клиента: защищённый хэш железа (HWID) и публичный IP.
/// Сырые системные идентификаторы никогда не покидают этот класс и не попадают в UI/логи.
/// </summary>
internal static class ClientIdentity
{
    // Соль разбавляет исходные значения: даже при утечке БД сырьё по хэшу не восстановить.
    private const string HardwareSalt = "LostinfogHardwareSalt2026";

    // Расчёт HWID идёт через WMI (несколько запросов, самый дорогой — процессор).
    // Lazy с потокобезопасным режимом гарантирует один расчёт даже при обращении из
    // фонового потока и не даёт посчитать отпечаток дважды параллельно.
    private static readonly Lazy<string> HwidValue =
        new(ComputeHwid, LazyThreadSafetyMode.ExecutionAndPublication);
    private static string? _publicIp;
    private static readonly SemaphoreSlim IpGate = new(1, 1);

    /// <summary>Стабильный SHA-256 отпечаток (64 hex-символа) из железа и системы.</summary>
    public static string Hwid => HwidValue.Value;

    /// <summary>Разогревает расчёт HWID в фоне, чтобы первый вход/запуск не ждал WMI.</summary>
    public static void WarmUp() => _ = Task.Run(() => HwidValue.Value);

    /// <summary>Публичный IP, если удалось определить; иначе пустая строка.</summary>
    public static string PublicIp => _publicIp ?? "";

    /// <summary>Определяет публичный IP один раз за запуск. Ошибки сети не критичны.</summary>
    public static async Task<string> ResolveIpAsync()
    {
        if (_publicIp is not null)
            return _publicIp;

        await IpGate.WaitAsync();
        try
        {
            if (_publicIp is not null)
                return _publicIp;

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var ip = (await client.GetStringAsync("https://api.ipify.org")).Trim();
            _publicIp = IsValidIp(ip) ? ip : "";
        }
        catch
        {
            _publicIp = "";
        }
        finally
        {
            IpGate.Release();
        }
        return _publicIp;
    }

    private static bool IsValidIp(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 45 &&
        System.Net.IPAddress.TryParse(value, out _);

    private static string ComputeHwid()
    {
        var parts = new List<string>();
        AddWmiValue(parts, "SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber");
        AddWmiValue(parts, "SELECT SerialNumber FROM Win32_BIOS", "SerialNumber");
        AddWmiValue(parts, "SELECT ProcessorId FROM Win32_Processor", "ProcessorId");
        AddWmiValue(parts, "SELECT SerialNumber FROM Win32_DiskDrive", "SerialNumber");
        AddMachineGuid(parts);

        if (parts.Count == 0)
            parts.Add(Environment.MachineName);

        var raw = string.Join("|", parts) + "|" + HardwareSalt;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    /// <summary>Безопасно читает одно поле WMI; при недоступности WMI просто пропускает шаг.</summary>
    private static void AddWmiValue(List<string> parts, string query, string column)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (var item in searcher.Get())
            {
                var value = item[column]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(value))
                    parts.Add(value!);
            }
        }
        catch
        {
            // WMI может быть отключён/недоступен — используем оставшиеся источники.
        }
    }

    private static void AddMachineGuid(List<string> parts)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var guid = key?.GetValue("MachineGuid")?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(guid))
                parts.Add(guid!);
        }
        catch
        {
            // Нет доступа к реестру — пропускаем.
        }
    }
}
