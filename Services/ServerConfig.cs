using System.Text;

namespace ProjectLauncher.Services;

/// <summary>
/// Адрес сервера и способ его скрытой передачи в игру.
/// Адрес зашит в код и никогда не выводится в интерфейс или открытые конфиги.
/// Чувствительные ключи собираются в рантайме из фрагментов, чтобы простой
/// поиск строк (strings) в бинарнике не выдавал секреты сразу.
/// </summary>
internal static class ServerConfig
{
    public const string Host = "Lostinfog.falix.me";
    public const int Port = 25565;

    /// <summary>Скрытая папка и файл с адресом/токеном внутри игровой директории (см. RuntimeConfig.java).</summary>
    public const string FolderName = ".lostinfog";
    public const string FileName = "runtime.dat";

    /// <summary>Общий ключ с Forge-модом (ClientMenu). Защита от простого чтения, не шифрование.</summary>
    private static readonly string Key = BuildKey();

    /// <summary>
    /// Секрет подписи сессионных токенов. Должен совпадать с серверным модом,
    /// который проверяет подпись и отсекает подключения без валидного токена.
    /// </summary>
    public static string TokenSecret => BuildTokenSecret();

    private static string BuildKey()
    {
        var parts = new[]
        {
            "LostinfogRuntime", "Key", "2026"
        };
        return string.Join("", parts);
    }

    private static string BuildTokenSecret()
    {
        var parts = new[]
        {
            "LostinfogSessionToken", "Key", "2026V1"
        };
        return string.Join("", parts);
    }

    /// <summary>
    /// Записывает в игровую папку скрытый файл с адресом сервера и подписанным токеном сессии.
    /// Токен содержит ник и HWID, но не светит сырые идентификаторы в открытом виде.
    /// </summary>
    public static void WriteForGame(string gameDirectory, string username, string token)
    {
        try
        {
            var directory = Path.Combine(gameDirectory, FolderName);
            Directory.CreateDirectory(directory);

            var file = Path.Combine(directory, FileName);
            var payload =
                $"{{\"h\":\"{Host}\",\"p\":{Port},\"u\":\"{Escape(username)}\",\"t\":\"{Escape(token)}\"}}";
            WriteWithRetry(file, Encode(payload));

            Hide(directory);
            Hide(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не роняем лаунчер: игра откроется, но не сможет определить адрес.
        }
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static void WriteWithRetry(string file, string content)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // Снимаем атрибуты «Только чтение»/«Скрытый», которые мешают перезаписи.
                if (File.Exists(file))
                    File.SetAttributes(file, FileAttributes.Normal);

                using var stream = new FileStream(
                    file, FileMode.Create, FileAccess.Write, FileShare.Read);
                using var writer = new StreamWriter(stream, Encoding.ASCII);
                writer.Write(content);
                return;
            }
            catch (Exception ex) when (
                (ex is IOException or UnauthorizedAccessException) && attempt < 5)
            {
                // Файл мог быть занят (антивирус/прошлый процесс) — ждём и пробуем снова.
                Thread.Sleep(150);
            }
        }
    }

    private static string Encode(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var key = Encoding.UTF8.GetBytes(Key);
        for (var i = 0; i < data.Length; i++)
            data[i] ^= key[i % key.Length];
        return Convert.ToBase64String(data);
    }

    private static void Hide(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            File.SetAttributes(path, attributes | FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Скрытие не критично для работы.
        }
    }
}
