using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace ProjectLauncher.Services;

/// <summary>
/// Переносит выбранную в лаунчере тему/обои игрового меню в конфиг игры,
/// который читает Forge-мод (config/projectlauncher).
/// </summary>
internal static class AppearanceExporter
{
    // Обои игрового меню не должны быть тяжелее 1080p: и мод грузится быстрее, и память экономнее.
    private const int MaxBackgroundWidth = 1920;
    private const int MaxBackgroundHeight = 1080;

    public static void ApplyForGame(LauncherConfig config, AppearanceConfig appearance)
    {
        try
        {
            var theme = ThemeCatalog.ById(appearance.GameThemeId);
            var directory = AppPaths.GameConfigDirectory;
            Directory.CreateDirectory(directory);

            var json = new StringBuilder()
                .Append('{')
                .Append($"\"theme\":\"{theme.Id}\",")
                .Append($"\"accent\":\"{theme.AccentHex}\",")
                .Append($"\"background\":\"{theme.BackgroundHex}\",")
                .Append($"\"panel\":\"{theme.PanelHex}\",")
                .Append($"\"gradientTop\":\"{theme.GradientTopHex}\",")
                .Append($"\"gradientBottom\":\"{theme.GradientBottomHex}\",")
                .Append($"\"text\":\"{theme.TextHex}\",")
                .Append($"\"lang\":\"{appearance.LanguageCode}\"")
                .Append('}')
                .ToString();

            var themeFile = AppPaths.GameThemeFile;
            if (File.Exists(themeFile))
                File.SetAttributes(themeFile, FileAttributes.Normal);
            File.WriteAllText(themeFile, json, Encoding.UTF8);

            var backgroundFile = AppPaths.GameBackgroundFile;
            if (!string.IsNullOrWhiteSpace(appearance.GameBackground) &&
                File.Exists(appearance.GameBackground))
            {
                ExportBackground(appearance.GameBackground, backgroundFile, directory);
            }
            else if (File.Exists(backgroundFile))
            {
                File.Delete(backgroundFile);
            }

            Hide(directory);
            Hide(themeFile);
            if (File.Exists(backgroundFile))
                Hide(backgroundFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            // Оформление не критично для запуска игры.
        }
    }

    /// <summary>
    /// Готовит обои для игрового меню: уменьшает большое фото и сохраняет PNG,
    /// но только если источник изменился — иначе повторная тяжёлая перекодировка на
    /// каждом запуске лаунчера просто тормозит старт.
    /// </summary>
    private static void ExportBackground(string source, string target, string directory)
    {
        var marker = Path.Combine(directory, "background.src");
        var stamp = $"{source}|{File.GetLastWriteTimeUtc(source).Ticks}";
        if (File.Exists(target) && File.Exists(marker))
        {
            try
            {
                if (File.ReadAllText(marker, Encoding.UTF8) == stamp)
                    return;
            }
            catch (IOException)
            {
                // Если маркер прочитать не удалось — просто пересоберём обои.
            }
        }

        using var image = Image.FromFile(source);
        var (width, height) = Fit(image.Width, image.Height, MaxBackgroundWidth, MaxBackgroundHeight);
        if (width == image.Width && height == image.Height)
        {
            image.Save(target, ImageFormat.Png);
        }
        else
        {
            using var scaled = new Bitmap(width, height);
            using (var graphics = Graphics.FromImage(scaled))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(image, 0, 0, width, height);
            }
            scaled.Save(target, ImageFormat.Png);
        }

        try
        {
            if (File.Exists(marker))
                File.SetAttributes(marker, FileAttributes.Normal);
            File.WriteAllText(marker, stamp, Encoding.UTF8);
            File.SetAttributes(marker, File.GetAttributes(marker) | FileAttributes.Hidden);
        }
        catch (IOException)
        {
            // Маркер необязателен: без него обои просто пересоберутся в следующий раз.
        }
    }

    private static (int Width, int Height) Fit(int width, int height, int maxWidth, int maxHeight)
    {
        if (width <= maxWidth && height <= maxHeight)
            return (width, height);
        var scale = Math.Min(maxWidth / (double)width, maxHeight / (double)height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static void Hide(string path)
    {
        try
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Скрытие не критично.
        }
    }
}
