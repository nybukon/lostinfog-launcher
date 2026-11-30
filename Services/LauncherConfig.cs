using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Настройки запуска. Игровая директория по умолчанию — изолированная папка проекта,
/// поэтому сторонний клиент не подхватывает кастомное меню в обход лаунчера.
/// </summary>
internal sealed class LauncherConfig
{
    public string GameDirectory { get; set; } = AppPaths.GameDirectory;

    /// <summary>Необязательная внешняя папка с модами сборки: синхронизируется в игровую.</summary>
    public string ModsSourceDirectory { get; set; } = "";

    /// <summary>Путь к java.exe/javaw.exe. Пусто — используется встроенная Java 17.</summary>
    public string JavaPath { get; set; } = "";

    public int RamMb { get; set; } = 3072;
    public string MinecraftVersion { get; set; } = "1.20.1";
    public string ForgeVersion { get; set; } = "47.4.0";

    /// <summary>Автоподбор объёма ОЗУ уже выполнен при первом запуске.</summary>
    public bool RamAutoTuned { get; set; } = false;

    /// <summary>Экран приветствия (мастер первого запуска) уже показан.</summary>
    public bool FirstRunDone { get; set; } = false;

    /// <summary>Масштаб интерфейса в процентах (75–150).</summary>
    public int UiScalePercent { get; set; } = 100;

    /// <summary>Суммарно наиграно в Lostinfog (секунды).</summary>
    public long TotalPlaySeconds { get; set; } = 0;

    /// <summary>Длительность последней игровой сессии (секунды).</summary>
    public int LastSessionSeconds { get; set; } = 0;

    /// <summary>Запускать лаунчер вместе с Windows (свёрнутым в трей) — п.58.</summary>
    public bool AutostartWithWindows { get; set; } = false;

    /// <summary>Прятать лаунчер в трей при запуске игры и возвращать после выхода — п.31.</summary>
    public bool HideOnLaunch { get; set; } = true;

    /// <summary>Режим энергосбережения: автоотключение анимаций при работе от батареи — п.57.</summary>
    public bool PowerSaverOnBattery { get; set; } = true;

    /// <summary>Показывать сводку производительности после сессии — п.55.</summary>
    public bool SessionTelemetry { get; set; } = true;

    /// <summary>«Игровой буст»: высокий приоритет процесса и очистка кэша памяти (п.32). Выкл по умолчанию.</summary>
    public bool GameBoost { get; set; } = false;

    /// <summary>Отключать телеметрию Mojang при запуске игры через JVM-флаги (п.37).</summary>
    public bool DisableTelemetry { get; set; } = false;

    /// <summary>Синхронизация настроек с облаком аккаунта (п.48).</summary>
    public bool CloudSync { get; set; } = true;

    /// <summary>Режим стримера: скрывает почту, IP и имена папок на экране (п.49).</summary>
    public bool StreamerMode { get; set; } = false;

    /// <summary>Красивый статус Discord Rich Presence (п.50).</summary>
    public bool DiscordRpcEnabled { get; set; } = true;

    /// <summary>Включён ли голосовой чат Simple Voice Chat (п.45).</summary>
    public bool VoiceChatEnabled { get; set; } = true;

    // Ссылки проекта (соцсети). Пустая ссылка — кнопка покажет подсказку.
    public string DiscordUrl { get; set; } = "";
    public string TelegramUrl { get; set; } = "https://t.me/tngs_on";
    public string WikiUrl { get; set; } = "";

    // Параметры окна/запуска.
    public int ResolutionWidth { get; set; } = 1280;
    public int ResolutionHeight { get; set; } = 720;
    public bool Fullscreen { get; set; } = false;
    public string ExtraJvmArgs { get; set; } = "";

    public string ResolvedGameDirectory() => AppPaths.GameDirectory;

    public static LauncherConfig Load()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        if (!File.Exists(AppPaths.ConfigFile))
        {
            var defaults = new LauncherConfig();
            defaults.Save();
            return defaults;
        }

        try
        {
            var config = JsonSerializer.Deserialize<LauncherConfig>(
                File.ReadAllText(AppPaths.ConfigFile),
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });
            config ??= new LauncherConfig();
            config.GameDirectory = AppPaths.GameDirectory;
            if (string.IsNullOrWhiteSpace(config.MinecraftVersion) ||
                config.MinecraftVersion.Length > 32 ||
                config.MinecraftVersion.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_'))
                config.MinecraftVersion = "1.20.1";
            if (string.IsNullOrWhiteSpace(config.ForgeVersion) ||
                config.ForgeVersion.Length > 32 ||
                config.ForgeVersion.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_'))
                config.ForgeVersion = "47.4.0";
            return config;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new LauncherConfig();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.WriteAllText(
            AppPaths.ConfigFile,
            JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
    }
}
