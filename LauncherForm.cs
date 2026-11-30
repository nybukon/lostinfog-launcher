using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ProjectLauncher.Services;

namespace ProjectLauncher;

internal sealed class LauncherForm : Form
{
    private readonly LauncherConfig _config = LauncherConfig.Load();
    private readonly AppearanceConfig _appearance = AppearanceConfig.Load();
    private readonly AuthService _auth = new();
    private readonly GameInstaller _installer = new();

    private const int CardWidth = 440;
    private const int LoginCardHeight = 364;
    private const int RegisterCardHeight = 418;

    // Форма авторизации.
    private readonly TextBox _username = new();
    private readonly TextBox _password = new();
    private readonly TextBox _repeatPassword = new();
    private TableLayoutPanel _authGrid = null!;
    private Control _repeatRow = null!;
    private int _repeatRowIndex;
    private Button _modeLogin = null!;
    private Button _modeRegister = null!;
    private Button _primary = null!;
    private Button _launch = null!;
    private TableLayoutPanel _root = null!;
    private Panel _header = null!;
    private Panel _statusBar = null!;
    private Button _minimizeButton = null!;
    private Button _closeButton = null!;
    private bool _registerMode;

    // Навигация по вкладкам: Запуск, Новости, Консоль, Правила, Настройки, Кастомизация.
    private readonly Panel _contentHost = new();
    private Control _launchTab = null!;
    private Control _newsTab = null!;
    private Control _consoleTab = null!;
    private Control _rulesTab = null!;
    private Control _settingsTab = null!;
    private Control _customTab = null!;
    private Button _navLaunch = null!;
    private Button _navNews = null!;
    private Button _navConsole = null!;
    private Button _navRules = null!;
    private Button _navSettings = null!;
    private Button _navCustom = null!;
    private Button _activeNav = null!;
    private Control? _activeTab;

    // Хосты вкладок: перекрашиваются под выбранную тему лаунчера.
    private TableLayoutPanel _launchHost = null!;
    private Panel _card = null!;
    private TableLayoutPanel _rulesHost = null!;
    private Panel _rulesPanel = null!;
    private RichTextBox _rulesText = null!;
    private Panel _customOuter = null!;
    private TableLayoutPanel _customGrid = null!;

    // Настройки: оперативная память.
    private readonly TrackBar _ramSlider = new();
    private readonly Label _ramValue = new();

    // Настройки: Java и параметры запуска.
    private readonly ComboBox _javaCombo = new();
    private bool _javaListLoading;
    private readonly NumericUpDown _widthBox = new();
    private readonly NumericUpDown _heightBox = new();
    private readonly CheckBox _fullscreenBox = new();
    private readonly TextBox _extraArgs = new();

    // Кастомизация.
    private ThemePreset _launcherTheme;
    private ThemePreset _gameTheme;
    private CheckBox _linkThemes = null!;
    private Panel _launcherPreview = null!;
    private Panel _gamePreview = null!;
    private Image? _launcherBackground;
    private Image? _gameBackground;
    private readonly List<(Button Button, ThemePreset Theme)> _launcherThemeButtons = new();
    private readonly List<(Button Button, ThemePreset Theme)> _gameThemeButtons = new();
    private double _previewPulse;

    // Свой акцентный HEX-цвет (п.8): поле ввода и образец цвета.
    private TextBox _hexBox = null!;
    private Panel _hexSwatch = null!;

    // Кэши тяжёлого рендера: превью тем и обои, отмасштабированные под размер окна.
    private readonly PreviewCache _launcherPreviewCache = new();
    private readonly PreviewCache _gamePreviewCache = new();
    private readonly ScaledBackgroundCache _rootBackgroundCache = new();

    // Подложки вкладок: перекрашиваются под выбранную тему лаунчера.
    private Panel _settingsOuter = null!;
    private TableLayoutPanel _settingsGrid = null!;
    private readonly TextBox _settingsSearch = new();
    private readonly List<(Control Control, int Height)> _settingsFilterRows = new();

    // Раздел ресурспаков (текстурпаков) в настройках.
    private FlowLayoutPanel _resourcePackList = null!;
    // Список ресурспаков загружается лениво: первый показ вкладки «Настройки»,
    // чтобы чтение/декодирование иконок не тормозило открытие лаунчера.
    private bool _resourcePacksLoaded;

    // Пресеты графики «под FPS» в настройках.
    private string? _graphicsPresetId;
    private readonly List<(Button Button, GraphicsPreset Preset)> _graphicsPresetButtons = new();

    // Уменьшенные копии обоев для превью: отрисовка превью остаётся дешёвой даже с большим фото.
    private Image? _launcherPreviewImage;
    private Image? _gamePreviewImage;

    // Статус и процесс игры.
    private readonly Label _status = new();
    private readonly System.Windows.Forms.Timer _processTimer = new() { Interval = 1000 };
    private Process? _gameProcess;
    private string? _gameLogPath;
    private string? _sessionUser;
    private string? _sessionToken;
    private bool _autoSession;
    private bool _launching;
    private bool _busy;

    // Плавные анимации: мягкий отклик кнопок, слайд-переход между вкладками,
    // появление окна и плавная смена цвета статуса. Движок — Services/Motion.cs.
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly List<ButtonFade> _buttonFades = new();
    private Control? _slideTab;
    private Control? _slidePrevious;
    private int _slideWidth;
    private int _slideOffset;
    private long _slideStartMs;
    private long _previewPulseStartMs;
    private long _statusFadeStartMs = -1;
    private Color _statusFrom = MutedColor;
    private Color _statusTo = MutedColor;
    private bool _effectsWired;
    private bool _soundsWired;
    private bool _closeFadeStarted;
    private System.Windows.Forms.Timer? _closeFadeTimer;

    // Партия 1: подсветка карточки при наведении, кнопка быстрого доступа к папкам,
    // кнопки соцсетей и предупреждение о перерасходе ОЗУ.
    private bool _cardHover;
    private Label? _ramWarn;
    private Button _foldersButton = null!;
    private readonly List<Button> _socialButtons = new();

    // Партия 2: статус сервера (пинг/онлайн), наигранное время, масштаб интерфейса.
    private Label _serverStatusLabel = null!;
    private Label _serverDot = null!;
    private Button _serverRefresh = null!;
    private ToolTip _serverStatusTip = null!;
    private readonly System.Windows.Forms.Timer _serverStatusTimer = new() { Interval = 30_000 };
    private bool _serverChecking;
    private Label _playtimeBadge = null!;
    private long _sessionStartMs = -1;

    // Партия 2: карточка системной информации (п.40).
    private Label _sysInfoText = null!;
    private bool _sysInfoLoaded;

    // Партия 2: панель прогресса загрузки клиента с ETA (п.4).
    private Panel _progressHost = null!;
    private Label _progressTitle = null!;
    private Label _progressStats = null!;
    private Label _progressFile = null!;
    private Panel _progressBar = null!;
    private double _progressFraction;
    private double _progressMarquee;
    private bool _progressVisible;

    // Партия 3: трей, автозапуск, энергосбережение, пасхалка (п.5/31/39/54/57/58).
    private NotifyIcon _tray = null!;
    private Label _logoLabel = null!;
    private int _logoClicks;
    private long _logoFirstClickMs;
    private bool _powerSaver;
    private bool _hiddenToTray;
    private bool _trayHintShown;
    private float _logoGlow;

    // Партия 4: вкладка консоли (живой лог с подсветкой) — п.13.
    private RichTextBox _consoleText = null!;
    private Label _consolePath = null!;
    private readonly System.Windows.Forms.Timer _consoleTimer = new() { Interval = 1500 };
    private long _consoleLastWriteTicks;
    private bool _uiScaleApplied;

    // Партия 5: Discord RPC, игровой буст, стример-режим, галерея/скин (п.32/44/49/50).
    private DiscordRpcService? _discord;
    private bool _streamerMode;
    private bool _selfUpdateChecked;

    // Партия 6: интерактивное 3D-превью скина справа от формы входа (п.7).
    private SkinPreviewControl? _skinPreview;

    // Партия 6: переливающиеся заглушки загрузки (skeleton loading, п.15).
    private readonly List<SkeletonPanel> _skeletons = new();
    private SkeletonPanel? _serverSkeleton;
    private SkeletonPanel? _packsSkeleton;
    private FlowLayoutPanel _newsList = null!;
    private System.Windows.Forms.Timer? _newsLoadTimer;
    private float _skeletonPhase;
    private long _skeletonStartMs = -1;

    // Базовые длительности (мс). Итоговая длительность считается через Motion.Duration
    // с учётом выбранной скорости и стиля; при стиле «Выкл» переходы мгновенные.
    private const int ButtonFadeBaseMs = 170;
    private const int SlideBaseMs = 300;
    private const int PreviewPulseBaseMs = 380;
    private const int StatusFadeBaseMs = 240;

    private sealed class ButtonFade
    {
        public Button Button = null!;
        public Color From;
        public Color To;
        public long StartMs = Environment.TickCount64;
    }

    /// <summary>
    /// Кэш отрендеренного превью расцветки: тяжёлое рисование (градиент, масштаб обоев,
    /// мокап интерфейса) выполняется один раз, а не на каждой перерисовке.
    /// </summary>
    private sealed class PreviewCache
    {
        private Bitmap? _bitmap;
        private ThemePreset? _theme;
        private Image? _background;
        private Size _size;

        public Bitmap? Get(ThemePreset theme, Image? background, Size size,
            Action<Graphics, Rectangle> draw)
        {
            if (size.Width <= 0 || size.Height <= 0)
                return null;
            if (_bitmap is not null && ReferenceEquals(_theme, theme) &&
                ReferenceEquals(_background, background) && _size == size)
                return _bitmap;

            _bitmap?.Dispose();
            _bitmap = new Bitmap(size.Width, size.Height);
            using (var graphics = Graphics.FromImage(_bitmap))
                draw(graphics, new Rectangle(Point.Empty, size));
            _theme = theme;
            _background = background;
            _size = size;
            return _bitmap;
        }

        public void Dispose()
        {
            _bitmap?.Dispose();
            _bitmap = null;
            _theme = null;
            _background = null;
        }
    }

    /// <summary>
    /// Кэш обоев, отмасштабированных под размер окна: тяжёлый ресайз большого фото
    /// выполняется только при смене картинки/размера, а не на каждой перерисовке.
    /// </summary>
    private sealed class ScaledBackgroundCache
    {
        private Bitmap? _bitmap;
        private Image? _source;
        private Size _size;
        private int _brightness = 100;

        public Bitmap? Get(Image? source, Size size, int brightness = 100)
        {
            brightness = Math.Clamp(brightness, 10, 100);
            if (source is null || size.Width <= 0 || size.Height <= 0)
            {
                Dispose();
                return null;
            }
            if (_bitmap is not null && ReferenceEquals(_source, source) &&
                _size == size && _brightness == brightness)
                return _bitmap;

            _bitmap?.Dispose();
            _bitmap = new Bitmap(size.Width, size.Height);
            using (var graphics = Graphics.FromImage(_bitmap))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                graphics.DrawImage(source, new Rectangle(Point.Empty, size));
                // Затемнение обоев (п.3): 100 — как есть, меньше — темнее (читаемость текста).
                if (brightness < 100)
                {
                    var alpha = (int)Math.Round((100 - brightness) / 100.0 * 220);
                    using var shade = new SolidBrush(Color.FromArgb(Math.Min(225, alpha), 0, 0, 0));
                    graphics.FillRectangle(shade, 0, 0, size.Width, size.Height);
                }
            }
            _source = source;
            _size = size;
            _brightness = brightness;
            return _bitmap;
        }

