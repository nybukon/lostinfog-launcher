using System.Drawing;

namespace ProjectLauncher.Services;

/// <summary>Цветовая тема (палитра) для лаунчера и игрового меню.</summary>
internal sealed record ThemePreset(
    string Id,
    string Name,
    Color Accent,
    Color Background,
    Color Panel,
    Color GradientTop,
    Color GradientBottom,
    Color Text)
{
    public string AccentHex => ToHex(Accent);
    public string BackgroundHex => ToHex(Background);
    public string PanelHex => ToHex(Panel);
    public string GradientTopHex => ToHex(GradientTop);
    public string GradientBottomHex => ToHex(GradientBottom);
    public string TextHex => ToHex(Text);

    /// <summary>Название темы на текущем языке интерфейса.</summary>
    public string LocalizedName => Localization.T($"theme.{Id}");

    /// <summary>Копия темы с подменённым акцентным цветом (для своего HEX-значения).</summary>
    public ThemePreset WithAccent(Color accent) => this with { Accent = accent };

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}

/// <summary>Четыре готовые расцветки Lostinfog + поддержка своего акцентного HEX-цвета.</summary>
internal static class ThemeCatalog
{
    /// <summary>Тема по умолчанию при первом запуске — «Бордовый туман».</summary>
    public const string DefaultId = "mist";

    public static readonly IReadOnlyList<ThemePreset> All = new[]
    {
        new ThemePreset("mist", "Бордовый туман",
            Color.FromArgb(176, 49, 74), Color.FromArgb(18, 11, 14), Color.FromArgb(34, 19, 25),
            Color.FromArgb(52, 22, 30), Color.FromArgb(8, 5, 7), Color.FromArgb(243, 232, 236)),
        new ThemePreset("cyber", "Киберпанк",
            Color.FromArgb(0, 229, 255), Color.FromArgb(10, 8, 24), Color.FromArgb(22, 16, 44),
            Color.FromArgb(38, 18, 66), Color.FromArgb(6, 4, 16), Color.FromArgb(231, 240, 255)),
        new ThemePreset("emerald", "Изумруд",
            Color.FromArgb(118, 197, 126), Color.FromArgb(15, 21, 18), Color.FromArgb(25, 45, 29),
            Color.FromArgb(23, 36, 27), Color.FromArgb(8, 13, 10), Color.FromArgb(237, 242, 235)),
        new ThemePreset("mono", "Монохром",
            Color.FromArgb(210, 210, 212), Color.FromArgb(14, 14, 15), Color.FromArgb(28, 28, 30),
            Color.FromArgb(38, 38, 40), Color.FromArgb(8, 8, 9), Color.FromArgb(238, 238, 240))
    };

    /// <summary>Разбирает HEX-цвет формата #RRGGBB (или #RGB). null — если значение невалидно.</summary>
    public static Color? ParseHex(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var s = text.Trim().TrimStart('#');
        if (s.Length == 3)
            s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
        if (s.Length != 6)
            return null;
        return int.TryParse(s, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? Color.FromArgb(255, (value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF)
            : null;
    }

    public static ThemePreset ById(string? id) =>
        All.FirstOrDefault(theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? All[0];
}
