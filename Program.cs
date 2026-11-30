using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using ProjectLauncher.Services;

namespace ProjectLauncher;

internal static class Program
{
    /// <summary>Имя глобального мьютекса для защиты от двойного запуска лаунчера.</summary>
    private const string SingleInstanceMutexName = "Lostinfog.SingleInstance.Global";

    [STAThread]
    private static void Main(string[] args)
    {
        // Защита от двойного запуска: только один экземпляр лаунчера на устройстве.
        using var singleInstance = new Mutex(true, SingleInstanceMutexName, out var created);
        if (!created)
        {
            using var current = Process.GetCurrentProcess();
            foreach (var other in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(current.MainModule!.FileName)))
            {
                if (other.Id != current.Id && !other.HasExited)
                {
                    try
                    {
                        var otherHwnd = other.MainWindowHandle;
                        if (otherHwnd != IntPtr.Zero)
                        {
                            NativeMethods.ShowWindow(otherHwnd, 9); // SW_SHOW
                            NativeMethods.SetForegroundWindow(otherHwnd);
                        }
                    }
                    catch { }
                    return;
                }
            }
            return;
        }

        ApplicationConfiguration.Initialize();

        // Единый exe-установщик: при первом запуске сам разворачивается в
        // %LocalAppData%\Lostinfog, создаёт ярлыки и запускает установленную копию.
        if (SetupInstaller.TrySelfInstall(args))
            return;

        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(AppPaths.DataDirectory);
        ApplySetupLanguage();
        AppPaths.MigrateLegacyGameDirectory();
        Application.Run(new LauncherForm());
    }

    /// <summary>
    /// Применяет язык интерфейса, выбранный пользователем в мастере установки
    /// (файл language.txt в папке данных). Выбор из установщика имеет приоритет,
    /// поэтому переустановка с другим языком сразу меняет язык лаунчера.
    /// </summary>
    private static void ApplySetupLanguage()
    {
        try
        {
            var marker = AppPaths.LanguageMarkerFile;
            if (!File.Exists(marker))
                return;

            var code = File.ReadAllText(marker).Trim().ToLowerInvariant();
            if (code is not ("en" or "cs" or "ru"))
                return;

            var appearance = AppearanceConfig.Load();
            if (string.Equals(appearance.LanguageCode, code, StringComparison.OrdinalIgnoreCase))
                return;

            appearance.LanguageCode = code;
            appearance.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Язык из установщика — не критично: остаётся текущий из appearance.json.
        }
    }
}
