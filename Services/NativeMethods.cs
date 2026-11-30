using System.Runtime.InteropServices;

namespace ProjectLauncher.Services;

/// <summary>
/// Win32/DWM примитивы: скругление углов окна, размытие фона (acrylic/glass),
/// защита от двойного запуска и прочая низкоуровневая интеграция.
/// </summary>
internal static class NativeMethods
{
    public const int GWL_STYLE = -16;
    public const int WS_CAPTION = 0x00C00000;
    public const int WS_THICKFRAME = 0x00040000;

    [DllImport("dwmapi.dll", PreserveSig = false)]
    public static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref DWM_BLURBEHIND blurBehind);

    [DllImport("dwmapi.dll", PreserveSig = false)]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    public static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    public static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);

    [DllImport("user32.dll")]
    public static extern int SetWindowRgn(IntPtr hwnd, IntPtr hRgn, bool redraw);

    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool Beep(uint frequency, uint duration);

    [DllImport("winmm.dll", CharSet = CharSet.Auto)]
    public static extern bool PlaySound(byte[]? pszSound, IntPtr hmod, uint fdwSound);

    public const uint SND_MEMORY = 0x4;
    public const uint SND_ASYNC = 0x1;
    public const uint SND_NODEFAULT = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DWM_BLURBEHIND
    {
        public uint dwFlags;
        public bool fEnable;
        public IntPtr hRgnBlur;
        public bool fTransitionOnMaximized;
    }

    public const uint DWM_BB_ENABLE = 0x1;
    public const uint DWM_BB_BLURREGION = 0x2;
    public const uint DWM_BB_TRANSITIONONMAXIMIZED = 0x4;

    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_MICA_EFFECT = 1024;
    public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    public const uint DWMSBT_MAINWINDOW = 2;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const uint DWMWCP_DONOTROUND = 1;
    public const uint DWMWCP_ROUND = 2;
}

internal static class GlassHelper
{
    /// <summary>Включает размытие фона за клиентской областью окна (эффект стекла).</summary>
    public static void EnableBlur(IntPtr hwnd) => SetBlur(hwnd, true);

    /// <summary>
    /// Включает/выключает размытие. Вызывается в try/catch: на старых сборках Windows
    /// или без DWM эффект просто не применяется, интерфейс остаётся рабочим.
    /// </summary>
    public static void SetBlur(IntPtr hwnd, bool enable)
    {
        try
        {
            if (hwnd == IntPtr.Zero || Environment.OSVersion.Version.Major < 10)
                return;
            var bb = new NativeMethods.DWM_BLURBEHIND
            {
                dwFlags = NativeMethods.DWM_BB_ENABLE | NativeMethods.DWM_BB_TRANSITIONONMAXIMIZED,
                fEnable = enable,
                hRgnBlur = IntPtr.Zero,
                fTransitionOnMaximized = false
            };
            NativeMethods.DwmEnableBlurBehindWindow(hwnd, ref bb);
        }
        catch
        {
            // Размытие не поддерживается — остаёмся на полупрозрачных цветах.
        }
    }

    /// <summary>Тёмный режим заголовка/рамки (если окно когда-нибудь будет с рамкой).</summary>
    public static void EnableDarkMode(IntPtr hwnd, bool enable)
    {
        try
        {
            uint value = enable ? 1u : 0u;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, 4);
        }
        catch { }
    }

    /// <summary>Скруглённые углы окна Windows 11 средствами DWM — без белых артефактов (п.11).</summary>
    public static void ApplyWindowCorners(IntPtr hwnd, bool round)
    {
        try
        {
            if (hwnd == IntPtr.Zero || Environment.OSVersion.Version.Build < 22000)
                return;
            uint preference = round ? NativeMethods.DWMWCP_ROUND : NativeMethods.DWMWCP_DONOTROUND;
            NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, 4);
        }
        catch
        {
            // Сборка Windows старше 11 или DWM недоступен — окно остаётся прямоугольным.
        }
    }
}
