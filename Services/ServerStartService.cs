using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Настройки запуска сервера Lostinfog.falix.me. Лежат в отдельном файле
/// %LocalAppData%\Lostinfog\server-start.json — вне EXE, чтобы не зашивать
/// в публичный билд ссылку на вебхук Discord или токен бота.
///
/// Пример (добавьте ссылку вебхука вашего Discord-канала, который слушает бот FalixNodes):
/// {
///   "triggerUrl": "https://discord.com/api/webhooks/XXXX/YYYY",
///   "httpMethod": "POST",
///   "contentType": "application/json",
///   "payload": "{\"content\":\"!start\"}"
/// }
/// </summary>
internal sealed class ServerStartConfig
{
    public string TriggerUrl { get; set; } = "";
    public string HttpMethod { get; set; } = "POST";
    public string ContentType { get; set; } = "application/json";
    public string Payload { get; set; } = "{\"content\":\"!start\"}";

    /// <summary>Необязательный эндпоинт статуса сервера (если есть у хостинга).</summary>
    public string StatusUrl { get; set; } = "";

    public static string FilePath => Path.Combine(AppPaths.DataDirectory, "server-start.json");

    /// <summary>True, если триггер автозапуска настроен.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(TriggerUrl);

    public static ServerStartConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var config = JsonSerializer.Deserialize<ServerStartConfig>(
                    File.ReadAllText(FilePath),
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true,
                        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                    });
                if (config is not null)
                    return config;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // Битый/недоступный конфиг не мешает запуску: просто нет автотриггера.
        }

        // Пишем шаблон, чтобы игрок/владелец знал, куда вставить ссылку вебхука.
        var defaults = new ServerStartConfig();
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            if (!File.Exists(FilePath))
                File.WriteAllText(FilePath, JsonSerializer.Serialize(defaults, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не критично.
        }
        return defaults;
    }
}

/// <summary>
/// Проверка доступности сервера и отправка запроса на его запуск (вебхук Discord / эндпоинт FalixNodes).
/// </summary>
internal static class ServerStartService
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>Быстрая проверка: открыт ли TCP-порт сервера (сервер поднят и принимает подключения).</summary>
    public static async Task<bool> IsOnlineAsync(string host, int port, int timeoutMs = 2500)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Отправляет запрос на запуск сервера, если триггер настроен. Ошибки сети не критичны.</summary>
    public static async Task TriggerAsync(ServerStartConfig config)
    {
        if (!config.IsConfigured)
            return;
        try
        {
            var method = new HttpMethod(
                string.IsNullOrWhiteSpace(config.HttpMethod) ? "POST" : config.HttpMethod.Trim().ToUpperInvariant());
            using var request = new HttpRequestMessage(method, config.TriggerUrl);
            if (!string.IsNullOrEmpty(config.Payload))
                request.Content = new StringContent(
                    config.Payload, Encoding.UTF8,
                    string.IsNullOrWhiteSpace(config.ContentType) ? "application/json" : config.ContentType);
            using var response = await Client.SendAsync(request).ConfigureAwait(false);
            _ = response.IsSuccessStatusCode;
        }
        catch
        {
            // Триггер может быть недоступен — игрок всё равно увидит экран ожидания.
        }
    }
}
