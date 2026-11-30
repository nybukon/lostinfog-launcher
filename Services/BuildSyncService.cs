using System.IO.Compression;
using System.Diagnostics;
using System.Net.Http;

namespace ProjectLauncher.Services;

/// <summary>Результат автосинхронизации модов (п.41): что ушло в карантин и что восстановлено.</summary>
public sealed record ModSyncResult(IReadOnlyList<string> Quarantined, IReadOnlyList<string> Restored);

/// <summary>Результат импорта по прямой ссылке (п.47): тип ("resourcepack"/"map"/"unknown") и путь назначения.</summary>
public sealed record UrlImportResult(string Kind, string Destination);

/// <summary>
/// Работа со сборкой клиента: автосинхронизация модов (п.41), экспорт/импорт конфигурации (п.42)
/// и импорт ресурспаков/карт по прямой ссылке (п.47). Только BCL, без внешних зависимостей.
/// </summary>
internal static class BuildSyncService
{
    private const string QuarantineFolderName = "quarantine_mods";
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly object DownloadLogLock = new();

    /// <summary>
    /// п.41 — Автосинхронизация модов. Лишние *.jar перемещаются в карантин (не удаляются),
    /// отсутствующие разрешённые моды копируются из sourceDirectory, если они там есть.
    /// </summary>
    public static ModSyncResult SyncMods(
        string modsDirectory, IReadOnlyCollection<string> allowedMods, string? sourceDirectory)
    {
        var quarantined = new List<string>();
        var restored = new List<string>();

        try
        {
            Directory.CreateDirectory(modsDirectory);
            var allowed = new HashSet<string>(
                allowedMods ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            // Карантин лежит рядом с папкой модов (сиблинг), с подпапкой по дате-времени.
            var parent = Path.GetDirectoryName(Path.GetFullPath(modsDirectory));
            var quarantineRoot = parent is null ? null : Path.Combine(parent, QuarantineFolderName);
            string? quarantineTarget = null;

            foreach (var jar in Directory.EnumerateFiles(modsDirectory, "*.jar", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(jar);
                if (allowed.Contains(name))
                    continue;

                if (quarantineTarget is null && quarantineRoot is not null)
                    quarantineTarget = Path.Combine(quarantineRoot, DateTime.Now.ToString("yyyyMMdd_HHmmss"));

                if (quarantineTarget is null)
                    continue;

                Directory.CreateDirectory(quarantineTarget);
                // Не перезатираем: при совпадении имён добавляем числовой суффикс.
                var destination = UniquePath(Path.Combine(quarantineTarget, name));
                File.Move(jar, destination);
                quarantined.Add(name);
            }

            // Восстанавливаем отсутствующие разрешённые моды из sourceDirectory.
            if (!string.IsNullOrWhiteSpace(sourceDirectory) && Directory.Exists(sourceDirectory))
            {
                foreach (var entry in allowed)
                {
                    var fileName = Path.GetFileName(entry);
                    if (string.IsNullOrWhiteSpace(fileName))
                        continue;

                    var target = Path.Combine(modsDirectory, fileName);
                    if (File.Exists(target))
                        continue;

                    var source = Path.Combine(sourceDirectory, fileName);
                    if (!File.Exists(source))
                        continue;

                    File.Copy(source, target, overwrite: true);
                    restored.Add(fileName);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or ArgumentException or NotSupportedException)
        {
            // Синхронизация не критична — возвращаем то, что успели обработать.
        }

        return new ModSyncResult(quarantined, restored);
    }

    /// <summary>
    /// п.42 — Экспорт конфигурации сборки в .zip: options.txt, config/, resourcepacks/, shaderpacks/.
    /// Сохраняются относительные пути; saves/ не включается; существующий архив перезаписывается.
    /// </summary>
    public static async Task ExportBuildAsync(string gameDirectory, string zipPath, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            var parent = Path.GetDirectoryName(Path.GetFullPath(zipPath));
            if (parent is not null)
                Directory.CreateDirectory(parent);
            if (File.Exists(zipPath))
                File.Delete(zipPath);

            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

            var options = Path.Combine(gameDirectory, "options.txt");
            if (File.Exists(options))
                zip.CreateEntryFromFile(options, "options.txt", CompressionLevel.Optimal);

            AddFolderToZip(zip, gameDirectory, "config");
            AddFolderToZip(zip, gameDirectory, "resourcepacks");
            AddFolderToZip(zip, gameDirectory, "shaderpacks");
        }, ct);
    }

    /// <summary>
    /// п.42 — Импорт конфигурации сборки из .zip в gameDirectory.
    /// Безопасная распаковка: каждая запись проверяется на выход за пределы папки (Zip Slip).
    /// </summary>
    public static async Task ImportBuildAsync(string zipPath, string gameDirectory, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            var targetRoot = Path.GetFullPath(gameDirectory);
            Directory.CreateDirectory(targetRoot);
            using var zip = ZipFile.OpenRead(zipPath);
            ExtractZipSafe(zip, targetRoot, stripPrefix: null, ct);
        }, ct);
    }

