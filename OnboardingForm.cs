using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ProjectLauncher.Services;

namespace ProjectLauncher;

/// <summary>
/// Мастер первого запуска (п.17): два коротких шага — подбор ОЗУ и проверка папки игры.
/// Показывается один раз; результат пишется в config.json (firstRunDone).
/// </summary>
internal sealed class OnboardingForm : Form
{
    private readonly LauncherConfig _config;
    private readonly ThemePreset _theme;
    private readonly Panel _content = new() { Dock = DockStyle.Fill };
    private readonly Label _stepTitle = new();
    private readonly Label _stepHint = new();
    private readonly TrackBar _ramSlider = new();
    private readonly Label _ramValue = new();
    private readonly Label _pathValue = new();
    private readonly Button _next = new();
    private readonly Button _skip = new();
    private int _step;

    public OnboardingForm(LauncherConfig config, ThemePreset theme)
    {
        _config = config;
        _theme = theme;

        Text = "Lostinfog";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(520, 340);
        BackColor = _theme.Background;
        ForeColor = _theme.Text;
        Font = new Font("Segoe UI", 10.5f);
        DoubleBuffered = true;

        BuildUi();
        ShowStep(0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            var region = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 24, 24);
            Region = System.Drawing.Region.FromHrgn(region);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
        }
    }

    private void BuildUi()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = _theme.Panel };
        header.MouseDown += (_, _) => DragWindow();
        var brand = new Label
        {
            Text = Localization.T("onboarding.title"),
            Dock = DockStyle.Fill,
            ForeColor = _theme.Text,
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(20, 0, 0, 0)
        };
        brand.MouseDown += (_, _) => DragWindow();
        header.Controls.Add(brand);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = _theme.Background };
        _skip.Text = Localization.T("onboarding.skip");
        _skip.FlatStyle = FlatStyle.Flat;
        _skip.FlatAppearance.BorderSize = 0;
        _skip.BackColor = _theme.Panel;
        _skip.ForeColor = _theme.Text;
        _skip.Size = new Size(220, 36);
        _skip.Location = new Point(20, 14);
        _skip.Cursor = Cursors.Hand;
        _skip.Click += (_, _) => Finish(skipped: true);

        _next.Text = Localization.T("onboarding.next");
        _next.FlatStyle = FlatStyle.Flat;
        _next.FlatAppearance.BorderSize = 0;
        _next.BackColor = _theme.Accent;
        _next.ForeColor = Color.FromArgb(16, 16, 18);
        _next.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _next.Size = new Size(150, 36);
        _next.Location = new Point(Width - 170, 14);
        _next.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _next.Cursor = Cursors.Hand;
        _next.Click += (_, _) => Advance();
        footer.Controls.Add(_skip);
        footer.Controls.Add(_next);

        _stepTitle.Dock = DockStyle.Top;
        _stepTitle.Height = 34;
        _stepTitle.ForeColor = _theme.Text;
        _stepTitle.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        _stepTitle.TextAlign = ContentAlignment.MiddleLeft;
        _stepTitle.Padding = new Padding(4, 0, 0, 0);

        _stepHint.Dock = DockStyle.Top;
        _stepHint.Height = 44;
        _stepHint.ForeColor = Color.FromArgb(200, 200, 205);
        _stepHint.TextAlign = ContentAlignment.TopLeft;
        _stepHint.Padding = new Padding(4, 0, 0, 0);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 12, 24, 0) };
        body.Controls.Add(BuildStepContent());
        body.Controls.Add(_stepHint);
        body.Controls.Add(_stepTitle);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private Control BuildStepContent()
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = _theme.Background };

        // Шаг 1: память (слайдер + значение).
        var ramPanel = new Panel { Dock = DockStyle.Fill, BackColor = _theme.Background };
        _ramSlider.Dock = DockStyle.Top;
        _ramSlider.Minimum = 1024;
        _ramSlider.Maximum = 16384;
        _ramSlider.TickFrequency = 1024;
        _ramSlider.SmallChange = 256;
        _ramSlider.LargeChange = 1024;
        _ramSlider.Value = Math.Clamp(
            _config.RamMb > 0 ? _config.RamMb : HardwareInfo.AutoRamMb(), 1024, 16384);
        _ramSlider.Scroll += (_, _) => UpdateRamValue();
        _ramValue.Dock = DockStyle.Top;
        _ramValue.Height = 30;
        _ramValue.ForeColor = _theme.Accent;
        _ramValue.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        ramPanel.Controls.Add(_ramValue);
        ramPanel.Controls.Add(_ramSlider);
        UpdateRamValue();

        // Шаг 2: путь к игре.
        var pathPanel = new Panel { Dock = DockStyle.Fill, BackColor = _theme.Background, Visible = false };
        _pathValue.Dock = DockStyle.Top;
        _pathValue.Height = 34;
        _pathValue.ForeColor = _theme.Text;
        _pathValue.Text = AppPaths.GameDirectory;
        var checkButton = new Button
        {
            Text = Localization.T("onboarding.path.check"),
            FlatStyle = FlatStyle.Flat,
            BackColor = _theme.Panel,
            ForeColor = _theme.Text,
            Size = new Size(170, 34),
            Location = new Point(0, 44),
            Cursor = Cursors.Hand
        };
        checkButton.FlatAppearance.BorderSize = 0;
        checkButton.Click += (_, _) => CheckPath();
        pathPanel.Controls.Add(checkButton);
        pathPanel.Controls.Add(_pathValue);

        ramPanel.Tag = "ram";
        pathPanel.Tag = "path";
        host.Controls.Add(pathPanel);
        host.Controls.Add(ramPanel);
        _ramPanel = ramPanel;
        _pathPanel = pathPanel;
        return host;
    }

    private Panel _ramPanel = null!;
    private Panel _pathPanel = null!;

    private void ShowStep(int step)
    {
        _step = step;
        var stepOne = step == 0;
        _ramPanel.Visible = stepOne;
        _pathPanel.Visible = !stepOne;
        _stepTitle.Text = stepOne
            ? Localization.T("onboarding.step1.title")
            : Localization.T("onboarding.step2.title");
        _stepHint.Text = stepOne
            ? Localization.T("onboarding.step1.hint")
            : Localization.T("onboarding.step2.hint");
        _next.Text = stepOne
            ? Localization.T("onboarding.next")
            : Localization.T("onboarding.finish");
    }

    private void Advance()
    {
        if (_step == 0)
        {
            _config.RamMb = _ramSlider.Value;
            _config.Save();
            ShowStep(1);
            return;
        }
        Finish(skipped: false);
    }

    private void UpdateRamValue()
    {
        var gb = _ramSlider.Value / 1024.0;
        _ramValue.Text = $"{gb:0.##} GB / {_ramSlider.Value} MB";
    }

    private void CheckPath()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.GameDirectory);
            _pathValue.ForeColor = Color.FromArgb(118, 197, 126);
            _pathValue.Text = AppPaths.GameDirectory + "  —  " + Localization.T("onboarding.path.ok");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _pathValue.ForeColor = Color.FromArgb(236, 130, 120);
            _pathValue.Text = ex.Message;
        }
    }

    private void Finish(bool skipped)
    {
        if (skipped && _config.RamMb <= 0)
            _config.RamMb = HardwareInfo.AutoRamMb();
        _config.FirstRunDone = true;
        _config.Save();
        DialogResult = DialogResult.OK;
        Close();
    }

    private void DragWindow()
    {
        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
    }
}
