using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>Снимок состояния сервера: онлайн, задержка и число игроков.</summary>
internal readonly record struct ServerStatusInfo(
    bool Online, int LatencyMs, int PlayersOnline, int PlayersMax,
    IReadOnlyList<string>? SamplePlayers = null)
{
    public static readonly ServerStatusInfo Offline = new(false, 0, 0, 0, Array.Empty<string>());
}

/// <summary>
/// Опрос сервера Lostinfog по протоколу Minecraft Server List Ping (SLPM):
/// замеряет задержку (мс) и читает число игроков онлайн/максимум из статуса сервера.
/// </summary>
internal static class ServerStatus
{
    public static async Task<ServerStatusInfo> QueryAsync(
        string host, int port, int timeoutMs = 4000, CancellationToken token = default)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(host, port);
            var completed = await Task.WhenAny(connect, Task.Delay(timeoutMs, token));
            if (completed != connect || !client.Connected)
                return ServerStatusInfo.Offline;
            stopwatch.Restart();

            using var stream = client.GetStream();
            stream.ReadTimeout = timeoutMs;
            stream.WriteTimeout = timeoutMs;

            await stream.WriteAsync(BuildHandshake(host, port));
            await stream.WriteAsync(new byte[] { 0x01, 0x00 }); // status request
            await stream.FlushAsync(token);

            var json = await ReadStatusStringAsync(stream, token);
            var latency = (int)stopwatch.ElapsedMilliseconds;
            var (online, max, names) = ParsePlayers(json);
            return new ServerStatusInfo(true, latency, online, max, names);
        }
        catch (Exception ex) when (ex is SocketException or IOException or InvalidOperationException
            or OperationCanceledException)
        {
            return ServerStatusInfo.Offline;
        }
    }

    private static byte[] BuildHandshake(string host, int port)
    {
        var body = new List<byte>();
        WriteVarInt(body, 0x00);          // packet id
        WriteVarInt(body, 767);           // protocol version (1.21)
        WriteString(body, host);
        body.Add((byte)((port >> 8) & 0xFF));
        body.Add((byte)(port & 0xFF));
        WriteVarInt(body, 1);             // next state: status

        var packet = new List<byte>();
        WriteVarInt(packet, body.Count);  // length prefix
        packet.AddRange(body);
        return packet.ToArray();
    }

    private static async Task<string> ReadStatusStringAsync(NetworkStream stream, CancellationToken token)
    {
        _ = await ReadVarIntAsync(stream, token);   // total packet length
        _ = await ReadVarIntAsync(stream, token);   // packet id (0x00)
        var length = await ReadVarIntAsync(stream, token);
        if (length <= 0 || length > 1_000_000)
            return "";
        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var chunk = await stream.ReadAsync(buffer.AsMemory(read, length - read), token);
            if (chunk <= 0)
                break;
            read += chunk;
        }
        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    private static (int Online, int Max, IReadOnlyList<string> Names) ParsePlayers(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("players", out var players) ||
                players.ValueKind != JsonValueKind.Object)
                return (0, 0, Array.Empty<string>());

            var online = players.TryGetProperty("online", out var onlineValue) &&
                         onlineValue.TryGetInt32(out var onlineCount) ? onlineCount : 0;
            var max = players.TryGetProperty("max", out var maxValue) &&
                      maxValue.TryGetInt32(out var maxCount) ? maxCount : 0;
            var names = new List<string>();
            if (players.TryGetProperty("sample", out var sample) &&
                sample.ValueKind == JsonValueKind.Array)
            {
                foreach (var player in sample.EnumerateArray())
                {
                    if (player.TryGetProperty("name", out var name) &&
                        name.ValueKind == JsonValueKind.String)
                    {
                        var value = name.GetString();
                        if (!string.IsNullOrWhiteSpace(value))
                            names.Add(value);
                    }
                }
            }
            return (online, max, names);
        }
        catch
        {
            return (0, 0, Array.Empty<string>());
        }
    }

    private static void WriteString(List<byte> buffer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteVarInt(buffer, bytes.Length);
        buffer.AddRange(bytes);
    }

    private static void WriteVarInt(List<byte> buffer, int value)
    {
        var v = (uint)value;
        while (true)
        {
            if ((v & ~0x7Fu) == 0)
            {
                buffer.Add((byte)v);
                return;
            }
            buffer.Add((byte)((v & 0x7F) | 0x80));
            v >>= 7;
        }
    }

    private static async Task<int> ReadVarIntAsync(NetworkStream stream, CancellationToken token)
    {
        var result = 0;
        var shift = 0;
        var one = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(one.AsMemory(0, 1), token);
            if (read <= 0)
                return 0;
            var b = one[0];
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return result;
            shift += 7;
            if (shift > 35)
                return 0;
        }
    }
}
