using System.Text;

namespace ProjectLauncher.Services;

/// <summary>Типы звуков интерфейса.</summary>
internal enum UiSound
{
    Click,
    Hover,
    Success,
    Error,
    Notify,
    Launch,
    Stop
}

/// <summary>
/// Микро-звуковой движок UI. Все звуки синтезируются в памяти при первом обращении:
/// никаких внешних файлов, проигрывателей и лишней нагрузки на диск.
///
/// - громкость регулируется (0 — выключено), применяется до синтеза;
/// - у каждого звука несколько вариантов высоты тона, чтобы серия кликов не звучала
///   механически одинаково;
/// - анти-наложение: один и тот же звук не играет чаще, чем раз в 45 мс, а общий
///   поток ограничен, поэтому клики не «хрипят» и не накладываются друг на друга.
/// </summary>
internal static class SoundHelper
{
    private const int SampleRate = 22050;

    private static readonly Dictionary<UiSound, byte[][]> Waves = new();
    private static readonly object Gate = new();
    private static readonly Dictionary<UiSound, long> LastPlayed = new();
    private static readonly Random Random = new();

    private static int _volume = 70;
    private static bool _enabled = true;

    /// <summary>Громкость 0..100. 0 полностью выключает звук.</summary>
    public static int Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0, 100);
    }

    public static bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>Применяет настройки из appearance.json.</summary>
    public static void Configure(bool enabled, int volume)
    {
        _enabled = enabled;
        Volume = volume;
    }

    /// <summary>Совместимость со старым кодом: короткий клик.</summary>
    public static void PlayClick() => Play(UiSound.Click);

    public static void Play(UiSound sound)
    {
        if (!_enabled || _volume <= 0)
            return;

        var now = Environment.TickCount64;
        lock (Gate)
        {
            if (LastPlayed.TryGetValue(sound, out var last) && now - last < 45)
                return;
            LastPlayed[sound] = now;

            if (!Waves.TryGetValue(sound, out var variants))
            {
                variants = BuildVariants(sound);
                Waves[sound] = variants;
            }
            if (variants.Length == 0)
                return;

            var wave = variants[Random.Next(variants.Length)];
            try
            {
                NativeMethods.PlaySound(wave, IntPtr.Zero,
                    NativeMethods.SND_MEMORY | NativeMethods.SND_ASYNC | NativeMethods.SND_NODEFAULT);
            }
            catch
            {
                // Звук — необязательная часть интерфейса.
            }
        }
    }

    private static byte[][] BuildVariants(UiSound sound)
    {
        // Три варианта высоты тона ±4%: живее, чем один и тот же сэмпл.
        var variants = new byte[3][];
        for (var i = 0; i < variants.Length; i++)
        {
            var detune = 1.0 + (i - 1) * 0.04;
            variants[i] = BuildWave(sound, detune);
        }
        return variants;
    }

    private static byte[] BuildWave(UiSound sound, double detune)
    {
        var gain = _volume / 100.0;
        return sound switch
        {
            UiSound.Click => Synthesize(880 * detune, 880 * detune, 36, 0.30 * gain, Envelope.Soft),
            UiSound.Hover => Synthesize(1320 * detune, 1320 * detune, 22, 0.12 * gain, Envelope.Soft),
            UiSound.Success => Synthesize(660 * detune, 990 * detune, 150, 0.26 * gain, Envelope.Pop),
            UiSound.Error => Synthesize(300 * detune, 180 * detune, 190, 0.28 * gain, Envelope.Soft),
            UiSound.Notify => Synthesize(1040 * detune, 1240 * detune, 110, 0.22 * gain, Envelope.Pop),
            UiSound.Launch => Synthesize(420 * detune, 900 * detune, 240, 0.24 * gain, Envelope.Rise),
            UiSound.Stop => Synthesize(560 * detune, 240 * detune, 200, 0.22 * gain, Envelope.Fall),
            _ => Array.Empty<byte>()
        };
    }

    private enum Envelope
    {
        Soft,
        Pop,
        Rise,
        Fall
    }

    /// <summary>Синтезирует короткий WAV (PCM 16-bit mono) с плавной огибающей.</summary>
    private static byte[] Synthesize(double startHz, double endHz, int durationMs, double amplitude, Envelope envelope)
    {
        var samples = Math.Max(1, SampleRate * durationMs / 1000);
        var pcm = new byte[samples * 2];
        var phase = 0.0;

        for (var i = 0; i < samples; i++)
        {
            var t = i / (double)samples;
            var frequency = startHz + (endHz - startHz) * t;
            phase += 2 * Math.PI * frequency / SampleRate;

            var env = envelope switch
            {
                Envelope.Soft => Math.Sin(Math.PI * Math.Clamp(t, 0, 1)),
                Envelope.Pop => Math.Pow(1 - t, 1.4),
                Envelope.Rise => Math.Pow(t, 0.7) * Math.Pow(1 - t, 0.8),
                Envelope.Fall => Math.Pow(1 - t, 1.8),
                _ => 1 - t
            };
            // Мягкое ограничение, чтобы громкие ноты не клиппили.
            var value = Math.Tanh(Math.Sin(phase) * env * amplitude * 1.6);
            var sample = (short)(value * short.MaxValue * 0.8);
            pcm[i * 2] = (byte)(sample & 0xFF);
            pcm[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        var header = new byte[44];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(header, 0);
        BitConverter.GetBytes(36 + pcm.Length).CopyTo(header, 4);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(header, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(header, 12);
        BitConverter.GetBytes(16).CopyTo(header, 16);
        BitConverter.GetBytes((short)1).CopyTo(header, 20);
        BitConverter.GetBytes((short)1).CopyTo(header, 22);
        BitConverter.GetBytes(SampleRate).CopyTo(header, 24);
        BitConverter.GetBytes(SampleRate * 2).CopyTo(header, 28);
        BitConverter.GetBytes((short)2).CopyTo(header, 32);
        BitConverter.GetBytes((short)16).CopyTo(header, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(header, 36);
        BitConverter.GetBytes(pcm.Length).CopyTo(header, 40);

        var wave = new byte[header.Length + pcm.Length];
        header.CopyTo(wave, 0);
        pcm.CopyTo(wave, header.Length);
        return wave;
    }
}
