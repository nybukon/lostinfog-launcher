using System.Diagnostics;

namespace ProjectLauncher.Services;

/// <summary>
/// п.46 — общие ресурсы между сборками. Тяжёлые, не зависящие от сборки папки (libraries,
/// assets) выносятся в общий кэш %LocalAppData%\Lostinfog\shared и подключаются обратно
/// junction-ссылкой. Экономит диск и делает структуру игры чистой (стандартный .minecraft).
/// </summary>
internal static class SharedResourcesService
{
    private static readonly string[] SharedFolders = { "libraries", "assets" };

    /// <summary>Переносит общие папки в общий кэш и подключает их junction-ссылками.</summary>
    public static string EnableShared(string gameDirectory)
    {
        var sharedRoot = Path.Combine(AppPaths.DataDirectory, "shared");
        Directory.CreateDirectory(sharedRoot);
        Directory.CreateDirectory(gameDirectory);

        var linked = new List<string>();
        var skipped = new List<string>();

        foreach (var name in SharedFolders)
        {
            var gamePath = Path.Combine(gameDirectory, name);
            var sharedPath = Path.Combine(sharedRoot, name);
            try
            {
                if (IsLink(gamePath))
                {
                    skipped.Add(name);
                    continue;
                }

                if (Directory.Exists(gamePath))
                {
                    // Переносим содержимое в общий кэш и убираем исходную папку.
                    Directory.CreateDirectory(sharedPath);
                    MoveContents(gamePath, sharedPath);
                    DeleteEmptyTree(gamePath);
                }

                if (!Directory.Exists(sharedPath) || Directory.Exists(gamePath))
                    continue;

                if (CreateJunction(gamePath, sharedPath))
                    linked.Add(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped.Add(name);
            }
        }

        return string.Join(", ", linked);
    }

    private static bool IsLink(string path)
    {
        try
        {
            if (!Directory.Exists(path))
                return false;
            return new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Junction создаётся без прав администратора (в отличие от симлинка).</summary>
    private static bool CreateJunction(string link, string target)
    {
        var info = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "/c", "mklink", "/J", link, target }
        };
        using var process = Process.Start(info);
        if (process is null)
            return false;
        process.WaitForExit(15_000);
        return process.HasExited && process.ExitCode == 0 && Directory.Exists(link);
    }

    private static void MoveContents(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(file));
            if (File.Exists(target))
                File.Delete(file);
            else
                File.Move(file, target);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(directory));
            MoveContents(directory, target);
            DeleteEmptyTree(directory);
        }
    }

    private static void DeleteEmptyTree(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Занято — оставляем как есть.
        }
    }
}
