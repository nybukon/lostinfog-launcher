using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace ProjectLauncher.Services;

internal sealed record JavaInfo(string Path, string Version, bool Bundled);

/// <summary>
/// Поиск и проверка Java: встроенная Java 17 (распаковывается из встроенного архива)
/// либо путь, указанный пользователем в настройках.
/// </summary>
internal static class JavaLocator
{
    /// <summary>Возвращает путь к java для запуска игры: пользовательский или встроенный.</summary>
    public static string Resolve(LauncherConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.JavaPath) && File.Exists(config.JavaPath))
            return Path.GetFullPath(config.JavaPath);
        return Bundled() ?? "javaw";
    }

    /// <summary>Распаковывает (один раз) и возвращает путь к встроенной Java 17.</summary>
    public static string? Bundled()
    {
        using var resource = typeof(JavaLocator).Assembly
            .GetManifestResourceStream("ProjectLauncher.runtime-jre17.zip");
        if (resource is null)
            return null;

        var runtimeRoot = AppPaths.JavaDirectory;
        var marker = Path.Combine(runtimeRoot, ".ready");
        if (File.Exists(marker))
        {
            var existing = FindJavaBinary(runtimeRoot);
            if (existing is not null)
                return existing;
        }

        if (Directory.Exists(runtimeRoot))
            TryDeleteDirectory(runtimeRoot);
        Directory.CreateDirectory(runtimeRoot);
        using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                var destination = Path.GetFullPath(Path.Combine(runtimeRoot,
                    entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!destination.StartsWith(
                        Path.GetFullPath(runtimeRoot) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);
            }
        }

        var java = FindJavaBinary(runtimeRoot);
        if (java is not null)
            File.WriteAllText(marker, DateTime.Now.ToString("O"));
        return java;
    }

    /// <summary>Читает версию Java, не создавая видимого окна консоли.</summary>
    public static string? Probe(string javaPath)
    {
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = javaPath,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            info.ArgumentList.Add("-version");
            using var process = Process.Start(info);
            if (process is null)
                return null;
            var text = process.StandardError.ReadToEnd() + process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            var match = Regex.Match(text, "\"([^\"]+)\"");
            return match.Success ? match.Groups[1].Value : text.Split('\n').FirstOrDefault()?.Trim();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Ищет найденные в системе и встроенную Java для списка в настройках.</summary>
    public static IReadOnlyList<JavaInfo> Detect(LauncherConfig config)
    {
        var result = new List<JavaInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? path, bool bundled)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;
            var full = Path.GetFullPath(path);
            if (!seen.Add(full))
                return;
            result.Add(new JavaInfo(full, Probe(full) ?? "неизвестная версия", bundled));
        }

        Add(Bundled(), bundled: true);
        foreach (var root in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Java")
                 })
        {
            if (!Directory.Exists(root))
                continue;
            foreach (var binary in Directory.EnumerateFiles(root, "javaw.exe", SearchOption.AllDirectories))
                Add(binary, bundled: false);
        }

        return result;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Каталог занят (например, запущен Java) — распаковка перезапишет файлы сама.
        }
    }

    /// <summary>Ищет javaw.exe (без окна консоли) и откатывается к java.exe.</summary>
    private static string? FindJavaBinary(string root)
    {
        var binaries = Directory
            .EnumerateFiles(root, "*.exe", SearchOption.AllDirectories)
            .Where(path => string.Equals(
                Path.GetFileName(Path.GetDirectoryName(path)), "bin", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return binaries.FirstOrDefault(path => string.Equals(
                   Path.GetFileName(path), "javaw.exe", StringComparison.OrdinalIgnoreCase))
               ?? binaries.FirstOrDefault(path => string.Equals(
                   Path.GetFileName(path), "java.exe", StringComparison.OrdinalIgnoreCase));
    }
}
