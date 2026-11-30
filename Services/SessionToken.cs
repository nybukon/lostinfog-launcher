using System.Security.Cryptography;
using System.Text;

namespace ProjectLauncher.Services;

/// <summary>
/// Подписанный сессионный токен, подтверждающий, что вход выполнен через лаунчер.
/// Формат (совпадает с проверкой на стороне серверного мода):
///   base64url( "u={nick}&h={hwid}&t={unixSeconds}&n={nonce}&b={buildHash}" ) + "." + base64url( HMAC-SHA256(secret, payload) )
/// Поле b — SHA-256 отпечаток состава сборки модов: сервер отсекает подменённые клиенты.
/// </summary>
internal static class SessionToken
{
    public static string Issue(string username, string hwid, long unixSeconds, string buildHash = "")
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var payload = $"u={username}&h={hwid}&t={unixSeconds}&n={nonce}&b={buildHash}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(ServerConfig.TokenSecret), payloadBytes);
        return $"{Base64Url(payloadBytes)}.{Base64Url(signature)}";
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
