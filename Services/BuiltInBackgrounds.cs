using System.Drawing;
using System.Drawing.Drawing2D;

namespace ProjectLauncher.Services;

/// <summary>
/// Встроенные обои Lostinfog (п.3 ТЗ). Внешних файлов нет — картинка рисуется в рантайме
/// из палитры темы: градиент неба + мягкая «дымка» и виньетка. Это даёт 4 готовых
/// варианта обоев, совпадающих по названию с расцветками лаунчера.
/// </summary>
internal static class BuiltInBackgrounds
{
    /// <summary>Префикс-маркер в LauncherBackground, отличающий встроенные обои от пути к файлу.</summary>
    public const string Prefix = "builtin:";

    public static bool IsBuiltIn(string? value) =>
        value is not null && value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static string IdFrom(string value) => value[Prefix.Length..];

    /// <summary>Доступные встроенные обои — по одной на каждую расцветку Lostinfog.</summary>
    public static IReadOnlyList<ThemePreset> Variants => ThemeCatalog.All;

    /// <summary>Рисует встроенные обои нужного размера. Никогда не бросает исключения наружу.</summary>
    public static Image Create(string themeId, Size size)
    {
        var width = Math.Max(64, size.Width);
        var height = Math.Max(64, size.Height);
        var theme = ThemeCatalog.ById(themeId);

        var bitmap = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

        // Основной градиент темы — от верхнего к нижнему оттенку.
        using (var gradient = new LinearGradientBrush(
                   new Rectangle(0, 0, width, height),
                   theme.GradientTop, theme.GradientBottom, 90f))
        {
            graphics.FillRectangle(gradient, 0, 0, width, height);
        }

        // Мягкое пятно акцента в верхней трети — «свет» из-за горизонта.
        using (var glow = new GraphicsPath())
        {
            var radius = (int)(Math.Max(width, height) * 0.55);
            var cx = (int)(width * 0.5);
            var cy = (int)(height * 0.28);
            glow.AddEllipse(cx - radius, cy - radius, radius * 2, radius * 2);
            using var path = new PathGradientBrush(glow)
            {
                CenterColor = Color.FromArgb(90, theme.Accent),
                SurroundColors = new[] { Color.FromArgb(0, theme.Accent) }
            };
            graphics.FillPath(path, glow);
        }

        // Пара горизонтальных полос-«дымки» для глубины (эффект тумана Lostinfog).
        for (var i = 0; i < 3; i++)
        {
            var y = (int)(height * (0.5 + i * 0.14));
            var bandHeight = (int)(height * 0.06);
            using var band = new LinearGradientBrush(
                new Rectangle(0, y, width, bandHeight),
                Color.FromArgb(0, theme.Text),
                Color.FromArgb(26, theme.Text),
                LinearGradientMode.Horizontal);
            graphics.FillRectangle(band, 0, y, width, bandHeight);
        }

        // Виньетка по краям — текст поверх обоев читается лучше.
        using (var vignette = new GraphicsPath())
        {
            vignette.AddEllipse(-width / 3, -height / 3, width + width * 2 / 3, height + height * 2 / 3);
            using var brush = new PathGradientBrush(vignette)
            {
                CenterColor = Color.FromArgb(0, 0, 0, 0),
                SurroundColors = new[] { Color.FromArgb(150, 0, 0, 0) }
            };
            graphics.FillRectangle(brush, 0, 0, width, height);
        }

        return bitmap;
    }
}
