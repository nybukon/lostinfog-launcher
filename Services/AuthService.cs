using System.Text;
using System.Text.RegularExpressions;
using BcryptEngine = BCrypt.Net.BCrypt;
using Microsoft.Data.Sqlite;

namespace ProjectLauncher.Services;

/// <summary>
/// Локальная авторизация и контроль входа по связке ник + HWID + IP:
/// регистрация/вход по bcrypt, таблица банов, привязка устройств и история входов.
/// </summary>
internal sealed class AuthService
{
    private static readonly Regex ValidUsername = new(@"^[A-Za-z0-9_]{3,16}$");

    public AuthService()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS users (
                username TEXT PRIMARY KEY,
                password_hash TEXT NOT NULL,
                created_at TEXT NOT NULL DEFAULT (datetime('now')),
                last_hwid TEXT,
                last_ip TEXT,
                last_login TEXT
            );

            CREATE TABLE IF NOT EXISTS bans (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT,
                hwid TEXT,
                ip TEXT,
                reason TEXT,
                created_at TEXT NOT NULL,
                expires_at TEXT,
                active INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS login_history (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL,
                hwid TEXT,
                ip TEXT,
                logged_at TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_bans_hwid ON bans (hwid);
            CREATE INDEX IF NOT EXISTS idx_bans_username ON bans (username);
            """;
        command.ExecuteNonQuery();
        EnsureUserColumns(connection);
    }

    /// <summary>Вход: проверяет пароль, активный бан по ник/HWID/IP и фиксирует связку.</summary>
    public string Login(string username, string password, string hwid, string ip)
    {
        username = PrepareUsername(username);
        ValidatePassword(password);

        using var connection = Open();
        using var lookup = connection.CreateCommand();
        lookup.CommandText =
            "SELECT username, password_hash FROM users WHERE username = $username COLLATE NOCASE;";
        lookup.Parameters.AddWithValue("$username", username);
        using var reader = lookup.ExecuteReader();
        if (!reader.Read())
            throw new InvalidOperationException(Localization.T("auth.error.notRegistered"));

        var savedName = reader.GetString(0);
        var savedHash = reader.GetString(1);
        reader.Close();
        if (!BcryptEngine.Verify(password, savedHash))
            throw new InvalidOperationException(Localization.T("auth.error.badPassword"));

        EnsureNotBanned(connection, savedName, hwid, ip);
        RecordAndBind(connection, savedName, hwid, ip);
        return savedName;
    }

    /// <summary>Регистрация: создаёт аккаунт, отклоняя баны по HWID/IP, и фиксирует связку.</summary>
    public string Register(string username, string password, string repeatedPassword,
        string hwid, string ip)
    {
        username = PrepareUsername(username);
        ValidatePassword(password);
        if (string.IsNullOrEmpty(repeatedPassword))
            throw new InvalidOperationException(Localization.T("auth.error.repeat"));
        if (!string.Equals(password, repeatedPassword, StringComparison.Ordinal))
            throw new InvalidOperationException(Localization.T("auth.error.mismatch"));

        using var connection = Open();
        EnsureNotBanned(connection, username, hwid, ip);

        using var insert = connection.CreateCommand();
        insert.CommandText =
            "INSERT INTO users (username, password_hash) VALUES ($username, $hash);";
        insert.Parameters.AddWithValue("$username", username);
        insert.Parameters.AddWithValue("$hash", BcryptEngine.HashPassword(password, workFactor: 12));
        try
        {
            insert.ExecuteNonQuery();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException(Localization.T("auth.error.taken"));
        }
        RecordAndBind(connection, username, hwid, ip);
        return username;
    }

    /// <summary>
    /// Проверяет сохранённую сессию устройства: пользователь существует и не забанен по ник/HWID.
    /// Пароль при этом не требуется — доверяем ранее сохранённой связке на этом ПК.
    /// </summary>
    public bool TryRestore(string username, string hwid, out string canonical)
    {
        canonical = "";
        username = (username ?? "").Trim();
        if (username.Length == 0)
            return false;

        using var connection = Open();
        using (var lookup = connection.CreateCommand())
        {
            lookup.CommandText = "SELECT username FROM users WHERE username = $username COLLATE NOCASE;";
            lookup.Parameters.AddWithValue("$username", username);
            if (lookup.ExecuteScalar() is not string saved)
                return false;
            canonical = saved;
        }

        try
        {
            EnsureNotBanned(connection, canonical, hwid, null);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        return true;
    }

    /// <summary>Бросает исключение с причиной, если по ник/HWID/IP есть активный бан.</summary>
    public void EnsureNotBanned(string username, string hwid, string ip)
    {
        using var connection = Open();
        EnsureNotBanned(connection, username, hwid, ip);
    }

    /// <summary>Сохраняет бан по связке (ник + HWID + IP). Пустые значения игнорируются.</summary>
    public void Ban(string? username, string? hwid, string? ip, string? reason, DateTime? expiresAt)
    {
        if (NullIfEmpty(username) is null && NullIfEmpty(hwid) is null && NullIfEmpty(ip) is null)
            throw new InvalidOperationException(Localization.T("auth.error.banNeedValue"));

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO bans (username, hwid, ip, reason, created_at, expires_at, active)
            VALUES ($u, $h, $i, $r, datetime('now'), $e, 1);
            """;
        command.Parameters.AddWithValue("$u", (object?)NullIfEmpty(username) ?? DBNull.Value);
        command.Parameters.AddWithValue("$h", (object?)NullIfEmpty(hwid) ?? DBNull.Value);
        command.Parameters.AddWithValue("$i", (object?)NullIfEmpty(ip) ?? DBNull.Value);
        command.Parameters.AddWithValue("$r", (object?)NullIfEmpty(reason) ?? DBNull.Value);
        command.Parameters.AddWithValue("$e", expiresAt.HasValue
            ? expiresAt.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss")
            : DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Снимает активные баны, совпадающие с указанным ником, HWID или IP.</summary>
    public int Unban(string value)
    {
        value = (value ?? "").Trim();
        if (value.Length == 0)
            return 0;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE bans SET active = 0
            WHERE active = 1
              AND (username = $value COLLATE NOCASE OR hwid = $value OR ip = $value);
            """;
        command.Parameters.AddWithValue("$value", value);
        return command.ExecuteNonQuery();
    }

    /// <summary>Список активных банов для администрирования.</summary>
    public IReadOnlyList<string> ListBans()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT username, hwid, ip, reason, expires_at, created_at
            FROM bans
            WHERE active = 1 AND (expires_at IS NULL OR expires_at > datetime('now'))
            ORDER BY id DESC;
            """;
        using var reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
        {
            var user = reader.IsDBNull(0) ? "-" : reader.GetString(0);
            var hwid = reader.IsDBNull(1) ? "-" : Mask(reader.GetString(1));
            var ip = reader.IsDBNull(2) ? "-" : Mask(reader.GetString(2));
            var reason = reader.IsDBNull(3) ? "-" : reader.GetString(3);
            var expires = reader.IsDBNull(4)
                ? Localization.T("auth.ban.foreverShort")
                : reader.GetString(4) + " UTC";
            var created = reader.IsDBNull(5) ? "-" : reader.GetString(5);
            result.Add(Localization.T("auth.ban.line", created, user, hwid, ip, reason, expires));
        }
        return result;
    }

    private static void EnsureNotBanned(SqliteConnection connection,
        string? username, string? hwid, string? ip)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT reason, expires_at FROM bans
            WHERE active = 1
              AND (expires_at IS NULL OR expires_at > datetime('now'))
              AND (
                    ($username IS NOT NULL AND username IS NOT NULL
                        AND username = $username COLLATE NOCASE)
                 OR ($hwid IS NOT NULL AND hwid IS NOT NULL AND hwid = $hwid)
                 OR ($ip IS NOT NULL AND ip IS NOT NULL AND ip = $ip)
              )
            ORDER BY id DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$username", (object?)NullIfEmpty(username) ?? DBNull.Value);
        command.Parameters.AddWithValue("$hwid", (object?)NullIfEmpty(hwid) ?? DBNull.Value);
        command.Parameters.AddWithValue("$ip", (object?)NullIfEmpty(ip) ?? DBNull.Value);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return;

        var reason = reader.IsDBNull(0) ? Localization.T("auth.ban.defaultReason") : reader.GetString(0);
        var expires = reader.IsDBNull(1) ? null : reader.GetString(1);
        var suffix = expires is null
            ? Localization.T("auth.ban.permanent")
            : Localization.T("auth.ban.until", expires);
        throw new InvalidOperationException(Localization.T("auth.error.banned", reason, suffix));
    }

    private static void RecordAndBind(SqliteConnection connection,
        string username, string hwid, string ip)
    {
        using (var update = connection.CreateCommand())
        {
            update.CommandText = """
                UPDATE users SET last_hwid = $hwid, last_ip = $ip, last_login = datetime('now')
                WHERE username = $username;
                """;
            update.Parameters.AddWithValue("$username", username);
            update.Parameters.AddWithValue("$hwid", (object?)NullIfEmpty(hwid) ?? DBNull.Value);
            update.Parameters.AddWithValue("$ip", (object?)NullIfEmpty(ip) ?? DBNull.Value);
            update.ExecuteNonQuery();
        }

        using (var history = connection.CreateCommand())
        {
            history.CommandText = """
                INSERT INTO login_history (username, hwid, ip, logged_at)
                VALUES ($u, $h, $i, datetime('now'));
                """;
            history.Parameters.AddWithValue("$u", username);
            history.Parameters.AddWithValue("$h", (object?)NullIfEmpty(hwid) ?? DBNull.Value);
            history.Parameters.AddWithValue("$i", (object?)NullIfEmpty(ip) ?? DBNull.Value);
            history.ExecuteNonQuery();
        }
    }

    /// <summary>Добавляет недостающие колонки в уже существующую таблицу users.</summary>
    private static void EnsureUserColumns(SqliteConnection connection)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA table_info(users);";
            using var reader = pragma.ExecuteReader();
            while (reader.Read())
                existing.Add(reader.GetString(1));
        }

        foreach (var name in new[] { "created_at", "last_hwid", "last_ip", "last_login" })
        {
            if (existing.Contains(name))
                continue;
            using var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE users ADD COLUMN {name} TEXT;";
            alter.ExecuteNonQuery();
        }
    }

    private static string PrepareUsername(string username)
    {
        username = (username ?? "").Trim();
        if (!ValidUsername.IsMatch(username))
            throw new InvalidOperationException(Localization.T("auth.error.username"));
        return username;
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new InvalidOperationException(Localization.T("auth.error.emptyPassword"));
        if (Encoding.UTF8.GetByteCount(password) > 72)
            throw new InvalidOperationException(Localization.T("auth.error.passwordLong"));
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value!.Trim();

    private static string Mask(string value) =>
        value.Length <= 8 ? "****" : value[..6] + "…" + value[^4..];

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(
            $"Data Source={AppPaths.UsersDatabase};Mode=ReadWriteCreate;Cache=Shared");
        connection.Open();
        return connection;
    }
}
