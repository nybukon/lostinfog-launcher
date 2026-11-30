using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ProjectLauncher.Services;

/// <summary>Тип всплывающего уведомления (задаёт цвет акцентной полосы).</summary>
internal enum ToastKind
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>
/// Плашка-уведомление в правом нижнем углу окна лаунчера: мягко выезжает справа,
/// висит ~3 секунды с полоской-таймером, затем уезжает и удаляется.
/// Заменяет системные окна MessageBox для ошибок, сохранений и завершения загрузки.
/// </summary>
internal sealed class Toast : Panel
{
    private const int LifetimeMs = 3000;
    private const int SlideMs = 200;
    private const int ToastWidth = 380;
    private const int ToastHeight = 68;
    private const double StepMs = 15.0;
    private const int MarginPx = 22;

    private readonly System.Windows.Forms.Timer _timer;
    private readonly Color _accent;
    private readonly Color _surface;
    private readonly Color _border;
    private readonly Color _textColor;
    private readonly Color _mutedColor;
    private readonly string _caption;
    private readonly string _message;
    private readonly int _restX;

    private double _elapsedMs;
    private bool _leaving;
    private double _leaveMs;

    private Toast(string caption, string message, ToastKind kind, ThemePreset theme,
        Size hostSize, int slot)
    {
        _caption = string.IsNullOrWhiteSpace(caption) ? "Lostinfog" : caption;
        _message = message;
        _accent = kind switch
        {
            ToastKind.Success => Color.FromArgb(96, 196, 122),
            ToastKind.Warning => Color.FromArgb(226, 176, 74),
            ToastKind.Error => Color.FromArgb(224, 84, 84),
            _ => theme.Accent
        };
        _surface = theme.Panel;
        _border = Blend(theme.Panel, _accent, 0.6);
        _textColor = theme.Text;
        _mutedColor = Blend(theme.Text, theme.Panel, 0.4);

        Size = new Size(ToastWidth, ToastHeight);
        BackColor = _surface;
        TabStop = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;

        _restX = Math.Max(MarginPx, hostSize.Width - ToastWidth - MarginPx);
        var restY = Math.Max(MarginPx, hostSize.Height - ToastHeight - MarginPx - slot * (ToastHeight + 10));
        Location = new Point(hostSize.Width + 12, restY);

        _timer = new System.Windows.Forms.Timer { Interval = (int)StepMs };
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    /// <summary>Показывает уведомление поверх окна лаунчера (правый нижний угол).</summary>
    public static void Show(Form host, string caption, string message, ToastKind kind, ThemePreset theme)
    {
        if (host.IsDisposed || !host.IsHandleCreated)
            return;
        var slot = host.Controls.OfType<Toast>().Count();
        var toast = new Toast(caption, message, kind, theme, host.ClientSize, slot);
        host.Controls.Add(toast);
        toast.BringToFront();
    }

    private void OnTick()
    {
        if (!_leaving)
        {
            _elapsedMs += StepMs;
            var slide = Math.Min(1.0, _elapsedMs / SlideMs);
            var eased = 1 - Math.Pow(1 - slide, 3);
            var hidden = _restX + ToastWidth + 24;
            Left = (int)Math.Round(hidden + (_restX - hidden) * eased);
            if (_elapsedMs >= SlideMs + LifetimeMs)
                _leaving = true;
        }
        else
        {
            _leaveMs += StepMs;
            var slide = Math.Min(1.0, _leaveMs / SlideMs);
            var eased = slide * slide;
            var hidden = _restX + ToastWidth + 24;
            Left = (int)Math.Round(_restX + (hidden - _restX) * eased);
            if (_leaveMs >= SlideMs)
            {
                _timer.Stop();
                _timer.Dispose();
                Parent?.Controls.Remove(this);
                Dispose();
                return;
            }
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = RoundedPath(rect, 14))
        using (var brush = new SolidBrush(_surface))
            g.FillPath(brush, path);
        using (var path = RoundedPath(rect, 14))
        using (var pen = new Pen(_border, 1.4f))
            g.DrawPath(pen, path);
        using (var brush = new SolidBrush(_accent))
            g.FillRectangle(brush, 0, 10, 4, Height - 20);

        using (var font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
        using (var brush = new SolidBrush(_accent))
            g.DrawString(_caption, font, brush, 18, 11);
        using (var font = new Font("Segoe UI", 9.5f, FontStyle.Regular))
        using (var brush = new SolidBrush(_textColor))
        using (var format = new StringFormat
               {
                   Trimming = StringTrimming.EllipsisCharacter,
                   FormatFlags = StringFormatFlags.NoWrap
               })
            g.DrawString(_message, font, brush, new RectangleF(18, 33, Width - 34, 24), format);

        var progress = _leaving ? 1.0 : Math.Clamp(_elapsedMs / LifetimeMs, 0, 1);
        var barWidth = (int)((Width - 28) * (1 - progress));
        if (barWidth > 0)
        {
            using var brush = new SolidBrush(_accent);
            g.FillRectangle(brush, 14, Height - 6, barWidth, 3);
        }

        // Тонкая подпись-разделитель, чтобы плашка не выглядела пустой снизу.
        using (var pen = new Pen(_mutedColor, 1f))
            g.DrawLine(pen, 14, Height - 10, Width - 14, Height - 10);
    }

    private static GraphicsPath RoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(from.R + (to.R - from.R) * amount),
            (int)(from.G + (to.G - from.G) * amount),
            (int)(from.B + (to.B - from.B) * amount));
    }
}