    /// <summary>
    /// п.47 — Импорт ресурспака или карты по прямой https-ссылке.
    /// Архивы: pack.mcmeta → ресурспак, level.dat → карта, иначе unknown. .jar — всегда ресурспак.
    /// </summary>
    public static async Task<UrlImportResult> ImportByUrlAsync(
        string url, string gameDirectory, CancellationToken ct)
    {
        var uri = new Uri(url, UriKind.Absolute);
        if (uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Only HTTPS download links are supported.", nameof(url));
        var extension = Path.GetExtension(uri.AbsolutePath);
        var baseName = Path.GetFileNameWithoutExtension(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(baseName) || baseName is "." or ".." ||
            baseName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            baseName = "import_" + Guid.NewGuid().ToString("N");

        var temp = Path.Combine(
            Path.GetTempPath(), "lostinfog_import_" + Guid.NewGuid().ToString("N") + extension);

        try
        {
            WriteDownloadLog($"Download started: host={uri.Host} file={Path.GetFileName(uri.AbsolutePath)}");
            using (var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                var fileName = Path.GetFileName(response.RequestMessage?.RequestUri?.AbsolutePath)
                    ?? Path.GetFileName(uri.AbsolutePath);
                WriteDownloadLog($"HTTP {(int)response.StatusCode}; expected-bytes={total}");
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(temp);
                await CopyDownloadWithProgressAsync(source, target, fileName, total, ct);
            }
            ct.ThrowIfCancellationRequested();

            var resourcepacksDir = Path.Combine(gameDirectory, "resourcepacks");

            // .jar — считаем ресурспаком и кладём как есть.
            if (string.Equals(extension, ".jar", StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(resourcepacksDir);
                var jarDest = Path.Combine(resourcepacksDir, baseName + extension);
                File.Copy(temp, jarDest, overwrite: true);
                WriteDownloadLog($"Import completed: kind=resourcepack destination={jarDest}");
                return new UrlImportResult("resourcepack", jarDest);
            }

            try
            {
                using var zip = ZipFile.OpenRead(temp);

                var nestedPack = SingleNestedFolder(zip, "pack.mcmeta");
                if (RootHas(zip, "pack.mcmeta") || nestedPack is not null)
                {
                    var destination = Path.Combine(resourcepacksDir, baseName);
                    ExtractResourceZip(zip, destination, nestedPack, ct);
                    WriteDownloadLog($"Import completed: kind=resourcepack destination={destination}");
                    return new UrlImportResult("resourcepack", destination);
                }

                var nestedLevel = SingleNestedFolder(zip, "level.dat");
                if (RootHas(zip, "level.dat") || nestedLevel is not null)
                {
                    var destination = Path.Combine(gameDirectory, "saves", baseName);
                    ExtractResourceZip(zip, destination, nestedLevel, ct);
                    WriteDownloadLog($"Import completed: kind=map destination={destination}");
                    return new UrlImportResult("map", destination);
                }

                // Не опознали — распаковываем в ресурспаки как обычно.
                var unknownDest = Path.Combine(resourcepacksDir, baseName);
                ExtractResourceZip(zip, unknownDest, null, ct);
                WriteDownloadLog($"Import completed: kind=unknown destination={unknownDest}");
                return new UrlImportResult("unknown", unknownDest);
            }
            catch (InvalidDataException)
            {
                // Не zip — на всякий случай кладём как есть в ресурспаки.
                Directory.CreateDirectory(resourcepacksDir);
                var fallback = Path.Combine(resourcepacksDir, baseName + extension);
                File.Copy(temp, fallback, overwrite: true);
                WriteDownloadLog($"Import completed: kind=unknown destination={fallback}");
                return new UrlImportResult("unknown", fallback);
            }
        }
        catch (Exception ex)
        {
            WriteDownloadLog($"Import failed: {ex.GetType().Name}");
            throw;
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Временный файл не критичен — оставляем системе.
            }
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LostinfogLauncher/1.0");
        return client;
    }

    private static async Task CopyDownloadWithProgressAsync(
        Stream source, Stream target, string fileName, long total, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long received = 0;
        var clock = Stopwatch.StartNew();
        var lastReportedBytes = 0L;
        var lastReportMs = 0L;
        var lastLoggedMs = 0L;

        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;

            var elapsedMs = clock.ElapsedMilliseconds;
            if (elapsedMs - lastReportMs >= 150)
            {
                var intervalSeconds = (elapsedMs - lastReportMs) / 1000.0;
                var speed = intervalSeconds > 0
                    ? (received - lastReportedBytes) / intervalSeconds
                    : 0;
                var eta = speed > 0 && total > 0
                    ? TimeSpan.FromSeconds(Math.Max(0, total - received) / speed)
                    : TimeSpan.Zero;
                GameInstaller.ReportDownload(fileName, received, total, speed, eta);
                lastReportedBytes = received;
                lastReportMs = elapsedMs;
            }

            if (elapsedMs - lastLoggedMs >= 2000)
            {
                WriteDownloadLog($"Download progress: {received}/{total} bytes");
                lastLoggedMs = elapsedMs;
            }
        }

        var averageSpeed = clock.Elapsed.TotalSeconds > 0
            ? received / clock.Elapsed.TotalSeconds
            : 0;
        GameInstaller.ReportDownload(fileName, received, total > 0 ? total : received,
            averageSpeed, TimeSpan.Zero);
        WriteDownloadLog($"Download finished: {received} bytes");
    }

    private static void WriteDownloadLog(string message)
    {
        try
        {
            lock (DownloadLogLock)
            {
                Directory.CreateDirectory(AppPaths.LogsDirectory);
                File.AppendAllText(AppPaths.LauncherLogFile,
                    $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] [DOWNLOAD] {message}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not write launcher download log: {ex.Message}");
        }
    }

    private static void AddFolderToZip(ZipArchive zip, string gameDirectory, string relativeFolder)
    {
        var full = Path.Combine(gameDirectory, relativeFolder);
        if (!Directory.Exists(full))
            return;

        foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(gameDirectory, file).Replace('\\', '/');
            zip.CreateEntryFromFile(file, relative, CompressionLevel.Optimal);
        }
    }

    private static void ExtractResourceZip(
        ZipArchive zip, string targetRoot, string? stripFolder, CancellationToken ct)
    {
        Directory.CreateDirectory(targetRoot);
        var prefix = stripFolder is null ? null : stripFolder.TrimEnd('/') + "/";
        ExtractZipSafe(zip, Path.GetFullPath(targetRoot), prefix, ct);
    }

    /// <summary>Безопасная распаковка: защита от Zip Slip (записи строго внутри targetRoot).</summary>
    private static void ExtractZipSafe(
        ZipArchive zip, string targetRoot, string? stripPrefix, CancellationToken ct)
    {
        var root = Path.GetFullPath(targetRoot);
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();

            var name = entry.FullName.Replace('\\', '/');
            if (stripPrefix is not null)
            {
                if (!name.StartsWith(stripPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                name = name[stripPrefix.Length..].TrimStart('/');
                if (name.Length == 0)
                    continue;
            }

            var destination = Path.GetFullPath(
                Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar)));

            // Zip Slip: итоговый путь обязан лежать внутри целевой папки.
            if (!destination.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            var parent = Path.GetDirectoryName(destination);
            if (parent is not null)
                Directory.CreateDirectory(parent);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    /// <summary>Ищет имя единственной вложенной папки, содержащей указанный файл, иначе null.</summary>
    private static string? SingleNestedFolder(ZipArchive zip, string fileName)
    {
        string? folder = null;
        foreach (var entry in zip.Entries)
        {
            var parts = entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !string.Equals(parts[1], fileName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (folder is null)
                folder = parts[0];
            else if (!string.Equals(folder, parts[0], StringComparison.OrdinalIgnoreCase))
                return null;
        }
        return folder;
    }

    /// <summary>Проверяет наличие записи с указанным именем в корне архива.</summary>
    private static bool RootHas(ZipArchive zip, string fileName) =>
        zip.Entries.Any(entry =>
            string.Equals(entry.FullName.Replace('\\', '/'), fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Подбирает свободный путь, добавляя числовой суффикс при совпадении имён.</summary>
    private static string UniquePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return path;

        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var index = 1; ; index++)
        {
            var candidate = Path.Combine(directory, $"{name}_{index}{extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }
    }
}
