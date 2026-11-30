using System.Drawing;

namespace ProjectLauncher.Services;

/// <summary>Стиль анимаций, выбранный в настройках.</summary>
internal enum MotionStyle
{
    Spring = 0,
    Gentle = 1,
    Fast = 2,
    Off = 3
}

/// <summary>
/// Единый движок анимаций лаунчера (в духе HyperOS / iOS).
///
/// Все переходы считаются по реальному времени (<see cref="Environment.TickCount64"/>),
/// а не по количеству кадров, поэтому на медленной машине анимация не растягивается
/// и не «дёргается», а просто доигрывается за то же время. Таймер лишь просит
/// перерисовать кадр; если эффекты отключены, <see cref="Duration"/> возвращает 0
/// и вызывающий код мгновенно переходит в конечное состояние (безопасный откат).
/// </summary>
internal static class Motion
{
    public static MotionStyle Style { get; private set; } = MotionStyle.Spring;
    public static double Speed { get; private set; } = 1.0;
    public static double Intensity { get; private set; } = 1.0;

    /// <summary>False — анимации выключены (стиль Off); все переходы мгновенные.</summary>
    public static bool Enabled => Style != MotionStyle.Off;

    /// <summary>Применяет настройки из appearance.json. Некорректные значения безопасно зажимаются.</summary>
    public static void Configure(int style, double speed, double intensity)
    {
        Style = (MotionStyle)Math.Clamp(style, 0, 3);
        Speed = double.IsFinite(speed) ? Math.Clamp(speed, 0.35, 2.5) : 1.0;
        Intensity = double.IsFinite(intensity) ? Math.Clamp(intensity, 0.0, 1.5) : 1.0;
    }

    /// <summary>Длительность перехода с учётом множителя скорости. 0 — без анимации.</summary>
    public static double Duration(double baseMs) =>
        !Enabled ? 0 : Math.Clamp(baseMs / Speed, 40, 2000);

    /// <summary>Нормированный прогресс 0..1 по реальному времени.</summary>
    public static double Progress(long startMs, double durationMs)
    {
        if (durationMs <= 0)
            return 1;
        var value = (Environment.TickCount64 - startMs) / durationMs;
        return value <= 0 ? 0 : value >= 1 ? 1 : value;
    }

    /// <summary>Кривая ускорения. Spring может давать лёгкий перелёт (&gt;1) — это и есть «пружина».</summary>
    public static double Ease(double t)
    {
        if (!Enabled)
            return 1;
        t = Math.Clamp(t, 0, 1);
        return Style switch
        {
            MotionStyle.Spring => Spring(t),
            MotionStyle.Fast => 1 - Math.Pow(1 - t, 4),
            _ => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2
        };
    }

    private static double Spring(double t)
    {
        if (t <= 0)
            return 0;
        if (t >= 1)
            return 1;
        // Затухающая пружина: лёгкий перелёт в начале, спокойное приземление в конце.
        var raw = 1 - Math.Pow(2, -10 * t) * Math.Cos(t * Math.PI * 4);
        return 1 + (raw - 1) * Intensity;
    }

    public static int Lerp(int from, int to, double t) =>
        (int)Math.Round(from + (to - from) * Math.Clamp(t, 0, 1));

    public static double Lerp(double from, double to, double t) =>
        from + (to - from) * Math.Clamp(t, 0, 1);

    public static Color Blend(Color from, Color to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (int)(from.A + (to.A - from.A) * t),
            (int)(from.R + (to.R - from.R) * t),
            (int)(from.G + (to.G - from.G) * t),
            (int)(from.B + (to.B - from.B) * t));
    }
}
