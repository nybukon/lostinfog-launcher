using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace ProjectLauncher.Services;

/// <summary>
/// Discord Rich Presence (п.50 ТЗ): минимальный самостоятельный клиент
/// Discord IPC поверх именованного канала. Без NuGet-пакетов — только BCL.
///
/// Протокол: little-endian int32 opcode + little-endian int32 length + UTF8-json.
///   opcode 0 — handshake ({"v":1,"client_id":"..."});
///   opcode 1 — SET_ACTIVITY.
///
/// Сервис НИКОГДА не бросает исключения наружу: любая ошибка глушится,
/// канал закрывается, IsConnected становится false. Всё выполняется синхронно
/// (методы вызываются из UI-потока редко), без async.
/// </summary>
internal sealed class DiscordRpcService : IDisposable
{
    private const int ConnectTimeoutMs = 200; // таймаут подключения на один канал

    private readonly string _appId;
    private NamedPipeClientStream? _pipe;
    private bool _connected;
    private bool _disposed;

    /// <summary>false, если appId пустой/whitespace — тогда все методы работают как no-op.</summary>
    public bool Enabled { get; }

    /// <summary>Состояние канала: true, если подключение установлено и канал открыт.</summary>
    public bool IsConnected => _connected && _pipe is { IsConnected: true };

    /// <summary>Создаёт сервис Rich Presence (п.50 ТЗ). Пустой appId отключает его целиком.</summary>
    public DiscordRpcService(string appId)
    {
        _appId = appId ?? "";
        Enabled = !string.IsNullOrWhiteSpace(_appId);
    }

    /// <summary>
    /// Открывает первый доступный канал discord-ipc-0 .. discord-ipc-9 и выполняет
    /// handshake (opcode 0). Никогда не бросает исключения наружу.
    /// </summary>
    public void Connect()
    {
        if (!Enabled)
            return;

        try
        {
            ClosePipe();

            for (var i = 0; i < 10; i++)
            {
                NamedPipeClientStream? pipe = null;
                try
                {
                    pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut);
                    pipe.Connect(ConnectTimeoutMs);
                    if (!pipe.IsConnected)
                    {
                        pipe.Dispose();
                        continue;
                    }

                    _pipe = pipe;
                    _connected = true;

                    // handshake: opcode 0, payload {"v":1,"client_id":"<appId>"}
                    var handshake = new JsonObject
                    {
                        ["v"] = 1,
                        ["client_id"] = _appId
                    };
                    Send(0, handshake.ToJsonString());
                    return;
                }
                catch
                {
                    // Канал занят/нет Discord — пробуем следующий.
                    try { pipe?.Dispose(); } catch { /* ignore */ }
                    _pipe = null;
                    _connected = false;
                }
            }
        }
        catch
        {
            ClosePipe();
        }
    }

    /// <summary>
    /// Отправляет активность игрока (п.50 ТЗ): опция 1, cmd SET_ACTIVITY.
    /// Пустые/null-поля в activity не включаются. Никогда не бросает исключения.
    /// </summary>
    public void SetActivity(string details, string state, long? startUnixSeconds,
                            string? largeImageKey, string? largeText)
    {
        if (!Enabled || !IsConnected)
            return;

        try
        {
            var activity = BuildActivity(details, state, startUnixSeconds, largeImageKey, largeText);

            var payload = new JsonObject
            {
                ["cmd"] = "SET_ACTIVITY",
                ["args"] = new JsonObject
                {
                    ["pid"] = Environment.ProcessId,
                    ["activity"] = activity
                },
                ["nonce"] = Guid.NewGuid().ToString()
            };

            Send(1, payload.ToJsonString());
        }
        catch
        {
            // Любая ошибка — сброс состояния, без throw.
            ClosePipe();
        }
    }

    /// <summary>
    /// Очищает активность (п.50 ТЗ): отправляет пустой объект activity.
    /// Никогда не бросает исключения наружу.
    /// </summary>
    public void ClearActivity()
    {
        if (!Enabled || !IsConnected)
            return;

        try
        {
            var payload = new JsonObject
            {
                ["cmd"] = "SET_ACTIVITY",
                ["args"] = new JsonObject
                {
                    ["pid"] = Environment.ProcessId,
                    ["activity"] = new JsonObject()
                },
                ["nonce"] = Guid.NewGuid().ToString()
            };

            Send(1, payload.ToJsonString());
        }
        catch
        {
            ClosePipe();
        }
    }

    /// <summary>Закрывает канал. Никогда не бросает исключения наружу.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ClosePipe();
    }

    /// <summary>
    /// Собирает объект activity (п.50 ТЗ), включая только непустые поля.
    /// </summary>
    private static JsonObject BuildActivity(string? details, string? state, long? startUnixSeconds,
                                            string? largeImageKey, string? largeText)
    {
        var activity = new JsonObject();

        if (!string.IsNullOrEmpty(details))
            activity["details"] = details;
        if (!string.IsNullOrEmpty(state))
            activity["state"] = state;

        if (startUnixSeconds.HasValue)
        {
            activity["timestamps"] = new JsonObject
            {
                ["start"] = startUnixSeconds.Value
            };
        }

        if (!string.IsNullOrEmpty(largeImageKey) || !string.IsNullOrEmpty(largeText))
        {
            var assets = new JsonObject();
            if (!string.IsNullOrEmpty(largeImageKey))
                assets["large_image"] = largeImageKey;
            if (!string.IsNullOrEmpty(largeText))
                assets["large_text"] = largeText;
            activity["assets"] = assets;
        }

        return activity;
    }

    /// <summary>
    /// Отправляет кадр IPC: int32 opcode + int32 length + UTF8-payload (little-endian).
    /// При ошибке закрывает канал. Никогда не бросает исключения наружу.
    /// </summary>
    private void Send(int opcode, string json)
    {
        try
        {
            if (_pipe is not { IsConnected: true })
            {
                _connected = false;
                return;
            }

            var payload = Encoding.UTF8.GetBytes(json);
            var header = new byte[8];
            BitConverter.GetBytes(opcode).CopyTo(header, 0);          // little-endian (Windows x86/x64)
            BitConverter.GetBytes(payload.Length).CopyTo(header, 4);

            _pipe.Write(header, 0, header.Length);
            _pipe.Write(payload, 0, payload.Length);
            _pipe.Flush();
        }
        catch
        {
            ClosePipe();
        }
    }

    /// <summary>Безопасно закрывает и освобождает канал, сбрасывая состояние подключения.</summary>
    private void ClosePipe()
    {
        _connected = false;
        var pipe = _pipe;
        _pipe = null;
        if (pipe is null)
            return;

        try
        {
            pipe.Dispose();
        }
        catch
        {
            // ignore
        }
    }
}
