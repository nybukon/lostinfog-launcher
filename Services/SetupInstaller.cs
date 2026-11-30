using System.Diagnostics;

namespace ProjectLauncher.Services;

/// <summary>
/// Единый .exe-установщик. При запуске из любой папки (например, из «Загрузок»)
/// лаунчер сам разворачивается в системную папку %LocalAppData%\Lostinfog,
/// создаёт ярлыки на Рабочем столе и в меню «Пуск» и запускает уже установленный
/// экземпляр. Так пользователю достаточно одного файла — не нужно ничего качать руками.
/// Флаг <c>--portable</c> отключает самоустановку (запуск прямо из текущей папки).
/// </summary>
internal static class SetupInstaller
{
    private const string PortableFlag = "--portable";

    /// <summary>Маркер полноценной установки через Setup-инсталлятор (подавляет самоустановку).</summary>
    private const string InstalledMarker = "Lostinfog.installed";

    /// <summary>
    /// Возвращает <c>true</c>, если была выполнена самоустановка и запущен
    /// установленный экземпляр (текущему процессу дальше работать не нужно).
    /// Возвращает <c>false</c>, если нужно запускать лаунчер как обычно.
    /// </summary>
    public static bool TrySelfInstall(string[] args)
    {
        foreach (var arg in args)
        {
            if (string.Equals(arg, PortableFlag, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(currentExe))
            return false;

        // Самоустановка корректна только для одиночного self-contained .exe.
        // Если рядом лежит Lostinfog.dll (framework-dependent/отладочная сборка),
        // копирование одного exe сделает установленную копию нерабочей — пропускаем.
        var currentDirectory = Path.GetDirectoryName(currentExe);
        if (!string.IsNullOrEmpty(currentDirectory) &&
            File.Exists(Path.Combine(currentDirectory, "Lostinfog.dll")))
            return false;

        // Лаунчер уже развёрнут полноценным Setup-инсталлятором (рядом лежит маркер):
        // повторная самоустановка не нужна — работаем прямо из папки установки.
        if (!string.IsNullOrEmpty(currentDirectory) &&
            File.Exists(Path.Combine(currentDirectory, InstalledMarker)))
            return false;

        var installedDirectory = AppPaths.DataDirectory;
        var installedExe = Path.Combine(installedDirectory, "Lostinfog.exe");

        if (IsSamePath(currentExe, installedExe))
            return false;

        try
        {
            Directory.CreateDirectory(installedDirectory);

            // Снимаем скрытый атрибут, если файл уже был установлен ранее.
            try
            {
                if (File.Exists(installedExe))
                    File.SetAttributes(installedExe, FileAttributes.Normal);
            }
            catch (IOException)
            {
                // Не критично — копирование ниже сообщит об ошибке, если файл занят.
            }

            File.Copy(currentExe, installedExe, overwrite: true);
            File.SetAttributes(installedExe, FileAttributes.Hidden | FileAttributes.Archive);
            HideDirectory(installedDirectory);
            CreateShortcuts(installedExe, installedDirectory);

            Process.Start(new ProcessStartInfo
            {
                FileName = installedExe,
                WorkingDirectory = installedDirectory,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            // Не удалось развернуться (например, нет прав) — работаем из текущей папки.
            return false;
        }
    }

    private static bool IsSamePath(string a, string b)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(a).TrimEnd('\\'),
                Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void HideDirectory(string directory)
    {
        try
        {
            var info = new DirectoryInfo(directory);
            info.Attributes |= FileAttributes.Hidden;
        }
        catch
        {
            // Скрытие — необязательная косметика.
        }
    }

    private static void CreateShortcuts(string exePath, string workingDirectory)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            return;

        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            dynamic shellDynamic = shell!;

            var targets = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            };

            foreach (var directory in targets)
            {
                if (string.IsNullOrEmpty(directory))
                    continue;

                var shortcutPath = Path.Combine(directory, "Lostinfog.lnk");
                dynamic shortcut = shellDynamic.CreateShortcut(shortcutPath);
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = workingDirectory;
                shortcut.IconLocation = exePath + ",0";
                shortcut.Description = "Lostinfog";
                shortcut.Save();
            }
        }
        catch
        {
            // Ярлыки можно создать и вручную — установка всё равно считается успешной.
        }
        finally
        {
            if (shell is not null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
        }
    }
}
