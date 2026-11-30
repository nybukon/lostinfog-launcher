using System.Runtime.InteropServices;
using ProjectLauncher.Services;

namespace ProjectLauncher;

/// <summary>
/// Галерея скриншотов внутри лаунчера (п.44): просмотр сделанных в игре снимков
/// (сначала новые), копирование картинки в буфер обмена и открытие файла.
/// </summary>
internal sealed class ScreenshotGalleryForm : Form
{
    private readonly string _directory;
    private readonly ThemePreset _theme;
    private readonly FlowLayoutPanel _list = new();
    private string? _selected;
    private readonly List<(Control Host, string Path)> _items = new();

    public ScreenshotGalleryForm(string screenshotsDirectory, ThemePreset theme)
    {
        _directory = screenshotsDirectory;
        _theme = theme;

        Text = Localization.T("gallery.title");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 520);
        BackColor = theme.Background;
        ForeColor = theme.Text;
        KeyPreview = true;

        BuildUi();
        LoadScreenshots();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = _theme.Background,
            Padding = new Padding(14)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        // Шапка: заголовок + количество + закрытие. Тянем окно за шапку.
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = _theme.Panel,
            Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        var title = new Label
        {
            Text = Localization.T("gallery.title"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = _theme.Text,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Padding = new Padding(8, 0, 0, 0)
        };
        var count = new Label
        {
            Name = "count",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = _theme.Accent,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        var close = new Button
        {
            Text = "✕",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = _theme.Panel,
            ForeColor = _theme.Text,
            Cursor = Cursors.Hand,
            Margin = new Padding(0)
        };
        close.FlatAppearance.BorderSize = 0;
        close.Click += (_, _) => Close();
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(count, 1, 0);
        header.Controls.Add(close, 2, 0);
        header.MouseDown += (_, _) => DragWindow();
        title.MouseDown += (_, _) => DragWindow();

        _list.Dock = DockStyle.Fill;
        _list.FlowDirection = FlowDirection.LeftToRight;
        _list.WrapContents = true;
        _list.AutoScroll = true;
        _list.BackColor = _theme.Panel;
        _list.Padding = new Padding(8);

        // Нижняя панель с действиями.
        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0)
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        var openFolder = MakeButton(Localization.T("folders.button"), () => OpenFolder());
        var copy = MakeButton(Localization.T("gallery.copy"), CopySelected);
        var open = MakeButton(Localization.T("gallery.open"), OpenSelected);
        copy.Margin = new Padding(0, 4, 6, 4);
        open.Margin = new Padding(6, 4, 0, 4);
        openFolder.Margin = new Padding(0, 4, 6, 4);
        actions.Controls.Add(openFolder, 0, 0);
        actions.Controls.Add(copy, 1, 0);
        actions.Controls.Add(open, 2, 0);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(_list, 0, 1);
        root.Controls.Add(actions, 0, 2);
        Controls.Add(root);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                Close();
        };
    }

    private Button MakeButton(string text, Action onClick)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = _theme.Panel,
            ForeColor = _theme.Text,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        return button;
    }

    private void LoadScreenshots()
    {
        _items.Clear();
        _list.Controls.Clear();
        string[] files;
        try
        {
            files = Directory.Exists(_directory)
                ? Directory.EnumerateFiles(_directory, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(path => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                   path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                   path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .ToArray()
                : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            files = Array.Empty<string>();
        }

        var count = Controls.Find("count", true).FirstOrDefault() as Label;
        if (count is not null)
            count.Text = Localization.T("gallery.count", files.Length);

        if (files.Length == 0)
        {
            _list.Controls.Add(new Label
            {
                Text = Localization.T("gallery.empty"),
                ForeColor = _theme.Text,
                AutoSize = false,
                Size = new Size(_list.ClientSize.Width - 24, 40),
                TextAlign = ContentAlignment.MiddleLeft
            });
            return;
        }

        foreach (var file in files)
        {
            var thumbnail = BuildThumbnail(file);
            if (thumbnail is not null)
            {
                _items.Add((thumbnail, file));
                _list.Controls.Add(thumbnail);
            }
        }
    }

    private Control? BuildThumbnail(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            var picture = new PictureBox
            {
                Image = new Bitmap(source, new Size(160, 90)),
                Size = new Size(160, 90),
                SizeMode = PictureBoxSizeMode.Zoom,
                Cursor = Cursors.Hand,
                Margin = new Padding(6),
                BackColor = _theme.Background,
                Tag = path
            };
            picture.Click += (_, _) => Select(path);
            return picture;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private void Select(string path)
    {
        _selected = path;
        foreach (var (host, itemPath) in _items)
            host.BackColor = string.Equals(itemPath, path, StringComparison.OrdinalIgnoreCase)
                ? _theme.Accent
                : _theme.Background;
    }

    private void CopySelected()
    {
        if (_selected is null)
            return;
        try
        {
            using var stream = File.OpenRead(_selected);
            using var image = Image.FromStream(stream);
            Clipboard.SetImage(image);
            Toast.Show(this, Localization.T("gallery.title"), Localization.T("gallery.copied"), ToastKind.Success, _theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException)
        {
            // Буфер обмена занят другим процессом — молча пропускаем.
        }
    }

    private void OpenSelected()
    {
        if (_selected is null)
            return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _selected,
                UseShellExecute = true
            });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // Открытие файла — не критичная операция.
        }
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_directory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _directory,
                UseShellExecute = true
            });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
        }
    }

    private void DragWindow()
    {
        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(Handle, 0xA1, 0x2, IntPtr.Zero);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var radius = 14;
        var region = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, radius, radius);
        NativeMethods.SetWindowRgn(Handle, region, true);
    }
}
