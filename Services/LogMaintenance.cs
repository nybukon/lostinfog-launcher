namespace ProjectLauncher.Services;

/// <summary>
/// Обслуживание игровых логов: автоочистка файлов старше заданного срока,
/// чтобы папка logs не разрасталась на сотни мегабайт.
/// </summary>
internal static class LogMaintenance
{
    /// <summary>Удаляет логи старше <paramref name="days"/> дней. Возвращает число удалённых файлов.</summary>
    public static int CleanOldLogs(int days)
    {
        var threshold = DateTime.Now.AddDays(-Math.Max(1, days));
        var removed = 0;
        foreach (var directory in CandidateDirectories())
        {
            if (!Directory.Exists(directory))
                continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (File.GetLastWriteTime(file) >= threshold)
                            continue;
                        File.Delete(file);
                        removed++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Файл занят текущим запуском — пропускаем.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Папка недоступна — просто пропускаем.
            }
        }
        return removed;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        yield return AppPaths.LogsDirectory;
        yield return Path.Combine(AppPaths.GameDirectory, "logs");
    }
}
