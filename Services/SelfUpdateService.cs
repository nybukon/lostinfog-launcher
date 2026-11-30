using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectLauncher.Services
{
    /// <summary>
    /// Информация об доступном обновлении, полученная из манифеста (п.24).
    /// </summary>
    internal sealed record UpdateInfo(string Version, string Url, string? Sha256, string? Notes);

    /// <summary>
    /// Сервис тихого автообновления лаунчера (п.24 ТЗ).
    /// Реализован как набор статических методов; методы не выбрасывают исключения наружу —
    /// при любой ошибке возвращают null / false.
    /// </summary>
    internal static class SelfUpdateService
    {
        // URL манифеста обновления. По умолчанию пустая строка — обновления отключены.
        // Пример: "https://example.com/lostinfog/update.json".
        public const string ManifestUrl = "";

        // Признак того, что автообновление включено (задан непустой адрес манифеста).
        public static bool Enabled => !string.IsNullOrWhiteSpace(ManifestUrl);

        // Ленивый статический HttpClient (единое подключение на весь процесс).
        private static readonly Lazy<HttpClient> _http = new Lazy<HttpClient>(CreateHttpClient, LazyThreadSafetyMode.ExecutionAndPublication);

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true
            };

            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            // Идентифицируем себя для сервера обновлений.
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LostinfogLauncher/1.0");
            return client;
        }

        /// <summary>
        /// Скачивает манифест обновления и сравнивает версию сервера с текущей.
        /// Возвращает <see cref="UpdateInfo"/>, если на сервере версия новее; иначе null.
        /// Любая ошибка (сеть, разбор, некорректная версия) приводит к возврату null.
        /// </summary>
        public static async Task<UpdateInfo?> CheckAsync(string currentVersion, CancellationToken ct)
        {
            // Если обновления отключены — ничего не делаем.
            if (!Enabled)
                return null;

            try
            {
                using var response = await _http.Value.GetAsync(ManifestUrl, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json))
                    return null;

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var serverVersion = GetString(root, "version");
                var url = GetString(root, "url");
                var sha256 = GetString(root, "sha256");
                var notes = GetString(root, "notes");

                // Обязательные поля версии и адреса загрузки.
                if (string.IsNullOrWhiteSpace(serverVersion) || string.IsNullOrWhiteSpace(url))
                    return null;

                // Сравнение версий: новее только если строго больше.
                if (!IsNewer(serverVersion, currentVersion))
                    return null;

                return new UpdateInfo(serverVersion!, url!, sha256, notes);
            }
            catch
            {
                // Тихо игнорируем ошибки — автообновление не должно ломать запуск.
                return null;
            }
        }

        /// <summary>
        /// Скачивает новый exe во временную папку рядом с текущим, при необходимости сверяет sha256,
        /// затем запускает cmd-скрипт апдейтера, который дождётся завершения текущего процесса,
        /// подменит exe и запустит его заново. Возвращает true, если апдейтер успешно запущен.
        /// </summary>
        public static async Task<bool> DownloadAndApplyAsync(UpdateInfo update, IProgress<int>? progress, CancellationToken ct)
        {
            if (update is null || string.IsNullOrWhiteSpace(update.Url))
                return false;

            try
            {
                // Путь к текущему исполняемому файлу (single-file publish).
                var currentExe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(currentExe))
                    return false;

                currentExe = Path.GetFullPath(currentExe);
                var newExe = currentExe + ".new";

                // Скачиваем новый файл с отчётом о прогрессе (в процентах).
                using (var response = await _http.Value.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();

                    var total = response.Content.Headers.ContentLength;

                    await using (var httpStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                    await using (var fileStream = new FileStream(newExe, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[81920];
                        long readTotal = 0;
                        int read;

                        while ((read = await httpStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                        {
                            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                            readTotal += read;

                            if (progress != null && total.HasValue && total.Value > 0)
                            {
                                var percent = (int)Math.Min(100, readTotal * 100 / total.Value);
                                progress.Report(percent);
                            }
                        }
                    }
                }

                // Если задана контрольная сумма — сверяем SHA256 скачанного файла.
                if (!string.IsNullOrWhiteSpace(update.Sha256))
                {
                    var actual = ComputeSha256(newExe);
                    if (!EqualsHex(actual, update.Sha256!))
                    {
                        // Файл повреждён или подменён — удаляем и отказываемся от обновления.
                        TryDelete(newExe);
                        return false;
                    }
                }

                // Имя процесса для taskkill (без расширения).
                var processName = Path.GetFileNameWithoutExtension(currentExe);

                // Пишем скрипт-апдейтер во временную папку.
                var scriptPath = Path.Combine(Path.GetTempPath(), "lostinfog_selfupdate_" + Guid.NewGuid().ToString("N") + ".cmd");
                var script = BuildScript(processName, currentExe, newExe);
                File.WriteAllText(scriptPath, script, Encoding.Default);

                // Запускаем скрипт скрыто, без ожидания его завершения.
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c " + Quote(scriptPath),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                var proc = Process.Start(psi);
                return proc != null;
            }
            catch
            {
                // Любая ошибка — тихо возвращаем false.
                return false;
            }
        }

        // Формирует тело .cmd-скрипта апдейтера (п.24).
        // Скрипт: пауза ~2 сек → taskkill → подмена файла → перезапуск → самоудаление.
        private static string BuildScript(string processName, string currentExe, string newExe)
        {
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul 2>&1");
            // Небольшая задержка, чтобы текущий процесс успел освободить файл и завершиться.
            sb.AppendLine("ping 127.0.0.1 -n 3 >nul");
            // Завершаем работающий лаунчер по имени процесса (ошибки подавляем).
            sb.AppendLine("taskkill /IM " + Quote(processName + ".exe") + " /F >nul 2>&1");
            sb.AppendLine("ping 127.0.0.1 -n 2 >nul");
            // Подменяем старый exe новым.
            sb.AppendLine("move /Y " + Quote(newExe) + " " + Quote(currentExe) + " >nul 2>&1");
            // Запускаем обновлённый лаунчер.
            sb.AppendLine("start \"\" " + Quote(currentExe));
            // Самоудаление скрипта (через отдельный cmd, чтобы файл не был занят).
            sb.AppendLine("del \"%~f0\"");
            return sb.ToString();
        }

        // Корректно оборачивает путь/имя в кавычки для cmd.
        private static string Quote(string value)
        {
            return "\"" + value + "\"";
        }

        // Вычисляет SHA256 файла и возвращает hex-строку в нижнем регистре.
        private static string ComputeSha256(string filePath)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            var hash = sha.ComputeHash(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        // Нечувствительное к регистру и пробелам сравнение hex-строк.
        private static bool EqualsHex(string a, string b)
        {
            if (a == null || b == null)
                return false;
            return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Сравнивает строки версий. true, если candidate строго новее current.
        // При неверном формате любой из версий возвращает false.
        private static bool IsNewer(string candidate, string current)
        {
            try
            {
                var vNew = new Version(NormalizeVersion(candidate));
                var vOld = new Version(NormalizeVersion(current));
                return vNew > vOld;
            }
            catch
            {
                return false;
            }
        }

        // Приводит строку версии к формату, принимаемому System.Version (минимум "major.minor").
        private static string NormalizeVersion(string version)
        {
            var v = (version ?? string.Empty).Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                v = v.Substring(1);

            var parts = v.Split('.');
            if (parts.Length == 1)
                return v + ".0";
            return v;
        }

        // Безопасно читает строковое свойство из JSON-объекта (или null).
        private static string? GetString(JsonElement root, string name)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            if (!root.TryGetProperty(name, out var el))
                return null;

            if (el.ValueKind != JsonValueKind.String)
                return null;

            return el.GetString();
        }

        // Пытается удалить файл, подавляя любые ошибки.
        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Игнорируем.
            }
        }
    }
}
