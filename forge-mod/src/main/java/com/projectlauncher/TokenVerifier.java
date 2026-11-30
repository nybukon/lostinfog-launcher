package com.projectlauncher;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Base64;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

/**
 * Проверка подписи сессионного токена, выпущенного лаунчером.
 * Формат совпадает с SessionToken.cs:
 *   base64url("u={nick}&h={hwid}&t={unixSeconds}&n={nonce}&b={buildHash}") + "." + base64url(HMAC-SHA256(secret, payload))
 */
public final class TokenVerifier {
    // Общий секрет с лаунчером. Меняйте синхронно в ServerConfig.cs и здесь.
    private static final String SECRET = "LostinfogSessionTokenKey2026V1";
    public static final long MAX_AGE_SECONDS = 12 * 3600L;

    private TokenVerifier() {}

    /** Возвращает данные токена или null, если подпись/формат/срок недействительны. */
    public static TokenPayload verify(String token) {
        if (token == null || token.isBlank()) {
            return null;
        }
        String[] parts = token.split("\\.");
        if (parts.length != 2) {
            return null;
        }
        try {
            byte[] payload = Base64.getUrlDecoder().decode(parts[0]);
            byte[] signature = Base64.getUrlDecoder().decode(parts[1]);

            Mac mac = Mac.getInstance("HmacSHA256");
            mac.init(new SecretKeySpec(SECRET.getBytes(StandardCharsets.UTF_8), "HmacSHA256"));
            byte[] expected = mac.doFinal(payload);
            if (!MessageDigest.isEqual(expected, signature)) {
                return null;
            }

            String text = new String(payload, StandardCharsets.UTF_8);
            String nick = field(text, "u");
            String hwid = field(text, "h");
            String time = field(text, "t");
            String nonce = field(text, "n");
            String build = field(text, "b");
            // HWID — строго 64 hex (SHA-256), отпечаток сборки — 64 hex: отсекаем самопальные токены.
            if (nick == null || nick.isBlank() || hwid == null || !hwid.matches("(?i)[0-9a-f]{64}")
                || time == null || nonce == null || !nonce.matches("(?i)[0-9a-f]{32}")
                || build == null || !build.matches("(?i)[0-9a-f]{64}")) {
                return null;
            }

            long unix = Long.parseLong(time);
            long now = System.currentTimeMillis() / 1000L;
            if (unix > now + 60L || unix < now - MAX_AGE_SECONDS) {
                return null;
            }
            return new TokenPayload(nick, hwid, unix, build.toLowerCase());
        } catch (Exception exception) {
            return null;
        }
    }

    private static String field(String text, String key) {
        for (String pair : text.split("&")) {
            int separator = pair.indexOf('=');
            if (separator > 0 && pair.substring(0, separator).equals(key)) {
                return pair.substring(separator + 1);
            }
        }
        return null;
    }

    /** Данные, извлечённые из проверенного токена. */
    public record TokenPayload(String nick, String hwid, long issuedAt, String buildHash) {}
}
