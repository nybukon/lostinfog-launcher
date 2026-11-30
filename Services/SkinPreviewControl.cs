using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WRect = System.Windows.Rect;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;

namespace ProjectLauncher.Services;

/// <summary>
/// Интерактивное 3D-превью скина игрока Minecraft (п.7 ТЗ).
///
/// Управляющие возможности:
///   - вращение мышью (drag) по горизонтали (Y) и ограниченный наклон по вертикали (X);
///   - лёгкий доворот корпуса за курсором, когда мышь просто двигается над контролом;
///   - «дыхание» в простое: слабое вертикальное покачивание и медленное вращение.
///
/// Реализовано как обычный WinForms-контрол: 3D-сцена живёт в WPF Viewport3D,
/// размещённом в ElementHost. Скин загружается как PNG 64x64 (или устаревший 64x32).
/// </summary>
internal sealed class SkinPreviewControl : System.Windows.Forms.UserControl
{
    // Один общий HTTP-клиент: не создаём соединения на каждый запрос.
    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>Прямоугольники UV-атласа кожи (в пикселях исходного PNG).</summary>
    private readonly struct BoxFaces
    {
        public readonly WRect Front, Right, Back, Left, Top, Bottom;

        public BoxFaces(WRect front, WRect right, WRect back, WRect left, WRect top, WRect bottom)
        {
            Front = front;
            Right = right;
            Back = back;
            Left = left;
            Top = top;
            Bottom = bottom;
        }
    }

    // Классическая раскладка шкура 64x64: каждая грань = часть атласа.
    private static readonly BoxFaces HeadFaces =
        new(R(8, 8, 8, 8), R(0, 8, 8, 8), R(24, 8, 8, 8), R(16, 8, 8, 8), R(8, 0, 8, 8), R(16, 0, 8, 8));
    private static readonly BoxFaces BodyFaces =
        new(R(20, 20, 8, 12), R(16, 20, 4, 12), R(32, 20, 8, 12), R(28, 20, 4, 12), R(20, 16, 8, 4), R(28, 16, 8, 4));
    private static readonly BoxFaces RightArmFaces =
        new(R(44, 20, 4, 12), R(40, 20, 4, 12), R(52, 20, 4, 12), R(48, 20, 4, 12), R(44, 16, 4, 4), R(48, 16, 4, 4));
    private static readonly BoxFaces LeftArmFaces =
        new(R(36, 52, 4, 12), R(32, 52, 4, 12), R(44, 52, 4, 12), R(40, 52, 4, 12), R(36, 48, 4, 4), R(40, 48, 4, 4));
    private static readonly BoxFaces RightLegFaces =
        new(R(4, 20, 4, 12), R(0, 20, 4, 12), R(12, 20, 4, 12), R(8, 20, 4, 12), R(4, 16, 4, 4), R(8, 16, 4, 4));
    private static readonly BoxFaces LeftLegFaces =
        new(R(20, 52, 4, 12), R(16, 52, 4, 12), R(28, 52, 4, 12), R(24, 52, 4, 12), R(20, 48, 4, 4), R(24, 48, 4, 4));

    private readonly ModelVisual3D _modelVisual = new();
    private readonly RotateTransform3D _yawTransform;
    private readonly RotateTransform3D _pitchTransform;
    private readonly RotateTransform3D _cursorTransform;
    private readonly RotateTransform3D _wobbleTransform;
    private readonly TranslateTransform3D _bob = new();
    private readonly DispatcherTimer _timer;
    private readonly Grid _previewRoot;
    private readonly Viewport3D _viewport;
    private readonly ElementHost _elementHost;

    private BitmapSource _skin;
    private int _skinWidth;
    private int _skinHeight;

    private bool _dragging;
    private int _lastMouseX;
    private int _lastMouseY;
    private double _time;

    public SkinPreviewControl()
    {
        // Прозрачный фон и двойная буферизация — сцена не «мигает».
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint, true);
        BackColor = System.Drawing.Color.Transparent;

        // Сразу строим встроенный скин, чтобы контрол был не пустым.
        _skin = BuildDefaultSkin();
        _skinWidth = _skin.PixelWidth;
        _skinHeight = _skin.PixelHeight;

