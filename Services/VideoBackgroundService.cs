using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace ProjectLauncher.Services;

/// <summary>
/// Извлекает статичный кадр из видео-обоев (.mp4) для использования в качестве фона (п.3 ТЗ).
/// WPF MediaPlayer создаётся на отдельном STA-потоке со своим Dispatcher — так корректно
/// доставляются события медиа-конвейера. Метод синхронный и best-effort: при любой ошибке
/// возвращает false и не бросает исключения наружу.
/// </summary>
internal static class VideoBackgroundService
{
    private const int OpenTimeoutMs = 12_000;

    /// <summary>Пытается получить первый кадр видео. false — если кадр извлечь не удалось.</summary>
    public static bool TryExtractFrame(string path, out Bitmap? frame)
    {
        frame = null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        Bitmap? result = null;
        var done = new ManualResetEventSlim(false);

        var thread = new Thread(() =>
        {
            try
            {
                result = ExtractOnStaThread(path);
            }
            catch
            {
                result = null;
            }
            finally
            {
                done.Set();
            }
        })
        {
            IsBackground = true,
            Name = "LostinfogVideoFrame"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!done.Wait(OpenTimeoutMs + 6_000))
            return false;

        frame = result;
        return frame is not null;
    }

    private static Bitmap? ExtractOnStaThread(string path)
    {
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        MediaPlayer? player = null;
        Bitmap? bitmap = null;
        var opened = false;
        var stopwatch = Stopwatch.StartNew();

        var timer = new System.Windows.Threading.DispatcherTimer(
            System.Windows.Threading.DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };

        timer.Tick += (_, _) =>
        {
            // Открытие не удалось/таймаут — выходим без кадра.
            if (!opened)
            {
                if (stopwatch.ElapsedMilliseconds > OpenTimeoutMs)
                {
                    timer.Stop();
                    dispatcher.InvokeShutdown();
                }
                return;
            }

            if (player is { NaturalVideoWidth: > 0, NaturalVideoHeight: > 0 })
            {
                bitmap = RenderFrame(player);
                timer.Stop();
                dispatcher.InvokeShutdown();
            }
        };

        try
        {
            player = new MediaPlayer { ScrubbingEnabled = true, IsMuted = true, Volume = 0 };
            player.MediaOpened += (_, _) => opened = true;
            player.MediaFailed += (_, _) =>
            {
                timer.Stop();
                dispatcher.InvokeShutdown();
            };
            player.Open(new Uri(path));
            player.Play();
            timer.Start();
            System.Windows.Threading.Dispatcher.Run();
        }
        finally
        {
            try { player?.Close(); } catch { /* ignore */ }
        }

        return bitmap;
    }

    private static Bitmap RenderFrame(MediaPlayer player)
    {
        var width = player.NaturalVideoWidth;
        var height = player.NaturalVideoHeight;

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawVideo(player, new Rect(0, 0, width, height));

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);

        var stride = width * 4;
        var pixels = new byte[stride * height];
        target.CopyPixels(pixels, stride, 0);

        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }
}