        public void Dispose()
        {
            _bitmap?.Dispose();
            _bitmap = null;
            _source = null;
            _size = Size.Empty;
        }
    }

    private static readonly Color BackgroundColor = Color.FromArgb(15, 21, 18);
    private static readonly Color PanelColor = Color.FromArgb(25, 35, 29);
    private static readonly Color TextColor = Color.FromArgb(237, 242, 235);
    private static readonly Color MutedColor = Color.FromArgb(161, 177, 164);
    private static readonly Color ErrorColor = Color.FromArgb(236, 130, 120);
    private static readonly Color WarningColor = Color.FromArgb(226, 176, 74);
    private static readonly Color SuccessColor = Color.FromArgb(118, 197, 126);
    private static readonly Color DarkText = Color.FromArgb(12, 22, 15);

    // Цвета полей ввода и вторичных кнопок выводятся из темы лаунчера — палитра остаётся цельной.
    private Color FieldColor => Blend(_launcherTheme.Panel, Color.Black, 0.45);
    private Color SecondaryColor => Blend(_launcherTheme.Panel, _launcherTheme.Accent, 0.28);

    private static readonly Font ThemeFontBold = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly Font ThemeFontRegular = new("Segoe UI", 9.5f, FontStyle.Regular);
    private static readonly Regex Ipv4Pattern = new(
        @"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1\d{2}|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d{2}|[1-9]?\d)(?![\d.])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public LauncherForm()
    {
        // Язык восстанавливаем до сборки интерфейса: все подписи строятся через Localization.T.
        Localization.SetLanguage(_appearance.LanguageCode);
        Motion.Configure(_appearance.AnimationStyle, _appearance.AnimationSpeed, _appearance.AnimationIntensity);
        SoundHelper.Configure(_appearance.UiSoundEnabled, _appearance.UiVolume);
        _launcherTheme = ThemeCatalog.ById(_appearance.LauncherThemeId);
        _gameTheme = _appearance.ThemesLinked
            ? _launcherTheme
            : ThemeCatalog.ById(_appearance.GameThemeId);
        // Свой HEX-акцент (п.8) накладывается поверх выбранной расцветки.
        if (ThemeCatalog.ParseHex(_appearance.CustomAccentHex) is { } customAccent)
        {
            _launcherTheme = _launcherTheme.WithAccent(customAccent);
            _gameTheme = _gameTheme.WithAccent(customAccent);
        }
        if (_appearance.ThemesLinked &&
            !string.Equals(_appearance.GameThemeId, _launcherTheme.Id, StringComparison.OrdinalIgnoreCase))
        {
            _appearance.GameThemeId = _launcherTheme.Id;
            _appearance.Save();
        }
        _launcherBackground = ResolveBackground(_appearance.LauncherBackground);
        _gameBackground = ResolveBackground(_appearance.GameBackground);
        _launcherPreviewImage = CreatePreviewImage(_launcherBackground);
        _gamePreviewImage = CreatePreviewImage(_gameBackground);

        // Первый запуск: подбираем безопасный объём ОЗУ под конкретный ПК
        // (50% доступной памяти, 2–8 ГБ), чтобы система не ушла в своп.
        if (!_config.RamAutoTuned)
        {
            _config.RamMb = HardwareInfo.AutoRamMb();
            _config.RamAutoTuned = true;
            _config.Save();
        }

        Text = "Lostinfog";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = new Size(900, 640);
        BackColor = BackgroundColor;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10.5f);
        MaximizedBounds = Screen.PrimaryScreen!.WorkingArea;
        BuildLayout();
        SetMode(register: false);
        ShowTab(_launchTab, _navLaunch);
        ApplyLauncherTheme();
        _processTimer.Tick += (_, _) => CheckGameProcess();
        _processTimer.Start();
        _animTimer.Tick += (_, _) => TickAnimations();
        // Периодический опрос сервера (пинг + онлайн): каждые 30 секунд.
        _serverStatusTimer.Tick += (_, _) => RefreshServerStatus();
        _serverStatusTimer.Start();
        // Живое обновление консоли логов, пока открыта вкладка «Консоль» (п.13).
        _consoleTimer.Tick += (_, _) => RefreshConsole();
        // Прогресс загрузки клиента приходит из установщика (в фоне) — маршалим на UI-поток.
        GameInstaller.DownloadProgressChanged += progress => RunOnUi(() => UpdateDownloadProgress(progress));
        // HWID считается через WMI (самый долгий шаг запуска) — прогреваем его в фоне,
        // чтобы окно показывалось мгновенно, а первый вход не ждал опроса железа.
        ClientIdentity.WarmUp();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        MaximizedBounds = Screen.PrimaryScreen!.WorkingArea;
        WindowState = FormWindowState.Maximized;
        // Масштаб интерфейса (п.16): применяется один раз при старте, чтобы не накапливать погрешность.
        if (!_uiScaleApplied && _config.UiScalePercent is >= 75 and <= 150 and not 100)
        {
            ScaleFonts(this, _config.UiScalePercent / 100f);
            _uiScaleApplied = true;
        }
        ApplyAppearanceEffects();
    }

    /// <summary>Рекурсивно масштабирует размеры шрифтов интерфейса под выбранный масштаб (п.16).</summary>
    private static void ScaleFonts(Control parent, float factor)
    {
        foreach (Control child in parent.Controls)
        {
            var font = child.Font;
            if (font.Size > 0)
                child.Font = new Font(font.FontFamily, Math.Max(6.5f, font.Size * factor), font.Style);
            if (child.HasChildren)
                ScaleFonts(child, factor);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Скруглённые углы окна средствами DWM (п.11): без белых артефактов по краям.
        GlassHelper.ApplyWindowCorners(Handle, round: true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyAppearanceEffects();
        WireUiSounds();
        // Трей-иконка и состояние питания (п.39, п.58): нужны для скрытия в трей и автономного режима.
        InitializeTray();
        UpdatePowerState();
        // Discord Rich Presence (п.50) и тихая проверка обновлений (п.24).
        _streamerMode = _config.StreamerMode;
        InitializeDiscordRpc();
        UpdateDiscordActivity(inGame: false);
        _ = CheckSelfUpdateAsync();

        // Мастер первого запуска (п.17): два шага и «Пропустить», показывается один раз.
        if (!_config.FirstRunDone)
        {
            using var onboarding = new OnboardingForm(_config, _launcherTheme);
            onboarding.ShowDialog(this);
            _ramSlider.Value = Math.Clamp(_config.RamMb, _ramSlider.Minimum, _ramSlider.Maximum);
            UpdateRamLabel();
        }
        // Первый опрос сервера сразу после показа окна (дальше — раз в 30 секунд).
        RefreshServerStatus();

        // Тихая автоочистка игровых логов старше срока хранения — в фоне, чтобы
        // не задерживать первый кадр.
        Task.Run(() => LogMaintenance.CleanOldLogs(7));

        // Восстановление сессии устройства выполняем в фоне: опрос HWID/БД не должен
        // задерживать первый кадр. Результат применяем на UI-потоке.
        Task.Run(RestoreSessionData).ContinueWith(task =>
        {
            if (IsDisposed)
                return;
            RunOnUi(() => ApplyRestoredSession(task.Result));
        });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closeFadeStarted &&
            e.CloseReason is not CloseReason.ApplicationExitCall and not CloseReason.WindowsShutDown)
        {
            e.Cancel = true;
            _closeFadeStarted = true;
            var started = Environment.TickCount64;
            _closeFadeTimer = new System.Windows.Forms.Timer { Interval = 15 };
            _closeFadeTimer.Tick += (_, _) =>
            {
                var progress = Math.Clamp((Environment.TickCount64 - started) / 150.0, 0.0, 1.0);
                Opacity = 1.0 - progress;
                if (progress < 1.0)
                    return;
                _closeFadeTimer.Stop();
                _closeFadeTimer.Dispose();
                _closeFadeTimer = null;
                Close();
            };
            _closeFadeTimer.Start();
            return;
        }

        // п.48 — сохраняем снимок настроек профиля перед закрытием лаунчера.
        SaveProfileSync();
        base.OnFormClosing(e);
    }

    /// <summary>
    /// п.48 — применяет сохранённые настройки профиля игрока (тема, масштаб, тумблеры).
    /// Объём ОЗУ не трогаем: он всегда локальный для каждого ПК.
    /// </summary>
    private void ApplyProfileSync(string user)
    {
        if (!_config.CloudSync || string.IsNullOrWhiteSpace(user))
            return;
        var saved = ProfileSyncService.Load(user);
        if (saved is null)
            return;

        _config.UiScalePercent = Math.Clamp(saved.UiScalePercent, 75, 150);
        _config.VoiceChatEnabled = saved.VoiceChatEnabled;
        _config.StreamerMode = saved.StreamerMode;
        _config.DiscordRpcEnabled = saved.DiscordRpcEnabled;
        _config.Save();
        _streamerMode = saved.StreamerMode;
        MinecraftService.ApplyVoiceChatSetting(_config);

        _appearance.LauncherThemeId = saved.LauncherThemeId;
        if (_appearance.ThemesLinked)
            _appearance.GameThemeId = saved.GameThemeId;
        _appearance.Save();
        _launcherTheme = ThemeCatalog.ById(_appearance.LauncherThemeId);
        _gameTheme = ThemeCatalog.ById(_appearance.GameThemeId);
        ApplyLauncherTheme();
        RefreshThemeButtons();
    }

    /// <summary>п.48 — сохраняет текущие настройки в профиль игрока (только если включена синхронизация).</summary>
    private void SaveProfileSync()
    {
        if (!_config.CloudSync || string.IsNullOrEmpty(_sessionUser))
            return;
        ProfileSyncService.Save(_sessionUser, ProfileSettings.From(_config, _appearance));
    }


    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // Останавливаем таймеры и освобождаем процесс игры, чтобы окно не «дёргало»
        // уже удалённые контролы, если пользователь закрыл лаунчер во время игры.
        _processTimer.Stop();
        _animTimer.Stop();
        _serverStatusTimer.Stop();
        _consoleTimer.Stop();
        _discord?.Dispose();
        _discord = null;
        AccumulateSession();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null!;
        }
        _gameProcess?.Dispose();
        _rootBackgroundCache.Dispose();
        _launcherPreviewCache.Dispose();
        _gamePreviewCache.Dispose();
        base.OnFormClosed(e);
    }

    /// <summary>Горячие клавиши: Enter — играть, Ctrl+, — настройки, F5 — обновить статус (п.52).</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Enter when ReferenceEquals(_activeTab, _launchTab) && !_launching && !_busy:
                LaunchClicked();
                return true;
            case Keys.F5:
                RefreshServerStatus();
                return true;
            case Keys.Control | Keys.Oemcomma:
            case Keys.Control | Keys.Oem102:
                ShowTab(_settingsTab, _navSettings);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Безопасно выполняет действие на UI-потоке из фоновой задачи: если окно ещё не создало
    /// дескриптор, действие откладывается до его появления, а не теряется.
    /// </summary>
    private void RunOnUi(Action action)
    {
        if (IsDisposed)
            return;
        if (IsHandleCreated)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // Окно успело закрыться между проверкой и вызовом.
            }
            return;
        }
        void OnHandleCreated(object? sender, EventArgs args)
        {
            HandleCreated -= OnHandleCreated;
            if (IsDisposed)
                return;
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
            }
        }
        HandleCreated += OnHandleCreated;
    }

    // ───────────────────────── Каркас окна ─────────────────────────

    private void BuildLayout()
    {
        // Корневой контейнер прозрачный: на нём лежат обои лаунчера, поэтому тема
        // «Кастомизация → Лаунчер» видна за панелями, а не перекрывается фоном.
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Padding = new Padding(0)
        };
        EnableDoubleBuffering(root);
        _root = root;
        // Обои окна кэшируются под текущий размер: при изменении размера пересобираем кэш.
        root.SizeChanged += (_, _) => RefreshRootBackground();
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Панель прогресса загрузки: высота 0 в покое, разворачивается во время установки (п.4).
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(BuildHeader(), 0, 0);

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = Color.Transparent;
        EnableDoubleBuffering(_contentHost);
        _launchTab = BuildLaunchTab();
        _newsTab = BuildNewsTab();
        _consoleTab = BuildConsoleTab();
        _rulesTab = BuildRulesTab();
        _settingsTab = BuildSettingsTab();
        _customTab = BuildCustomizationTab();
        foreach (var tab in new[] { _launchTab, _newsTab, _consoleTab, _rulesTab, _settingsTab, _customTab })
        {
            EnableDoubleBuffering(tab);
            tab.Dock = DockStyle.Fill;
            tab.Visible = false;
            _contentHost.Controls.Add(tab);
        }
        root.Controls.Add(_contentHost, 0, 1);

        _progressHost = BuildProgressPanel();
        root.Controls.Add(_progressHost, 0, 2);

        root.Controls.Add(BuildStatusBar(), 0, 3);
    }

    private Control BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PanelColor,
            Padding = new Padding(26, 0, 8, 0)
        };
        EnableDoubleBuffering(header);
        _header = header;
        // Перетаскивание окна за верхнюю шапку (п.11).
        header.MouseDown += (_, _) => DragWindow();

        var title = new Label
        {
            Text = "LOSTINFOG",
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            Dock = DockStyle.Left,
            Width = 230,
            TextAlign = ContentAlignment.MiddleLeft
        };
        // Живой логотип с эффектом тумана (п.5) и пасхалкой по 10 кликам (п.54).
        _logoLabel = title;
        title.Paint += PaintLogo;
        title.MouseEnter += (_, _) => title.Cursor = Cursors.Hand;
        title.Click += (_, _) => LogoClicked();
        header.Controls.Add(title);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            Padding = new Padding(0, 15, 0, 15)
        };

        _navLaunch = CreateNavButton(Localization.T("nav.launch"), () => ShowTab(_launchTab, _navLaunch));
        _navNews = CreateNavButton(Localization.T("nav.news"), () => ShowTab(_newsTab, _navNews));
        _navConsole = CreateNavButton(Localization.T("nav.console"), () => ShowTab(_consoleTab, _navConsole));
        _navRules = CreateNavButton(Localization.T("nav.rules"), () => ShowTab(_rulesTab, _navRules));
        _navSettings = CreateNavButton(Localization.T("nav.settings"), () => ShowTab(_settingsTab, _navSettings));
        _navCustom = CreateNavButton(Localization.T("nav.custom"), () => ShowTab(_customTab, _navCustom));
        EnableHoverFade(_navLaunch, () => NavRestColor(_navLaunch));
        EnableHoverFade(_navNews, () => NavRestColor(_navNews));
        EnableHoverFade(_navConsole, () => NavRestColor(_navConsole));
        EnableHoverFade(_navRules, () => NavRestColor(_navRules));
        EnableHoverFade(_navSettings, () => NavRestColor(_navSettings));
        EnableHoverFade(_navCustom, () => NavRestColor(_navCustom));
        var navTip = new ToolTip { AutoPopDelay = 6000, InitialDelay = 300 };
        navTip.SetToolTip(_navLaunch, Localization.T("hotkey.launch"));
        navTip.SetToolTip(_navSettings, Localization.T("hotkey.settings"));
        right.Controls.Add(_navLaunch);
        right.Controls.Add(_navNews);
        right.Controls.Add(_navConsole);
        right.Controls.Add(_navRules);
        right.Controls.Add(_navSettings);
        right.Controls.Add(_navCustom);

        var minimize = CreateWindowButton("—", () => WindowState = FormWindowState.Minimized);
        minimize.Margin = new Padding(20, 0, 6, 0);
        var close = CreateWindowButton("✕", Close);
        EnableHoverFade(minimize, () => _launcherTheme.Panel);
        EnableHoverFade(close, () => _launcherTheme.Panel);
        _minimizeButton = minimize;
        _closeButton = close;
        right.Controls.Add(minimize);
        right.Controls.Add(close);

        header.Controls.Add(right);
        right.BringToFront();
        return header;
    }

    private static Button CreateNavButton(string text, Action onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Size = new Size(126, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelColor,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            Margin = new Padding(6, 0, 0, 0),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        return button;
    }

    private static Button CreateWindowButton(string glyph, Action onClick)
    {
        var button = new Button
        {
            Text = glyph,
            AutoSize = false,
            Size = new Size(42, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelColor,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            Margin = new Padding(0),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        return button;
    }

    private void ShowTab(Control tab, Button navButton)
    {
        var previous = _activeTab;
        SetActiveNav(tab, navButton);

        // Список ресурспаков читаем только при первом входе в «Настройки» (в фоне),
        // чтобы старт лаунчера не ждал обход папок и декодирование иконок.
        if (ReferenceEquals(tab, _settingsTab) && !_resourcePacksLoaded)
        {
            _resourcePacksLoaded = true;
            RefreshResourcePacks();
        }
        if (ReferenceEquals(tab, _settingsTab))
            FillSystemInfo();
        if (ReferenceEquals(tab, _rulesTab) && string.IsNullOrWhiteSpace(_rulesText.Text))
            _rulesText.Text = Localization.T("rules.body");

        // Консоль: при входе читаем лог сразу и следим за его обновлением (п.13).
        if (ReferenceEquals(tab, _consoleTab))
        {
            RefreshConsole();
            _consoleTimer.Start();
        }
        else
        {
            _consoleTimer.Stop();
        }

        // Первый показ, слишком узкое окно или выключенные эффекты — без анимации.
        if (previous is null || ReferenceEquals(previous, tab) ||
            _contentHost.ClientSize.Width < 240 || !Motion.Enabled)
        {
            SettleTabs(tab);
            return;
        }

        // Слайд-переход: новая вкладка «въезжает» справа поверх предыдущей.
        FinishSlide();
        var size = _contentHost.ClientSize;
        _contentHost.SuspendLayout();
        foreach (var control in TabControls)
            control.Dock = DockStyle.None;
        previous.Bounds = new Rectangle(0, 0, size.Width, size.Height);
        previous.Visible = true;
        tab.Bounds = new Rectangle(size.Width, 0, size.Width, size.Height);
        tab.Visible = true;
        tab.BringToFront();
        // Раскладку новой вкладки считаем заранее, до старта анимации: иначе тяжёлая
        // первая раскладка приходилась бы на момент «въезда» и переход дёргался.
        _contentHost.ResumeLayout(performLayout: true);
        tab.PerformLayout();

        _slidePrevious = previous;
        _slideTab = tab;
        _slideWidth = size.Width;
        _slideOffset = Math.Min(72, Math.Max(24, size.Width / 20));
        _slideStartMs = Environment.TickCount64;
        _animTimer.Start();
    }

    private Control[] TabControls => new[]
        { _launchTab, _newsTab, _consoleTab, _rulesTab, _settingsTab, _customTab };

    private void SetActiveNav(Control tab, Button navButton)
    {
        _activeTab = tab;
        _activeNav = navButton;
        foreach (var button in new[]
                     { _navLaunch, _navNews, _navConsole, _navRules, _navSettings, _navCustom })
        {
            var active = ReferenceEquals(button, navButton);
            button.BackColor = active ? _launcherTheme.Accent : _launcherTheme.Panel;
            button.ForeColor = active ? DarkText : MutedColor;
        }
    }

    /// <summary>Мгновенно показывает вкладку без анимации (старт, узкое окно).</summary>
    private void SettleTabs(Control active)
    {
        FinishSlide();
        _activeTab = active;
        foreach (var control in TabControls)
        {
            control.Dock = DockStyle.Fill;
            control.Visible = ReferenceEquals(control, active);
        }
    }

    /// <summary>Завершает слайд-переход: возвращает докинг и скрывает прошлую вкладку.</summary>
    private void FinishSlide()
    {
        var active = _slideTab;
        var previous = _slidePrevious;
        _slideTab = null;
        _slidePrevious = null;
        if (active is null)
            return;

        foreach (var control in TabControls)
            control.Dock = DockStyle.Fill;
        var size = _contentHost.ClientSize;
        active.Bounds = new Rectangle(0, 0, size.Width, size.Height);
        foreach (var control in TabControls)
            control.Visible = ReferenceEquals(control, active);
        if (previous is not null)
            previous.Visible = false;
    }

    /// <summary>Панель прогресса загрузки клиента: заголовок, скорость/ETA и имя файла (п.4).</summary>
    private Panel BuildProgressPanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PanelColor,
            Padding = new Padding(26, 6, 26, 6),
            Visible = false
        };
        EnableDoubleBuffering(panel);
        _progressTitle = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        _progressStats = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = _launcherTheme.Accent,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true
        };
        var headerRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320));
        headerRow.Controls.Add(_progressTitle, 0, 0);
        headerRow.Controls.Add(_progressStats, 1, 0);

        _progressBar = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        _progressBar.Paint += PaintProgressBar;

        _progressFile = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 8f),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
        grid.Controls.Add(headerRow, 0, 0);
        grid.Controls.Add(_progressBar, 0, 1);
        grid.Controls.Add(_progressFile, 0, 2);
        panel.Controls.Add(grid);
        return panel;
    }

    private void PaintProgressBar(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var width = _progressBar.Width;
        var height = _progressBar.Height;
        if (width <= 2 || height <= 2)
            return;
        var radius = Math.Max(2, height / 2);
        using (var track = new SolidBrush(Blend(_launcherTheme.Panel, Color.Black, 0.5)))
        using (var trackPath = RoundedRectPath(new Rectangle(0, 0, width, height), radius))
            g.FillPath(track, trackPath);

        var fraction = _progressFraction;
        Rectangle fillRect;
        if (fraction <= 0)
        {
            // Неопределённый прогресс: «бегающий» блик (марке).
            var span = width * 0.3;
            var x = (int)(_progressMarquee * (width + span) - span);
            fillRect = new Rectangle(x, 0, (int)span, height);
        }
        else
        {
            fillRect = new Rectangle(0, 0, (int)(width * fraction), height);
        }
        if (fillRect.Width <= 0)
            return;
        fillRect.Intersect(new Rectangle(0, 0, width, height));
        if (fillRect.Width <= 0)
            return;
        using var fill = new SolidBrush(_launcherTheme.Accent);
        using var fillPath = RoundedRectPath(fillRect, radius);
        g.FillPath(fill, fillPath);
    }

    /// <summary>Показывает/скрывает панель прогресса загрузки и запускает её анимацию.</summary>
    private void ShowProgress(bool show)
    {
        _progressVisible = show;
        if (_root.IsDisposed)
            return;
        _root.RowStyles[2].Height = show ? 60 : 0;
        _progressHost.Visible = show;
        if (show)
        {
            _progressTitle.Text = Localization.T("progress.title");
            _progressStats.Text = Localization.T("progress.details", "0,0", "0,0", "0,0",
                Localization.T("progress.eta.unknown"));
            _progressFile.Text = "";
            _progressFraction = 0;
            _animTimer.Start();
        }
        _progressBar.Invalidate();
    }

    /// <summary>Обновляет прогресс-бар по каналу установщика (вызывается на UI-потоке).</summary>
    private void UpdateDownloadProgress(DownloadProgress progress)
    {
        if (!_progressVisible)
            ShowProgress(true);
        const double mb = 1024 * 1024;
        var receivedMb = progress.ReceivedBytes / mb;
        var totalMb = progress.TotalBytes > 0 ? progress.TotalBytes / mb : 0;
        var speedMb = progress.BytesPerSecond / mb;
        var eta = progress.Eta > TimeSpan.Zero
            ? progress.Eta.ToString(@"mm\:ss")
            : Localization.T("progress.eta.unknown");
        _progressStats.Text = Localization.T("progress.details",
            receivedMb.ToString("0.0"), totalMb.ToString("0.0"), speedMb.ToString("0.0"), eta);
        _progressFile.Text = progress.FileName;
        _progressFraction = progress.TotalBytes > 0
            ? Math.Clamp((double)progress.ReceivedBytes / progress.TotalBytes, 0, 1)
            : 0;
        _progressBar.Invalidate();
    }

    private Control BuildStatusBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PanelColor,
            Padding = new Padding(26, 0, 26, 0)
        };
        EnableDoubleBuffering(bar);
        _statusBar = bar;
        _status.Dock = DockStyle.Fill;
        _status.ForeColor = MutedColor;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.AutoEllipsis = true;
        // Статус добавляем первым (Dock=Fill), ссылки соцсетей — вторым (Dock=Left):
        // так ссылки занимают левый край, а текст статуса — всё остальное.
        _playtimeBadge = new Label
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = _launcherTheme.Accent,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = new Padding(12, 0, 0, 0)
        };
        bar.Controls.Add(_status);
        bar.Controls.Add(BuildSocialLinks());
        bar.Controls.Add(_playtimeBadge);
        RefreshPlaytimeBadge();
        return bar;
    }

    /// <summary>Кнопки-ссылки проекта в левом нижнем углу окна.</summary>
    private Control BuildSocialLinks()
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0),
            Padding = new Padding(0, 5, 14, 5)
        };
        var tip = new ToolTip { AutoPopDelay = 6000, InitialDelay = 300, ReshowDelay = 100 };
        foreach (var (key, url) in new[]
                 {
                     ("social.discord", _config.DiscordUrl),
                     ("social.telegram", _config.TelegramUrl),
                     ("social.wiki", _config.WikiUrl)
                 })
        {
            var button = CreateSocialButton(Localization.T(key), url);
            tip.SetToolTip(button, Localization.T("social.tooltip"));
            row.Controls.Add(button);
        }
        return row;
    }

    private Button CreateSocialButton(string caption, string url)
    {
        var button = new Button
        {
            Text = caption,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelColor,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0),
            TabStop = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => OpenUrl(url);
        _socialButtons.Add(button);
        return button;
    }

    private void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            ShowToast("Lostinfog", Localization.T("social.tooltip"), ToastKind.Info);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ShowToast("Lostinfog", ex.Message, ToastKind.Error);
        }
    }

    /// <summary>Обновляет бейдж «Наиграно: X ч. Y мин.» в статусной строке (п.14).</summary>
    private void RefreshPlaytimeBadge()
    {
        if (_playtimeBadge is null)
            return;
        var total = TimeSpan.FromSeconds(_config.TotalPlaySeconds);
        _playtimeBadge.Text = Localization.T("profile.playtime.badge", (int)total.TotalHours, total.Minutes);
    }

    /// <summary>Учитывает длительность завершившейся сессии и показывает её в уведомлении (п.14).</summary>
    private void AccumulateSession()
    {
        if (_sessionStartMs < 0)
            return;
        var seconds = (int)Math.Max(0, (Environment.TickCount64 - _sessionStartMs) / 1000);
        _sessionStartMs = -1;
        _config.TotalPlaySeconds += seconds;
        _config.LastSessionSeconds = seconds;
        _config.Save();
        RefreshPlaytimeBadge();
        var span = TimeSpan.FromSeconds(seconds);
        ShowToast("Lostinfog",
            Localization.T("profile.playtime.session", (int)span.TotalHours, span.Minutes),
            ToastKind.Info);
        // Сводка производительности после сессии (п.55).
        ShowSessionTelemetry(seconds);
    }

    /// <summary>Показывает всплывающую плашку в правом нижнем углу окна.</summary>
    private void ShowToast(string caption, string message, ToastKind kind)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            Toast.Show(this, caption, message, kind, _launcherTheme);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            // Плашка — косметика, при сбое интерфейс остаётся рабочим.
        }
    }

    // ───────────────────────── Вкладка «Запуск» ─────────────────────────

    private Control BuildLaunchTab()
    {
        _launchHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 3,
            RowCount = 3
        };
        EnableDoubleBuffering(_launchHost);
        _launchHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _launchHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, CardWidth));
        _launchHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _launchHost.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _launchHost.RowStyles.Add(new RowStyle(SizeType.Absolute, LoginCardHeight));
        _launchHost.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        _card = new Panel
        {
            BackColor = PanelColor,
            Size = new Size(CardWidth, LoginCardHeight),
            Padding = new Padding(28, 24, 28, 24),
            Anchor = AnchorStyles.None
        };
        EnableDoubleBuffering(_card);
        _card.Paint += PaintCard;
        _card.MouseEnter += (_, _) => SetCardHover(true);
        _card.MouseLeave += (_, _) => SetCardHover(false);

        _authGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0
        };
        _authGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(MakeTitle(Localization.T("auth.title")), 44);
        AddRow(BuildModeToggle(), 40);
        AddRow(CreateInputRow(Localization.T("auth.field.nick"), _username, false), 54);
        AddRow(CreateInputRow(Localization.T("auth.field.password"), _password, true), 54);
        _repeatRow = CreateInputRow(Localization.T("auth.field.repeat"), _repeatPassword, true);
        _repeatRowIndex = AddRow(_repeatRow, 54);
        AddRow(BuildServerStatusRow(), 28);
        AddRow(BuildActionButtons(), 58);
        AddRow(BuildFoldersRow(), 38);

        _card.Controls.Add(_authGrid);
        // Сетка прозрачна: сквозь неё виден градиент карточки (бордовый → чёрный).
        _authGrid.BackColor = Color.Transparent;
        _launchHost.Controls.Add(_card, 1, 1);

        // 3D-превью скина справа от формы входа/профиля (п.7).
        _skinPreview = new SkinPreviewControl
        {
            Size = new Size(250, 360),
            Anchor = AnchorStyles.None,
            BackColor = Color.Transparent
        };
        var skinTip = new ToolTip { AutoPopDelay = 6000, InitialDelay = 300 };
        skinTip.SetToolTip(_skinPreview, Localization.T("skin.hint"));
        _launchHost.Controls.Add(_skinPreview, 2, 1);
        return _launchHost;
    }

    private int AddRow(Control control, int height)
    {
        var index = _authGrid.RowCount;
        _authGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0);
        _authGrid.Controls.Add(control, 0, index);
        _authGrid.RowCount = index + 1;
        return index;
    }

    private Control BuildModeToggle()
    {
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _modeLogin = CreateModeButton(Localization.T("auth.mode.login"));
        _modeRegister = CreateModeButton(Localization.T("auth.mode.register"));
        _modeLogin.Click += (_, _) => SetMode(register: false);
        _modeRegister.Click += (_, _) => SetMode(register: true);
        EnableHoverFade(_modeLogin, () => _registerMode ? PanelColor : _launcherTheme.Accent);
        EnableHoverFade(_modeRegister, () => _registerMode ? _launcherTheme.Accent : PanelColor);

        row.Controls.Add(_modeLogin, 0, 0);
        row.Controls.Add(_modeRegister, 1, 0);
        return row;
    }

    private static Button CreateModeButton(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
        Cursor = Cursors.Hand,
        Margin = new Padding(0)
    };

    private Control BuildActionButtons()
    {
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 10, 0, 0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _primary = new Button
        {
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = _launcherTheme.Accent,
            ForeColor = DarkText,
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 6, 0),
            Cursor = Cursors.Hand
        };
        _primary.FlatAppearance.BorderSize = 0;
        _primary.Click += (_, _) => AuthenticateClicked();
        EnableHoverFade(_primary, () => _launcherTheme.Accent);

        _launch = new Button
        {
            Text = Localization.T("launch.button"),
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = SecondaryColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            Margin = new Padding(6, 0, 0, 0),
            Cursor = Cursors.Hand
        };
        _launch.FlatAppearance.BorderSize = 0;
        _launch.Click += (_, _) => LaunchClicked();
        EnableHoverFade(_launch, () => SecondaryColor);
        new ToolTip { AutoPopDelay = 6000, InitialDelay = 300 }
            .SetToolTip(_launch, Localization.T("hotkey.launch"));

        row.Controls.Add(_primary, 0, 0);
        row.Controls.Add(_launch, 1, 0);
        return row;
    }

    private void SetMode(bool register)
    {
        _registerMode = register;
        _modeLogin.BackColor = register ? PanelColor : _launcherTheme.Accent;
        _modeLogin.ForeColor = register ? MutedColor : DarkText;
        _modeRegister.BackColor = register ? _launcherTheme.Accent : PanelColor;
        _modeRegister.ForeColor = register ? DarkText : MutedColor;
        _primary.Text = register ? Localization.T("auth.button.register") : Localization.T("auth.button.login");

        _repeatRow.Visible = register;
        _authGrid.RowStyles[_repeatRowIndex].Height = register ? 54 : 0;
        _repeatPassword.Clear();

        var height = register ? RegisterCardHeight : LoginCardHeight;
        _launchHost.RowStyles[1].Height = height;
        _card.Height = height;
    }

    /// <summary>Кнопка быстрого доступа к папкам игры (Скриншоты, Моды, Ресурспаки, Логи).</summary>
    private Control BuildFoldersRow()
    {
        _foldersButton = new Button
        {
            Text = "🗂  " + Localization.T("folders.button") + "  ▾",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = SecondaryColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _foldersButton.FlatAppearance.BorderSize = 0;
        _foldersButton.Click += (_, _) => ShowFoldersMenu(_foldersButton);
        EnableHoverFade(_foldersButton, () => SecondaryColor);
        var tip = new ToolTip { AutoPopDelay = 6000, InitialDelay = 300 };
        tip.SetToolTip(_foldersButton, Localization.T("folders.tooltip"));
        return _foldersButton;
    }

    /// <summary>Строка статуса сервера: индикатор, пинг/онлайн и кнопка обновления (п.10).</summary>
    private Control BuildServerStatusRow()
    {
        var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 2, 0, 2) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));

        _serverDot = new Label
        {
            Text = "●",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = MutedColor
        };
        _serverStatusLabel = new Label
        {
            Text = Localization.T("status.server.checking"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            AutoEllipsis = true
        };
        _serverRefresh = new Button
        {
            Text = "⟳",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = SecondaryColor,
            ForeColor = TextColor,
            Cursor = Cursors.Hand,
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold)
        };
        _serverRefresh.FlatAppearance.BorderSize = 0;
        _serverRefresh.Click += (_, _) => RefreshServerStatus();
        EnableHoverFade(_serverRefresh, () => SecondaryColor);

        _serverStatusTip = new ToolTip { AutoPopDelay = 8000, InitialDelay = 300 };
        _serverStatusTip.SetToolTip(_serverRefresh, Localization.T("status.server.refresh"));
        _serverStatusTip.SetToolTip(_serverStatusLabel, Localization.T("status.server.hint"));

        // Заглушка-скелетон показывается, пока идёт опрос сервера (п.15).
        _serverSkeleton = CreateSkeleton(120, 20);
        _serverSkeleton.Dock = DockStyle.Fill;
        _serverSkeleton.Visible = false;
        _serverSkeleton.SetBlocks(new RectangleF(0f, 0.3f, 0.5f, 0.4f));
        var statusHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _serverStatusLabel.Dock = DockStyle.Fill;
        statusHost.Controls.Add(_serverStatusLabel);
        statusHost.Controls.Add(_serverSkeleton);
        _serverSkeleton.BringToFront();

        row.Controls.Add(_serverDot, 0, 0);
        row.Controls.Add(statusHost, 1, 0);
        row.Controls.Add(_serverRefresh, 2, 0);
        return row;
    }

    /// <summary>Подкрашивает заглушки-скелетоны под текущую тему (п.15).</summary>
    private void ApplySkeletonTheme(SkeletonPanel skeleton)
    {
        skeleton.BaseColor = Blend(_launcherTheme.Panel, _launcherTheme.Text, 0.06);
        skeleton.HighlightColor = Blend(_launcherTheme.Panel, _launcherTheme.Accent, 0.28);
    }

    /// <summary>Создаёт заглушку, ставит её в очередь анимации и подкрашивает под тему (п.15).</summary>
    private SkeletonPanel CreateSkeleton(int width, int height, int alpha = 255)
    {
        var skeleton = new SkeletonPanel { Width = width, Height = height, BaseAlpha = alpha };
        ApplySkeletonTheme(skeleton);
        _skeletons.Add(skeleton);
        return skeleton;
    }

    /// <summary>Снимает заглушку с анимации и освобождает ресурсы (п.15).</summary>
    private void DropSkeleton(SkeletonPanel skeleton)
    {
        _skeletons.Remove(skeleton);
        skeleton.Dispose();
    }

    /// <summary>Обновляет цвета всех заглушек после смены темы (п.15).</summary>
    private void ApplyAllSkeletonThemes()
    {
        foreach (var skeleton in _skeletons)
        {
            if (!skeleton.IsDisposed)
                ApplySkeletonTheme(skeleton);
        }
        if (_serverSkeleton is { IsDisposed: false })
            ApplySkeletonTheme(_serverSkeleton);
    }

    /// <summary>Открывает фоновый опрос сервера и обновляет индикатор (п.10, автораз в 30 c).</summary>
    private async void RefreshServerStatus()
    {
        if (_serverChecking || IsDisposed || !IsHandleCreated)
            return;
        _serverChecking = true;
        _serverStatusLabel.Text = Localization.T("status.server.checking");
        _serverDot.ForeColor = MutedColor;
        ShowServerSkeleton(true);
        try
        {
            var info = await ServerStatus.QueryAsync(ServerConfig.Host, ServerConfig.Port);
            if (IsDisposed)
                return;
            ApplyServerStatus(info);
        }
        finally
        {
            _serverChecking = false;
            ShowServerSkeleton(false);
        }
    }

    /// <summary>Показывает/скрывает заглушку-скелетон строки статуса сервера (п.15).</summary>
    private void ShowServerSkeleton(bool visible)
    {
        if (_serverSkeleton is not { IsDisposed: false })
            return;
        if (_serverSkeleton.Visible == visible)
            return;
        _serverSkeleton.Visible = visible;
        if (visible)
        {
            _skeletonStartMs = -1;
            _animTimer.Start();
        }
    }

    private void ApplyServerStatus(ServerStatusInfo info)
    {
        if (info.Online)
        {
            _serverDot.ForeColor = info.LatencyMs < 120 ? SuccessColor : WarningColor;
            _serverStatusLabel.ForeColor = _launcherTheme.Text;
            _serverStatusLabel.Text = Localization.T("status.server.online", info.PlayersOnline, info.LatencyMs);
            var players = info.SamplePlayers is { Count: > 0 }
                ? string.Join(Environment.NewLine, info.SamplePlayers)
                : Localization.T("status.server.playersUnavailable");
            _serverStatusTip.SetToolTip(_serverStatusLabel, players);
        }
        else
        {
            _serverDot.ForeColor = ErrorColor;
            _serverStatusLabel.ForeColor = MutedColor;
            _serverStatusLabel.Text = Localization.T("status.server.offline");
            _serverStatusTip.SetToolTip(_serverStatusLabel, Localization.T("status.server.offline"));
        }
    }

    private void ShowFoldersMenu(Control anchor)
    {
        var menu = new ContextMenuStrip
        {
            BackColor = _launcherTheme.Panel,
            ForeColor = TextColor,
            ShowImageMargin = false,
            Font = ThemeFontRegular
        };
        var game = _config.ResolvedGameDirectory();
        menu.Items.Add(BuildFolderItem(Localization.T("folders.screenshots"),
            Path.Combine(game, "screenshots")));
        menu.Items.Add(BuildFolderItem(Localization.T("folders.mods"),
            Path.Combine(game, "mods")));
        menu.Items.Add(BuildFolderItem(Localization.T("folders.resourcepacks"),
            Path.Combine(game, "resourcepacks")));
        menu.Items.Add(BuildFolderItem(Localization.T("folders.logs"),
            Path.Combine(AppPaths.LogsDirectory)));
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private ToolStripMenuItem BuildFolderItem(string caption, string path) =>
        new(caption, null, (EventHandler)((_, _) => OpenFolder(path)))
        {
            ForeColor = TextColor,
            BackColor = _launcherTheme.Panel
        };

    /// <summary>Рисует градиентную подложку карточки и лёгкое свечение обводки при наведении.</summary>
    private void PaintCard(object? sender, PaintEventArgs e)
    {
        if (_card.Width <= 0 || _card.Height <= 0)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, _card.Width, _card.Height);
        using (var brush = new LinearGradientBrush(rect, _launcherTheme.GradientTop,
                   _launcherTheme.GradientBottom, LinearGradientMode.Vertical))
            g.FillRectangle(brush, rect);

        var radius = Math.Max(2, (int)Math.Round(_appearance.PanelRoundness));
        var border = _cardHover ? _launcherTheme.Accent
            : Blend(_launcherTheme.Panel, _launcherTheme.Accent, 0.25);
        using var path = RoundedRectPath(new Rectangle(0, 0, rect.Width - 1, rect.Height - 1), radius);
        using var pen = new Pen(border, _cardHover ? 1.8f : 1f);
        g.DrawPath(pen, path);
    }

    private void SetCardHover(bool hover)
    {
        if (_card.IsDisposed || _cardHover == hover)
            return;
        _cardHover = hover;
        _card.Invalidate();
    }

    // ───────────────────────── Вкладка «Правила» ─────────────────────────

    private Control BuildRulesTab()
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = _launcherTheme.Background,
            Padding = new Padding(28, 20, 28, 20)
        };
        _rulesHost = host;
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        host.Controls.Add(MakeTitle(Localization.T("rules.title")), 0, 0);

        var panel = new Panel { Dock = DockStyle.Fill, BackColor = _launcherTheme.Panel, Padding = new Padding(24, 16, 24, 16) };
        _rulesPanel = panel;
        var rules = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = _launcherTheme.Panel,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 11f),
            ScrollBars = RichTextBoxScrollBars.Vertical,
            TabStop = false,
            DetectUrls = false,
            Text = Localization.T("rules.body")
        };
        _rulesText = rules;
        panel.Controls.Add(rules);
        host.Controls.Add(panel, 0, 1);
        return host;
    }

    // ───────────────────────── Вкладка «Новости» (п.6) ─────────────────────────

    private Control BuildNewsTab()
    {
        var outer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _launcherTheme.Background,
            Padding = new Padding(28, 20, 28, 20),
            AutoScroll = true
        };
        var list = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent
        };
        list.Controls.Add(MakeTitle(Localization.T("news.title")));
        _newsList = list;

        // Пока список новостей подтягивается, показываем переливающиеся карточки-заглушки (п.15).
        for (var i = 0; i < 3; i++)
        {
            var card = CreateSkeleton(720, 92, alpha: 110);
            card.Margin = new Padding(0, 0, 0, 10);
            card.SetBlocks(
                new RectangleF(0.02f, 0.14f, 0.1f, 0.2f),
                new RectangleF(0.16f, 0.2f, 0.14f, 0.12f),
                new RectangleF(0.02f, 0.48f, 0.5f, 0.18f),
                new RectangleF(0.02f, 0.78f, 0.82f, 0.12f));
            list.Controls.Add(card);
        }
        outer.Controls.Add(list);

        _newsLoadTimer = new System.Windows.Forms.Timer { Interval = 700 };
        _newsLoadTimer.Tick += (_, _) =>
        {
            _newsLoadTimer!.Stop();
            _newsLoadTimer.Dispose();
            _newsLoadTimer = null;
            PopulateNewsList();
        };
        _newsLoadTimer.Start();
        return outer;
    }

    /// <summary>Заменяет заглушки на реальные карточки новостей после короткой задержки (п.15).</summary>
    private void PopulateNewsList()
    {
        foreach (var control in _newsList.Controls.Cast<Control>().ToArray())
        {
            if (control is not SkeletonPanel skeleton)
                continue;
            _newsList.Controls.Remove(skeleton);
            DropSkeleton(skeleton);
        }
        foreach (var item in NewsItems())
            _newsList.Controls.Add(BuildNewsCard(item.Tag, item.Date, item.Title, item.Body, item.IsFix));
    }

    private readonly record struct NewsItem(string Tag, string Date, string Title, string Body, bool IsFix);

    /// <summary>Встроенный локальный список новостей/патчноутов проекта (п.6).</summary>
    private static IEnumerable<NewsItem> NewsItems()
    {
        yield return new NewsItem("news.tag.update", "2026-11-30", "Lostinfog 1.0.1",
            "Новый лаунчер Lostinfog: цветовые темы, статус сервера, прогресс загрузки с ETA и трей.", false);
        yield return new NewsItem("news.tag.fix", "2026-11-28", "Синхронизация сборки",
            "Исправлена сверка обязательных модов сервера и очистка кэша после сбоя.", true);
        yield return new NewsItem("news.tag.update", "2026-11-25", "Свой фон и звуки",
            "Добавлены свои обои лаунчера, UI-звуки и масштаб интерфейса.", false);
    }

    private Control BuildNewsCard(string tagKey, string date, string title, string body, bool isFix)
    {
        var card = new Panel
        {
            Width = 720,
            Height = 92,
            BackColor = _launcherTheme.Panel,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(16, 12, 16, 12)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(_launcherTheme.Accent, 3);
            e.Graphics.DrawLine(pen, 0, 0, 0, card.Height);
        };
        var badge = new Label
        {
            Text = Localization.T(tagKey),
            AutoSize = true,
            ForeColor = DarkText,
            BackColor = isFix ? WarningColor : _launcherTheme.Accent,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(8, 3, 8, 3),
            Location = new Point(16, 12)
        };
        var dateLabel = new Label
        {
            Text = date,
            AutoSize = true,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9f),
            Location = new Point(90, 15)
        };
        var titleLabel = new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            Location = new Point(16, 42)
        };
        var bodyLabel = new Label
        {
            Text = body,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9.5f),
            Location = new Point(16, 66),
            Width = 688,
            AutoEllipsis = true
        };
        card.Controls.Add(badge);
        card.Controls.Add(dateLabel);
        card.Controls.Add(titleLabel);
        card.Controls.Add(bodyLabel);
        return card;
    }

    // ───────────────────────── Вкладка «Консоль» (п.13) ─────────────────────────

    private Control BuildConsoleTab()
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = _launcherTheme.Background,
            Padding = new Padding(28, 20, 28, 20)
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        host.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        host.Controls.Add(MakeTitle(Localization.T("console.title")), 0, 0);

        var toolbar = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var refresh = CreateSmallButton(Localization.T("status.server.refresh"), RefreshConsole);
        refresh.Margin = new Padding(0, 4, 6, 4);
        var copy = CreateActionButton(Localization.T("console.copy"), CopyCrashSummary);
        copy.Margin = new Padding(0, 4, 12, 4);
        _consolePath = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9f),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        toolbar.Controls.Add(refresh, 0, 0);
        toolbar.Controls.Add(copy, 1, 0);
        toolbar.Controls.Add(_consolePath, 2, 0);
        host.Controls.Add(toolbar, 0, 1);

        _consoleText = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Blend(_launcherTheme.Panel, Color.Black, 0.35),
            ForeColor = TextColor,
            Font = new Font("Consolas", 9.75f),
            ScrollBars = RichTextBoxScrollBars.Both,
            WordWrap = false,
            TabStop = false,
            DetectUrls = false,
            Text = Localization.T("console.empty")
        };
        host.Controls.Add(_consoleText, 0, 2);
        return host;
    }

    /// <summary>Путь к самому свежему логу игры или лаунчера (п.13).</summary>
    private string? ResolveConsoleLogPath()
    {
        var candidates = new List<string>();
        if (!string.IsNullOrEmpty(_gameLogPath) && File.Exists(_gameLogPath))
            candidates.Add(_gameLogPath);
        var latest = Path.Combine(_config.ResolvedGameDirectory(), "logs", "latest.log");
        if (File.Exists(latest))
            candidates.Add(latest);
        if (File.Exists(AppPaths.LauncherLogFile))
            candidates.Add(AppPaths.LauncherLogFile);
        return candidates
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    /// <summary>Перечитывает хвост лога и подсвечивает ERROR/WARN (п.13).</summary>
    private void RefreshConsole()
    {
        if (_consoleText is null || _consoleText.IsDisposed)
            return;
        var path = ResolveConsoleLogPath();
        _consolePath.Text = path ?? Localization.T("console.empty");
        if (path is null)
            return;
        try
        {
            var info = new FileInfo(path);
            if (info.LastWriteTimeUtc.Ticks == _consoleLastWriteTicks)
                return;
            _consoleLastWriteTicks = info.LastWriteTimeUtc.Ticks;
            var lines = File.ReadLines(path).TakeLast(400).ToArray();
            var reason = ExplainCrash(lines);
            _consolePath.Text = $"{( _streamerMode ? Path.GetFileName(path) : path)}  •  {reason}";
            _consoleText.SuspendLayout();
            _consoleText.Clear();
            foreach (var line in lines)
                AppendConsoleLine(line);
            _consoleText.SelectionStart = _consoleText.TextLength;
            _consoleText.ScrollToCaret();
            _consoleText.ResumeLayout();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Лог занят другим процессом — попробуем на следующем тике.
        }
    }

    private void AppendConsoleLine(string line)
    {
        var (color, prefix) = line.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
            ? (ErrorColor, "")
            : line.Contains("WARN", StringComparison.OrdinalIgnoreCase)
                ? (WarningColor, "")
                : (TextColor, "");
        _consoleText.SelectionColor = color;
        _consoleText.AppendText(prefix + line + Environment.NewLine);
    }

    /// <summary>Копирует суть ошибок из лога и, если есть, свежий краш-репорт (п.13).</summary>
    private void CopyCrashSummary()
    {
        var path = ResolveConsoleLogPath();
        if (path is null)
        {
            ShowToast("Lostinfog", Localization.T("console.empty"), ToastKind.Info);
            return;
        }
        try
        {
            var errors = File.ReadLines(path)
                .Where(line => line.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
                               || line.Contains("Exception", StringComparison.OrdinalIgnoreCase))
                .TakeLast(40)
                .ToArray();
            var tail = File.ReadLines(path).TakeLast(400).ToArray();
            var text = Localization.T("console.reason.label", ExplainCrash(tail)) +
                       Environment.NewLine + Environment.NewLine +
                       (errors.Length > 0
                           ? string.Join(Environment.NewLine, errors)
                           : string.Join(Environment.NewLine, tail.TakeLast(40)));
            try { Clipboard.SetText(text); }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException) { }
            ShowToast("Lostinfog", Localization.T("console.errorShort"), ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Lostinfog", ex.Message, ToastKind.Error);
        }
    }

    private static string ExplainCrash(IEnumerable<string> lines)
    {
        var text = string.Join("\n", lines).ToLowerInvariant();
        if (text.Contains("outofmemory") || text.Contains("could not reserve enough space") ||
            text.Contains("not enough memory"))
            return Localization.T("console.reason.ram");
        if (text.Contains("unsupportedclassversion") || text.Contains("java version"))
            return Localization.T("console.reason.java");
        if (text.Contains("mixin apply failed") || text.Contains("modloadingexception") ||
            text.Contains("duplicate mods") || text.Contains("mod resolution"))
            return Localization.T("console.reason.mods");
        if (text.Contains("exception") || text.Contains("fatal"))
            return Localization.T("console.reason.generic");
        return Localization.T("console.reason.none");
    }

    // ───────────────────────── Вкладка «Настройки» ─────────────────────────

    private Control BuildSettingsTab()
    {
        var outer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _launcherTheme.Background,
            Padding = new Padding(28, 20, 28, 20),
            AutoScroll = true
        };
        _settingsOuter = outer;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = _launcherTheme.Panel,
            Padding = new Padding(24, 18, 24, 18)
        };
        _settingsGrid = grid;
        _settingsFilterRows.Clear();
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddSettingsRow(grid, MakeTitle(Localization.T("settings.title")), 44);
        _settingsSearch.Dock = DockStyle.Fill;
        _settingsSearch.PlaceholderText = Localization.T("settings.search");
        _settingsSearch.BackColor = FieldColor;
        _settingsSearch.ForeColor = TextColor;
        _settingsSearch.BorderStyle = BorderStyle.FixedSingle;
        _settingsSearch.Font = ThemeFontRegular;
        _settingsSearch.Margin = new Padding(0, 2, 0, 6);
        _settingsSearch.TextChanged -= SettingsSearchChanged;
        _settingsSearch.TextChanged += SettingsSearchChanged;
        AddSettingsRow(grid, _settingsSearch, 36);

        // Оперативная память.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.ram.label")), 30);
        var ramTop = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        ramTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ramTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        _ramValue.ForeColor = _launcherTheme.Accent;
        _ramValue.Font = new Font("Segoe UI", 14, FontStyle.Bold);
        _ramValue.Dock = DockStyle.Fill;
        _ramValue.TextAlign = ContentAlignment.MiddleLeft;
        var ramAuto = CreateSmallButton(Localization.T("settings.ram.auto"), ApplyAutoRam);
        ramAuto.Margin = new Padding(0, 3, 0, 3);
        ramTop.Controls.Add(_ramValue, 0, 0);
        ramTop.Controls.Add(ramAuto, 1, 0);
        AddSettingsRow(grid, ramTop, 40);

        _ramSlider.Minimum = 1024;
        var availableMb = (int)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024));
        _ramSlider.Maximum = Math.Clamp(availableMb - 2048, 2048, 32768);
        _ramSlider.TickFrequency = 4096;
        _ramSlider.SmallChange = 256;
        _ramSlider.LargeChange = 1024;
        _ramSlider.Dock = DockStyle.Fill;
        _config.RamMb = Math.Clamp(_config.RamMb, _ramSlider.Minimum, _ramSlider.Maximum);
        _ramSlider.Value = _config.RamMb;
        UpdateRamLabel();
        _ramSlider.Scroll += (_, _) =>
        {
            var snapped = Math.Clamp((int)Math.Round(_ramSlider.Value / 256.0) * 256,
                _ramSlider.Minimum, _ramSlider.Maximum);
            _ramSlider.Value = snapped;
            _config.RamMb = snapped;
            UpdateRamLabel();
            _config.Save();
        };
        AddSettingsRow(grid, _ramSlider, 54);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.ram.hint")), 28);
        _ramWarn = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = WarningColor,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Visible = false
        };
        AddSettingsRow(grid, _ramWarn, 26);

        // Java.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.java.label")), 30);
        var javaRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        _javaCombo.Dock = DockStyle.Fill;
        _javaCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _javaCombo.FlatStyle = FlatStyle.Flat;
        _javaCombo.BackColor = FieldColor;
        _javaCombo.ForeColor = TextColor;
        _javaCombo.Margin = new Padding(0, 6, 6, 6);
        _javaCombo.SelectedIndexChanged += (_, _) => SaveJavaSelection();
        var javaBrowse = CreateSmallButton(Localization.T("settings.java.browse"), BrowseJava);
        javaBrowse.Margin = new Padding(0, 6, 6, 6);
        var javaCheck = CreateSmallButton(Localization.T("settings.java.check"), CheckJava);
        javaCheck.Margin = new Padding(0, 6, 0, 6);
        javaRow.Controls.Add(_javaCombo, 0, 0);
        javaRow.Controls.Add(javaBrowse, 1, 0);
        javaRow.Controls.Add(javaCheck, 2, 0);
        AddSettingsRow(grid, javaRow, 44);
        FillJavaList();

        // Параметры окна.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.window.label")), 30);
        var windowRow = new TableLayoutPanel { ColumnCount = 5, RowCount = 1, Margin = new Padding(0) };
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        windowRow.Controls.Add(FieldLabel(Localization.T("settings.window.width")), 0, 0);
        _widthBox.Minimum = 640;
        _widthBox.Maximum = 7680;
        _widthBox.Increment = 10;
        _widthBox.Value = Math.Clamp(_config.ResolutionWidth, 640, 7680);
        _widthBox.Dock = DockStyle.Fill;
        _widthBox.BackColor = FieldColor;
        _widthBox.ForeColor = TextColor;
        _widthBox.BorderStyle = BorderStyle.FixedSingle;
        _widthBox.Margin = new Padding(0, 5, 12, 5);
        _widthBox.ValueChanged += (_, _) => { _config.ResolutionWidth = (int)_widthBox.Value; _config.Save(); };
        windowRow.Controls.Add(_widthBox, 1, 0);
        windowRow.Controls.Add(FieldLabel(Localization.T("settings.window.height")), 2, 0);
        _heightBox.Minimum = 480;
        _heightBox.Maximum = 4320;
        _heightBox.Increment = 10;
        _heightBox.Value = Math.Clamp(_config.ResolutionHeight, 480, 4320);
        _heightBox.Dock = DockStyle.Fill;
        _heightBox.BackColor = FieldColor;
        _heightBox.ForeColor = TextColor;
        _heightBox.BorderStyle = BorderStyle.FixedSingle;
        _heightBox.Margin = new Padding(0, 5, 12, 5);
        _heightBox.ValueChanged += (_, _) => { _config.ResolutionHeight = (int)_heightBox.Value; _config.Save(); };
        windowRow.Controls.Add(_heightBox, 3, 0);
        _fullscreenBox.Text = Localization.T("settings.window.fullscreen");
        _fullscreenBox.ForeColor = TextColor;
        _fullscreenBox.Dock = DockStyle.Fill;
        _fullscreenBox.Checked = _config.Fullscreen;
        _fullscreenBox.CheckedChanged += (_, _) => { _config.Fullscreen = _fullscreenBox.Checked; _config.Save(); };
        windowRow.Controls.Add(_fullscreenBox, 4, 0);
        AddSettingsRow(grid, windowRow, 44);

        // Быстрые пресеты разрешения окна игры (п.34): 1920x1080 / 1600x900 / 1280x720 + «Своё».
        var resolutionRow = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 4) };
        for (var column = 0; column < 3; column++)
            resolutionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        resolutionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var resolutions = new[] { (1920, 1080), (1600, 900), (1280, 720) };
        for (var i = 0; i < resolutions.Length; i++)
        {
            var (width, height) = resolutions[i];
            var presetButton = CreateSmallButton($"{width}×{height}", () =>
            {
                _widthBox.Value = Math.Clamp(width, (int)_widthBox.Minimum, (int)_widthBox.Maximum);
                _heightBox.Value = Math.Clamp(height, (int)_heightBox.Minimum, (int)_heightBox.Maximum);
            });
            presetButton.Margin = new Padding(0, 2, 8, 2);
            resolutionRow.Controls.Add(presetButton, i, 0);
        }
        resolutionRow.Controls.Add(new Label
        {
            Text = Localization.T("settings.window.custom"),
            ForeColor = MutedColor,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = ThemeFontRegular
        }, 3, 0);
        AddSettingsRow(grid, resolutionRow, 38);

        // Пресеты графики «под FPS»: пишутся прямо в options.txt игры.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.presets.label")), 30);
        AddSettingsRow(grid, BuildGraphicsPresetsRow(), 44);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.presets.hint")), 26);

        // Дополнительные аргументы JVM.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.jvm.label")), 30);
        _extraArgs.Dock = DockStyle.Fill;
        _extraArgs.BackColor = FieldColor;
        _extraArgs.ForeColor = TextColor;
        _extraArgs.BorderStyle = BorderStyle.FixedSingle;
        _extraArgs.Text = _config.ExtraJvmArgs;
        _extraArgs.TextChanged += (_, _) => { _config.ExtraJvmArgs = _extraArgs.Text; _config.Save(); };
        AddSettingsRow(grid, _extraArgs, 34);

        // Текстурпаки клиента: подключение и переключение прямо из лаунчера.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.packs.label")), 30);
        AddSettingsRow(grid, BuildResourcePackToolbar(), 40);
        _resourcePackList = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0)
        };
        AddSettingsRow(grid, _resourcePackList, 168);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.packs.hint")), 26);

        // Обслуживание.
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.maintenance.label")), 34);
        var serviceRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        serviceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        serviceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        serviceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        var installButton = CreateActionButton(Localization.T("settings.maintenance.install"), () => InstallGameAsync(force: false));
        installButton.Margin = new Padding(0, 0, 6, 0);
        var verifyButton = CreateActionButton(Localization.T("settings.maintenance.verify"), () => InstallGameAsync(force: true));
        verifyButton.Margin = new Padding(0, 0, 6, 0);
        var cacheButton = CreateActionButton(Localization.T("settings.maintenance.cache"), ClearCache);
        cacheButton.Margin = new Padding(0);
        serviceRow.Controls.Add(installButton, 0, 0);
        serviceRow.Controls.Add(verifyButton, 1, 0);
        serviceRow.Controls.Add(cacheButton, 2, 0);
        AddSettingsRow(grid, serviceRow, 46);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.maintenance.hint")), 26);

        // Общие ресурсы между сборками: junction-ссылки на libraries/assets (п.46).
        var sharedButton = CreateActionButton(Localization.T("settings.shared.button"), EnableSharedResources);
        AddSettingsRow(grid, sharedButton, 42);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.shared.hint")), 26);

        // Быстрый доступ к файлам: только логи диагностики (пути к сборке/модам не раскрываются).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.files.label")), 30);
        var pathsRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        pathsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pathsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var openLogs = CreateActionButton(Localization.T("settings.files.logs"), () => OpenFolder(AppPaths.LogsDirectory));
        openLogs.Margin = new Padding(0, 0, 6, 0);
        var cleanLogs = CreateActionButton(Localization.T("settings.logs.clean"), CleanLogsAndCache);
        cleanLogs.Margin = new Padding(6, 0, 0, 0);
        pathsRow.Controls.Add(openLogs, 0, 0);
        pathsRow.Controls.Add(cleanLogs, 1, 0);
        AddSettingsRow(grid, pathsRow, 46);

        // Системная информация о ПК (п.40).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.sysinfo.label")), 30);
        AddSettingsRow(grid, BuildSystemInfoRow(), 104);

        // Масштаб интерфейса: кнопки − / 100% / + (п.16).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.scale.label")), 30);
        var scaleRow = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Margin = new Padding(0) };
        scaleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        scaleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        scaleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        scaleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var scaleValue = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = _launcherTheme.Accent,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            Text = _config.UiScalePercent + "%"
        };
        var minusButton = CreateSmallButton("−", () => SetUiScale(_config.UiScalePercent - 5, scaleValue));
        minusButton.Margin = new Padding(0, 4, 6, 4);
        var plusButton = CreateSmallButton("+", () => SetUiScale(_config.UiScalePercent + 5, scaleValue));
        plusButton.Margin = new Padding(0, 4, 6, 4);
        var resetButton = CreateSmallButton("100%", () => SetUiScale(100, scaleValue));
        resetButton.Margin = new Padding(0, 4, 0, 4);
        scaleRow.Controls.Add(minusButton, 0, 0);
        scaleRow.Controls.Add(scaleValue, 1, 0);
        scaleRow.Controls.Add(plusButton, 2, 0);
        scaleRow.Controls.Add(resetButton, 3, 0);
        AddSettingsRow(grid, scaleRow, 40);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.scale.hint")), 26);

        // Системная интеграция: автозапуск, трей, энергосбережение, сводка сессии (п.31/55/57/58).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.autostart.label")), 30);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.autostart.label"),
            _config.AutostartWithWindows, value =>
            {
                _config.AutostartWithWindows = value;
                _config.Save();
                SetAutostart(value);
            }), 32);
        AddSettingsRow(grid, CreateToggle(Localization.T("tray.hint.settings"),
            _config.HideOnLaunch, value => { _config.HideOnLaunch = value; _config.Save(); }), 32);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.power.label"),
            _config.PowerSaverOnBattery, value =>
            {
                _config.PowerSaverOnBattery = value;
                _config.Save();
                UpdatePowerState();
            }), 32);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.telemetry.label"),
            _config.SessionTelemetry, value => { _config.SessionTelemetry = value; _config.Save(); }), 32);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.autostart.hint")), 24);

        // Диагностика сети: пингер и трассировка до сервера Lostinfog (п.53).
        AddSettingsRow(grid, SectionLabel(Localization.T("diag.label")), 30);
        var diagRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        diagRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        diagRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var pingButton = CreateActionButton(Localization.T("diag.ping"), () => RunNetworkDiagnostics(false));
        pingButton.Margin = new Padding(0, 0, 6, 0);
        var traceButton = CreateActionButton(Localization.T("diag.trace"), () => RunNetworkDiagnostics(true));
        traceButton.Margin = new Padding(6, 0, 0, 0);
        diagRow.Controls.Add(pingButton, 0, 0);
        diagRow.Controls.Add(traceButton, 1, 0);
        AddSettingsRow(grid, diagRow, 46);

        // Резервная копия всех настроек в один JSON (п.59).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.backup.label")), 30);
        var backupRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        backupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        backupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var exportButton = CreateActionButton(Localization.T("settings.backup.export"), ExportSettings);
        exportButton.Margin = new Padding(0, 0, 6, 0);
        var importButton = CreateActionButton(Localization.T("settings.backup.import"), ImportSettings);
        importButton.Margin = new Padding(6, 0, 0, 0);
        backupRow.Controls.Add(exportButton, 0, 0);
        backupRow.Controls.Add(importButton, 1, 0);
        AddSettingsRow(grid, backupRow, 46);

        // Сборка: синхронизация модов, экспорт/импорт конфигурации, импорт по ссылке (п.41/42/47).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.buildsync.label")), 30);
        var syncButton = CreateActionButton(Localization.T("settings.buildsync.button"), SyncModsWithManifest);
        AddSettingsRow(grid, syncButton, 42);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.buildsync.hint")), 24);

        AddSettingsRow(grid, SectionLabel(Localization.T("settings.buildexport.label")), 30);
        var buildRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        buildRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buildRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var buildExport = CreateActionButton(Localization.T("settings.buildexport.export"), ExportBuildZip);
        buildExport.Margin = new Padding(0, 0, 6, 0);
        var buildImport = CreateActionButton(Localization.T("settings.buildexport.import"), ImportBuildZip);
        buildImport.Margin = new Padding(6, 0, 0, 0);
        buildRow.Controls.Add(buildExport, 0, 0);
        buildRow.Controls.Add(buildImport, 1, 0);
        AddSettingsRow(grid, buildRow, 46);

        AddSettingsRow(grid, SectionLabel(Localization.T("settings.importurl.label")), 30);
        var urlButton = CreateActionButton(Localization.T("settings.importurl.button"), ImportByUrl);
        AddSettingsRow(grid, urlButton, 42);

        AddSettingsRow(grid, SectionLabel(Localization.T("settings.changelog.label")), 30);
        var changelogButton = CreateActionButton(Localization.T("settings.changelog.button"), ShowChangelog);
        AddSettingsRow(grid, changelogButton, 42);

        AddSettingsRow(grid, SectionLabel(Localization.T("settings.shots.label")), 30);
        var shotsButton = CreateActionButton(Localization.T("settings.shots.open"), OpenScreenshotGallery);
        AddSettingsRow(grid, shotsButton, 42);

        // Аккаунт и интеграции: войсчат, синхронизация, стример-режим, Discord RPC (п.45/48/49/50).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.voice.label")), 30);
        var voiceChatStatus = CreateToggle(Localization.T("settings.voice.alwaysOn"), true, _ => { });
        voiceChatStatus.Enabled = false;
        AddSettingsRow(grid, voiceChatStatus, 32);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.voice.hint")), 22);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.cloud.label"),
            _config.CloudSync, value =>
            {
                _config.CloudSync = value;
                _config.Save();
                if (value)
                    SaveProfileSync();
            }), 32);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.cloud.hint")), 22);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.streamer.label"),
            _config.StreamerMode, value =>
            {
                _config.StreamerMode = value;
                _streamerMode = value;
                _config.Save();
                if (value)
                    ShowToast("Lostinfog", Localization.T("settings.streamer.on"), ToastKind.Info);
            }), 32);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.discordrpc.label"),
            _config.DiscordRpcEnabled, value =>
            {
                _config.DiscordRpcEnabled = value;
                _config.Save();
                if (value)
                    InitializeDiscordRpc();
                else
                {
                    _discord?.Dispose();
                    _discord = null;
                }
            }), 32);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.streamer.hint")), 22);

        // Оптимизация запуска: игровой буст и отключение телеметрии (п.32/37).
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.boost.label")), 30);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.boost.label"),
            _config.GameBoost, value => { _config.GameBoost = value; _config.Save(); }), 32);
        AddSettingsRow(grid, CreateToggle(Localization.T("settings.telemetry37.label"),
            _config.DisableTelemetry, value => { _config.DisableTelemetry = value; _config.Save(); }), 32);
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.telemetry37.hint")), 22);

        var factoryResetButton = CreateActionButton(Localization.T("settings.reset"), ResetLauncherSettings);
        AddSettingsRow(grid, factoryResetButton, 46);

        outer.Controls.Add(grid);
        // Список паков/сборок читается лениво: до загрузки показываем заглушки-скелетоны (п.15).
        _resourcePackList.Controls.Add(BuildPacksSkeleton());
        return outer;
    }

    /// <summary>Заглушки-скелетоны для списка ресурспаков/сборок, пока он ещё читается (п.15).</summary>
    private SkeletonPanel BuildPacksSkeleton()
    {
        _packsSkeleton = CreateSkeleton(560, 96, alpha: 110);
        _packsSkeleton.Margin = new Padding(0);
        _packsSkeleton.SetBlocks(
            new RectangleF(0f, 0.08f, 0.6f, 0.22f),
            new RectangleF(0f, 0.42f, 0.82f, 0.2f),
            new RectangleF(0f, 0.74f, 0.45f, 0.2f));
        return _packsSkeleton;
    }

    private void AddSettingsRow(TableLayoutPanel grid, Control control, int height)
    {
        var index = grid.RowCount;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0);
        grid.Controls.Add(control, 0, index);
        grid.RowCount = index + 1;
        if (ReferenceEquals(grid, _settingsGrid) && index > 0 &&
            !ReferenceEquals(control, _settingsSearch))
            _settingsFilterRows.Add((control, height));
    }

    private void SettingsSearchChanged(object? sender, EventArgs e) => ApplySettingsSearch();

    private void ApplySettingsSearch()
    {
        if (_settingsGrid is null)
            return;
        var query = _settingsSearch.Text.Trim();
        foreach (var (control, height) in _settingsFilterRows)
        {
            var visible = query.Length == 0 ||
                GetSettingsSearchText(control).Contains(query, StringComparison.CurrentCultureIgnoreCase);
            var row = _settingsGrid.GetRow(control);
            if (row < 0 || row >= _settingsGrid.RowStyles.Count)
                continue;
            _settingsGrid.RowStyles[row].Height = visible ? height : 0;
            control.Visible = visible;
        }
        _settingsGrid.PerformLayout();
    }

    private static string GetSettingsSearchText(Control control)
    {
        var text = new StringBuilder(control.Text);
        foreach (Control child in control.Controls)
            text.Append(' ').Append(GetSettingsSearchText(child));
        return text.ToString();
    }

    private void ResetLauncherSettings()
    {
        var confirm = MessageBox.Show(this, Localization.T("settings.reset.confirm"),
            Localization.T("settings.reset"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
            return;
        try
        {
            File.Delete(AppPaths.ConfigFile);
            File.Delete(AppPaths.AppearanceFile);
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Application.Exit();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            ShowToast("Lostinfog", ex.Message, ToastKind.Error);
        }
    }

    private void UpdateRamLabel()
    {
        var gb = _config.RamMb / 1024.0;
        _ramValue.Text = Localization.T("settings.ram.value", _config.RamMb, gb.ToString("0.#"));
        UpdateRamWarning();
    }

    /// <summary>Подсвечивает предупреждение, если игре выделено больше 85% всей памяти ПК.</summary>
    private void UpdateRamWarning()
    {
        if (_ramWarn is null)
            return;
        var total = HardwareInfo.TotalRamMb;
        var overLimit = total > 0 && _config.RamMb > total * 0.85;
        _ramWarn.Text = overLimit ? Localization.T("settings.ram.warn") : "";
        _ramWarn.Visible = overLimit;
    }

    /// <summary>Автоподбор объёма ОЗУ под текущий ПК (50% доступной памяти, 2–8 ГБ).</summary>
    private void ApplyAutoRam()
    {
        var auto = Math.Clamp(HardwareInfo.AutoRamMb(), _ramSlider.Minimum, _ramSlider.Maximum);
        _config.RamMb = auto;
        _config.RamAutoTuned = true;
        _ramSlider.Value = auto;
        UpdateRamLabel();
        _config.Save();
        ShowToast("Lostinfog", _ramValue.Text, ToastKind.Success);
    }

    /// <summary>Ручная очистка кэша и старых логов из настроек.</summary>
    private void CleanLogsAndCache()
    {
        if (_busy || _launching)
            return;
        try
        {
            GameInstaller.ClearCache();
            var removed = LogMaintenance.CleanOldLogs(7);
            var message = Localization.T("status.logs.cleaned", removed);
            SetStatus(message, false);
            ShowToast("Lostinfog", message, ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("status.cache.failed", ex.Message), true);
        }
    }

    private static Label SectionLabel(string text) => new()
    {
        Text = text,
        ForeColor = MutedColor,
        Dock = DockStyle.Fill,
        AutoSize = false,
        TextAlign = ContentAlignment.BottomLeft
    };

    /// <summary>Карточка «Железо в 1 клик»: CPU/GPU/RAM/ОС/Java + кнопка копирования (п.40).</summary>
    private Control BuildSystemInfoRow()
    {
        var panel = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        _sysInfoText = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI", 9f),
            Text = "…"
        };
        panel.Controls.Add(_sysInfoText, 0, 0);
        var copy = CreateSmallButton(Localization.T("settings.sysinfo.copy"), CopySystemInfo);
        panel.Controls.Add(copy, 0, 1);
        return panel;
    }

    /// <summary>Заполняет карточку железа один раз (WMI-запросы недешёвые).</summary>
    private void FillSystemInfo()
    {
        if (_sysInfoLoaded || _sysInfoText is null)
            return;
        _sysInfoLoaded = true;
        Task.Run(BuildSystemInfoText).ContinueWith(task =>
        {
            if (IsDisposed || !task.IsCompletedSuccessfully)
                return;
            RunOnUi(() => _sysInfoText.Text = task.Result);
        });
    }

    private string BuildSystemInfoText()
    {
        var totalGb = HardwareInfo.TotalRamMb / 1024.0;
        var freeGb = HardwareInfo.AvailableRamMb / 1024.0;
        var java = JavaLocator.Probe(JavaLocator.Resolve(_config));
        return string.Join(Environment.NewLine,
            $"CPU: {HardwareInfo.CpuName}",
            $"GPU: {HardwareInfo.GpuName}",
            $"RAM: {totalGb:0.#} GB ({freeGb:0.#} GB free)",
            $"Windows {Environment.OSVersion.Version} • Java {(string.IsNullOrEmpty(java) ? "n/a" : java)}");
    }

    private void CopySystemInfo()
    {
        try
        {
            Clipboard.SetText(BuildSystemInfoText());
            ShowToast("Lostinfog", Localization.T("settings.sysinfo.copied"), ToastKind.Success);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            // Буфер обмена мог быть занят — не роняем лаунчер.
        }
    }

    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        ForeColor = TextColor,
        Dock = DockStyle.Fill,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0)
    };

    // ───────────────────────── Пресеты графики ─────────────────────────

    /// <summary>Кнопки-пресеты графики «под FPS»: пишут настройки прямо в options.txt игры.</summary>
    private Control BuildGraphicsPresetsRow()
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0, 4, 0, 4)
        };
        _graphicsPresetId = GraphicsPresets.Detect(_config.ResolvedGameDirectory());
        _graphicsPresetButtons.Clear();
        foreach (var preset in GraphicsPresets.All)
        {
            var target = preset;
            var button = new Button
            {
                Text = PresetName(target),
                AutoSize = false,
                Size = new Size(150, 32),
                FlatStyle = FlatStyle.Flat,
                Font = ThemeFontRegular,
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Tag = target
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => ApplyGraphicsPreset(target);
            EnableHoverFade(button, () =>
                string.Equals(target.Id, _graphicsPresetId, StringComparison.OrdinalIgnoreCase)
                    ? _launcherTheme.Accent
                    : FieldColor);
            _graphicsPresetButtons.Add((button, target));
            flow.Controls.Add(button);
        }
        RefreshGraphicsPresetButtons();
        return flow;
    }

    private static string PresetName(GraphicsPreset preset) =>
        Localization.T($"preset.{preset.Id}.name");

    private static string PresetDescription(GraphicsPreset preset) =>
        Localization.T($"preset.{preset.Id}.desc");

    private void ApplyGraphicsPreset(GraphicsPreset preset)
    {
        GraphicsPresets.Apply(_config.ResolvedGameDirectory(), preset);
        _graphicsPresetId = preset.Id;
        RefreshGraphicsPresetButtons();
        SetStatus(Localization.T("status.preset.applied", PresetName(preset), PresetDescription(preset)), false);
    }

    private void RefreshGraphicsPresetButtons()
    {
        foreach (var (button, preset) in _graphicsPresetButtons)
        {
            var selected = string.Equals(preset.Id, _graphicsPresetId, StringComparison.OrdinalIgnoreCase);
            button.BackColor = selected ? _launcherTheme.Accent : FieldColor;
            button.ForeColor = selected ? DarkText : TextColor;
            button.FlatAppearance.BorderSize = selected ? 2 : 0;
            button.FlatAppearance.BorderColor = selected ? Color.White : button.BackColor;
            button.Font = selected ? ThemeFontBold : ThemeFontRegular;
        }
    }

    // ───────────────────────── Текстурпаки ─────────────────────────

    private Control BuildResourcePackToolbar()
    {
        var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        var add = CreateSmallButton(Localization.T("settings.packs.add"), ImportResourcePack);
        add.Margin = new Padding(0, 4, 6, 4);
        var open = CreateSmallButton(Localization.T("settings.packs.open"), OpenResourcePackFolder);
        open.Margin = new Padding(0, 4, 6, 4);
        var refresh = CreateSmallButton(Localization.T("settings.packs.refresh"), RefreshResourcePacks);
        refresh.Margin = new Padding(0, 4, 0, 4);
        row.Controls.Add(add, 0, 0);
        row.Controls.Add(open, 1, 0);
        row.Controls.Add(refresh, 2, 0);
        return row;
    }

    /// <summary>
    /// Пересобирает список текстурпаков. Чтение папок и декодирование иконок идёт в фоне,
    /// поэтому даже десятки паков не подвешивают интерфейс.
    /// </summary>
    private void RefreshResourcePacks()
    {
        if (_resourcePackList is null)
            return;
        ClearResourcePackRows();
        // Пока список читается в фоне, показываем переливающиеся заглушки (п.15).
        _resourcePackList.Controls.Add(BuildPacksSkeleton());

        var gameDirectory = _config.ResolvedGameDirectory();
        Task.Run(() =>
        {
            try
            {
                return ResourcePackService.List(gameDirectory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }).ContinueWith(task =>
        {
            if (IsDisposed)
                return;
            RunOnUi(() => ApplyResourcePacks(task.Result));
        });
    }

    /// <summary>Применяет загруженный список паков на UI-потоке.</summary>
    private void ApplyResourcePacks(IReadOnlyList<ResourcePack>? packs)
    {
        if (_resourcePackList is null || _resourcePackList.IsDisposed)
            return;
        ClearResourcePackRows();
        if (packs is null)
        {
            SetStatus(Localization.T("status.packs.failed"), true);
            return;
        }
        if (packs.Count == 0)
        {
            _resourcePackList.Controls.Add(new Label
            {
                Text = Localization.T("settings.packs.empty"),
                ForeColor = MutedColor,
                AutoSize = false,
                Size = new Size(560, 28),
                TextAlign = ContentAlignment.MiddleLeft
            });
            return;
        }
        foreach (var pack in packs)
            _resourcePackList.Controls.Add(BuildResourcePackRow(pack));
    }

    /// <summary>Освобождает прежние строки паков вместе с их иконками.</summary>
    private void ClearResourcePackRows()
    {
        if (_resourcePackList is null)
            return;
        // Снимок списка перед очисткой: Dispose изменяет коллекцию Controls, поэтому
        // перебирать её напрямую нельзя.
        var rows = _resourcePackList.Controls.Cast<Control>().ToArray();
        _resourcePackList.Controls.Clear();
        foreach (var old in rows)
        {
            foreach (Control child in old.Controls)
            {
                if (child is PictureBox { Image: { } image } picture)
                {
                    picture.Image = null;
                    image.Dispose();
                }
            }
            // Скелетоны снимаем с анимации, иначе список заглушек копился бы при перезагрузках (п.15).
            if (old is SkeletonPanel skeleton)
                _skeletons.Remove(skeleton);
            old.Dispose();
        }
    }

    private Control BuildResourcePackRow(ResourcePack pack)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 1,
            Width = 640,
            Height = 48,
            Margin = new Padding(0, 2, 0, 2),
            BackColor = FieldColor
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));

        var icon = new PictureBox
        {
            Size = new Size(32, 32),
            SizeMode = PictureBoxSizeMode.Zoom,
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 8, 6, 8),
            Image = pack.Icon
        };
        row.Controls.Add(icon, 0, 0);

        var toggle = new CheckBox
        {
            Text = string.IsNullOrWhiteSpace(pack.Description)
                ? pack.DisplayName
                : $"{pack.DisplayName} — {pack.Description}",
            Checked = pack.Enabled,
            ForeColor = TextColor,
            FlatStyle = FlatStyle.Flat,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 4, 6, 4),
            Tag = pack.Name
        };
        toggle.CheckedChanged += (_, _) => SaveEnabledResourcePacks();
        row.Controls.Add(toggle, 1, 0);

        var remove = CreateSmallButton(Localization.T("settings.packs.remove"), () =>
        {
            try
            {
                ResourcePackService.Remove(_config.ResolvedGameDirectory(), pack);
                SetStatus(Localization.T("status.pack.removed", pack.DisplayName), false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetStatus(Localization.T("status.pack.removeFailed", ex.Message), true);
            }
            RefreshResourcePacks();
            SaveEnabledResourcePacks();
        });
        remove.Margin = new Padding(0, 8, 6, 8);
        row.Controls.Add(remove, 2, 0);
        return row;
    }

    /// <summary>Пишет список включённых паков в options.txt, сохраняя порядок в списке.</summary>
    private void SaveEnabledResourcePacks()
    {
        var names = new List<string>();
        foreach (Control row in _resourcePackList.Controls)
        {
            if (row is not TableLayoutPanel { Controls.Count: > 1 } table)
                continue;
            if (table.GetControlFromPosition(1, 0) is CheckBox { Checked: true } toggle &&
                toggle.Tag is string name)
                names.Add(name);
        }
        ResourcePackService.SetEnabled(_config.ResolvedGameDirectory(), names);
    }

    private void ImportResourcePack()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Localization.T("dialog.pack.title"),
            Filter = $"{Localization.T("dialog.pack.filter")}|*.zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var name = ResourcePackService.Import(_config.ResolvedGameDirectory(), dialog.FileName);
            SetStatus(Localization.T("status.pack.added", name), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("status.pack.addFailed", ex.Message), true);
        }
        RefreshResourcePacks();
    }

    private void OpenResourcePackFolder() =>
        OpenFolder(ResourcePackService.DirectoryFor(_config.ResolvedGameDirectory()));

    /// <summary>Открывает папку в Проводнике, создавая её при необходимости.</summary>
    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            SetStatus(Localization.T("status.folder.failed", ex.Message), true);
        }
    }

    private Button CreateSmallButton(string text, Action onClick)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = SecondaryColor,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        EnableHoverFade(button, () => SecondaryColor);
        return button;
    }

    private Button CreateActionButton(string text, Action onClick)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = _launcherTheme.Accent,
            ForeColor = DarkText,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        EnableHoverFade(button, () => _launcherTheme.Accent);
        return button;
    }

    /// <summary>Тумблер-галочка для настроек (системная интеграция, диагностика) — п.31/55/57/58.</summary>
    private CheckBox CreateToggle(string text, bool value, Action<bool> onChanged)
    {
        var box = new CheckBox
        {
            Text = text,
            Checked = value,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            ForeColor = TextColor,
            Font = new Font("Segoe UI", 10, FontStyle.Regular),
            Cursor = Cursors.Hand,
            Padding = new Padding(4, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };
        box.CheckedChanged += (_, _) => onChanged(box.Checked);
        return box;
    }

    // ───────────────────────── Вкладка «Кастомизация» ─────────────────────────

    private Control BuildCustomizationTab()
    {
        var outer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _launcherTheme.Background,
            Padding = new Padding(28, 20, 28, 20),
            AutoScroll = true
        };
        _customOuter = outer;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = _launcherTheme.Panel,
            Padding = new Padding(24, 18, 24, 18)
        };
        _customGrid = grid;
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddSettingsRow(grid, MakeTitle(Localization.T("custom.title")), 44);

        _linkThemes = new CheckBox
        {
            Text = Localization.T("custom.link"),
            AutoSize = true,
            Checked = _appearance.ThemesLinked,
            BackColor = _launcherTheme.Panel,
            ForeColor = _launcherTheme.Text,
            Font = ThemeFontRegular,
            Margin = new Padding(0, 4, 0, 4)
        };
        _linkThemes.CheckedChanged += (_, _) =>
        {
            _appearance.ThemesLinked = _linkThemes.Checked;
            if (_appearance.ThemesLinked)
                SelectTheme(false, _launcherTheme);
            else
                _appearance.Save();
        };
        AddSettingsRow(grid, _linkThemes, 30);

        // Раздел «Лаунчер».
        AddSettingsRow(grid, SectionLabel(Localization.T("custom.launcher.section")), 30);
        _launcherPreview = CreatePreviewPanel(game: false);
        AddSettingsRow(grid, _launcherPreview, 150);
        AddSettingsRow(grid, BuildThemeChooser(game: false), 40);
        AddSettingsRow(grid, BuildHexPickerRow(), 40);
        AddSettingsRow(grid, BuildBackgroundChooser(game: false), 40);

        // Обои (п.3): встроенные варианты Lostinfog, видео-фон и яркость обоев.
        AddSettingsRow(grid, SectionLabel(Localization.T("custom.builtin.label")), 26);
        AddSettingsRow(grid, BuildBuiltInBackgroundChooser(), 40);
        var videoRow = new TableLayoutPanel { ColumnCount = 1, RowCount = 1, Margin = new Padding(0) };
        var videoButton = CreateSmallButton(Localization.T("custom.video.button"), ChooseVideoBackground);
        videoButton.Margin = new Padding(0, 4, 0, 4);
        videoRow.Controls.Add(videoButton, 0, 0);
        AddSettingsRow(grid, videoRow, 40);
        AddSettingsRow(grid, BuildSliderRow(
            Localization.T("custom.brightness.label"), 30, 100,
            _appearance.BackgroundBrightness,
            value => value + "%",
            value =>
            {
                _appearance.BackgroundBrightness = value;
                _appearance.Save();
                RefreshRootBackground();
            }), 42);

        // Раздел «Игра».
        AddSettingsRow(grid, SectionLabel(Localization.T("custom.game.section")), 30);
        _gamePreview = CreatePreviewPanel(game: true);
        AddSettingsRow(grid, _gamePreview, 150);
        AddSettingsRow(grid, BuildThemeChooser(game: true), 40);
        AddSettingsRow(grid, BuildBackgroundChooser(game: true), 40);

        // ── Анимации и эффекты ──
        AddSettingsRow(grid, SectionLabel(Localization.T("settings.animations.title")), 32);

        var styleRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 2) };
        styleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        styleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        styleRow.Controls.Add(FieldLabel(Localization.T("settings.animations.style")), 0, 0);
        var styleCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Dock = DockStyle.Fill,
            BackColor = FieldColor,
            ForeColor = TextColor,
            Margin = new Padding(0, 4, 0, 4)
        };
        styleCombo.Items.AddRange(new object[]
        {
            Localization.T("settings.animations.style.spring"),
            Localization.T("settings.animations.style.gentle"),
            Localization.T("settings.animations.style.fast"),
            Localization.T("settings.animations.style.off")
        });
        styleCombo.SelectedIndex = Math.Clamp(_appearance.AnimationStyle, 0, 3);
        styleCombo.SelectedIndexChanged += (_, _) =>
        {
            _appearance.AnimationStyle = styleCombo.SelectedIndex;
            _appearance.Save();
            Motion.Configure(_appearance.AnimationStyle, _appearance.AnimationSpeed, _appearance.AnimationIntensity);
            SoundHelper.Play(UiSound.Notify);
        };
        styleRow.Controls.Add(styleCombo, 1, 0);
        AddSettingsRow(grid, styleRow, 40);

        AddSettingsRow(grid, BuildSliderRow(
            Localization.T("settings.animations.speed"), 35, 250,
            (int)Math.Round(_appearance.AnimationSpeed * 100),
            value => $"{value}%",
            value =>
            {
                _appearance.AnimationSpeed = value / 100.0;
                _appearance.Save();
                Motion.Configure(_appearance.AnimationStyle, _appearance.AnimationSpeed, _appearance.AnimationIntensity);
            }), 42);

        AddSettingsRow(grid, BuildSliderRow(
            Localization.T("settings.animations.intensity"), 0, 150,
            (int)Math.Round(_appearance.AnimationIntensity * 100),
            value => $"{value}%",
            value =>
            {
                _appearance.AnimationIntensity = value / 100.0;
                _appearance.Save();
                Motion.Configure(_appearance.AnimationStyle, _appearance.AnimationSpeed, _appearance.AnimationIntensity);
            }), 42);

        var soundBox = new CheckBox
        {
            Text = Localization.T("settings.animations.sound"),
            Checked = _appearance.UiSoundEnabled,
            AutoSize = true,
            BackColor = _launcherTheme.Panel,
            ForeColor = _launcherTheme.Text,
            Font = ThemeFontRegular,
            Margin = new Padding(0, 6, 0, 2)
        };
        soundBox.CheckedChanged += (_, _) =>
        {
            _appearance.UiSoundEnabled = soundBox.Checked;
            _appearance.Save();
            SoundHelper.Enabled = soundBox.Checked;
            if (soundBox.Checked)
                SoundHelper.Play(UiSound.Click);
        };
        AddSettingsRow(grid, soundBox, 30);

        var clicksBox = new CheckBox
        {
            Text = Localization.T("settings.animations.clicks"),
            Checked = _appearance.UiClickSounds,
            AutoSize = true,
            BackColor = _launcherTheme.Panel,
            ForeColor = _launcherTheme.Text,
            Font = ThemeFontRegular,
            Margin = new Padding(0, 2, 0, 2)
        };
        clicksBox.CheckedChanged += (_, _) =>
        {
            _appearance.UiClickSounds = clicksBox.Checked;
            _appearance.Save();
            if (clicksBox.Checked)
            {
                _soundsWired = false;
                WireUiSounds();
            }
        };
        AddSettingsRow(grid, clicksBox, 30);

        AddSettingsRow(grid, BuildSliderRow(
            Localization.T("settings.animations.volume"), 0, 100,
            _appearance.UiVolume,
            value => $"{value}%",
            value =>
            {
                _appearance.UiVolume = value;
                _appearance.Save();
                SoundHelper.Volume = value;
                SoundHelper.Play(UiSound.Click);
            }), 42);

        // ── Закругления ──
        AddSettingsRow(grid, SectionLabel(Localization.T("custom.appearance.title")), 32);

        AddSettingsRow(grid, BuildSliderRow(
            Localization.T("custom.roundness"), 0, 32,
            (int)Math.Round(_appearance.PanelRoundness),
            value => $"{value} px",
            value =>
            {
                _appearance.PanelRoundness = value;
                _appearance.Save();
                ApplyAppearanceEffects();
            }), 42);

        outer.Controls.Add(grid);
        return outer;
    }

    /// <summary>Строка «подпись + слайдер + значение» для панели настроек.</summary>
    private Control BuildSliderRow(string caption, int min, int max, int value,
        Func<int, string> format, Action<int> changed)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 0, 1)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));

        row.Controls.Add(FieldLabel(caption), 0, 0);
        var slider = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            TickStyle = TickStyle.None,
            Dock = DockStyle.Fill,
            BackColor = _launcherTheme.Panel,
            Margin = new Padding(0, 2, 8, 0)
        };
        var valueLabel = new Label
        {
            Text = format(slider.Value),
            ForeColor = _launcherTheme.Accent,
            TextAlign = ContentAlignment.MiddleRight,
            Dock = DockStyle.Fill,
            AutoSize = false
        };
        slider.ValueChanged += (_, _) =>
        {
            valueLabel.Text = format(slider.Value);
            changed(slider.Value);
        };
        row.Controls.Add(slider, 1, 0);
        row.Controls.Add(valueLabel, 2, 0);
        return row;
    }

    private Panel CreatePreviewPanel(bool game)
    {
        var panel = new Panel
        {
            BackColor = game ? _gameTheme.Panel : _launcherTheme.Panel,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 6, 0, 6)
        };
        EnableDoubleBuffering(panel);
        panel.Paint += (_, e) => PaintPreview(e.Graphics, panel, game);
        return panel;
    }

    /// <summary>
    /// Рисует превью расцветки из кэша (тяжёлый рендер выполняется один раз) и добавляет
    /// лёгкую пульсацию/рамку поверх — перерисовка стоит доли миллисекунды, без подлагиваний.
    /// </summary>
    private void PaintPreview(Graphics g, Panel panel, bool game)
    {
        var size = panel.ClientSize;
        var theme = game ? _gameTheme : _launcherTheme;
        // Для превью используем уменьшенную копию обоев — отрисовка дешёвая даже с большим фото.
        var background = game ? _gamePreviewImage : _launcherPreviewImage;
        var cache = game ? _gamePreviewCache : _launcherPreviewCache;
        var bitmap = cache.Get(theme, background, size,
            (graphics, bounds) => DrawPreview(graphics, bounds, theme, background, game));

        if (bitmap is not null)
        {
            g.DrawImageUnscaled(bitmap, 0, 0);
        }
        else
        {
            using var fill = new SolidBrush(theme.Background);
            g.FillRectangle(fill, 0, 0, size.Width, size.Height);
        }

        // Мягкое «появление» превью при смене темы — рисуется поверх кэша и почти бесплатно.
        if (_previewPulse > 0)
        {
            using var pulse = new SolidBrush(Color.FromArgb((int)(_previewPulse * 55), Color.White));
            g.FillRectangle(pulse, 0, 0, size.Width, size.Height);
        }

        g.DrawRectangle(Pens.Gray, 0, 0, size.Width - 1, size.Height - 1);
    }

    /// <summary>Рисует живое превью темы: градиент + обои + мокап интерфейса + свотчи палитры.</summary>
    private void DrawPreview(Graphics g, Rectangle bounds, ThemePreset theme, Image? background, bool game)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
                   bounds, theme.GradientTop, theme.GradientBottom,
                   System.Drawing.Drawing2D.LinearGradientMode.Vertical))
        {
            g.FillRectangle(gradient, bounds);
        }
        if (background is not null)
        {
            g.DrawImage(background, bounds);
            using var overlay = new SolidBrush(Color.FromArgb(120, theme.Background));
            g.FillRectangle(overlay, bounds);
        }

        using var accent = new SolidBrush(theme.Accent);
        using var panelBrush = new SolidBrush(Color.FromArgb(225, theme.Panel));
        using var ghostBrush = new SolidBrush(Color.FromArgb(45, theme.Text));
        using var textBrush = new SolidBrush(theme.Text);
        using var darkBrush = new SolidBrush(DarkText);
        using var titleFont = new Font("Segoe UI", 12, FontStyle.Bold);
        using var buttonFont = new Font("Segoe UI", 9, FontStyle.Bold);
        using var chipFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var borderPen = new Pen(Color.FromArgb(90, theme.Accent));

        // Мокап «карточки» поверх фона, чтобы превью читалось как реальный интерфейс.
        var card = new Rectangle(
            Math.Max(10, bounds.Width / 2 - 130),
            Math.Max(10, bounds.Height / 2 - 60),
            Math.Min(260, bounds.Width - 20),
            Math.Min(120, bounds.Height - 20));
        g.FillRectangle(panelBrush, card);
        g.DrawRectangle(borderPen, card);

        if (game)
        {
            var size = g.MeasureString("LOSTINFOG", titleFont);
            g.DrawString("LOSTINFOG", titleFont, accent,
                card.X + (card.Width - size.Width) / 2f, card.Y + 8);
            var labels = new[]
            {
                Localization.T("custom.preview.join"),
                Localization.T("custom.preview.settings"),
                Localization.T("custom.preview.exit")
            };
            var top = card.Y + 40;
            for (var i = 0; i < labels.Length; i++)
            {
                var rect = new Rectangle(card.X + (card.Width - 156) / 2, top + i * 25, 156, 20);
                g.FillRectangle(i == 0 ? accent : ghostBrush, rect);
                var color = i == 0 ? darkBrush : textBrush;
                var label = g.MeasureString(labels[i], buttonFont);
                g.DrawString(labels[i], buttonFont, color,
                    rect.X + (rect.Width - label.Width) / 2, rect.Y + (rect.Height - label.Height) / 2);
            }
        }
        else
        {
            g.DrawString("LOSTINFOG", titleFont, accent, card.X + 14, card.Y + 10);
            var rect = new Rectangle(card.X + (card.Width - 168) / 2, card.Y + 62, 168, 26);
            g.FillRectangle(accent, rect);
            var playText = Localization.T("custom.preview.play");
            var label = g.MeasureString(playText, buttonFont);
            g.DrawString(playText, buttonFont, darkBrush,
                rect.X + (rect.Width - label.Width) / 2, rect.Y + (rect.Height - label.Height) / 2);
        }

        // Название темы и свотчи палитры — «Celestial»-превью расцветки.
        var chipText = (game ? Localization.T("custom.chip.game") : Localization.T("custom.chip.launcher")) + theme.LocalizedName;
        var chipSize = g.MeasureString(chipText, chipFont);
        var chip = new Rectangle(bounds.Width - (int)chipSize.Width - 22, 8, (int)chipSize.Width + 14, 22);
        g.FillRectangle(accent, chip);
        g.DrawString(chipText, chipFont, darkBrush, chip.X + 7, chip.Y + 4);

        var swatchX = 12;
        var swatchY = bounds.Height - 26;
        foreach (var color in new[] { theme.Accent, theme.Panel, theme.Background, theme.Text })
        {
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, swatchX, swatchY, 18, 14);
            g.DrawRectangle(Pens.Gray, swatchX, swatchY, 18, 14);
            swatchX += 22;
        }
    }

    private Control BuildThemeChooser(bool game)
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0, 4, 0, 0)
        };
        var target = game ? _gameThemeButtons : _launcherThemeButtons;
        // Список пересобирается с нуля: при перестройке интерфейса (смена языка) старые
        // кнопки уже не существуют и не должны копиться.
        target.Clear();
        foreach (var theme in ThemeCatalog.All)
        {
            var preset = theme;
            var button = new Button
            {
                Text = preset.LocalizedName,
                AutoSize = false,
                Size = new Size(104, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = preset.Accent,
                ForeColor = DarkText,
                Font = ThemeFontRegular,
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Tag = preset
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => SelectTheme(game, preset);
            EnableHoverFade(button, () => preset.Accent);
            target.Add((button, preset));
            flow.Controls.Add(button);
        }
        return flow;
    }

    private void SelectTheme(bool game, ThemePreset theme)
    {
        _previewPulse = 1;
        _previewPulseStartMs = Environment.TickCount64;
        _animTimer.Start();
        ApplyThemeSelection(game, theme);
        if (_appearance.ThemesLinked)
            ApplyThemeSelection(!game, theme);
        _appearance.Save();
        // Полная перерисовка окна нужна только когда затронута тема лаунчера
        // (она же обновляет подсветку кнопок и пресеты графики) — без двойного прохода.
        if (!game || _appearance.ThemesLinked)
            ApplyLauncherTheme();
        else
            RefreshThemeButtons();
    }

    private void ApplyThemeSelection(bool game, ThemePreset theme)
    {
        if (game)
        {
            _gameTheme = theme;
            _appearance.GameThemeId = theme.Id;
            _gamePreview.BackColor = theme.Panel;
            _gamePreview.Invalidate();
        }
        else
        {
            _launcherTheme = theme;
            _appearance.LauncherThemeId = theme.Id;
            _launcherPreview.BackColor = theme.Panel;
            _launcherPreview.Invalidate();
        }
    }

    /// <summary>Подсвечивает активную расцветку в списках «Лаунчер» и «Игра».</summary>
    private void RefreshThemeButtons()
    {
        foreach (var (button, theme) in _launcherThemeButtons)
            StyleThemeButton(button, string.Equals(theme.Id, _launcherTheme.Id, StringComparison.OrdinalIgnoreCase));
        foreach (var (button, theme) in _gameThemeButtons)
            StyleThemeButton(button, string.Equals(theme.Id, _gameTheme.Id, StringComparison.OrdinalIgnoreCase));
    }

    private static void StyleThemeButton(Button button, bool selected)
    {
        button.FlatAppearance.BorderSize = selected ? 2 : 0;
        button.FlatAppearance.BorderColor = selected ? Color.White : button.BackColor;
        button.Font = selected ? ThemeFontBold : ThemeFontRegular;
    }

    /// <summary>Строка своего акцентного HEX-цвета: поле, образец и кнопка «Применить» (п.8).</summary>
    private Control BuildHexPickerRow()
    {
        var row = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 4, 0, 0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        row.Controls.Add(FieldLabel(Localization.T("custom.hex.label")), 0, 0);
        _hexBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = FieldColor,
            ForeColor = TextColor,
            BorderStyle = BorderStyle.FixedSingle,
            Text = _appearance.CustomAccentHex,
            Margin = new Padding(0, 6, 8, 6)
        };
        _hexBox.TextChanged += (_, _) => UpdateHexSwatch();
        row.Controls.Add(_hexBox, 1, 0);
        _hexSwatch = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _launcherTheme.Accent,
            Margin = new Padding(0, 8, 8, 8)
        };
        row.Controls.Add(_hexSwatch, 2, 0);
        var apply = CreateSmallButton(Localization.T("custom.hex.apply"), ApplyCustomHex);
        apply.Margin = new Padding(0, 6, 0, 6);
        row.Controls.Add(apply, 3, 0);
        return row;
    }

    private void UpdateHexSwatch()
    {
        if (_hexSwatch is null)
            return;
        _hexSwatch.BackColor = ThemeCatalog.ParseHex(_hexBox.Text) ?? Color.Transparent;
    }

    /// <summary>Применяет свой HEX-акцент ко всей палитре лаунчера (и игры при связке тем).</summary>
    private void ApplyCustomHex()
    {
        var color = ThemeCatalog.ParseHex(_hexBox.Text);
        if (color is null)
        {
            ShowToast("Lostinfog", Localization.T("custom.hex.invalid"), ToastKind.Warning);
            return;
        }
        _appearance.CustomAccentHex = ThemePreset.ToHex(color.Value);
        _hexBox.Text = _appearance.CustomAccentHex;
        _launcherTheme = _launcherTheme.WithAccent(color.Value);
        if (_appearance.ThemesLinked)
            _gameTheme = _gameTheme.WithAccent(color.Value);
        _appearance.Save();
        _previewPulse = 1;
        _previewPulseStartMs = Environment.TickCount64;
        _animTimer.Start();
        ApplyLauncherTheme();
        RefreshThemeButtons();
        ShowToast("Lostinfog", _appearance.CustomAccentHex, ToastKind.Success);
    }

    private Control BuildBackgroundChooser(bool game)
    {
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var choose = CreateSmallButton(Localization.T("custom.choose"), () => ChooseBackground(game));
        choose.Margin = new Padding(0, 4, 6, 4);
        var reset = CreateSmallButton(Localization.T("custom.reset"), () => ResetBackground(game));
        reset.Margin = new Padding(6, 4, 0, 4);
        row.Controls.Add(choose, 0, 0);
        row.Controls.Add(reset, 1, 0);
        return row;
    }

    private void ChooseBackground(bool game)
    {
        using var dialog = new OpenFileDialog
        {
            Title = Localization.T("dialog.image.title"),
            Filter = Localization.T("dialog.image.filter") + "|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var path = dialog.FileName;
        // Декодирование и ресайз большого фото выполняем в фоне: интерфейс не «замерзает»
        // при выборе тяжёлой картинки, а превью появляется плавной пульсацией.
        SetStatus(Localization.T("status.image.processing"), false);
        Task.Run(() =>
        {
            var image = LoadImage(path);
            var preview = CreatePreviewImage(image);
            return (Image: image, Preview: preview);
        }).ContinueWith(task =>
        {
            if (IsDisposed || !task.IsCompletedSuccessfully)
                return;
            RunOnUi(() => ApplyChosenBackground(game, path, task.Result.Image, task.Result.Preview));
        });
    }

    /// <summary>Применяет декодированные обои на UI-потоке и освобождает прежние картинки.</summary>
    private void ApplyChosenBackground(bool game, string path, Image? image, Image? preview)
    {
        if (image is null)
        {
            SetStatus(Localization.T("status.image.failed"), true);
            return;
        }
        _previewPulse = 1;
        _previewPulseStartMs = Environment.TickCount64;
        _animTimer.Start();
        if (game)
        {
            _gamePreviewImage?.Dispose();
            _gameBackground?.Dispose();
            _gameBackground = image;
            _gamePreviewImage = preview;
            _appearance.GameBackground = path;
            _gamePreview.Invalidate();
        }
        else
        {
            _launcherPreviewImage?.Dispose();
            _launcherBackground?.Dispose();
            _launcherBackground = image;
            _launcherPreviewImage = preview;
            _appearance.LauncherBackground = path;
            _launcherPreview.Invalidate();
            ApplyLauncherTheme();
        }
        _appearance.Save();
        SetStatus(Localization.T("status.wallpaper.updated"), false);
    }

    private void ResetBackground(bool game)
    {
        _previewPulse = 1;
        _previewPulseStartMs = Environment.TickCount64;
        _animTimer.Start();
        if (game)
        {
            _gamePreviewImage?.Dispose();
            _gameBackground?.Dispose();
            _gameBackground = null;
            _gamePreviewImage = null;
            _appearance.GameBackground = "";
            _gamePreview.Invalidate();
        }
        else
        {
            _launcherPreviewImage?.Dispose();
            _launcherBackground?.Dispose();
            _launcherBackground = null;
            _launcherPreviewImage = null;
            _appearance.LauncherBackground = "";
            _launcherPreview.Invalidate();
            ApplyLauncherTheme();
        }
        _appearance.Save();
    }

    /// <summary>Применяет выбранную тему/обои к самому окну лаунчера.</summary>
    private void ApplyLauncherTheme()
    {
        _buttonFades.Clear();
        // Все цвета выставляются одним пакетом: приостанавливаем раскладку, чтобы не
        // запускать её повторно на каждое изменение (иначе панели «перестраивались» по
        // очереди и смену темы сопровождало каскадное дёрганье).
        SuspendLayout();
        // Базовая расцветка окна следует теме, а обои рисуются на корневом контейнере,
        // который прозрачен для дочерних панелей (иначе картинка была бы не видна).
        BackColor = _launcherTheme.Background;
        _header.BackColor = _launcherTheme.Panel;
        _statusBar.BackColor = _launcherTheme.Panel;
        _minimizeButton.BackColor = _launcherTheme.Panel;
        _closeButton.BackColor = _launcherTheme.Panel;
        RefreshRootBackground();
        foreach (var button in new[]
                 {
                     _navLaunch, _navNews, _navConsole, _navRules, _navSettings, _navCustom
                 })
        {
            var active = ReferenceEquals(button, _activeNav);
            button.BackColor = active ? _launcherTheme.Accent : _launcherTheme.Panel;
            button.ForeColor = active ? DarkText : MutedColor;
        }
        _primary.BackColor = _launcherTheme.Accent;
        _launch.BackColor = SecondaryColor;
        _ramValue.ForeColor = _launcherTheme.Accent;
        _linkThemes.BackColor = _launcherTheme.Panel;
        _linkThemes.ForeColor = _launcherTheme.Text;

        // Кнопки быстрого доступа и ссылок проекта следуют палитре темы.
        _foldersButton.BackColor = SecondaryColor;
        _foldersButton.ForeColor = TextColor;
        foreach (var social in _socialButtons)
        {
            social.BackColor = _launcherTheme.Panel;
            social.ForeColor = MutedColor;
        }
        _playtimeBadge.ForeColor = _launcherTheme.Accent;

        // Единая палитра: подложки вкладок, карточка входа, поля и превью следуют теме.
        _card.BackColor = _launcherTheme.Panel;
        _rulesHost.BackColor = _launcherTheme.Background;
        _rulesPanel.BackColor = _launcherTheme.Panel;
        _rulesText.BackColor = _launcherTheme.Panel;
        _rulesText.ForeColor = _launcherTheme.Text;
        _settingsOuter.BackColor = _launcherTheme.Background;
        _settingsGrid.BackColor = _launcherTheme.Panel;
        _customOuter.BackColor = _launcherTheme.Background;
        _customGrid.BackColor = _launcherTheme.Panel;
        _launcherPreview.BackColor = _launcherTheme.Panel;
        _gamePreview.BackColor = _gameTheme.Panel;
        foreach (var input in new[] { _username, _password, _repeatPassword })
        {
            input.BackColor = FieldColor;
            input.ForeColor = TextColor;
        }
        _javaCombo.BackColor = FieldColor;
        _widthBox.BackColor = FieldColor;
        _heightBox.BackColor = FieldColor;
        _extraArgs.BackColor = FieldColor;
        _launcherPreview.Invalidate();
        _skinPreview?.SetBackdropColor(_launcherTheme.Background);
        SetMode(_registerMode);
        RefreshThemeButtons();
        RefreshGraphicsPresetButtons();
        ApplyAllSkeletonThemes();
        // Одна итоговая раскладка и перерисовка вместо каскада промежуточных.
        ResumeLayout(performLayout: true);
        _root.Invalidate(invalidateChildren: true);
        ApplyAppearanceEffects();
    }

    /// <summary>
    /// Применяет закругления панелей. Панели полностью непрозрачны: фон лаунчера
    /// и содержимое за окном сквозь них не просвечивают.
    /// Все эффекты обёрнуты в try/catch: если система/видеокарта их не тянет,
    /// интерфейс просто остаётся прямоугольным и полностью рабочим.
    /// </summary>
    private void ApplyAppearanceEffects()
    {
        if (IsDisposed)
            return;

        try
        {
            var surface = _launcherTheme.Panel;

            _card.BackColor = surface;
            _rulesPanel.BackColor = surface;
            _settingsGrid.BackColor = surface;
            _customGrid.BackColor = surface;
            _header.BackColor = surface;
            _statusBar.BackColor = surface;
            _minimizeButton.BackColor = surface;
            _closeButton.BackColor = surface;

            var radius = _appearance.PanelRoundness;
            ApplyRoundedRegion(_card, radius);
            ApplyRoundedRegion(_rulesPanel, radius);
            ApplyRoundedRegion(_settingsGrid, radius);
            ApplyRoundedRegion(_customGrid, radius);
            ApplyRoundedRegion(_launcherPreview, radius);
            ApplyRoundedRegion(_gamePreview, radius);

            if (!_effectsWired)
            {
                _effectsWired = true;
                // Большие прокручиваемые панели меняют размер — пересчитываем регион,
                // чтобы закругление не «съедало» нижние строки.
                _settingsGrid.Resize += (_, _) => ApplyRoundedRegion(_settingsGrid, _appearance.PanelRoundness);
                _customGrid.Resize += (_, _) => ApplyRoundedRegion(_customGrid, _appearance.PanelRoundness);
                _launcherPreview.Resize += (_, _) => ApplyRoundedRegion(_launcherPreview, _appearance.PanelRoundness);
                _gamePreview.Resize += (_, _) => ApplyRoundedRegion(_gamePreview, _appearance.PanelRoundness);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ObjectDisposedException)
        {
            // Эффекты — косметика, при сбое остаётся обычный вид.
        }
    }

    private static void ApplyRoundedRegion(Control control, double roundness)
    {
        if (control.IsDisposed)
            return;
        try
        {
            var radius = (int)Math.Clamp(roundness, 0, Math.Min(control.Width, control.Height) / 2.0);
            var old = control.Region;
            if (radius <= 0)
            {
                control.Region = null;
            }
            else
            {
                using var path = RoundedRectPath(new Rectangle(0, 0, control.Width, control.Height), radius);
                control.Region = new Region(path);
            }
            old?.Dispose();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Скругление не критично для работы интерфейса.
        }
    }

    private static GraphicsPath RoundedRectPath(Rectangle rect, int radius)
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

    /// <summary>Включает двойную буферизацию: убирает мерцание при перерисовке прозрачных панелей.</summary>
    private static void EnableDoubleBuffering(Control control) =>
        typeof(Control)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(control, true);

    /// <summary>
    /// Пересобирает кэш обоев окна под текущий размер: тяжёлый ресайз большого фото
    /// выполняется лишь при смене картинки/размера, а не на каждой перерисовке.
    /// </summary>
    private void RefreshRootBackground()
    {
        if (_root.IsDisposed)
            return;
        // Картинка уже приведена к размеру окна, поэтому рисуем её без дополнительного масштаба.
        _root.BackgroundImage = _rootBackgroundCache.Get(
            _launcherBackground, _root.ClientSize, _appearance.BackgroundBrightness);
        _root.BackgroundImageLayout = ImageLayout.None;
    }

    // ───────────────────────── Плавные анимации ─────────────────────────

    /// <summary>Мягкий отклик кнопки: цвет плавно перетекает между «покоем» и подсветкой.</summary>
    private void EnableHoverFade(Button button, Func<Color> restColor)
    {
        button.MouseEnter += (_, _) => StartButtonFade(button, Lighten(restColor(), 0.16));
        button.MouseLeave += (_, _) => StartButtonFade(button, restColor());
    }

    private Color NavRestColor(Button button) =>
        ReferenceEquals(button, _activeNav) ? _launcherTheme.Accent : _launcherTheme.Panel;

    private void StartButtonFade(Button button, Color target)
    {
        _buttonFades.RemoveAll(fade => ReferenceEquals(fade.Button, button));
        if (!Motion.Enabled)
        {
            button.BackColor = target;
            return;
        }
        if (button.BackColor.ToArgb() == target.ToArgb())
            return;
        _buttonFades.Add(new ButtonFade { Button = button, From = button.BackColor, To = target });
        _animTimer.Start();
    }

    private void TickAnimations()
    {
        var busy = false;

        // Партия 2: «бегающий» блик неопределённого прогресса загрузки (п.4).
        if (_progressVisible && _progressFraction <= 0 && !_progressBar.IsDisposed)
        {
            _progressMarquee += 0.025;
            if (_progressMarquee > 1)
                _progressMarquee = 0;
            _progressBar.Invalidate();
            busy = true;
        }

        // Переливающиеся заглушки загрузки (skeleton loading, п.15): блик ~1.2 секунды.
        if (_skeletons.Any(s => !s.IsDisposed && s.Visible))
        {
            if (_skeletonStartMs < 0)
                _skeletonStartMs = Environment.TickCount64;
            _skeletonPhase = (float)((Environment.TickCount64 - _skeletonStartMs) % 1200 / 1200.0);
            foreach (var skeleton in _skeletons)
            {
                if (!skeleton.IsDisposed && skeleton.Visible)
                    skeleton.Phase = _skeletonPhase;
            }
            busy = true;
        }
        else
        {
            _skeletonStartMs = -1;
        }

        // Живой логотип: мягкое пульсирующее свечение тумана; при энергосбережении — выкл (п.5/57).
        if (!_powerSaver && !_hiddenToTray && Visible &&
            WindowState != FormWindowState.Minimized && _logoLabel is { IsDisposed: false })
        {
            var seconds = Environment.TickCount64 / 1000.0;
            var target = (float)(0.4 + 0.25 * Math.Sin(seconds * 1.6));
            _logoGlow += (target - _logoGlow) * 0.15f;
            _logoLabel.Invalidate();
            busy = true;
        }
        else if (_logoGlow > 0)
        {
            _logoGlow = 0;
            if (_logoLabel is { IsDisposed: false })
                _logoLabel.Invalidate();
        }

        // Плавная смена цвета статусной строки (обычный/ошибка).
        if (_statusFadeStartMs >= 0)
        {
            var progress = Motion.Progress(_statusFadeStartMs, Motion.Duration(StatusFadeBaseMs));
            var eased = Math.Clamp(Motion.Ease(progress), 0, 1);
            _status.ForeColor = Motion.Blend(_statusFrom, _statusTo, eased);
            if (progress >= 1)
                _statusFadeStartMs = -1;
            else
                busy = true;
        }

        for (var index = _buttonFades.Count - 1; index >= 0; index--)
        {
            var fade = _buttonFades[index];
            if (fade.Button.IsDisposed)
            {
                _buttonFades.RemoveAt(index);
                continue;
            }
            var progress = Motion.Progress(fade.StartMs, Motion.Duration(ButtonFadeBaseMs));
            var eased = Math.Clamp(Motion.Ease(progress), 0, 1);
            fade.Button.BackColor = Motion.Blend(fade.From, fade.To, eased);
            if (progress >= 1)
                _buttonFades.RemoveAt(index);
            else
                busy = true;
        }

        // Слайд-переход вкладки: новая въезжает справа, предыдущая мягко уходит влево.
        if (_slideTab is not null)
        {
            var progress = Motion.Progress(_slideStartMs, Motion.Duration(SlideBaseMs));
            var eased = Motion.Ease(progress);
            _slideTab.Left = (int)(_slideOffset * (1 - eased));
            if (_slidePrevious is { IsDisposed: false })
                _slidePrevious.Left = (int)(-_slideOffset * 0.2 * Math.Clamp(eased, 0, 1));
            if (progress >= 1)
                FinishSlide();
            else
                busy = true;
        }

        // Плавное «появление» превью расцветки после смены темы или обоев.
        if (_previewPulse > 0)
        {
            var progress = Motion.Progress(_previewPulseStartMs, Motion.Duration(PreviewPulseBaseMs));
            _previewPulse = Math.Max(0, 1 - Math.Clamp(Motion.Ease(progress), 0, 1));
            _launcherPreview.Invalidate();
            _gamePreview.Invalidate();
            if (_previewPulse > 0)
                busy = true;
        }

        if (!busy)
            _animTimer.Stop();
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(from.A + (to.A - from.A) * amount),
            (int)(from.R + (to.R - from.R) * amount),
            (int)(from.G + (to.G - from.G) * amount),
            (int)(from.B + (to.B - from.B) * amount));
    }

    private static Color Lighten(Color color, double amount) => Blend(color, Color.White, amount);

    /// <summary>Разбор ссылки на обои: встроенная картинка (builtin:), видео (по кадру) или файл-изображение (п.3).</summary>
    private static Image? ResolveBackground(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (BuiltInBackgrounds.IsBuiltIn(value))
            return BuiltInBackgrounds.Create(BuiltInBackgrounds.IdFrom(value), new Size(2560, 1440));
        if (value.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            return VideoBackgroundService.TryExtractFrame(value, out var frame) ? frame : null;
        return LoadImage(value);
    }

    private static Image? LoadImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;
        try
        {
            using var stream = File.OpenRead(path);
            using var decoded = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            if (decoded.Width > 8192 || decoded.Height > 8192 ||
                (long)decoded.Width * decoded.Height > 40_000_000)
                return null;
            // Сразу уменьшаем большое фото: иначе тяжёлый ресайз на превью/фоне тормозит интерфейс.
            return Downscale(decoded, 2560, 1440);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Уменьшает картинку до границ (по длинной стороне) — один раз, а не на каждой отрисовке.</summary>
    private static Image Downscale(Image source, int maxWidth, int maxHeight)
    {
        if (source.Width <= maxWidth && source.Height <= maxHeight)
            return new Bitmap(source);
        var scale = Math.Min(maxWidth / (double)source.Width, maxHeight / (double)source.Height);
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var scaled = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(scaled);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, 0, 0, width, height);
        return scaled;
    }

    /// <summary>Дешёвая (уменьшенная) копия обоев только для отрисовки превью.</summary>
    private static Image? CreatePreviewImage(Image? source) =>
        source is null ? null : Downscale(source, 640, 400);

    // ───────────────────────── Java ─────────────────────────

    private sealed record JavaOption(string Display, string Path);

    private static JavaOption BundledOption() =>
        new(Localization.T("settings.java.bundled"), "");

    /// <summary>
    /// Заполняет список Java. Дорогой опрос (обход каталогов и запуск java -version для
    /// каждой найденной установки) идёт в фоне: окно и открытие настроек остаются отзывчивыми.
    /// </summary>
    private void FillJavaList()
    {
        _javaListLoading = true;
        _javaCombo.Items.Clear();
        _javaCombo.Items.Add(BundledOption());
        _javaCombo.SelectedIndex = 0;
        _javaListLoading = false;

        Task.Run(() => JavaLocator.Detect(_config)).ContinueWith(task =>
        {
            if (IsDisposed || !task.IsCompletedSuccessfully)
                return;
            RunOnUi(() => ApplyJavaList(task.Result));
        });
    }

    /// <summary>Применяет найденные установки Java на UI-потоке, сохраняя выбор пользователя.</summary>
    private void ApplyJavaList(IReadOnlyList<JavaInfo> javas)
    {
        if (IsDisposed || _javaCombo.IsDisposed)
            return;
        _javaListLoading = true;
        var configured = _config.JavaPath;
        _javaCombo.Items.Clear();
        _javaCombo.Items.Add(BundledOption());
        foreach (var java in javas)
            _javaCombo.Items.Add(new JavaOption(java.Version + "  —  " + java.Path, java.Path));

        var selected = 0;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            for (var i = 0; i < _javaCombo.Items.Count; i++)
            {
                if (_javaCombo.Items[i] is JavaOption option &&
                    string.Equals(option.Path, configured, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                    break;
                }
            }
        }
        _javaCombo.SelectedIndex = selected;
        _javaListLoading = false;
    }

    private void SaveJavaSelection()
    {
        // Во время перестройки списка событие не должно перезаписывать настройку.
        if (_javaListLoading)
            return;
        if (_javaCombo.SelectedItem is JavaOption option)
        {
            _config.JavaPath = option.Path;
            _config.Save();
        }
    }

    private void BrowseJava()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Localization.T("dialog.java.title"),
            Filter = Localization.T("dialog.java.filter") + "|javaw.exe;java.exe"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        _config.JavaPath = dialog.FileName;
        _config.Save();
        FillJavaList();
        CheckJava();
    }

    private void CheckJava()
    {
        var path = JavaLocator.Resolve(_config);
        var version = JavaLocator.Probe(path);
        SetStatus(version is null
            ? Localization.T("status.java.dead", path)
            : Localization.T("status.java.ok", version, path), version is null);
    }

    // ───────────────────────── Обслуживание ─────────────────────────

    private async void InstallGameAsync(bool force)
    {
        if (_busy || _launching)
            return;
        _busy = true;
        var progress = new Progress<string>(message => SetStatus(message, false));
        ShowProgress(true);
        try
        {
            if (force && Directory.Exists(AppPaths.CacheDirectory))
                GameInstaller.ClearCache();
            SetStatus(force ? Localization.T("status.verify") : Localization.T("status.install"), false);
            await _installer.EnsureInstalledAsync(_config, progress, force: force);
            // Починка (п.29): восстанавливаем только обязательные моды сборки (чужие — в карантин).
            if (force)
                SyncModsWithManifest();
            AppearanceExporter.ApplyForGame(_config, _appearance);
            SetStatus(Localization.T("status.install.done"), false);
            SoundHelper.Play(UiSound.Success);
            ShowToast("Lostinfog", Localization.T("status.install.done"), ToastKind.Success);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally
        {
            _busy = false;
            ShowProgress(false);
        }
    }

    private void ClearCache()
    {
        if (_busy || _launching)
            return;
        try
        {
            GameInstaller.ClearCache();
            SetStatus(Localization.T("status.cache.cleared"), false);
            ShowToast("Lostinfog", Localization.T("status.cache.cleared"), ToastKind.Info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("status.cache.failed", ex.Message), true);
        }
    }

    /// <summary>п.46 — вынести общие папки в общий кэш и подключить их junction-ссылками.</summary>
    private async void EnableSharedResources()
    {
        if (_busy || _launching)
            return;
        _busy = true;
        SetStatus(Localization.T("settings.shared.working"), false);
        try
        {
            var gameDirectory = _config.ResolvedGameDirectory();
            var linked = await Task.Run(() => SharedResourcesService.EnableShared(gameDirectory));
            var message = string.IsNullOrEmpty(linked)
                ? Localization.T("settings.shared.none")
                : Localization.T("settings.shared.done", linked);
            SetStatus(message, false);
            ShowToast("Lostinfog", message, ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("settings.shared.failed", ex.Message), true);
        }
        finally
        {
            _busy = false;
        }
    }

    // ───────────────────────── Авторизация и запуск ─────────────────────────

    private async void AuthenticateClicked()
    {
        if (_launching || _busy)
            return;
        var (user, isNew) = await AuthenticateAsync();
        if (user is null)
            return;
        SetStatus(isNew
            ? Localization.T("status.account.created", user)
            : Localization.T("status.login.done", user), false);
    }

    /// <summary>
    /// Выполняет вход или регистрацию в зависимости от режима, сверяя связку ник + HWID + IP.
    /// Возвращает ник (или null, если вход отклонён) и признак нового аккаунта.
    /// </summary>
    private async Task<(string? User, bool IsNew)> AuthenticateAsync()
    {
        // Тихий вход по сохранённой сессии: пароль на этом устройстве вводить не нужно.
        if (TryUseSavedSession())
            return (_sessionUser, false);

        try
        {
            var ip = await ClientIdentity.ResolveIpAsync();
            var hwid = ClientIdentity.Hwid;
            string user;
            var isNew = false;
            if (_registerMode)
            {
                user = _auth.Register(_username.Text, _password.Text, _repeatPassword.Text, hwid, ip);
                isNew = true;
            }
            else
            {
                user = _auth.Login(_username.Text, _password.Text, hwid, ip);
            }
            _sessionUser = user;
            _autoSession = false;
            ApplyProfileSync(user);
            _ = _skinPreview?.LoadSkinByNickAsync(user);
            // Запоминаем сессию устройства, чтобы в следующий раз входить без пароля.
            SessionStore.Save(user, hwid,
                SessionToken.Issue(user, hwid, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            return (user, isNew);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            return (null, false);
        }
        finally
        {
            _password.Clear();
            _repeatPassword.Clear();
        }
    }

    /// <summary>
    /// Тихий вход по сохранённой сессии: если пароль не введён, а ник совпадает с
    /// сохранённым на этом устройстве — авторизуемся без запроса пароля и сети.
    /// </summary>
    private bool TryUseSavedSession()
    {
        if (_registerMode || !_autoSession || string.IsNullOrEmpty(_sessionUser))
            return false;
        if (!string.IsNullOrEmpty(_password.Text))
            return false;
        if (!string.Equals(_username.Text.Trim(), _sessionUser, StringComparison.OrdinalIgnoreCase))
            return false;
        // Вход по сохранённой сессии проходит тихо, без лишней надписи под полем пароля.
        return true;
    }

    /// <summary>Результат фоновой проверки сохранённой сессии.</summary>
    private readonly record struct RestoredSession(bool HasSession, bool Valid, string Username, string Token);

    /// <summary>Читает и проверяет сохранённую сессию на фоновом потоке (опрос HWID/БД).</summary>
    private RestoredSession RestoreSessionData()
    {
        var saved = SessionStore.Load();
        if (saved is null)
            return default;
        if (!_auth.TryRestore(saved.Username, ClientIdentity.Hwid, out var canonical))
            return new RestoredSession(true, false, "", "");
        var token = SessionToken.Issue(canonical, ClientIdentity.Hwid,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return new RestoredSession(true, true, canonical, token);
    }

    /// <summary>Применяет результат восстановления сессии на UI-потоке.</summary>
    private void ApplyRestoredSession(RestoredSession result)
    {
        if (!result.HasSession)
            return;
        if (!result.Valid)
        {
            // Сессия устарела или аккаунт заблокирован — просим войти заново.
            SessionStore.Clear();
            return;
        }
        _sessionUser = result.Username;
        _autoSession = true;
        _username.Text = result.Username;
        _sessionToken = result.Token;
        _password.Clear();
        ApplyProfileSync(result.Username);
        _ = _skinPreview?.LoadSkinByNickAsync(result.Username);
    }

    private async void LaunchClicked()
    {
        if (_launching || _busy)
            return;
        SoundHelper.Play(UiSound.Launch);

        // Мягкая подсказка о нехватке ОЗУ перед запуском (п.38) — не блокирует игру.
        if (OptimizationService.IsLowRamBeforeLaunch(_config.RamMb))
            ShowToast("Lostinfog", Localization.T("settings.lowram.body"), ToastKind.Warning);

        var typedUser = _username.Text.Trim();
        if (_sessionUser is null || !string.Equals(_sessionUser, typedUser, StringComparison.OrdinalIgnoreCase))
        {
            var (user, _) = await AuthenticateAsync();
            if (user is null)
                return;
        }

        // Свежий подписанный токен: подтверждает серверу, что вход сделан через лаунчер.
        _sessionToken = SessionToken.Issue(
            _sessionUser!, ClientIdentity.Hwid, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        _launching = true;
        UpdateButtonsEnabled();
        var progress = new Progress<string>(message => SetStatus(message, false));

        try
        {
            // Портативная Java (п.22): при первом «Играть» разворачиваем встроенный рантайм
            // в папку лаунчера, если пользователь не выбрал свою Java в настройках.
            if (string.IsNullOrWhiteSpace(_config.JavaPath))
            {
                SetStatus(Localization.T("status.java.prepare"), false);
                await Task.Run(() => JavaLocator.Bundled());
            }

            // Первый запуск: EXE сам докачивает изолированный клиент, Forge и мод.
            if (!GameInstaller.IsReady(_config))
            {
                ShowProgress(true);
                try
                {
                    await _installer.EnsureInstalledAsync(_config, progress);
                }
                finally
                {
                    ShowProgress(false);
                }
            }

            AppearanceExporter.ApplyForGame(_config, _appearance);

            var service = new MinecraftService();
            // Сначала пытаемся подключиться к серверу, если он уже запущен.
            // Если сервер спит — показываем экран ожидания с пингом и триггером Discord.
            var waiting = new WaitingScreen(
                ServerConfig.Host,
                ServerConfig.Port,
                60, // ~1 минута
                () =>
                {
                    // Сервер ответил — запуск выполним сразу после закрытия диалога.
                },
                () =>
                {
                    // Отправляем триггер на запуск сервера в Discord (FalixNodes).
                    var reportConfig = DiscordReportService.ReportConfig.Load();
                    _ = DiscordReportService.SendTriggerAsync(reportConfig);
                });

            var waitingResult = waiting.ShowDialog();
            if (waitingResult == DialogResult.Cancel)
            {
                SetStatus(Localization.T("wait.cancel"), false);
                return;
            }

            // OK — сервер уже поднят; Ignore — не дождались за минуту, но запускаем игру
            // (клиент откроется и подключится, как только сервер проснётся).
            var session = await service.LaunchAsync(_sessionUser!, _sessionToken, _config, progress);
            _gameProcess = session.Process;
            _gameLogPath = session.LogPath;
            _sessionStartMs = Environment.TickCount64;
            SetStatus(Localization.T("status.launching", _sessionUser), false);
            SendLaunchReport();
            UpdateDiscordActivity(inGame: true);
            // «Игровой буст» (п.32): выше среднего приоритет + очистка кэша памяти — если включён.
            if (_config.GameBoost && _gameProcess is { HasExited: false })
            {
                try
                {
                    OptimizationService.ApplyGameBoost(_gameProcess.Id);
                    OptimizationService.ClearStandbyRam();
                }
                catch (ArgumentException)
                {
                    // Процесс уже завершился — буст не нужен.
                }
            }
            await Task.Delay(900);
            if (_gameProcess is { HasExited: false })
            {
                // Прячем лаунчер в трей, освобождая память (п.31); вернётся после выхода из игры.
                if (_config.HideOnLaunch)
                    HideToTray();
                else
                    WindowState = FormWindowState.Minimized;
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
            // Собираем понятный отчёт и только потом отправляем его в Discord.
            var reportConfig = DiscordReportService.ReportConfig.Load();
            var crashLog = Path.Combine(AppPaths.DataDirectory, $"crash-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
            try
            {
                var builder = new StringBuilder();
                builder.AppendLine(Localization.T("report.title"));
                builder.AppendLine($"{Localization.T("report.time")}: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                builder.AppendLine($"{Localization.T("report.exitCode")}: {ex.HResult}");
                builder.AppendLine($"User: {_username.Text}");
                builder.AppendLine();
                builder.AppendLine(ex.ToString());
                File.WriteAllText(crashLog, builder.ToString(), Encoding.UTF8);
                _ = DiscordReportService.SendErrorReportAsync(
                    Localization.T("report.title"), crashLog, _username.Text, reportConfig);
            }
            catch (Exception logEx) when (logEx is IOException or UnauthorizedAccessException)
            {
                // Не удалось сохранить отчёт — показываем ошибку запуска как есть.
            }
        }
        finally
        {
            _launching = false;
            UpdateButtonsEnabled();
        }
    }

    /// <summary>Отправляет в Discord краткий отчёт об успешном запуске (без сырых HWID/путей).</summary>
    private void SendLaunchReport()
    {
        try
        {
            var config = DiscordReportService.ReportConfig.Load();
            if (!config.IsConfigured)
                return;

            var modsDirectory = Path.Combine(_config.ResolvedGameDirectory(), "mods");
            var modCount = Directory.Exists(modsDirectory)
                ? Directory.EnumerateFiles(modsDirectory, "*.jar").Count()
                : 0;
            var buildHash = MinecraftService.ComputeBuildHash(modsDirectory);
            if (buildHash.Length > 16)
                buildHash = buildHash[..16];
            var hwid = ClientIdentity.Hwid;
            if (hwid.Length > 16)
                hwid = hwid[..16];

            var report = new DiscordReportService.LaunchReport
            {
                Status = "OK",
                Username = _sessionUser ?? _username.Text,
                HwIdHash = hwid,
                ModCount = modCount,
                BuildHash = buildHash,
                LauncherHash = "",
                Java = string.IsNullOrWhiteSpace(_config.JavaPath) ? "bundled 17" : Path.GetFileName(_config.JavaPath),
                RamMb = _config.RamMb,
                Os = Environment.OSVersion.VersionString
            };
            _ = DiscordReportService.SendLaunchReportAsync(report, config);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Отчёт не должен мешать запуску игры.
        }
    }

    private void UpdateButtonsEnabled()
    {
        _primary.Enabled = !_launching;
        _launch.Enabled = !_launching;
        _launch.Text = _launching ? Localization.T("launch.button.busy") : Localization.T("launch.button");
    }

    private void CheckGameProcess()
    {
        if (IsDisposed)
            return;
        if (_gameProcess is null || !_gameProcess.HasExited)
            return;
        var exitCode = _gameProcess.ExitCode;
        _gameProcess.Dispose();
        _gameProcess = null;
        // Засчитываем время сессии в общий счётчик (п.14).
        AccumulateSession();
        UpdateDiscordActivity(inGame: false);

        // Игра закрылась — возвращаем лаунчер на экран в полноэкранном режиме.
        RestoreLauncherWindow();
        if (exitCode == 0)
        {
            SetStatus(Localization.T("status.game.closed"), false);
            SoundHelper.Play(UiSound.Stop);
            return;
        }

        // Быстрое восстановление: чистим распакованные natives/кэш, чтобы следующий
        // запуск не спотыкался на повреждённых файлах после сбоя.
        QuickRepair();
        var report = BuildCrashReport(exitCode);
        SetStatus(Localization.T("status.game.crashed", exitCode, report), true);
    }

    /// <summary>Быстрое восстановление после сбоя старта: чистит кэш/natives и обновляет оформление.</summary>
    private void QuickRepair()
    {
        try
        {
            GameInstaller.ClearCache();
            AppearanceExporter.ApplyForGame(_config, _appearance);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Восстановление — по мере возможности, падать из-за него нельзя.
        }
    }

    private void RestoreLauncherWindow()
    {
        if (IsDisposed)
            return;
        _hiddenToTray = false;
        Show();
        WindowState = FormWindowState.Maximized;
        Activate();
        BringToFront();
    }

    /// <summary>Собирает понятный отчёт о сбое игры и возвращает путь к нему.</summary>
    private string BuildCrashReport(int exitCode)
    {
        var logsDirectory = AppPaths.LogsDirectory;
        Directory.CreateDirectory(logsDirectory);
        var reportPath = Path.Combine(
            logsDirectory, $"crash-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");

        var builder = new StringBuilder();
        builder.AppendLine(Localization.T("report.title"));
        builder.AppendLine($"{Localization.T("report.time")}: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"{Localization.T("report.exitCode")}: {exitCode}");
        builder.AppendLine($"{Localization.T("report.launchLog")}: {_gameLogPath}");
        builder.AppendLine();

        AppendLogTail(builder, Localization.T("report.processOutput"), _gameLogPath, 150);

        try
        {
            var gameDirectory = _config.ResolvedGameDirectory();
            AppendLogTail(builder, Localization.T("report.mcLog"),
                Path.Combine(gameDirectory, "logs", "latest.log"), 250);

            var crashDirectory = Path.Combine(gameDirectory, "crash-reports");
            if (Directory.Exists(crashDirectory))
            {
                var newest = Directory.EnumerateFiles(crashDirectory, "*.txt")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest is not null)
                    AppendLogTail(builder, Localization.T("report.crash", Path.GetFileName(newest)),
                        newest, 250);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            builder.AppendLine(Localization.T("report.logsFailed", ex.Message));
        }

        try
        {
            File.WriteAllText(reportPath, builder.ToString(), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Localization.T("report.saveFailed", ex.Message);
        }
        return reportPath;
    }

    private static void AppendLogTail(StringBuilder builder, string title, string? path, int lines)
    {
        builder.AppendLine($"=== {title} ===");
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            builder.AppendLine(Localization.T("report.missing"));
            builder.AppendLine();
            return;
        }
        try
        {
            foreach (var line in File.ReadLines(path).TakeLast(lines))
                builder.AppendLine(RedactLogLine(line));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            builder.AppendLine(Localization.T("report.readFailed", ex.Message));
        }
        builder.AppendLine();
    }

    private static string RedactLogLine(string line)
    {
        line = line.Replace(ServerConfig.Host, "[server]", StringComparison.OrdinalIgnoreCase);
        return Ipv4Pattern.Replace(line, "[ip]");
    }

    /// <summary>Навешивает звуки на все кнопки/чекбоксы (один раз, после построения UI).</summary>
    private void WireUiSounds()
    {
        if (_soundsWired)
            return;
        _soundsWired = true;
        // Клики/наведения — отдельный тумблер (по умолчанию выключены), чтобы
        // интерфейс не «тикал» при каждом движении мыши.
        if (!_appearance.UiClickSounds)
            return;
        WireUiSounds(this);
    }

    // Именованные обработчики звука: при повторной привязке (после перестройки интерфейса)
    // снимаем прежний и навешиваем заново — без дубликатов и «двойных» кликов.
    private static void OnUiSoundHover(object? sender, EventArgs e) => SoundHelper.Play(UiSound.Hover);
    private static void OnUiSoundClick(object? sender, EventArgs e) => SoundHelper.Play(UiSound.Click);

    private static void WireUiSounds(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            switch (child)
            {
                case Button button:
                    button.MouseEnter -= OnUiSoundHover;
                    button.MouseEnter += OnUiSoundHover;
                    button.Click -= OnUiSoundClick;
                    button.Click += OnUiSoundClick;
                    break;
                case CheckBox checkBox:
                    checkBox.MouseEnter -= OnUiSoundHover;
                    checkBox.MouseEnter += OnUiSoundHover;
                    checkBox.Click -= OnUiSoundClick;
                    checkBox.Click += OnUiSoundClick;
                    break;
            }
            if (child.HasChildren)
                WireUiSounds(child);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        _status.Text = message.Replace("\r\n", "  ").Replace("\n", "  ");
        if (isError)
        {
            SoundHelper.Play(UiSound.Error);
            ShowToast("Lostinfog", _status.Text, ToastKind.Error);
        }
        var target = isError ? ErrorColor : MutedColor;
        if (!Motion.Enabled)
        {
            _status.ForeColor = target;
            _statusFadeStartMs = -1;
            return;
        }
        _statusFrom = _status.ForeColor;
        _statusTo = target;
        _statusFadeStartMs = Environment.TickCount64;
        _animTimer.Start();
    }

    // ───────────────────────── Общие помощники ─────────────────────────

    private Control CreateInputRow(string label, TextBox input, bool secret)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var caption = new Label
        {
            Text = label,
            ForeColor = TextColor,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        input.Dock = DockStyle.Fill;
        input.Font = new Font("Segoe UI", 12);
        input.BorderStyle = BorderStyle.FixedSingle;
        input.BackColor = FieldColor;
        input.ForeColor = TextColor;
        input.Margin = new Padding(6, 7, 0, 7);
        if (secret)
            input.UseSystemPasswordChar = true;
        row.Controls.Add(caption, 0, 0);
        row.Controls.Add(input, 1, 0);
        return row;
    }

    private static Label MakeTitle(string text) => new()
    {
        Text = text,
        ForeColor = TextColor,
        Font = new Font("Segoe UI", 17, FontStyle.Bold),
        TextAlign = ContentAlignment.MiddleLeft,
        Dock = DockStyle.Fill,
        AutoSize = false
    };

    // ───────────────────────── Партия 3: логотип, трей, системная интеграция ─────────────────────────

    /// <summary>Перетаскивание окна за шапку (п.11); в развёрнутом виде Windows игнорирует запрос.</summary>
    private void DragWindow()
    {
        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
    }

    /// <summary>Рисует дымку вокруг логотипа Lostinfog (п.5): мягкий градиентный ореол акцента.</summary>
    private void PaintLogo(object? sender, PaintEventArgs e)
    {
        var glow = _logoGlow;
        if (glow <= 0.01f || _logoLabel is null)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = _logoLabel.ClientRectangle;
        var alphaBase = (int)(48 * glow);
        using var brush = new SolidBrush(Color.FromArgb(alphaBase, _launcherTheme.Accent));
        var cx = rect.Left + 12;
        var cy = rect.Top + rect.Height / 2;
        var radius = (int)(26 + 10 * glow);
        g.FillEllipse(brush, cx - radius, cy - radius, radius * 2, radius * 2);
        using var core = new SolidBrush(Color.FromArgb((int)(60 * glow), _launcherTheme.Accent));
        g.FillEllipse(core, cx - radius / 2, cy - radius / 2, radius, radius);
    }

    /// <summary>Пасхалка (п.54): 10 быстрых кликов по логотипу включают секретную «туманную» тему.</summary>
    private void LogoClicked()
    {
        var now = Environment.TickCount64;
        if (_logoFirstClickMs == 0 || now - _logoFirstClickMs > 2500)
        {
            _logoClicks = 0;
            _logoFirstClickMs = now;
        }
        _logoClicks++;
        if (_logoClicks < 10)
            return;
        _logoClicks = 0;
        _logoFirstClickMs = 0;
        ToggleSecretTheme();
    }

    private void ToggleSecretTheme()
    {
        var secretOn = !string.Equals(_appearance.LauncherThemeId, "mono", StringComparison.OrdinalIgnoreCase);
        if (secretOn)
        {
            _launcherTheme = ThemeCatalog.ById("mono").WithAccent(Color.FromArgb(155, 92, 214));
            ShowToast(Localization.T("egg.caption"), Localization.T("egg.message"), ToastKind.Success);
        }
        else
        {
            _launcherTheme = ThemeCatalog.ById(_appearance.LauncherThemeId);
            if (ThemeCatalog.ParseHex(_appearance.CustomAccentHex) is { } custom)
                _launcherTheme = _launcherTheme.WithAccent(custom);
            ShowToast(Localization.T("egg.caption"), Localization.T("egg.off"), ToastKind.Info);
        }
        ApplyLauncherTheme();
    }

    /// <summary>Создаёт иконку в системном трее с быстрым меню (п.39).</summary>
    private void InitializeTray()
    {
        if (_tray is not null)
            return;
        try
        {
            _tray = new NotifyIcon
            {
                Icon = CreateTrayIcon(),
                Text = "Lostinfog",
                Visible = true
            };
            _tray.DoubleClick += (_, _) => RestoreLauncherWindow();

            var menu = new ContextMenuStrip();
            menu.Items.Add(Localization.T("tray.open"), null, (_, _) => RestoreLauncherWindow());
            menu.Items.Add(Localization.T("tray.play"), null, (_, _) =>
            {
                RestoreLauncherWindow();
                if (!_launching && !_busy)
                    LaunchClicked();
            });
            menu.Items.Add(Localization.T("tray.kill"), null, (_, _) => KillAndRestartGame());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Localization.T("tray.exit"), null, (_, _) =>
            {
                _tray.Visible = false;
                Close();
            });
            _tray.ContextMenuStrip = menu;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Трей недоступен — интерфейс продолжает работать без него.
        }
    }

    /// <summary>Простая иконка трея «L» на акцентном круге (внешних .ico в проекте нет).</summary>
    private static Icon CreateTrayIcon()
    {
        var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(Color.FromArgb(176, 49, 74));
            g.FillEllipse(brush, 1, 1, 30, 30);
            using var font = new Font("Segoe UI", 16, FontStyle.Bold);
            TextRenderer.DrawText(g, "L", font, new Rectangle(0, 0, 32, 32), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }

    /// <summary>Прячет окно в трей при запуске игры (п.31): память освобождается, лаунчер ждёт в фоне.</summary>
    private void HideToTray()
    {
        if (_tray is null)
        {
            WindowState = FormWindowState.Minimized;
            return;
        }
        _hiddenToTray = true;
        Hide();
        if (!_trayHintShown && _tray is not null)
        {
            _trayHintShown = true;
            _tray.BalloonTipTitle = "Lostinfog";
            _tray.BalloonTipText = Localization.T("tray.hint");
            try { _tray.ShowBalloonTip(2000); } catch (InvalidOperationException) { }
        }
    }

    /// <summary>Принудительно завершает процесс игры и запускает заново (п.39).</summary>
    private void KillAndRestartGame()
    {
        if (_gameProcess is { HasExited: false })
        {
            try { _gameProcess.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        ShowToast("Lostinfog", Localization.T("tray.killed"), ToastKind.Warning);
        RestoreLauncherWindow();
        if (!_launching && !_busy)
            LaunchClicked();
    }

    /// <summary>Прописывает/убирает автозапуск лаунчера с Windows (п.58).</summary>
    private static void SetAutostart(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(runKey, writable: true)
                           ?? Microsoft.Win32.Registry.CurrentUser.CreateSubKey(runKey);
            if (key is null)
                return;
            if (enabled)
                key.SetValue("Lostinfog", $"\"{Application.ExecutablePath}\" --tray");
            else
                key.DeleteValue("Lostinfog", throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Политика реестра может запрещать запись — тихо игнорируем.
        }
    }

    /// <summary>Определяет состояние питания и включает/выключает энергосбережение (п.57).</summary>
    private void UpdatePowerState()
    {
        var onBattery = false;
        try
        {
            onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
        }
        _powerSaver = _config.PowerSaverOnBattery && onBattery;
    }

    /// <summary>Изменяет масштаб интерфейса (75–150%) и сохраняет его в config.json (п.16).</summary>
    private void SetUiScale(int percent, Label label)
    {
        _config.UiScalePercent = Math.Clamp(percent, 75, 150);
        _config.Save();
        label.Text = _config.UiScalePercent + "%";
        ShowToast("Lostinfog", Localization.T("settings.scale.restart"), ToastKind.Info);
    }

    /// <summary>Экспорт всех настроек лаунчера в один JSON-файл (п.59).</summary>
    private void ExportSettings()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Lostinfog settings (*.json)|*.json",
            FileName = "lostinfog-settings.json",
            Title = Localization.T("settings.backup.export")
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            _config.Save();
            _appearance.Save();
            var bundle = new { config = _config, appearance = _appearance };
            File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(
                bundle, new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                }));
            ShowToast("Lostinfog", Localization.T("settings.backup.exported"), ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Lostinfog", Localization.T("settings.backup.failed", ex.Message), ToastKind.Error);
        }
    }

    /// <summary>Импорт настроек из JSON-файла с авто-сбросом недоступного пути (п.59).</summary>
    private void ImportSettings()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Lostinfog settings (*.json)|*.json",
            Title = Localization.T("settings.backup.import")
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(dialog.FileName));
            var root = document.RootElement;
            if (root.TryGetProperty("config", out var configElement))
            {
                var imported = System.Text.Json.JsonSerializer.Deserialize<LauncherConfig>(configElement.GetRawText());
                if (imported is not null)
                {
                    // Если на новом ПК нет исходного диска — подставляем доступную папку игры (п.59).
                    imported.GameDirectory = AppPaths.GameDirectory;
                    File.WriteAllText(AppPaths.ConfigFile, System.Text.Json.JsonSerializer.Serialize(
                        imported, new System.Text.Json.JsonSerializerOptions
                        {
                            WriteIndented = true,
                            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                        }));
                }
            }
            if (root.TryGetProperty("appearance", out var appearanceElement))
                File.WriteAllText(AppPaths.AppearanceFile, appearanceElement.GetRawText());
            ShowToast("Lostinfog", Localization.T("settings.backup.imported"), ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or System.Text.Json.JsonException)
        {
            ShowToast("Lostinfog", Localization.T("settings.backup.failed", ex.Message), ToastKind.Error);
        }
    }

    /// <summary>Пингер/трассировка до сервера Lostinfog с копированием отчёта (п.53).</summary>
    private async void RunNetworkDiagnostics(bool traceroute)
    {
        if (_busy)
            return;
        _busy = true;
        SetStatus(Localization.T("diag.running"), false);
        try
        {
            string report;
            if (!traceroute)
            {
                var info = await ServerStatus.QueryAsync(ServerConfig.Host, ServerConfig.Port);
                report = info.Online
                    ? $"Ping {ServerConfig.Host}:{ServerConfig.Port} — {info.LatencyMs} ms, " +
                      $"{info.PlayersOnline}/{info.PlayersMax} online"
                    : $"Ping {ServerConfig.Host}:{ServerConfig.Port} — offline";
            }
            else
            {
                report = await RunTracerouteAsync();
            }
            try { Clipboard.SetText(report); }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException) { }
            ShowToast("Lostinfog", Localization.T("diag.copied"), ToastKind.Success);
            SetStatus(report, false);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task<string> RunTracerouteAsync()
    {
        var builder = new StringBuilder();
        builder.AppendLine($"tracert {ServerConfig.Host}");
        try
        {
            var startInfo = new ProcessStartInfo("tracert", $"-h 12 -d -w 1000 {ServerConfig.Host}")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process is null)
                return builder.ToString();
            var output = await process.StandardOutput.ReadToEndAsync();
            builder.Append(output);
            await process.WaitForExitAsync();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            builder.AppendLine(ex.Message);
        }
        return builder.ToString();
    }

    /// <summary>Показывает сводку прошедшей сессии (длительность, лимит ОЗУ) — п.55.</summary>
    private void ShowSessionTelemetry(int seconds)
    {
        if (!_config.SessionTelemetry || seconds < 30)
            return;
        var span = TimeSpan.FromSeconds(seconds);
        ShowToast(Localization.T("telemetry.title"),
            Localization.T("telemetry.body", (int)span.TotalHours, span.Minutes, _config.RamMb),
            ToastKind.Info);
    }

    // ───────────────────────── Партия 5: обои, Discord, автообновление, сборка ─────────────────────────

    // Discord Application ID проекта Lostinfog (п.50). Заменить на реальный ID приложения.
    private const string DiscordAppId = "0000000000000000000";

    /// <summary>Строка выбора встроенных обоев Lostinfog (п.3) — по одной на расцветку.</summary>
    private Control BuildBuiltInBackgroundChooser()
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0, 4, 0, 0)
        };
        foreach (var theme in BuiltInBackgrounds.Variants)
        {
            var preset = theme;
            var button = new Button
            {
                Text = preset.LocalizedName,
                AutoSize = false,
                Size = new Size(104, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = preset.GradientTop,
                ForeColor = DarkText,
                Font = ThemeFontRegular,
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => ApplyBuiltInBackground(preset.Id);
            flow.Controls.Add(button);
        }
        return flow;
    }

    /// <summary>Применяет встроенные обои темы как фон лаунчера (п.3).</summary>
    private void ApplyBuiltInBackground(string themeId)
    {
        var image = BuiltInBackgrounds.Create(themeId, new Size(2560, 1440));
        _previewPulse = 1;
        _previewPulseStartMs = Environment.TickCount64;
        _animTimer.Start();
        _launcherPreviewImage?.Dispose();
        _launcherBackground?.Dispose();
        _launcherBackground = image;
        _launcherPreviewImage = CreatePreviewImage(image);
        _appearance.LauncherBackground = BuiltInBackgrounds.Prefix + themeId;
        _appearance.LauncherVideoBackground = "";
        _launcherPreview.Invalidate();
        ApplyLauncherTheme();
        _appearance.Save();
        SetStatus(Localization.T("status.wallpaper.updated"), false);
    }

    /// <summary>Выбор видео-фона (.mp4): из кадра делается статичная картинка (п.3).</summary>
    private void ChooseVideoBackground()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Localization.T("custom.video.title"),
            Filter = Localization.T("custom.video.filter") + "|*.mp4"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var path = dialog.FileName;
        SetStatus(Localization.T("status.image.processing"), false);
        Task.Run(() =>
        {
            if (!VideoBackgroundService.TryExtractFrame(path, out var frame))
                return (Image?)null;
            return frame;
        }).ContinueWith(task =>
        {
            if (IsDisposed || !task.IsCompletedSuccessfully)
                return;
            RunOnUi(() =>
            {
                var frame = task.Result;
                if (frame is null)
                {
                    ShowToast("Lostinfog", Localization.T("custom.video.unsupported"), ToastKind.Warning);
                    return;
                }
                _appearance.LauncherVideoBackground = path;
                ApplyChosenBackground(game: false, path, frame, CreatePreviewImage(frame));
            });
        });
    }

    /// <summary>Подключает Discord Rich Presence (п.50).</summary>
    private void InitializeDiscordRpc()
    {
        if (!_config.DiscordRpcEnabled)
        {
            _discord?.Dispose();
            _discord = null;
            return;
        }
        if (_discord is { IsConnected: true })
            return;
        _discord?.Dispose();
        _discord = new DiscordRpcService(DiscordAppId);
        _discord.Connect();
    }

    /// <summary>Обновляет статус в Discord: в меню / в игре (п.50).</summary>
    private void UpdateDiscordActivity(bool inGame)
    {
        if (_discord is not { Enabled: true })
            return;
        if (!_discord.IsConnected)
            _discord.Connect();
        if (!_discord.IsConnected)
            return;

        var start = (_sessionStartMs >= 0 ? _sessionStartMs : Environment.TickCount64) / 1000;
        var details = inGame
            ? Localization.T("discordrpc.ingame")
            : Localization.T("discordrpc.menu");
        // В режиме стримера название сервера скрыто (п.49).
        var state = _streamerMode
            ? Localization.T("discordrpc.hidden")
            : Localization.T("discordrpc.server");
        _discord.SetActivity(details, state, start, null, null);
    }

    /// <summary>Тихая проверка обновлений при старте (п.24).</summary>
    private async Task CheckSelfUpdateAsync()
    {
        if (_selfUpdateChecked || !SelfUpdateService.Enabled)
            return;
        _selfUpdateChecked = true;
        try
        {
            var current = typeof(LauncherForm).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
            var update = await SelfUpdateService.CheckAsync(current, CancellationToken.None);
            if (update is null)
                return;
            RunOnUi(() => ShowToast("Lostinfog",
                Localization.T("update.available", update.Version), ToastKind.Info));
            var applied = await SelfUpdateService.DownloadAndApplyAsync(update, null, CancellationToken.None);
            if (applied)
                RunOnUi(() => ShowToast("Lostinfog", Localization.T("update.applied"), ToastKind.Success));
        }
        catch
        {
            // Тихая проверка: ошибки не показываем, чтобы не беспокоить пользователя.
        }
    }

    /// <summary>Сверяет моды со сборкой: лишние — в карантин, недостающие — восстановить (п.41).</summary>
    private void SyncModsWithManifest()
    {
        try
        {
            var modsDirectory = Path.Combine(_config.ResolvedGameDirectory(), "mods");
            var result = BuildSyncService.SyncMods(
                modsDirectory, IntegrityService.AllowedModNames, _config.ModsSourceDirectory);
            ShowToast("Lostinfog", Localization.T("settings.buildsync.done",
                result.Quarantined.Count, result.Restored.Count), ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Localization.T("status.folder.failed", ex.Message), true);
        }
    }

    /// <summary>Экспорт конфигурации сборки в .zip (п.42).</summary>
    private void ExportBuildZip()
    {
        using var dialog = new SaveFileDialog
        {
            Title = Localization.T("settings.buildexport.export"),
            Filter = "ZIP (*.zip)|*.zip",
            FileName = "lostinfog-build.zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var zipPath = dialog.FileName;
        var gameDirectory = _config.ResolvedGameDirectory();
        SetStatus(Localization.T("status.export.processing"), false);
        _ = BuildSyncService.ExportBuildAsync(gameDirectory, zipPath, CancellationToken.None)
            .ContinueWith(task =>
            {
                if (IsDisposed || !task.IsCompletedSuccessfully)
                    return;
                RunOnUi(() => ShowToast("Lostinfog",
                    Localization.T("settings.buildexport.done", Path.GetFileName(zipPath)), ToastKind.Success));
            });
    }

    /// <summary>Импорт конфигурации сборки из .zip (п.42).</summary>
    private void ImportBuildZip()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Localization.T("settings.buildexport.import"),
            Filter = "ZIP (*.zip)|*.zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var zipPath = dialog.FileName;
        var gameDirectory = _config.ResolvedGameDirectory();
        SetStatus(Localization.T("status.import.processing"), false);
        _ = BuildSyncService.ImportBuildAsync(zipPath, gameDirectory, CancellationToken.None)
            .ContinueWith(task =>
            {
                if (IsDisposed || !task.IsCompletedSuccessfully)
                    return;
                RunOnUi(() => ShowToast("Lostinfog",
                    Localization.T("settings.buildexport.imported"), ToastKind.Success));
            });
    }

    /// <summary>Импорт ресурспака или карты по прямой ссылке (п.47).</summary>
    private void ImportByUrl()
    {
        var url = PromptForText(Localization.T("settings.importurl.label"), Localization.T("settings.importurl.prompt"));
        if (string.IsNullOrWhiteSpace(url))
            return;
        var gameDirectory = _config.ResolvedGameDirectory();
        SetStatus(Localization.T("status.import.processing"), false);
        _ = BuildSyncService.ImportByUrlAsync(url.Trim(), gameDirectory, CancellationToken.None)
            .ContinueWith(task =>
            {
                if (IsDisposed)
                    return;
                RunOnUi(() =>
                {
                    if (task.IsCompletedSuccessfully)
                        ShowToast("Lostinfog", Localization.T("settings.importurl.done",
                            task.Result.Kind, task.Result.Destination), ToastKind.Success);
                    else
                        ShowToast("Lostinfog", Localization.T("settings.importurl.failed",
                            task.Exception?.GetBaseException().Message ?? "?"), ToastKind.Error);
                    ShowProgress(false);
                });
            });
    }

    /// <summary>Простое окно ввода одной строки (для ссылки импорта).</summary>
    private string? PromptForText(string caption, string prompt)
    {
        using var dialog = new Form
        {
            Text = caption,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(460, 150),
            BackColor = _launcherTheme.Background,
            ForeColor = _launcherTheme.Text,
            Font = new Font("Segoe UI", 10)
        };
        var label = new Label
        {
            Text = prompt,
            Dock = DockStyle.Top,
            Height = 56,
            Padding = new Padding(12, 12, 12, 0),
            ForeColor = _launcherTheme.Text
        };
        var input = new TextBox
        {
            Dock = DockStyle.Top,
            Margin = new Padding(12),
            BackColor = FieldColor,
            ForeColor = TextColor,
            BorderStyle = BorderStyle.FixedSingle
        };
        var ok = new Button
        {
            Text = Localization.T("custom.choose"),
            DialogResult = DialogResult.OK,
            Dock = DockStyle.Bottom,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = _launcherTheme.Accent,
            ForeColor = DarkText
        };
        ok.FlatAppearance.BorderSize = 0;
        dialog.Controls.Add(input);
        dialog.Controls.Add(label);
        dialog.Controls.Add(ok);
        dialog.AcceptButton = ok;
        return dialog.ShowDialog(this) == DialogResult.OK ? input.Text : null;
    }

    /// <summary>Окно «Что нового» — изменения сборки (п.43).</summary>
    private void ShowChangelog()
    {
        var changelogPath = Path.Combine(_config.ResolvedGameDirectory(), "changelog.txt");
        string body;
        try
        {
            body = File.Exists(changelogPath)
                ? File.ReadAllText(changelogPath)
                : Localization.T("gallery.empty");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            body = ex.Message;
        }

        using var dialog = new Form
        {
            Text = Localization.T("settings.changelog.label"),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(560, 460),
            BackColor = _launcherTheme.Background,
            ForeColor = _launcherTheme.Text,
            Font = new Font("Segoe UI", 10)
        };
        var text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = _launcherTheme.Panel,
            ForeColor = _launcherTheme.Text,
            Font = new Font("Consolas", 10),
            Text = body
        };
        dialog.Controls.Add(text);
        dialog.ShowDialog(this);
    }

    /// <summary>Галерея скриншотов (п.44).</summary>
    private void OpenScreenshotGallery()
    {
        var directory = Path.Combine(_config.ResolvedGameDirectory(), "screenshots");
        using var gallery = new ScreenshotGalleryForm(directory, _launcherTheme);
        gallery.ShowDialog(this);
    }
}