        _yawTransform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), -25), 0, 16, 0);
        _pitchTransform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0), 0, 16, 0);
        _cursorTransform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), 0, 16, 0);
        _wobbleTransform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), 0, 16, 0);

        _viewport = new Viewport3D
        {
            // Перспективная камера кадрирует фигуру высотой ~32 единицы.
            Camera = new PerspectiveCamera(new Point3D(0, 17, 62), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 40)
        };

        // Освещение: подсветка + несколько направленных источников, чтобы модель
        // была читаемой при любом угле поворота.
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(MediaColor.FromRgb(0x88, 0x88, 0x88)));
        lights.Children.Add(new DirectionalLight(MediaColor.FromRgb(0xD0, 0xD0, 0xD0), new Vector3D(-0.4, -0.6, -1)));
        lights.Children.Add(new DirectionalLight(MediaColor.FromRgb(0x80, 0x80, 0x80), new Vector3D(0.6, -0.2, 1)));
        lights.Children.Add(new DirectionalLight(MediaColor.FromRgb(0x50, 0x50, 0x50), new Vector3D(0, 0.6, 0)));
        _viewport.Children.Add(new ModelVisual3D { Content = lights });

        _viewport.Children.Add(_modelVisual);
        RebuildModel();

        _previewRoot = new Grid { Background = MediaBrushes.Transparent };
        _previewRoot.Children.Add(_viewport);

        _elementHost = new ElementHost
        {
            Dock = DockStyle.Fill,
            BackColor = System.Drawing.Color.Transparent,
            Child = _previewRoot
        };
        Controls.Add(_elementHost);

        // «Дыхание» в простое: вертикальное подпрыгивание и медленное покачивание.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    /// <summary>Подгоняет непрозрачный фон WPF-хоста к теме лаунчера.</summary>
    public void SetBackdropColor(System.Drawing.Color color)
    {
        var brush = new SolidColorBrush(MediaColor.FromRgb(color.R, color.G, color.B));
        _previewRoot.Background = brush;
        _elementHost.BackColor = color;
    }

    /// <summary>Загружает скин из PNG-потока (64x64 или 64x32). При ошибке остаётся текущий скин.</summary>
    public void SetSkinFromStream(Stream pngStream)
    {
        if (pngStream == null)
            return;

        try
        {
            var frame = DecodePng(pngStream);
            ApplySkinOnUiThread(frame);
        }
        catch
        {
            // Некорректный файл — оставляем прежний скин.
        }
    }

    /// <summary>
    /// Скачивает скин по нику с mc-heads.net и применяет его.
    /// Любая ошибка сети/формата проглатывается: остаётся текущий или встроенный скин.
    /// </summary>
    public async Task LoadSkinByNickAsync(string nickname, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(nickname))
            return;

        try
        {
            var url = "https://mc-heads.net/skin/" + Uri.EscapeDataString(nickname.Trim());
            var bytes = await Http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);

            BitmapSource frame;
            using (var ms = new MemoryStream(bytes))
                frame = DecodePng(ms);

            ApplySkinOnUiThread(frame);
        }
        catch
        {
            // Сеть недоступна / нет такого игрока — ничего не меняем.
        }
    }

    /// <summary>Сбрасывает поворот к значению по умолчанию.</summary>
    public void ResetView()
    {
        SetYaw(-25);
        SetPitch(0);
        _cursorTransform.Rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
    }

    protected override void OnMouseDown(System.Windows.Forms.MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == System.Windows.Forms.MouseButtons.Left)
        {
            _dragging = true;
            _lastMouseX = e.X;
            _lastMouseY = e.Y;
            Capture = true;
        }
    }

    protected override void OnMouseMove(System.Windows.Forms.MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_dragging)
        {
            var dx = e.X - _lastMouseX;
            var dy = e.Y - _lastMouseY;
            _lastMouseX = e.X;
            _lastMouseY = e.Y;

            SetYaw(CurrentYaw + dx * 0.6);
            SetPitch(Math.Clamp(CurrentPitch + dy * 0.4, -35, 35));
        }
        else if (Width > 0)
        {
            // Лёгкий доворот корпуса за курсором (без удержания кнопки).
            var rel = e.X / (double)Width - 0.5; // -0.5 .. 0.5
            _cursorTransform.Rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), rel * 12);
        }
    }

    protected override void OnMouseUp(System.Windows.Forms.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == System.Windows.Forms.MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Tick -= OnTick;
        }

        base.Dispose(disposing);
    }

    private double CurrentYaw => ((AxisAngleRotation3D)_yawTransform.Rotation).Angle;

    private double CurrentPitch => ((AxisAngleRotation3D)_pitchTransform.Rotation).Angle;

    private void SetYaw(double angle) =>
        _yawTransform.Rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), angle);

    private void SetPitch(double angle) =>
        _pitchTransform.Rotation = new AxisAngleRotation3D(new Vector3D(1, 0, 0), angle);

    private void OnTick(object? sender, EventArgs e)
    {
        _time += 0.05;

        // Плавное «дыхание»: ±0.15 единицы по вертикали.
        _bob.OffsetY = Math.Sin(_time * 2.0) * 0.15;

        // Очень медленное покачивание вокруг вертикали.
        _wobbleTransform.Rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), Math.Sin(_time * 0.5) * 2.0);
    }

    /// <summary>Применяет декодированный скин и пересобирает геометрию (только UI-поток).</summary>
    private void ApplySkin(BitmapSource frame)
    {
        _skin = frame;
        _skinWidth = frame.PixelWidth;
        _skinHeight = frame.PixelHeight;
        RebuildModel();
    }

    private void ApplySkinOnUiThread(BitmapSource frame)
    {
        try
        {
            if (IsDisposed)
                return;

            if (IsHandleCreated && InvokeRequired)
                BeginInvoke(new Action(() => ApplySkin(frame)));
            else
                ApplySkin(frame);
        }
        catch
        {
            // Контрол уже уничтожен — игнорируем.
        }
    }

    /// <summary>Собирает фигуру из шести блоков и навешивает общий трансформ.</summary>
    private void RebuildModel()
    {
        var oldFormat = _skinHeight <= 32; // устаревший скин: левые конечности зеркалятся к правым
        var leftArm = oldFormat ? RightArmFaces : LeftArmFaces;
        var leftLeg = oldFormat ? RightLegFaces : LeftLegFaces;

        var root = new Model3DGroup();
        root.Children.Add(CreateBox(new Point3D(0, 28, 0), 8, 8, 8, HeadFaces));
        root.Children.Add(CreateBox(new Point3D(0, 18, 0), 8, 12, 4, BodyFaces));
        // Руки/ноги чуть отодвинуты наружу, чтобы совпадающие грани не «мерцали».
        root.Children.Add(CreateBox(new Point3D(6.05, 18, 0), 4, 12, 4, RightArmFaces));
        root.Children.Add(CreateBox(new Point3D(-6.05, 18, 0), 4, 12, 4, leftArm));
        root.Children.Add(CreateBox(new Point3D(2.05, 6, 0), 4, 12, 4, RightLegFaces));
        root.Children.Add(CreateBox(new Point3D(-2.05, 6, 0), 4, 12, 4, leftLeg));

        // Порядок: наклон → поворот мышью → доворот за курсором → покачивание → «дыхание».
        var transform = new Transform3DGroup();
        transform.Children.Add(_pitchTransform);
        transform.Children.Add(_yawTransform);
        transform.Children.Add(_cursorTransform);
        transform.Children.Add(_wobbleTransform);
        transform.Children.Add(_bob);
        root.Transform = transform;

        _modelVisual.Content = root;
    }

    /// <summary>Строит параллелепипед с раздельной текстурой каждой грани.</summary>
    private Model3DGroup CreateBox(Point3D center, double sizeX, double sizeY, double sizeZ, BoxFaces faces)
    {
        var group = new Model3DGroup();

        var hx = sizeX / 2.0;
        var hy = sizeY / 2.0;
        var hz = sizeZ / 2.0;
        var x0 = center.X - hx;
        var x1 = center.X + hx;
        var y0 = center.Y - hy;
        var y1 = center.Y + hy;
        var z0 = center.Z - hz;
        var z1 = center.Z + hz;

        // Порядок углов: низ-лево, низ-право, верх-право, верх-лево (снаружи).
        group.Children.Add(CreateFace(faces.Front,
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1)));
        group.Children.Add(CreateFace(faces.Back,
            new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0)));
        group.Children.Add(CreateFace(faces.Right,
            new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1)));
        group.Children.Add(CreateFace(faces.Left,
            new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0)));
        group.Children.Add(CreateFace(faces.Top,
            new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0)));
        group.Children.Add(CreateFace(faces.Bottom,
            new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1)));

        return group;
    }

    /// <summary>Создаёт одну грань: меш с UV из прямоугольника атласа и ImageBrush над ним.</summary>
    private GeometryModel3D CreateFace(WRect pixelUv, Point3D bottomLeft, Point3D bottomRight, Point3D topRight, Point3D topLeft)
    {
        // Нормируем пиксельный прямоугольник в диапазон 0..1 по реальным размерам скина.
        var u0 = pixelUv.Left / _skinWidth;
        var v0 = pixelUv.Top / _skinHeight;
        var u1 = pixelUv.Right / _skinWidth;
        var v1 = pixelUv.Bottom / _skinHeight;

        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection { bottomLeft, bottomRight, topRight, topLeft },
            TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 },
            // V=0 — верх изображения (как в Minecraft): верхние углы берут v0.
            TextureCoordinates = new PointCollection { new(u0, v1), new(u1, v1), new(u1, v0), new(u0, v0) }
        };

        // UV-координаты меша уже выбирают нужную грань из атласа скина.
        // Не задаём тот же прямоугольник повторно как Viewport ImageBrush:
        // двойное преобразование вызывало повторяющуюся/растянутую текстуру.
        var brush = new ImageBrush(_skin)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };

        return new GeometryModel3D(mesh, new DiffuseMaterial(brush));
    }

    /// <summary>Декодирует PNG в замороженный BitmapSource (поток можно закрыть сразу).</summary>
    private static BitmapSource DecodePng(Stream stream)
    {
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        if (frame.CanFreeze)
            frame.Freeze();
        return frame;
    }

    /// <summary>Процедурный «стивовский» скин 64x64 — виден, пока не задан настоящий.</summary>
    private static BitmapSource BuildDefaultSkin()
    {
        const int size = 64;
        var px = new byte[size * size * 4];

        var skin = C(226, 178, 140);
        var shirt = C(0, 153, 153);
        var pants = C(54, 54, 150);
        var hair = C(46, 32, 24);
        var white = C(240, 240, 240);
        var eye = C(60, 60, 140);

        FillRect(px, size, 0, 0, size, size, skin);

        FillRect(px, size, 8, 0, 8, 8, hair);   // верх головы
        FillRect(px, size, 24, 8, 8, 8, hair);  // затылок
        FillRect(px, size, 8, 8, 8, 2, hair);   // чёлка
        SetPixel(px, size, 10, 12, white);      // глаза
        SetPixel(px, size, 11, 12, eye);
        SetPixel(px, size, 13, 12, white);
        SetPixel(px, size, 14, 12, eye);

        FillRect(px, size, 16, 16, 24, 16, shirt); // корпус
        FillRect(px, size, 40, 16, 16, 16, skin);  // правая рука
        FillRect(px, size, 0, 16, 16, 16, pants);  // правая нога
        FillRect(px, size, 32, 48, 16, 16, skin);  // левая рука
        FillRect(px, size, 16, 48, 16, 16, pants); // левая нога

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LostinfogLauncher/1.0");
        return client;
    }

    /// <summary>Цвет BGRA (порядок байтов BitmapSource Bgra32).</summary>
    private static byte[] C(byte r, byte g, byte b) => new[] { b, g, r, (byte)255 };

    private static void FillRect(byte[] px, int stride, int x, int y, int w, int h, byte[] color)
    {
        for (var yy = y; yy < y + h; yy++)
        {
            for (var xx = x; xx < x + w; xx++)
            {
                var i = (yy * stride + xx) * 4;
                px[i] = color[0];
                px[i + 1] = color[1];
                px[i + 2] = color[2];
                px[i + 3] = color[3];
            }
        }
    }

    private static void SetPixel(byte[] px, int stride, int x, int y, byte[] color)
    {
        var i = (y * stride + x) * 4;
        px[i] = color[0];
        px[i + 1] = color[1];
        px[i + 2] = color[2];
        px[i + 3] = color[3];
    }

    private static WRect R(double x, double y, double w, double h) => new(x, y, w, h);
}
