using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProjectLauncher.Services;

internal sealed class MinecraftService
{
    public static string? FindForgeProfile(string gameDirectory, string minecraftVersion)
    {
        var versions = Path.Combine(gameDirectory, "versions");
        if (!Directory.Exists(versions))
            return null;

        foreach (var directory in Directory.EnumerateDirectories(versions))
        {
            var jsonFiles = Directory.EnumerateFiles(directory, "*.json");
            foreach (var file in jsonFiles)
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(file));
                    var root = document.RootElement;
                    var id = GetString(root, "id") ?? Path.GetFileName(directory);
                    var parent = GetString(root, "inheritsFrom") ?? "";
                    if (id.Contains("forge", StringComparison.OrdinalIgnoreCase) &&
                        (id.Contains(minecraftVersion, StringComparison.OrdinalIgnoreCase) ||
                         parent.Equals(minecraftVersion, StringComparison.OrdinalIgnoreCase)))
                        return id;
                }
                catch (JsonException)
                {
                    // An unrelated or partially written profile is not usable.
                }
            }
        }
        return null;
    }

    public async Task<LaunchSession> LaunchAsync(
        string username,
        string sessionToken,
        LauncherConfig config,
        IProgress<string> progress)
    {
        // Подготовка (синхронизация модов, чтение профиля Forge, сборка команды) — тяжёлая
        // синхронная работа с файлами. Выполняем её в фоне: окно лаунчера не замирает,
        // а статус успевает обновляться по шагам. Сам процесс стартуем в UI-потоке.
        var prepared = await Task.Run(() => PrepareLaunch(username, sessionToken, config, progress));
        progress.Report(Localization.T("svc.launchingMc"));
        var process = Process.Start(prepared.Command)
            ?? throw new InvalidOperationException(Localization.T("svc.javaFailed"));
        AttachLogCapture(process, prepared.LogPath);
        return new LaunchSession(process, prepared.LogPath);
    }

    private readonly record struct PreparedLaunch(ProcessStartInfo Command, string LogPath);

    /// <summary>Готовит изолированную игру к запуску и возвращает команду старта (без процесса).</summary>
    private static PreparedLaunch PrepareLaunch(
        string username,
        string sessionToken,
        LauncherConfig config,
        IProgress<string> progress)
    {
        var gameDirectory = config.ResolvedGameDirectory();
        Directory.CreateDirectory(gameDirectory);
        Directory.CreateDirectory(AppPaths.LogsDirectory);

        // Дополнительные моды сборки (если задана внешняя папка) — в изолированную игру.
        var gameModsDirectory = Path.Combine(gameDirectory, "mods");
        if (!string.IsNullOrWhiteSpace(config.ModsSourceDirectory))
        {
            var modsSource = Path.GetFullPath(
                Environment.ExpandEnvironmentVariables(config.ModsSourceDirectory));
            if (Directory.Exists(modsSource))
                SyncMods(modsSource, gameModsDirectory);
        }
        EnsureMenuMod(gameModsDirectory);
        HideMods(gameModsDirectory);
        EnableVoiceChat(gameModsDirectory);

        // Контроль целостности сборки: отпечаток состава модов кладём в токен. Сервер сверяет
        // его и отсекает подменённые/урезанные клиенты, не мешая легитимному входу.
        var buildHash = ComputeBuildHash(gameModsDirectory);
        if (!string.IsNullOrEmpty(buildHash))
            sessionToken = SessionToken.Issue(
                username, ClientIdentity.Hwid, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), buildHash);

        ServerConfig.WriteForGame(gameDirectory, username, sessionToken);
        ApplyWindowOptions(gameDirectory, config);

        var profile = FindForgeProfile(gameDirectory, config.MinecraftVersion);
        if (profile is null)
            throw new InvalidOperationException(Localization.T("svc.notInstalled"));

        progress.Report(Localization.T("svc.preparingForge", profile));
        var logPath = CreateGameLogPath();
        var command = BuildLaunchCommand(username, gameDirectory, profile, config, logPath);
        return new PreparedLaunch(command, logPath);
    }

    /// <summary>Путь к файлу, куда пишутся весь вывод и ошибки процесса игры.</summary>
    public static string CreateGameLogPath()
    {
        var logsDirectory = Path.Combine(AppPaths.DataDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        return Path.Combine(logsDirectory, $"game-{stamp}.log");
    }

    /// <summary>
    /// Перенаправляет stdout/stderr процесса игры в лог-файл (без окна консоли).
    /// Буфер копится в памяти и сбрасывается на диск пачками — открывать файл на каждую
    /// строку слишком дорого, а логов при старте Forge очень много.
    /// </summary>
    private static void AttachLogCapture(Process process, string logPath)
    {
        const int FlushThreshold = 16 * 1024;
        var gate = new object();
        var pending = new StringBuilder();
        StreamWriter? writer = null;
        try
        {
            writer = new StreamWriter(
                new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.Read),
                Encoding.UTF8) { AutoFlush = false };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Если лог открыть не удалось — игра всё равно должна запуститься.
            return;
        }

        void Append(string text)
        {
            lock (gate)
            {
                if (writer is null)
                    return;
                pending.Append(text).Append(Environment.NewLine);
                if (pending.Length < FlushThreshold)
                    return;
                writer.Write(pending.ToString());
                writer.Flush();
                pending.Clear();
            }
        }

        void FlushAndClose()
        {
            lock (gate)
            {
                if (writer is null)
                    return;
                if (pending.Length > 0)
                {
                    writer.Write(pending.ToString());
                    pending.Clear();
                }
                try
                {
                    writer.Flush();
                    writer.Dispose();
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // Закрытие лога не критично.
                }
                writer = null;
            }
        }

        try
        {
            Append(Localization.T("svc.logHeader", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
            process.EnableRaisingEvents = true;
            process.OutputDataReceived += (_, e) => { if (e.Data is not null) Append(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Append(e.Data); };
            process.Exited += (_, _) => FlushAndClose();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch (InvalidOperationException)
        {
            // Процесс завершился раньше, чем мы успели подключиться к потокам.
            FlushAndClose();
        }
    }

    private static void SyncMods(string source, string target)
    {
        Directory.CreateDirectory(target);
        var sourceFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var targetFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        if (sourceFull.Equals(targetFull, StringComparison.OrdinalIgnoreCase))
            return;

        var jars = Directory.EnumerateFiles(source, "*.jar", SearchOption.TopDirectoryOnly).ToArray();
        foreach (var jar in jars)
        {
            var destination = Path.Combine(target, Path.GetFileName(jar));
            if (!Path.GetFullPath(jar).Equals(destination, StringComparison.OrdinalIgnoreCase))
                File.Copy(jar, destination, overwrite: true);
        }
    }

    /// <summary>
    /// Считает SHA-256 отпечаток состава сборки: имена и хэши всех JAR в папке модов.
    /// Отпечаток уходит на сервер в токене — так подмена/урезание сборки видно сразу.
    /// </summary>
    public static string ComputeBuildHash(string modsDirectory)
    {
        try
        {
            if (!Directory.Exists(modsDirectory))
                return "";

            // Учитываем и выключенные моды (voicechat*.jar.disabled, п.45), нормализуя имя:
            // отпечаток сборки не должен меняться от тумблера голосового чата.
            var jars = Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name) &&
                    (name!.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)))
                .Select(name => name!.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)
                    ? name[..^".disabled".Length]
                    : name!)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (jars.Length == 0)
                return "";

            using var aggregate = SHA256.Create();
            var builder = new StringBuilder();
            foreach (var name in jars)
            {
                var full = Path.Combine(modsDirectory, name!);
                using var stream = File.OpenRead(full);
                var fileHash = Convert.ToHexString(SHA256.HashData(stream));
                builder.Append(name).Append(':').Append(fileHash).Append('\n');
            }
            return Convert.ToHexString(aggregate.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString())));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static void EnsureMenuMod(string gameModsDirectory)
    {
        const string fileName = "projectlauncher-menu-1.0.0.jar";
        Directory.CreateDirectory(gameModsDirectory);
        var installed = Path.Combine(gameModsDirectory, fileName);

        // Удаляем устаревшие версии нашего мода, чтобы игра всегда видела актуальную проверку сессии.
        try
        {
            foreach (var stale in Directory.EnumerateFiles(gameModsDirectory, "projectlauncher-menu-*.jar"))
            {
                if (string.Equals(Path.GetFileName(stale), fileName, StringComparison.OrdinalIgnoreCase))
                    continue;
                File.SetAttributes(stale, FileAttributes.Normal);
                File.Delete(stale);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не критично: устаревший файл просто останется рядом.
        }

        // Источник истины — JAR, встроенный в EXE: он всегда совпадает с текущей сборкой
        // лаунчера. Пишем его сразу в игру, без промежуточной копии в папке данных.
        using (var embedded = typeof(MinecraftService).Assembly
                   .GetManifestResourceStream("ProjectLauncher.projectlauncher-menu.jar"))
        {
            if (embedded is not null && TryWriteStream(embedded, installed))
                return;
        }

        // Резерв для сборки из исходников без публикации: берём JAR прямо из выходной папки Forge.
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "forge-mod", "build", "libs", fileName),
            Path.Combine(Environment.CurrentDirectory, "forge-mod", "build", "libs", fileName)
        };
        var builtJar = candidates.FirstOrDefault(File.Exists);
        if (builtJar is null)
            throw new FileNotFoundException(Localization.T("svc.menuJarMissing"));

        File.Copy(builtJar, installed, overwrite: true);
    }

    /// <summary>Перезаписывает файл содержимым потока; при ошибке доступа возвращает false.</summary>
    private static bool TryWriteStream(Stream source, string path)
    {
        try
        {
            using var output = File.Create(path);
            source.CopyTo(output);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void HideMods(string modsDirectory)
    {
        try
        {
            Directory.CreateDirectory(modsDirectory);
            foreach (var file in Directory.EnumerateFiles(modsDirectory, "*", SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(file);
                File.SetAttributes(file, attributes | FileAttributes.Hidden);
            }
            File.SetAttributes(modsDirectory, File.GetAttributes(modsDirectory) | FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Скрытие не критично для запуска игры.
        }
    }

    /// <summary>
    /// п.45 — Simple Voice Chat обязателен, игрокам нужно слышать остальных на сервере.
    /// Файл мода возвращается из disabled-состояния и никогда не отключается настройкой.
    /// </summary>
    private static void EnableVoiceChat(string modsDirectory)
    {
        try
        {
            if (!Directory.Exists(modsDirectory))
                return;

            foreach (var disabled in Directory.EnumerateFiles(
                         modsDirectory, "voicechat*.jar.disabled", SearchOption.TopDirectoryOnly))
            {
                var target = disabled[..^".disabled".Length];
                if (!File.Exists(target))
                    File.Move(disabled, target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Настройка войсчата не критична для запуска игры.
        }
    }

    /// <summary>п.45 — гарантирует наличие активного голосового чата.</summary>
    public static void ApplyVoiceChatSetting(LauncherConfig config) =>
        EnableVoiceChat(Path.Combine(config.ResolvedGameDirectory(), "mods"));

    private static ProcessStartInfo BuildLaunchCommand(
        string username,
        string gameDirectory,
        string profile,
        LauncherConfig config,
        string logPath)
    {
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        var profileFile = Path.Combine(versionsDirectory, profile, profile + ".json");
        if (!File.Exists(profileFile))
            throw new FileNotFoundException(Localization.T("svc.forgeProfileMissing"), profileFile);

        var chain = ReadVersionChain(profileFile, versionsDirectory);
        var libraries = chain.SelectMany(item => ReadLibraries(item.RootElement)).ToList();
        var libraryRoot = Path.Combine(gameDirectory, "libraries");
        var classpath = new List<string>();
        var nativesDirectory = Path.Combine(AppPaths.NativesDirectory, profile);
        Directory.CreateDirectory(nativesDirectory);
        foreach (var library in libraries)
        {
            AddLibrary(library, libraryRoot, classpath, nativesDirectory);
        }

        // Игровой JAR должен быть ровно один и называться ${version_name}.jar (имя профиля):
        // именно оно перечислено в -DignoreList, поэтому Forge не превращает его в отдельный
        // JPMS-модуль. Ванильный JAR под именем 1.20.1.jar в ignoreList НЕ попадает и даёт
        // лишний модуль _1._20._1, который конфликтует с "minecraft" (краш ResolutionException).
        var baseVersionId = GetString(chain[0].RootElement, "id") ?? config.MinecraftVersion;
        var baseJar = Path.Combine(versionsDirectory, baseVersionId, baseVersionId + ".jar");
        var gameJar = Path.Combine(versionsDirectory, profile, profile + ".jar");
        if (!File.Exists(gameJar))
        {
            // Forge-профиль может не содержать собственного JAR — подставляем клиентский JAR
            // базовой версии под именем профиля (как это делает официальный лаунчер).
            if (!File.Exists(baseJar))
                throw new InvalidOperationException(Localization.T("svc.baseJarMissing"));
            Directory.CreateDirectory(Path.GetDirectoryName(gameJar)!);
            File.Copy(baseJar, gameJar, overwrite: true);
        }
        if (!classpath.Contains(gameJar, StringComparer.OrdinalIgnoreCase))
            classpath.Add(gameJar);

        var assetsRoot = Path.Combine(gameDirectory, "assets");
        var assetIndex = chain.Select(item =>
        {
            var root = item.RootElement;
            return GetString(root, "assets") ?? GetString(TryProperty(root, "assetIndex"), "id");
        }).FirstOrDefault(value => value is not null);
        if (assetIndex is null)
            throw new InvalidOperationException(Localization.T("svc.noAssetIndex"));
        var assetIndexFile = Path.Combine(assetsRoot, "indexes", assetIndex + ".json");
        if (!File.Exists(assetIndexFile))
            throw new FileNotFoundException(
                Localization.T("svc.assetIndexMissing", assetIndex),
                assetIndexFile);
        if (classpath.Count == 0)
            throw new InvalidOperationException(Localization.T("svc.noClasspath"));

        var mainClass = chain.Select(item => GetString(item.RootElement, "mainClass"))
            .LastOrDefault(value => !string.IsNullOrWhiteSpace(value))
            ?? throw new InvalidOperationException(Localization.T("svc.noMainClass"));
        var uuid = MakeOfflineUuid(username);
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["${natives_directory}"] = nativesDirectory,
            ["${launcher_name}"] = "ProjectLauncher",
            ["${launcher_version}"] = "1.0",
            ["${classpath}"] = string.Join(Path.PathSeparator, classpath.Distinct(StringComparer.OrdinalIgnoreCase)),
            ["${classpath_separator}"] = Path.PathSeparator.ToString(),
            ["${library_directory}"] = libraryRoot,
            ["${auth_player_name}"] = username,
            ["${version_name}"] = profile,
            ["${game_directory}"] = gameDirectory,
            ["${assets_root}"] = assetsRoot,
            ["${assets_index_name}"] = assetIndex,
            ["${auth_uuid}"] = uuid,
            ["${auth_access_token}"] = "0",
            ["${clientid}"] = "",
            ["${auth_xuid}"] = "",
            ["${user_type}"] = "legacy",
            ["${version_type}"] = "release",
            ["${resolution_width}"] = config.ResolutionWidth.ToString(),
            ["${resolution_height}"] = config.ResolutionHeight.ToString(),
            ["${quickPlayPath}"] = "",
            ["${quickPlaySingleplayer}"] = "",
            ["${quickPlayMultiplayer}"] = "",
            ["${quickPlayRealms}"] = ""
        };

        var info = new ProcessStartInfo
        {
            FileName = JavaLocator.Resolve(config),
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var jvmArgs = chain.SelectMany(item => GetArgumentArray(item.RootElement, "jvm")).ToList();
        var gameArgs = chain.SelectMany(item => GetArgumentArray(item.RootElement, "game")).ToList();
        if (gameArgs.Count == 0)
        {
            var legacyArgs = chain.Select(item => GetString(item.RootElement, "minecraftArguments"))
                .LastOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (legacyArgs is not null)
                gameArgs.AddRange(SplitCommandLine(legacyArgs));
        }

        var formattedJvm = jvmArgs.Select(arg => ReplaceTokens(arg, replacements)).ToList();
        formattedJvm.RemoveAll(arg =>
            arg.StartsWith("-Xmx", StringComparison.OrdinalIgnoreCase) ||
            arg.StartsWith("-Xms", StringComparison.OrdinalIgnoreCase));
        formattedJvm.Add($"-Xmx{config.RamMb}M");
        // Xms не может превышать Xmx — иначе JVM не запустится при небольшом объёме памяти.
        formattedJvm.Add($"-Xms{Math.Min(config.RamMb, 1024)}M");
        // G1GC с ограничением паузы ощутимо снижает фризы и просадки FPS во время игры.
        foreach (var flag in new[]
                 {
                     "-XX:+UseG1GC",
                     "-XX:+ParallelRefProcEnabled",
                     "-XX:MaxGCPauseMillis=50",
                     "-XX:+DisableExplicitGC",
                     "-XX:+PerfDisableSharedMem"
                 })
        {
            if (!formattedJvm.Contains(flag, StringComparer.Ordinal))
                formattedJvm.Add(flag);
        }
        if (!string.IsNullOrWhiteSpace(config.ExtraJvmArgs))
        {
            foreach (var token in SplitCommandLine(config.ExtraJvmArgs))
                if (!string.IsNullOrWhiteSpace(token))
                    formattedJvm.Add(token);
        }
        // Отключение фоновой телеметрии Mojang по тумблеру (п.37): ускоряет загрузку меню.
        if (config.DisableTelemetry)
        {
            foreach (var flag in OptimizationService.TelemetryJvmFlags)
                if (!formattedJvm.Contains(flag, StringComparer.Ordinal))
                    formattedJvm.Add(flag);
        }
        // Отключаем раннее окно-заглушку Forge: на старых драйверах Intel HD Graphics
        // оно вызывает нативный краш (ig75icd64.dll) до загрузки самой игры.
        if (!formattedJvm.Any(arg => arg.StartsWith("-Dfml.earlyprogresswindow", StringComparison.OrdinalIgnoreCase)))
            formattedJvm.Add("-Dfml.earlyprogresswindow=false");
        if (!formattedJvm.Any(arg => arg == "-cp" || arg == "-classpath"))
        {
            formattedJvm.Add("-cp");
            formattedJvm.Add(string.Join(Path.PathSeparator, classpath.Distinct(StringComparer.OrdinalIgnoreCase)));
        }
        foreach (var arg in formattedJvm)
            info.ArgumentList.Add(arg);
        info.ArgumentList.Add(mainClass);

        foreach (var arg in gameArgs.Select(arg => ReplaceTokens(arg, replacements)))
            info.ArgumentList.Add(arg);
        return info;
    }

    private static List<JsonDocument> ReadVersionChain(string profileFile, string versionsDirectory)
    {
        var result = new List<JsonDocument>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = profileFile;
        while (true)
        {
            if (!seen.Add(Path.GetFullPath(current)))
                throw new InvalidOperationException(Localization.T("svc.cyclic"));
            var document = JsonDocument.Parse(File.ReadAllText(current));
            result.Insert(0, document);
            var parent = GetString(document.RootElement, "inheritsFrom");
            if (string.IsNullOrWhiteSpace(parent))
                break;
            current = Path.Combine(versionsDirectory, parent, parent + ".json");
            if (!File.Exists(current))
                throw new FileNotFoundException(
                    Localization.T("svc.missingBaseVersion", parent), current);
        }
        return result;
    }

    private static IEnumerable<JsonElement> ReadLibraries(JsonElement root)
    {
        if (!root.TryGetProperty("libraries", out var libraries) ||
            libraries.ValueKind != JsonValueKind.Array)
            return Array.Empty<JsonElement>();
        return libraries.EnumerateArray().Select(item => item.Clone()).ToArray();
    }

    private static void AddLibrary(
        JsonElement library,
        string libraryRoot,
        List<string> classpath,
        string nativesDirectory)
    {
        if (!IsAllowedByRules(library))
            return;

        // Библиотеки с "downloadOnly": true (client-extra/srg/slim, forge-universal, forge-client,
        // fmlcore, javafmllanguage, lowcodelanguage, mclanguage) НЕЛЬЗЯ помещать в classpath:
        // BootstrapLauncher сам находит их через -DlibraryDirectory. Если добавить их в classpath,
        // появляются дублирующиеся JPMS-модули minecraft/client с общими пакетами и игра падает
        // с java.lang.module.ResolutionException ещё до открытия окна.
        if (IsDownloadOnly(library))
            return;

        var downloads = TryProperty(library, "downloads");
        var artifact = TryProperty(downloads, "artifact");
        var artifactPath = GetString(artifact, "path");
        if (artifactPath is null && GetString(library, "name") is { } coordinate)
            artifactPath = MavenRelativePath(coordinate);
        if (artifactPath is not null)
        {
            var fullPath = Path.Combine(libraryRoot,
                artifactPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
                throw new FileNotFoundException(
                    Localization.T("svc.libraryMissing", artifactPath),
                    fullPath);
            if (!classpath.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
                classpath.Add(fullPath);
        }

        var natives = TryProperty(library, "natives");
        var nativeClassifier = GetString(natives, "windows");
        if (nativeClassifier is null)
            return;
        nativeClassifier = nativeClassifier.Replace("${arch}", Environment.Is64BitProcess ? "64" : "32");
        var classifiers = TryProperty(downloads, "classifiers");
        var nativeArtifact = TryProperty(classifiers, nativeClassifier);
        var nativePath = GetString(nativeArtifact, "path");
        if (nativePath is null)
            return;
        var nativeFile = Path.Combine(libraryRoot,
            nativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(nativeFile))
            throw new FileNotFoundException(Localization.T("svc.nativeMissing", nativePath), nativeFile);
        ExtractNatives(nativeFile, nativesDirectory);
    }

    private static void ExtractNatives(string archive, string destination)
    {
        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) ||
                entry.FullName.EndsWith("module-info.class", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(entry.Name))
                continue;
            var target = Path.GetFullPath(Path.Combine(destination,
                entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(Path.GetFullPath(destination) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    /// <summary>Проверяет флаг "downloadOnly": true — такие библиотеки не идут в classpath.</summary>
    private static bool IsDownloadOnly(JsonElement library)
    {
        return library.TryGetProperty("downloadOnly", out var flag) &&
               flag.ValueKind == JsonValueKind.True;
    }

    private static bool IsAllowedByRules(JsonElement library)
    {
        if (!library.TryGetProperty("rules", out var rules) ||
            rules.ValueKind != JsonValueKind.Array)
            return true;
        var allowed = false;
        foreach (var rule in rules.EnumerateArray())
        {
            if (!RuleApplies(rule))
                continue;
            var action = GetString(rule, "action");
            allowed = action == "allow";
        }
        return allowed;
    }

    private static List<string> GetArgumentArray(JsonElement root, string key)
    {
        var result = new List<string>();
        if (!root.TryGetProperty("arguments", out var arguments) ||
            !arguments.TryGetProperty(key, out var list) ||
            list.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var element in list.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                result.Add(element.GetString()!);
                continue;
            }
            if (element.ValueKind != JsonValueKind.Object || !RuleMatches(element))
                continue;
            var value = TryProperty(element, "value");
            if (value.ValueKind == JsonValueKind.String)
                result.Add(value.GetString()!);
            else if (value.ValueKind == JsonValueKind.Array)
                result.AddRange(value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!));
        }
        return result;
    }

    private static bool RuleMatches(JsonElement argument)
    {
        if (!argument.TryGetProperty("rules", out var rules) ||
            rules.ValueKind != JsonValueKind.Array)
            return true;
        var allowed = false;
        foreach (var rule in rules.EnumerateArray())
        {
            if (!RuleApplies(rule))
                continue;
            var action = GetString(rule, "action");
            allowed = action == "allow";
        }
        return allowed;
    }

    private static bool RuleApplies(JsonElement rule)
    {
        var os = TryProperty(rule, "os");
        var name = GetString(os, "name");
        if (name is not null && name != "windows")
            return false;
        var arch = GetString(os, "arch");
        if (arch is not null && !Regex.IsMatch(CurrentArchitectureName(), arch))
            return false;
        var version = GetString(os, "version");
        if (version is not null &&
            !Regex.IsMatch(Environment.OSVersion.Version.ToString(), version))
            return false;

        var features = TryProperty(rule, "features");
        if (features.ValueKind == JsonValueKind.Object)
        {
            foreach (var feature in features.EnumerateObject())
            {
                var actual = feature.Name switch
                {
                    "has_custom_resolution" or "is_demo_user" or
                    "has_quick_plays_support" or "is_quick_play_singleplayer" or
                    "is_quick_play_multiplayer" or "is_quick_play_realms" => false,
                    _ => false
                };
                if (feature.Value.ValueKind == JsonValueKind.True && !actual ||
                    feature.Value.ValueKind == JsonValueKind.False && actual)
                    return false;
            }
        }
        return true;
    }

    private static string ReplaceTokens(string value, IReadOnlyDictionary<string, string> replacements)
    {
        foreach (var pair in replacements)
            value = value.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
        return value;
    }

    private static string MavenRelativePath(string coordinate)
    {
        var parts = coordinate.Split('@', 2);
        var segments = parts[0].Split(':');
        if (segments.Length < 3)
            throw new InvalidOperationException(Localization.T("svc.badMaven", coordinate));
        var groupPath = segments[0].Replace('.', Path.DirectorySeparatorChar);
        var artifact = segments[1];
        var version = segments[2];
        var classifier = segments.Length > 3 ? "-" + segments[3] : "";
        var extension = parts.Length > 1 ? parts[1] : "jar";
        return Path.Combine(groupPath, artifact, version,
            $"{artifact}-{version}{classifier}.{extension}");
    }

    private static string MakeOfflineUuid(string username)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + username));
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x30);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        var hex = Convert.ToHexString(bytes).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    /// <summary>
    /// Прописывает окно/разрешение в options.txt, не затирая остальные настройки игры
    /// (графика, ресурспаки, привязки). Адрес сервера скрываем и на уровне самой игры.
    /// </summary>
    private static void ApplyWindowOptions(string gameDirectory, LauncherConfig config)
    {
        var options = GameOptions.Load(gameDirectory);
        options.SetInt("overrideWidth", config.ResolutionWidth);
        options.SetInt("overrideHeight", config.ResolutionHeight);
        options.SetBool("fullscreen", config.Fullscreen);
        options.SetBool("hideServerAddress", true);
        options.Save();
    }

    private static string[] SplitCommandLine(string commandLine) =>
        Regex.Matches(commandLine, @"[^\s""]+|""([^""]*)""")
            .Select(match => match.Groups[1].Success ? match.Groups[1].Value : match.Value)
            .ToArray();

    private static string CurrentArchitectureName() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x86_64",
            Architecture.X86 => "x86",
            Architecture.Arm64 => "aarch64",
            Architecture.Arm => "arm",
            _ => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()
        };

    private static JsonElement TryProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : default;

    private static string? GetString(JsonElement element, string name)
    {
        var value = TryProperty(element, name);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}

/// <summary>Запущенный процесс игры и путь к его лог-файлу.</summary>
internal sealed record LaunchSession(Process Process, string LogPath);
