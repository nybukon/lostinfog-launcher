using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace ProjectLauncher.Services;

/// <summary>
/// Экран ожидания сервера Lostinfog.
///
/// Показывает плавную карточку с обратным отсчётом и кольцом прогресса, параллельно
/// пингует TCP-порт сервера. Все анимации считаются по реальному времени (Stopwatch),
/// поэтому не зависят от частоты кадров и не подвешивают UI-поток. Сетевые проверки
/// идут в фоне и отменяются при закрытии окна.
///
/// Результат диалога:
///   OK      — сервер ответил, можно запускать игру;
///   Ignore  — время вышло, сервер не поднялся (лаунчер решает, что делать дальше);
///   Cancel  — пользователь отменил ожидание.
/// </summary>
internal sealed class WaitingScreen : Form
{
    private static readonly Color BackgroundColor = Color.FromArgb(15, 21, 18);
    private static readonly Color PanelColor = Color.FromArgb(25, 35, 29);
    private static readonly Color TextColor = Color.FromArgb(237, 242, 235);
    private static readonly Color MutedColor = Color.FromArgb(161, 177, 164);
    private static readonly Color AccentColor = Color.FromArgb(118, 197, 126);

    private const int CardWidth = 380;
    private const int CardHeight = 190;

    private readonly string _host;
    private readonly int _port;
    private readonly int _countdownTotal;
    private readonly Action _onServerOnline;
    private readonly Action _onTriggerSent;
    private readonly AppearanceConfig _appearance;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer _frameTimer;
    private CancellationTokenSource? _pingCts;

    private readonly Panel _card = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly Label _secondsLabel = new();
    private readonly Label _statusLabel = new();
    private readonly Label _countdownLabel = new();
    private readonly Button _cancelButton = new();

    private Color _cardColor;
    private int _cardTopBase;
    private int _secondsLeft;
    private long _countdownStartMs;
    private long _openStartMs;
    private long _closeStartMs;
    private long _statusPulseStart = -1;
    private bool _triggerSent;
    private bool _connected;
    private bool _timedOut;
    private bool _closing;
    private DialogResult _closeResult = DialogResult.Cancel;

    public WaitingScreen(string host, int port, int countdownSeconds,
        Action onServerOnline, Action onTriggerSent)
    {
        _host = host;
        _port = port;
        _countdownTotal = Math.Max(1, countdownSeconds);
        _secondsLeft = _countdownTotal;
        _onServerOnline = onServerOnline;
        _onTriggerSent = onTriggerSent;
        _appearance = AppearanceConfig.Load();
        Motion.Configure(_appearance.AnimationStyle, _appearance.AnimationSpeed, _appearance.AnimationIntensity);
        SoundHelper.Configure(_appearance.UiSoundEnabled, _appearance.UiVolume);
        _cardColor = PanelColor;

        Text = Localization.T("wait.title");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(560, 420);
        Size = new Size(640, 460);
        BackColor = BackgroundColor;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10.5f);
        DoubleBuffered = true;
        KeyPreview = true;
        ShowInTaskbar = false;

        _titleLabel.Text = Localization.T("wait.title");
        _titleLabel.Font = new Font("Segoe UI", 20, FontStyle.Bold);
        _titleLabel.ForeColor = TextColor;
        _titleLabel.AutoSize = false;
        _titleLabel.TextAlign = ContentAlignment.MiddleCenter;

        _subtitleLabel.Text = Localization.T("wait.subtitle");
        _subtitleLabel.Font = new Font("Segoe UI", 11);
        _subtitleLabel.ForeColor = MutedColor;
        _subtitleLabel.AutoSize = false;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleCenter;

        _card.BackColor = Color.Transparent;
        _card.Size = new Size(CardWidth, CardHeight);
        _card.Paint += Card_Paint;
        EnableDoubleBuffering(_card);

        _secondsLabel.Text = _secondsLeft.ToString();
        _secondsLabel.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        _secondsLabel.ForeColor = TextColor;
        _secondsLabel.AutoSize = false;
        _secondsLabel.Size = new Size(64, 64);
        _secondsLabel.TextAlign = ContentAlignment.MiddleCenter;
        _secondsLabel.BackColor = Color.Transparent;
        _secondsLabel.Location = new Point((CardWidth - 64) / 2, 12);

        _statusLabel.Text = Localization.T("wait.checking");
        _statusLabel.Font = new Font("Segoe UI", 10);
        _statusLabel.ForeColor = MutedColor;
        _statusLabel.AutoSize = false;
        _statusLabel.Size = new Size(CardWidth - 40, 24);
        _statusLabel.TextAlign = ContentAlignment.MiddleCenter;
        _statusLabel.BackColor = Color.Transparent;
        _statusLabel.Location = new Point(20, 86);

        _countdownLabel.Text = Localization.T("wait.countdown", _secondsLeft);
        _countdownLabel.Font = new Font("Segoe UI", 9);
        _countdownLabel.ForeColor = MutedColor;
        _countdownLabel.AutoSize = false;
        _countdownLabel.Size = new Size(CardWidth - 40, 22);
        _countdownLabel.TextAlign = ContentAlignment.MiddleCenter;
        _countdownLabel.BackColor = Color.Transparent;
        _countdownLabel.Location = new Point(20, 116);

