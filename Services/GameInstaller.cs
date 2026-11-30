using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Разворачивает изолированный клиент Minecraft (ваниль + Forge + ресурсы) в папке проекта.
/// Позволяет не таскать отдельные программы руками: один EXE сам докачивает нужные файлы.
/// </summary>
internal sealed class GameInstaller
{
    private const string ManifestUrl =
        "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    private const string ResourcesBase = "https://resources.download.minecraft.net";
    private const string ForgeMavenBase = "https://maven.minecraftforge.net/net/minecraftforge/forge";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>
    /// Тонкий канал прогресса загрузки для UI: имя файла, байты, скорость и ETA (п.4).
    /// Статическое событие, т.к. загрузка всегда одна за раз.
    /// </summary>
    public static event Action<DownloadProgress>? DownloadProgressChanged;

    internal static void ReportDownload(string fileName, long received, long total,
        double bytesPerSecond, TimeSpan eta) =>
        DownloadProgressChanged?.Invoke(new DownloadProgress(fileName, received, total, bytesPerSecond, eta));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LostinfogLauncher/1.0");
        return client;
    }

    /// <summary>Проверяет и при необходимости докачивает ваниль и Forge.</summary>
    public async Task EnsureInstalledAsync(
        LauncherConfig config,
        IProgress<string> progress,
        CancellationToken cancellationToken = default,
        bool force = false)
    {
        var gameDirectory = config.ResolvedGameDirectory();
        Directory.CreateDirectory(gameDirectory);

        // п.35 — мгновенный старт: при обычном запуске состав уже проверен, поэтому без
        // сетевых запросов и хеширования. Полная перепроверка файлов — только по кнопке
        // «Проверить и восстановить» (force = true).
        if (!force && IsReady(config))
            return;

        try
        {
            await EnsureVanillaAsync(gameDirectory, config.MinecraftVersion, progress, cancellationToken, force);
            await EnsureForgeAsync(gameDirectory, config, progress, cancellationToken, force);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException)
        {
            // Уже понятная причина (например, версия не найдена) — показываем как есть.
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                Localization.T("installer.clientFailed", ex.Message),
                ex);
        }
    }

    /// <summary>Есть ли уже установленный Forge-профиль и ванильный клиент.</summary>
    public static bool IsReady(LauncherConfig config)
    {
        var gameDirectory = config.ResolvedGameDirectory();
        var vanilla = Path.Combine(gameDirectory, "versions",
            config.MinecraftVersion, config.MinecraftVersion + ".jar");
        var version = Path.Combine(gameDirectory, "versions",
            config.MinecraftVersion, config.MinecraftVersion + ".json");
        return File.Exists(vanilla) && File.Exists(version) &&
               MinecraftService.FindForgeProfile(gameDirectory, config.MinecraftVersion) is not null;
    }

    /// <summary>Удаляет временные файлы загрузок и распакованные natives (на случай сбоев запуска).</summary>
    public static void ClearCache()
    {
        TryDelete(AppPaths.CacheDirectory);
        TryDelete(AppPaths.NativesDirectory);
        DeletePartialDownloadFiles();
    }

    private static void DeletePartialDownloadFiles()
    {
        if (!Directory.Exists(AppPaths.GameDirectory))
            return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(
                         AppPaths.GameDirectory, "*.part", SearchOption.AllDirectories))
            {
                try { File.Delete(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Каталог занят — пропускаем.
        }
    }

    // ───────────────────────── Ванильный клиент ─────────────────────────

    private async Task EnsureVanillaAsync(
        string gameDirectory,
        string version,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        bool force)
    {
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        var versionDirectory = Path.Combine(versionsDirectory, version);
        var versionJsonPath = Path.Combine(versionDirectory, version + ".json");
        var clientJarPath = Path.Combine(versionDirectory, version + ".jar");
        var librariesRoot = Path.Combine(gameDirectory, "libraries");
        var assetsRoot = Path.Combine(gameDirectory, "assets");

        using var versionJson = await LoadOrDownloadVersionJsonAsync(
            versionJsonPath, version, progress, cancellationToken, force);
        var root = versionJson.RootElement;

        // Клиентский JAR.
        var client = TryProp(TryProp(root, "downloads"), "client");
        var clientUrl = GetString(client, "url");
        var clientSha1 = GetString(client, "sha1");
        if (clientUrl is not null)
            await DownloadAsync(clientUrl, clientJarPath, clientSha1, progress, cancellationToken, verifyExisting: force);

        // Библиотеки.
        if (root.TryGetProperty("libraries", out var libraries) &&
            libraries.ValueKind == JsonValueKind.Array)
        {
            foreach (var library in libraries.EnumerateArray())
            {
                if (!AllowedByRules(library))
                    continue;
                var artifact = TryProp(TryProp(library, "downloads"), "artifact");
                var path = GetString(artifact, "path");
                var url = GetString(artifact, "url");
                if (path is null || url is null)
                    continue;
                var destination = SafePathUnder(librariesRoot, path);
                await DownloadAsync(url, destination, GetString(artifact, "sha1"), progress, cancellationToken, verifyExisting: force);
            }
        }

        // Индекс ресурсов и сами объекты.
        var assetIndex = TryProp(root, "assetIndex");
        var assetIndexId = GetString(assetIndex, "id");
        var assetIndexUrl = GetString(assetIndex, "url");
        if (assetIndexId is not null && assetIndexUrl is not null)
        {
            if (assetIndexId.Length > 64 ||
                assetIndexId.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_'))
                throw new InvalidDataException(Localization.T("installer.badAssetName"));
            var assetIndexFile = SafePathUnder(assetsRoot, Path.Combine("indexes", assetIndexId + ".json"));
            await DownloadAsync(assetIndexUrl, assetIndexFile, GetString(assetIndex, "sha1"),
                progress, cancellationToken, verifyExisting: force);
            await DownloadAssetsAsync(assetsRoot, assetIndexFile, progress, cancellationToken, force);
        }

        progress.Report(Localization.T("installer.clientReady"));
    }

    private static async Task<JsonDocument> LoadOrDownloadVersionJsonAsync(
        string versionJsonPath,
        string version,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        bool force)
    {
        // п.35 — уже установленный манифест версии читаем локально, без сетевого запроса.
        if (!force && File.Exists(versionJsonPath))
            return JsonDocument.Parse(await File.ReadAllTextAsync(versionJsonPath, cancellationToken));

        progress.Report(Localization.T("installer.fetchVersions"));
        var manifestText = await Http.GetStringAsync(ManifestUrl, cancellationToken);
        using var manifest = JsonDocument.Parse(manifestText);
        var versionEntry = manifest.RootElement.GetProperty("versions").EnumerateArray()
            .Where(item => GetString(item, "id") == version)
            .FirstOrDefault();
        if (versionEntry.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(Localization.T("installer.versionMissing", version));

        var url = GetString(versionEntry, "url");
        var sha1 = GetString(versionEntry, "sha1");
        if (url is null)
            throw new InvalidDataException(Localization.T("installer.noManifestUrl"));

        if (!File.Exists(versionJsonPath) || !Matches(versionJsonPath, sha1))
            await DownloadAsync(url, versionJsonPath, sha1, progress, cancellationToken);
        return JsonDocument.Parse(await File.ReadAllTextAsync(versionJsonPath, cancellationToken));
    }

    private static async Task DownloadAssetsAsync(
        string assetsRoot,
        string assetIndexFile,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        bool force)
    {
        using var index = JsonDocument.Parse(await File.ReadAllTextAsync(assetIndexFile, cancellationToken));
        if (!index.RootElement.TryGetProperty("objects", out var objects) ||
            objects.ValueKind != JsonValueKind.Object)
            return;

        // Один и тот же объект может встречаться в индексе несколько раз (одинаковый hash у разных
        // записей). Без дедупликации две параллельные задачи писали бы в один и тот же ".part"
        // и падали с ошибкой «файл занят другим процессом».
        var candidates = new List<(string Url, string Destination, string Hash)>();
        var seenDestinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in objects.EnumerateObject())
        {
            var hash = GetString(item.Value, "hash");
            if (hash is null || hash.Length != 40 ||
                hash.Any(character => !Uri.IsHexDigit(character)))
                continue;
            var prefix = hash[..2];
            var destination = SafePathUnder(assetsRoot, Path.Combine("objects", prefix, hash));
            if (!seenDestinations.Add(destination))
                continue;
            candidates.Add(($"{ResourcesBase}/{prefix}/{hash}", destination, hash));
        }

        List<(string Url, string Destination, string Hash)> pending;
        if (force)
        {
            // п.35 — полная перепроверка ресурсов в многопотоке (не более 4 потоков, чтобы
            // не грузить слабые диски) выполняется только при починке.
            var missing = new System.Collections.Concurrent.ConcurrentBag<(string Url, string Destination, string Hash)>();
            Parallel.ForEach(candidates, new ParallelOptions
            {
                MaxDegreeOfParallelism = 4,
                CancellationToken = cancellationToken
            }, candidate =>
            {
                if (!Matches(candidate.Destination, candidate.Hash))
                    missing.Add(candidate);
            });
            pending = missing.ToList();
        }
        else
        {
            // п.35 — на обычном запуске достаточно наличия файла: мгновенная проверка.
            pending = candidates.Where(candidate => !File.Exists(candidate.Destination)).ToList();
        }

        if (pending.Count == 0)
            return;

        var done = 0;
        progress.Report(Localization.T("installer.downloadAssets", 0, pending.Count));
        using var gate = new SemaphoreSlim(16);
        var tasks = pending.Select(async item =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                await DownloadAsync(item.Url, item.Destination, item.Hash, null, cancellationToken, verifyExisting: false);
                var current = Interlocked.Increment(ref done);
                if (current % 32 == 0 || current == pending.Count)
                    progress.Report(Localization.T("installer.downloadAssets", current, pending.Count));
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
    }

    // ───────────────────────── Forge ─────────────────────────

    private async Task EnsureForgeAsync(
        string gameDirectory,
        LauncherConfig config,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        bool force)
    {
        var forgeId = $"{config.MinecraftVersion}-forge-{config.ForgeVersion}";
        var forgeJson = Path.Combine(gameDirectory, "versions", forgeId, forgeId + ".json");
        if (!force && File.Exists(forgeJson))
            return;

        if (!force && MinecraftService.FindForgeProfile(gameDirectory, config.MinecraftVersion) is not null)
            return;

        progress.Report(Localization.T("installer.forgeInstall", config.ForgeVersion));
        var coordinate = $"{config.MinecraftVersion}-{config.ForgeVersion}";
        var installerUrl = $"{ForgeMavenBase}/{coordinate}/forge-{coordinate}-installer.jar";
        var installerPath = Path.Combine(AppPaths.CacheDirectory, $"forge-{coordinate}-installer.jar");
        await DownloadAsync(installerUrl, installerPath, null, progress, cancellationToken);

        // Официальный установщик Forge отказывается работать без файла профилей лаунчера
        // («you need to run the launcher first»), поэтому создаём минимальный корректный файл.
        EnsureLauncherProfile(gameDirectory);

        var java = JavaLocator.Resolve(config);
        var info = new ProcessStartInfo
        {
            FileName = java,
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add("-jar");
        info.ArgumentList.Add(installerPath);
        info.ArgumentList.Add("--installClient");
        info.ArgumentList.Add(gameDirectory);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException(Localization.T("installer.forgeStartFailed"));
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            var logPath = Path.Combine(AppPaths.LogsDirectory, "forge-installer.log");
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            await File.WriteAllTextAsync(logPath, output + "\n" + error, Encoding.UTF8, cancellationToken);
            throw new InvalidOperationException(
                Localization.T("installer.forgeFailed", process.ExitCode, logPath));
        }
        progress.Report(Localization.T("installer.forgeInstalled", config.ForgeVersion));
    }

    // ───────────────────────── Общие помощники ─────────────────────────

    /// <summary>Создаёт минимальный launcher_profiles.json, который требует установщик Forge.</summary>
    private static void EnsureLauncherProfile(string gameDirectory)
    {
        var file = Path.Combine(gameDirectory, "launcher_profiles.json");
        if (File.Exists(file))
            return;
        const string content = """
            {
              "profiles": {},
              "selectedProfile": "",
              "clientToken": "",
              "authenticationDatabase": {},
              "launcherVersion": { "name": "Lostinfog", "format": 21 },
              "settings": {},
              "version": 3
            }
            """;
        File.WriteAllText(file, content, Encoding.UTF8);
    }

    /// <summary>Скачивает файл, если он отсутствует (при известном SHA-1 — сверяет хэш).</summary>
    private static async Task DownloadAsync(
        string url,
        string destination,
        string? expectedSha1,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        bool verifyExisting = true)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException(Localization.T("installer.insecure"));
        if (expectedSha1 is not null &&
            (expectedSha1.Length != 40 || expectedSha1.Any(character => !Uri.IsHexDigit(character))))
            throw new InvalidDataException(Localization.T("installer.badChecksum"));

        // п.35 — на обычном запуске достаточно наличия файла (verifyExisting = false);
        // хеш сверяем только при починке.
        if (File.Exists(destination) && (!verifyExisting || Matches(destination, expectedSha1)))
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = destination + ".part";
        try
        {
            using (var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? -1;
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var target = File.Create(temporary);
                await CopyWithProgressAsync(source, target, Path.GetFileName(destination), total, cancellationToken);
            }

            if (!Matches(temporary, expectedSha1))
                throw new InvalidDataException(Localization.T("installer.checksumFailed"));
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (IOException)
            {
                // A later repair run will replace the temporary file.
            }
            throw;
        }
    }

    /// <summary>Копирует поток, публикуя прогресс (байты, скорость, ETA) в UI (п.4).</summary>
    private static async Task CopyWithProgressAsync(Stream source, Stream target, string fileName,
        long total, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long received = 0;
        var clock = Stopwatch.StartNew();
        var lastReportedBytes = 0L;
        var lastReportMs = 0L;

        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;

            var nowMs = clock.ElapsedMilliseconds;
            if (nowMs - lastReportMs >= 150)
            {
                var windowSeconds = (nowMs - lastReportMs) / 1000.0;
                var speed = windowSeconds > 0 ? (received - lastReportedBytes) / windowSeconds : 0;
                var eta = speed > 0 && total > 0
                    ? TimeSpan.FromSeconds((total - received) / speed)
                    : TimeSpan.Zero;
                ReportDownload(fileName, received, total, speed, eta);
                lastReportedBytes = received;
                lastReportMs = nowMs;
            }
        }

        var finalSpeed = clock.Elapsed.TotalSeconds > 0 ? received / clock.Elapsed.TotalSeconds : 0;
        ReportDownload(fileName, received, total > 0 ? total : received, finalSpeed, TimeSpan.Zero);
    }

    private static string SafePathUnder(string root, string relativePath)
    {
        if (Path.IsPathRooted(relativePath))
            throw new InvalidDataException(Localization.T("installer.absolutePath"));

        var rootPath = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
        var prefix = Path.TrimEndingDirectorySeparator(rootPath) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Localization.T("installer.outsidePath"));
        return fullPath;
    }

    private static bool Matches(string path, string? expectedSha1)
    {
        if (expectedSha1 is null)
            return new FileInfo(path).Length > 0;
        try
        {
            using var stream = File.OpenRead(path);
            var hash = Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
            return hash == expectedSha1.ToLowerInvariant();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool AllowedByRules(JsonElement library)
    {
        if (!library.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array)
            return true;
        var allowed = false;
        foreach (var rule in rules.EnumerateArray())
        {
            var os = TryProp(rule, "os");
            var name = GetString(os, "name");
            if (name is not null && name != "windows")
                continue;
            allowed = GetString(rule, "action") == "allow";
        }
        return allowed;
    }

    private static JsonElement TryProp(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : default;

    private static string? GetString(JsonElement element, string name)
    {
        var value = TryProp(element, name);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}

/// <summary>Снимок прогресса одной загрузки для прогресс-бара (п.4).</summary>
internal readonly record struct DownloadProgress(
    string FileName,
    long ReceivedBytes,
    long TotalBytes,
    double BytesPerSecond,
    TimeSpan Eta);
