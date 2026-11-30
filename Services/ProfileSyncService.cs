using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Настройки, привязанные к профилю игрока (п.48): тема, масштаб, тумблеры интеграций.
/// Объём ОЗУ сюда СОЗНАТЕЛЬНО не входит — он всегда локальный для каждого ПК.
/// </summary>
internal sealed record ProfileSettings
{
    public string LauncherThemeId { get; set; } = "mist";
    public string GameThemeId { get; set; } = "mist";
    public int UiScalePercent { get; set; } = 100;
    public bool VoiceChatEnabled { get; set; } = true;
    public bool StreamerMode { get; set; }
    public bool DiscordRpcEnabled { get; set; } = true;

    public static ProfileSettings From(LauncherConfig config, AppearanceConfig appearance) => new()
    {
        LauncherThemeId = appearance.LauncherThemeId,
        GameThemeId = appearance.GameThemeId,
        UiScalePercent = config.UiScalePercent,
        VoiceChatEnabled = config.VoiceChatEnabled,
        StreamerMode = config.StreamerMode,
        DiscordRpcEnabled = config.DiscordRpcEnabled
    };
}

/// <summary>
/// п.48 — «облачная» привязка настроек к аккаунту игрока. Снимок настроек хранится рядом с
/// данными проекта (profiles/&lt;ник&gt;.json); при входе применяется к текущему профилю,
/// при изменении — сохраняется. Объём ОЗУ между ПК не переносится (п.48).
/// </summary>
internal static class ProfileSyncService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static string Directory => Path.Combine(AppPaths.DataDirectory, "profiles");

    /// <summary>Читает сохранённые настройки профиля. null — для этого ника ещё ничего нет.</summary>
    public static ProfileSettings? Load(string username)
    {
        try
        {
            var file = FileFor(username);
            if (!File.Exists(file))
                return null;
            return JsonSerializer.Deserialize<ProfileSettings>(File.ReadAllText(file), JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Сохраняет снимок настроек для профиля игрока.</summary>
    public static void Save(string username, ProfileSettings settings)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FileFor(username), JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Синхронизация настроек не критична для работы лаунчера.
        }
    }

    private static string FileFor(string username)
    {
        var safe = new string(username.Where(char.IsLetterOrDigit).ToArray());
        if (safe.Length == 0)
            safe = "player";
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(username.ToLowerInvariant())))[..8];
        return Path.Combine(Directory, $"{safe}_{hash}.json");
    }
}
