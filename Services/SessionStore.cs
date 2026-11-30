using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>Сохранённая сессия устройства: ник, привязка к HWID и подписанный токен.</summary>
internal sealed class SavedSession
{
    public string Username { get; set; } = "";
    public string Hwid { get; set; } = "";
    public string Token { get; set; } = "";
    public long IssuedAt { get; set; }
}

/// <summary>
/// Хранилище сессии устройства: позволяет входить без повторного пароля на этом ПК.
/// Данные шифруются AES-GCM ключом, производным от HWID, поэтому файл бесполезен
/// на другом устройстве (расшифровать его под другим железом невозможно).
/// </summary>
internal static class SessionStore
{
    private const int MaxAgeDays = 30;
    private const string KeySalt = "LostinfogSessionKey2026";

    /// <summary>Сохраняет сессию текущего устройства.</summary>
    public static void Save(string username, string hwid, string token)
    {
        try
        {
            var session = new SavedSession
            {
                Username = username,
                Hwid = hwid,
                Token = token,
                IssuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(AppPaths.SessionFile, Protect(session, hwid));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Сохранение сессии — удобство, а не критичная операция.
        }
    }

    /// <summary>Загружает сессию, если она валидна для текущего устройства и не устарела.</summary>
    public static SavedSession? Load()
    {
        try
        {
            if (!File.Exists(AppPaths.SessionFile))
                return null;
            var session = Unprotect(File.ReadAllText(AppPaths.SessionFile));
            if (session is null)
                return null;
            if (!string.Equals(session.Hwid, ClientIdentity.Hwid, StringComparison.OrdinalIgnoreCase))
                return null;
            var age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - session.IssuedAt;
            if (age < 0 || age > TimeSpan.FromDays(MaxAgeDays).TotalSeconds)
                return null;
            return session;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or FormatException
            or CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Удаляет сохранённую сессию (например, при бане или смене устройства).</summary>
    public static void Clear()
    {
        try
        {
            if (File.Exists(AppPaths.SessionFile))
                File.Delete(AppPaths.SessionFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Игнорируем: отсутствие файла сессии не мешает работе.
        }
    }

    private static string Protect(SavedSession session, string hwid)
    {
        var plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(session));
        var key = DeriveKey(hwid);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, tag.Length))
            aes.Encrypt(nonce, plain, cipher, tag);

        var result = new byte[nonce.Length + cipher.Length + tag.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
        Buffer.BlockCopy(cipher, 0, result, nonce.Length, cipher.Length);
        Buffer.BlockCopy(tag, 0, result, nonce.Length + cipher.Length, tag.Length);
        return Convert.ToBase64String(result);
    }

    private static SavedSession? Unprotect(string data)
    {
        var raw = Convert.FromBase64String(data.Trim());
        if (raw.Length < 12 + 16 + 1)
            return null;

        var key = DeriveKey(ClientIdentity.Hwid);
        var nonce = raw.AsSpan(0, 12);
        var tag = raw.AsSpan(raw.Length - 16, 16);
        var cipher = raw.AsSpan(12, raw.Length - 12 - 16);
        var plain = new byte[cipher.Length];
        using (var aes = new AesGcm(key, tag.Length))
            aes.Decrypt(nonce, cipher, tag, plain);
        return JsonSerializer.Deserialize<SavedSession>(Encoding.UTF8.GetString(plain));
    }

    private static byte[] DeriveKey(string hwid) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(hwid + "|" + KeySalt));
}
