using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Настройки кастомизации: оформление самого лаунчера и игрового меню.
/// Хранятся в appearance.json рядом с остальными данными проекта.
/// </summary>
internal sealed class AppearanceConfig
{
    // Раздел «Лаунчер».
    public string LauncherThemeId { get; set; } = "mist";
    public string LauncherBackground { get; set; } = "";

    // Видео-обои лаунчера (.mp4): путь к файлу. Пусто — статичные обои/градиент (п.3).
    public string LauncherVideoBackground { get; set; } = "";

    // Затемнение обоев для читаемости текста, % (30..100). Меньше — темнее (п.3).
    public int BackgroundBrightness { get; set; } = 100;

    // Раздел «Игра».
    public string GameThemeId { get; set; } = "mist";
    public string GameBackground { get; set; } = "";
    public bool ThemesLinked { get; set; } = true;

    // Свой акцентный цвет (HEX, например "#B0314A"). Пусто — используется цвет темы.
    public string CustomAccentHex { get; set; } = "";

    // Язык интерфейса лаунчера и игрового меню: en / cs / ru.
    public string LanguageCode { get; set; } = "en";

    // Настройки анимаций: стиль (0=Пружина, 1=Плавно, 2=Быстро, 3=Выкл),
    // множитель скорости и интенсивность эффектов (0..1).
    public int AnimationStyle { get; set; } = 1;
    public double AnimationSpeed { get; set; } = 1.0;
    public double AnimationIntensity { get; set; } = 1.0;

    // Звук интерфейса: звук завершения загрузки и громкость 0..100.
    // Клики/наведения — отдельный тумблер (по умолчанию выключены).
    public bool UiSoundEnabled { get; set; } = true;
    public bool UiClickSounds { get; set; } = false;
    public int UiVolume { get; set; } = 70;

    // Окно кастомизации.
    public double PanelRoundness { get; set; } = 16;   // радиус скругления в пикселях

    // Срок хранения игровых логов (дней) для автоочистки.
    public int LogsRetentionDays { get; set; } = 7;

    public static AppearanceConfig Load()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        if (!File.Exists(AppPaths.AppearanceFile))
        {
            var defaults = new AppearanceConfig();
            defaults.Save();
            return defaults;
        }
        try
        {
            var config = JsonSerializer.Deserialize<AppearanceConfig>(
                File.ReadAllText(AppPaths.AppearanceFile),
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });
            return config ?? new AppearanceConfig();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new AppearanceConfig();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.WriteAllText(
            AppPaths.AppearanceFile,
            JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
    }
}
