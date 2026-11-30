namespace ProjectLauncher.Services;

/// <summary>
/// Единые пути проекта. Все данные хранятся в изолированной папке лаунчера,
/// поэтому сторонний Minecraft/чужой клиент не смешивается с проектом.
/// </summary>
internal static class AppPaths
{
    public static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lostinfog");

    /// <summary>
    /// Игровые данные (клиент, библиотеки, ассеты, Java) лежат внутри папки лаунчера:
    /// %LocalAppData%\Lostinfog\game. Так установщик (п.20/п.23/п.28) и лаунчер работают
    /// с одним и тем же путём, а установка не требует прав администратора.
    /// </summary>
    public static readonly string GameDataDirectory = DataDirectory;

    public static string ConfigFile => Path.Combine(DataDirectory, "config.json");
    public static string AppearanceFile => Path.Combine(DataDirectory, "appearance.json");
    public static string UsersDatabase => Path.Combine(DataDirectory, "users.db");

    /// <summary>Язык интерфейса, выбранный в мастере установки (пишет Setup-инсталлятор).</summary>
    public static string LanguageMarkerFile => Path.Combine(DataDirectory, "language.txt");

    /// <summary>Сохранённая сессия устройства для входа без повторного пароля.</summary>
    public static string SessionFile => Path.Combine(DataDirectory, "session.dat");

    /// <summary>Изолированный клиент внутри папки проекта на Рабочем столе.</summary>
    public static string GameDirectory => Path.Combine(GameDataDirectory, "game");

    /// <summary>Каталог портативной Java 17 (распаковывается из встроенного архива).</summary>
    public static string JavaDirectory => Path.Combine(GameDataDirectory, "java17");

    public static string NativesDirectory => Path.Combine(GameDirectory, "natives");

    /// <summary>Скрытая папка настроек игры, которые читает Forge-мод (тема/обои).</summary>
    public static string GameConfigDirectory =>
        Path.Combine(GameDirectory, "config", "projectlauncher");

    public static string GameThemeFile => Path.Combine(GameConfigDirectory, "theme.json");
    public static string GameBackgroundFile => Path.Combine(GameConfigDirectory, "background.png");
    public static string LauncherBackgroundFile => Path.Combine(DataDirectory, "launcher-background.png");

    /// <summary>Кэш загруженных файлов игры (можно очищать из настроек).</summary>
    public static string CacheDirectory => Path.Combine(GameDataDirectory, "cache");
    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");
    public static string LauncherLogFile => Path.Combine(LogsDirectory, "launcher.log");

    public static void MigrateLegacyGameDirectory()
    {
        var legacy = Path.Combine(DataDirectory, "game");
        if (!Directory.Exists(legacy) ||
            string.Equals(Path.GetFullPath(legacy), Path.GetFullPath(GameDirectory),
                StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            MoveContents(legacy, GameDirectory);
            if (!Directory.EnumerateFileSystemEntries(legacy).Any())
                Directory.Delete(legacy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The installer can redownload files that could not be moved.
        }
    }

    private static void MoveContents(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(file));
            if (!File.Exists(target))
                File.Move(file, target);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(directory));
            if (Directory.Exists(target))
                MoveContents(directory, target);
            else
                Directory.Move(directory, target);

            if (Directory.Exists(directory) &&
                !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
    }
}
