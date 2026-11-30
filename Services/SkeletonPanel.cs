using System.Drawing.Drawing2D;

namespace ProjectLauncher.Services;

/// <summary>
/// Переливающиеся заглушки загрузки (skeleton loading, п.15).
/// Пока данные ещё не пришли, рисует набор скруглённых «косточек» с бегущим справа налево
/// бликом (~1.2 c). Прямоугольники задаются в долях (0..1), поэтому панель корректно
/// тянется при изменении размера.
/// </summary>
internal sealed class SkeletonPanel : Control
{
    private readonly List<RectangleF> _blocks = new();
    private float _phase;

    public SkeletonPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        DoubleBuffered = true;
    }

    /// <summary>Базовый цвет «косточек».</summary>
    public Color BaseColor { get; set; } = Color.FromArgb(46, 34, 38);

    /// <summary>Цвет бегущего блика.</summary>
    public Color HighlightColor { get; set; } = Color.FromArgb(92, 66, 72);

    /// <summary>Прозрачность заглушек (0..255) для наложения поверх фона.</summary>
    public int BaseAlpha { get; set; } = 255;

    /// <summary>Задаёт заглушки в долях от размера панели.</summary>
    public void SetBlocks(params RectangleF[] blocks)
    {
        _blocks.Clear();
        _blocks.AddRange(blocks);
        Invalidate();
    }

    /// <summary>Фаза блика 0..1; двигается из общего таймера анимаций.</summary>
    public float Phase
    {
        get => _phase;
        set
        {
            _phase = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_blocks.Count == 0 || Width <= 0 || Height <= 0)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Блик — мягкая диагональная полоса, идущая слева направо за ~1.2 секунды.
        var sweep = (float)(_phase * 1.6 - 0.3);
        var highlightPosition = Math.Clamp(sweep, 0.001f, 0.999f);
        using var highlight = new LinearGradientBrush(
            new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
            Color.FromArgb(0, HighlightColor), Color.FromArgb(0, HighlightColor), 0f);
        var blend = new ColorBlend(3)
        {
            Colors = new[]
            {
                Color.FromArgb(0, HighlightColor),
                Color.FromArgb(BaseAlpha, HighlightColor),
                Color.FromArgb(0, HighlightColor)
            },
            Positions = new[]
            {
                0f,
                highlightPosition,
                1f
            }
        };
        highlight.InterpolationColors = blend;

        using var baseBrush = new SolidBrush(Color.FromArgb(BaseAlpha, BaseColor));
        foreach (var block in _blocks)
        {
            var rect = new RectangleF(block.X * Width, block.Y * Height,
                Math.Max(2f, block.Width * Width), Math.Max(2f, block.Height * Height));
            var radius = Math.Min(8f, rect.Height / 2f);
            using var path = RoundedRect(rect, radius);
            g.FillPath(baseBrush, path);
            g.FillPath(highlight, path);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        if (d <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
