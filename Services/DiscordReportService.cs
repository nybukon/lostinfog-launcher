using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Отчёты и триггеры Lostinfog через Discord Webhook.
/// URL вебхука НЕ зашит в EXE: берётся из изолированного конфига
/// %LocalAppData%\Lostinfog\reports.json (поля reportUrl / triggerUrl).
/// Если конфиг не заполнен — отправка тихо пропускается.
///
/// Сеть работает в фоне и никогда не бросает исключения наружу:
/// - жёсткий таймаут на запрос (10 с) и на весь отчёт;
/// - до 3 попыток с экспоненциальной паузой, уважается Retry-After;
/// - анти-флуд: не чаще одного запроса в 1.5 с и не более 8 в минуту на канал;
/// - защита от дублей: одинаковый payload не уходит дважды за 15 секунд.
/// </summary>
internal static class DiscordReportService
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    private const int MaxAttempts = 3;
    private const int MinIntervalMs = 1500;
    private const int FloodWindowMs = 60_000;
    private const int MaxPerWindow = 8;
    private const int DuplicateWindowMs = 15_000;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, long> LastSentAt = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Queue<long>> SentWindow = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, (string Payload, long At)> LastPayload = new(StringComparer.Ordinal);

    public sealed class ReportConfig
    {
        public string ReportUrl { get; set; } = "";
        public string TriggerUrl { get; set; } = "";
        public bool Enabled { get; set; } = true;

        // Параметры триггера автозапуска сервера (Discord webhook / FalixNodes).
        public string HttpMethod { get; set; } = "POST";
        public string ContentType { get; set; } = "application/json";
        public string Payload { get; set; } = "{\"content\":\"!start\"}";

        public static string FilePath => Path.Combine(AppPaths.DataDirectory, "reports.json");

        public static ReportConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var config = JsonSerializer.Deserialize<ReportConfig>(File.ReadAllText(FilePath),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (config is not null)
                        return config;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // Конфиг бит — отчётов не будет, но лаунчер должен работать.
            }

            var @default = new ReportConfig();
            try
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                if (!File.Exists(FilePath))
                    File.WriteAllText(FilePath, JsonSerializer.Serialize(@default, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            return @default;
        }

        public bool IsConfigured => Enabled && IsHttpUrl(ReportUrl);
        public bool IsTriggerConfigured => Enabled && IsHttpUrl(TriggerUrl);
    }

    public sealed class LaunchReport
    {
        public string Status { get; set; } = "";
        public string Username { get; set; } = "";
        public string HwIdHash { get; set; } = "";
        public int ModCount { get; set; }
        public string BuildHash { get; set; } = "";
        public string LauncherHash { get; set; } = "";
        public string Java { get; set; } = "";
        public int RamMb { get; set; }
        public string Os { get; set; } = "";
        public string? LogTail { get; set; }
    }

    /// <summary>Отправляет JSON-отчёт о загрузке клиента. Возвращает true при успехе.</summary>
    public static Task<bool> SendLaunchReportAsync(LaunchReport report, ReportConfig config)
    {
        if (!config.IsConfigured)
            return Task.FromResult(false);

        var payload = new
        {
            content = $"🟢 **Lostinfog client launched** — `{Sanitize(report.Username)}`",
            embeds = new[]
            {
                new
                {
                    title = "Отчёт о запуске клиента",
                    color = 0x76C57E,
                    fields = new[]
                    {
                        new { name = "Статус", value = Field(report.Status), inline = true },
                        new { name = "Игрок", value = Field(report.Username), inline = true },
                        new { name = "Модов", value = report.ModCount.ToString(), inline = true },
                        new { name = "HWID hash", value = Field(report.HwIdHash), inline = true },
                        new { name = "Build hash", value = Field(report.BuildHash), inline = true },
                        new { name = "RAM", value = $"{report.RamMb} МБ", inline = true },
                        new { name = "Java", value = Field(report.Java), inline = true },
                        new { name = "ОС", value = Field(report.Os), inline = true },
                    },
                    footer = new { text = "Lostinfog · " + DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC") }
                }
            }
        };

        return PostAsync("launch", config.ReportUrl, JsonSerializer.Serialize(payload), "application/json");
    }

    /// <summary>Отправляет описание бага и последние строки игрового лога в настроенный webhook.</summary>
    public static async Task<bool> SendBugReportAsync(
        string description, string? logPath, string? username, ReportConfig config)
    {
        if (!config.IsConfigured || string.IsNullOrWhiteSpace(description))
            return false;

        var tail = "";
        try
        {
            if (!string.IsNullOrWhiteSpace(logPath) && File.Exists(logPath))
                tail = string.Join(Environment.NewLine, File.ReadLines(logPath).TakeLast(60));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            tail = "(Не удалось прочитать игровой лог.)";
        }
        if (tail.Length > 2800)
            tail = tail[^2800..];

        var payload = new
        {
            content = "Lostinfog bug report",
            embeds = new[]
            {
                new
                {
                    title = "Сообщение об ошибке",
                    description = Field(description) +
                        (tail.Length == 0 ? "" : "\n\n**Последние строки лога**\n```\n" +
                         EscapeMarkdown(tail) + "\n```"),
                    color = 0xB0314A,
                    fields = new[]
                    {
                        new { name = "Игрок", value = Field(username), inline = true },
                        new { name = "Версия", value = Field(typeof(DiscordReportService).Assembly.GetName().Version?.ToString()), inline = true }
                    },
                    footer = new { text = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC") }
                }
            }
        };
        return await PostAsync("bug", config.ReportUrl, JsonSerializer.Serialize(payload), "application/json")
            .ConfigureAwait(false);
    }

    /// <summary>Отправляет хвост лога при ошибке запуска.</summary>
    public static async Task<bool> SendErrorReportAsync(string title, string logPath, string? username, ReportConfig config)
    {
        if (!config.IsConfigured || string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
            return false;

        string tail;
        try
        {
            tail = await File.ReadAllTextAsync(logPath).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            tail = "(не удалось прочитать лог: " + ex.Message + ")";
        }
        if (tail.Length > 3500)
            tail = tail[^3500..];

        var payload = new
        {
            content = $"🔴 **Lostinfog launch error**{(string.IsNullOrWhiteSpace(username) ? "" : $" — `{Sanitize(username)}`")}",
            embeds = new[]
            {
                new
                {
                    title = Field(title),
                    description = "```\n" + EscapeMarkdown(tail) + "\n```",
                    color = 0xED4C5C,
                    footer = new { text = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC") }
                }
            }
        };

        return await PostAsync("error", config.ReportUrl, JsonSerializer.Serialize(payload), "application/json")
            .ConfigureAwait(false);
    }

    /// <summary>Отправляет триггер на запуск сервера (Discord webhook / FalixNodes).</summary>
    public static Task<bool> SendTriggerAsync(ReportConfig config)
    {
        if (!config.IsTriggerConfigured)
            return Task.FromResult(false);

        var method = string.IsNullOrWhiteSpace(config.HttpMethod)
            ? HttpMethod.Post
            : new HttpMethod(config.HttpMethod.Trim().ToUpperInvariant());
        var contentType = string.IsNullOrWhiteSpace(config.ContentType) ? "application/json" : config.ContentType;
        return SendAsync("trigger", config.TriggerUrl, method, config.Payload ?? "", contentType);
    }

    private static async Task<bool> PostAsync(string channel, string url, string body, string contentType) =>
        await SendAsync(channel, url, HttpMethod.Post, body, contentType).ConfigureAwait(false);

    private static async Task<bool> SendAsync(
        string channel, string url, HttpMethod method, string body, string contentType)
    {
        if (!IsHttpUrl(url))
            return false;
        if (!TryAcquire(channel, body))
            return false;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(method, url);
                if (body.Length > 0 || method == HttpMethod.Post || method == HttpMethod.Put || method == HttpMethod.Patch)
                    request.Content = new StringContent(body, Encoding.UTF8, contentType);

                using var response = await Client.SendAsync(request).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return true;

                // Слишком много запросов — ждём столько, сколько просит Discord, и пробуем снова.
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var wait = response.Headers.RetryAfter?.Delta?.TotalMilliseconds ?? 1000;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(wait, 200, 5000))).ConfigureAwait(false);
                    continue;
                }

                // 4xx (кроме 429) повторять бессмысленно: неверный URL/токен/полезная нагрузка.
                if ((int)response.StatusCode < 500)
                    return false;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                // Сеть/таймаут — повторим с паузой.
            }

            if (attempt < MaxAttempts)
                await Task.Delay(TimeSpan.FromMilliseconds(400 * Math.Pow(2, attempt - 1))).ConfigureAwait(false);
        }
        return false;
    }

    /// <summary>
    /// Анти-флуд и анти-дубль. Возвращает false, если отправку нужно пропустить:
    /// слишком частые запросы или тот же payload только что отправляли.
    /// </summary>
    private static bool TryAcquire(string channel, string payload)
    {
        var now = Environment.TickCount64;
        lock (Gate)
        {
            if (LastPayload.TryGetValue(channel, out var last) &&
                now - last.At < DuplicateWindowMs &&
                string.Equals(last.Payload, payload, StringComparison.Ordinal))
            {
                return false;
            }

            if (LastSentAt.TryGetValue(channel, out var lastAt) && now - lastAt < MinIntervalMs)
                return false;

            if (!SentWindow.TryGetValue(channel, out var window))
            {
                window = new Queue<long>();
                SentWindow[channel] = window;
            }
            while (window.Count > 0 && now - window.Peek() > FloodWindowMs)
                window.Dequeue();
            if (window.Count >= MaxPerWindow)
                return false;

            window.Enqueue(now);
            LastSentAt[channel] = now;
            LastPayload[channel] = (payload, now);
            return true;
        }
    }

    private static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static string Sanitize(string value) =>
        EscapeMarkdown(value).Replace("`", "´");

    /// <summary>Экранирует markdown и глушит @упоминания, чтобы отчёт не пинговал канал.</summary>
    private static string EscapeMarkdown(string text) =>
        text.Replace("```", "´´´").Replace("@", "@\u200B");

    /// <summary>Безопасное значение поля embed: не пустое и не длиннее лимита Discord (1024).</summary>
    private static string Field(string? value)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "—" : value;
        return text.Length > 1000 ? text[..1000] : text;
    }
}