        _card.Controls.Add(_secondsLabel);
        _card.Controls.Add(_statusLabel);
        _card.Controls.Add(_countdownLabel);

        _cancelButton.Text = Localization.T("wait.cancel");
        _cancelButton.Size = new Size(130, 36);
        _cancelButton.BackColor = AccentColor;
        _cancelButton.ForeColor = Color.FromArgb(12, 22, 15);
        _cancelButton.FlatStyle = FlatStyle.Flat;
        _cancelButton.FlatAppearance.BorderSize = 0;
        _cancelButton.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _cancelButton.Cursor = Cursors.Hand;
        _cancelButton.Click += (_, _) => BeginClose(DialogResult.Cancel);

        Controls.Add(_titleLabel);
        Controls.Add(_subtitleLabel);
        Controls.Add(_card);
        Controls.Add(_cancelButton);

        _frameTimer = new System.Windows.Forms.Timer { Interval = Motion.Enabled ? 16 : 200 };
        _frameTimer.Tick += (_, _) => TickFrame();

        Resize += (_, _) => LayoutVisuals();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                BeginClose(DialogResult.Cancel);
        };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutVisuals();
        _countdownStartMs = _clock.ElapsedMilliseconds;
        _openStartMs = _countdownStartMs;
        if (!Motion.Enabled)
        {
            _card.Top = _cardTopBase;
        }
        else
            _card.Top = _cardTopBase + 18;

        _frameTimer.Start();

        _pingCts = new CancellationTokenSource();
        _ = PingLoopAsync(_pingCts.Token);
    }

    private void LayoutVisuals()
    {
        if (IsDisposed)
            return;
        var width = ClientSize.Width;
        var height = ClientSize.Height;

        _card.Size = new Size(CardWidth, CardHeight);
        _cardTopBase = (height - CardHeight) / 2 + 6;
        _card.Location = new Point((width - CardWidth) / 2, _cardTopBase);

        _titleLabel.Bounds = new Rectangle(0, _cardTopBase - 96, width, 40);
        _subtitleLabel.Bounds = new Rectangle(0, _cardTopBase - 54, width, 28);
        _cancelButton.Location = new Point((width - _cancelButton.Width) / 2, _cardTopBase + CardHeight + 28);

        ApplyRoundedRegion(_card, _appearance.PanelRoundness);
        _card.Invalidate();
    }

    private void TickFrame()
    {
        if (IsDisposed)
            return;
        var now = _clock.ElapsedMilliseconds;

        if (_closing)
        {
            var closeProgress = Motion.Progress(_closeStartMs, Motion.Duration(190));
            var closeEase = Math.Clamp(Motion.Ease(closeProgress), 0, 1);
            _card.Top = _cardTopBase + (int)(16 * closeEase);
            if (closeProgress >= 1)
                FinishClose();
            return;
        }

        // Карточка мягко выезжает снизу, не меняя непрозрачность окна.
        var openProgress = Motion.Progress(_openStartMs, Motion.Duration(340));
        var openEase = Math.Clamp(Motion.Ease(openProgress), 0, 1);
        _card.Top = _cardTopBase + (int)(18 * (1 - openEase));
        if (openProgress >= 1)
            _card.Top = _cardTopBase;

        if (!_connected)
        {
            var elapsed = (int)((now - _countdownStartMs) / 1000);
            var left = Math.Max(0, _countdownTotal - elapsed);
            if (left != _secondsLeft)
            {
                _secondsLeft = left;
                UpdateCountdownText();
            }
            if (left <= 0 && !_timedOut)
                OnTimedOut();
        }

        if (_statusPulseStart >= 0)
        {
            var pulseProgress = Motion.Progress(_statusPulseStart, Motion.Duration(420));
            var pulseEase = Math.Clamp(Motion.Ease(pulseProgress), 0, 1);
            _statusLabel.ForeColor = Motion.Blend(AccentColor, MutedColor, pulseEase);
            if (pulseProgress >= 1)
                _statusPulseStart = -1;
        }

        // Кольцо и бегущая точка перерисовываются только когда анимации включены.
        if (Motion.Enabled)
            _card.Invalidate();
    }

    private async Task PingLoopAsync(CancellationToken token)
    {
        var firstAttempt = true;
        try
        {
            while (!token.IsCancellationRequested && !_connected)
            {
                var online = await ServerStartService.IsOnlineAsync(_host, _port).ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return;
                if (online)
                {
                    RunOnUi(HandleServerOnline);
                    return;
                }

                // Сервер спит — один раз просим Discord-бота/FalixNodes поднять его.
                if (!_triggerSent)
                {
                    _triggerSent = true;
                    RunOnUi(() =>
                    {
                        try
                        {
                            _onTriggerSent();
                        }
                        catch
                        {
                            // Триггер — дополнительный канал; ожидание продолжается.
                        }
                    });
                }

                var key = firstAttempt ? "wait.pinging" : "wait.offline";
                firstAttempt = false;
                RunOnUi(() =>
                {
                    if (!_connected && !_timedOut)
                        SetStatus(Localization.T(key));
                });

                await Task.Delay(3000, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Окно закрыли — это нормальный путь завершения.
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or InvalidOperationException)
        {
            RunOnUi(() =>
            {
                if (!_connected && !_timedOut)
                    SetStatus(Localization.T("wait.failed"));
            });
        }
    }

    private void HandleServerOnline()
    {
        if (_connected || _closing)
            return;
        _connected = true;
        SetStatus(Localization.T("wait.online"), highlight: true);
        SoundHelper.PlayClick();
        try
        {
            _onServerOnline();
        }
        catch
        {
            // Запуск игры обрабатывает вызывающая сторона; экран не должен падать.
        }
        _ = CloseSoonAsync(DialogResult.OK, 420);
    }

    private void OnTimedOut()
    {
        _timedOut = true;
        SetStatus(Localization.T("wait.failed"), highlight: true);
        _ = CloseSoonAsync(DialogResult.Ignore, 900);
    }

    private async Task CloseSoonAsync(DialogResult result, int delayMs)
    {
        try
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        RunOnUi(() =>
        {
            if (!_closing)
                BeginClose(result);
        });
    }

    private void UpdateCountdownText()
    {
        _secondsLabel.Text = _secondsLeft.ToString();
        _countdownLabel.Text = Localization.T("wait.countdown", _secondsLeft);
        _card.Invalidate();
    }

    private void SetStatus(string text, bool highlight = false)
    {
        if (_statusLabel.Text != text)
            _statusLabel.Text = text;
        if (highlight)
            _statusPulseStart = _clock.ElapsedMilliseconds;
        _card.Invalidate();
    }

    private void BeginClose(DialogResult result)
    {
        if (_closing)
            return;
        _closing = true;
        _closeResult = result;
        _closeStartMs = _clock.ElapsedMilliseconds;
        _cancelButton.Enabled = false;
        _pingCts?.Cancel();
        if (!Motion.Enabled)
            FinishClose();
    }

    private void FinishClose()
    {
        _frameTimer.Stop();
        try
        {
            DialogResult = _closeResult;
        }
        catch (InvalidOperationException)
        {
            // Форма могла быть уже закрыта пользователем.
        }
        Close();
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // Окно закрылось между проверкой и вызовом.
            }
            return;
        }
        action();
    }

    private void Card_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new Rectangle(0, 0, _card.Width - 1, _card.Height - 1);
        var radius = (int)Math.Clamp(_appearance.PanelRoundness, 0, Math.Min(rect.Width, rect.Height) / 2);
        using var path = RoundedRect(rect, radius);
        using (var brush = new LinearGradientBrush(rect, Motion.Blend(_cardColor, Color.White, 0.04), _cardColor, 90f))
            g.FillPath(brush, path);
        using (var border = new Pen(Color.FromArgb(46, AccentColor), 1f))
            g.DrawPath(border, path);

        var ringSize = 64;
        var ring = new Rectangle((_card.Width - ringSize) / 2, 12, ringSize, ringSize);
        using (var track = new Pen(Color.FromArgb(38, AccentColor), 4f))
            g.DrawEllipse(track, ring);

        var fraction = _countdownTotal <= 0 ? 1.0 : Math.Clamp(_secondsLeft / (double)_countdownTotal, 0, 1);
        if (fraction > 0.001)
        {
            using var arc = new Pen(AccentColor, 4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(arc, ring, -90f, (float)(360 * fraction));
        }

        if (Motion.Enabled && !_closing)
        {
            var angle = _clock.ElapsedMilliseconds * 0.25 % 360.0;
            var radians = angle * Math.PI / 180.0;
            var cx = ring.X + ring.Width / 2.0;
            var cy = ring.Y + ring.Height / 2.0;
            var radiusDot = ring.Width / 2.0;
            var x = (float)(cx + Math.Cos(radians) * radiusDot);
            var y = (float)(cy + Math.Sin(radians) * radiusDot);
            using var dot = new SolidBrush(Color.FromArgb(210, AccentColor));
            g.FillEllipse(dot, x - 2.5f, y - 2.5f, 5f, 5f);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }
        var diameter = radius * 2;
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void ApplyRoundedRegion(Control control, double roundness)
    {
        try
        {
            var radius = (int)Math.Clamp(roundness, 0, Math.Min(control.Width, control.Height) / 2);
            var old = control.Region;
            if (radius <= 0)
            {
                control.Region = null;
            }
            else
            {
                using var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius);
                control.Region = new Region(path);
            }
            old?.Dispose();
        }
        catch
        {
            // Скругление — косметика; при любой ошибке остаётся обычный прямоугольник.
        }
    }

    private static void EnableDoubleBuffering(Control control) =>
        typeof(Control)
            .GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(control, true);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _pingCts?.Cancel();
        _frameTimer.Stop();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _frameTimer.Stop();
            _frameTimer.Dispose();
            _pingCts?.Cancel();
            _pingCts?.Dispose();
            _pingCts = null;
        }
        base.Dispose(disposing);
    }
}
