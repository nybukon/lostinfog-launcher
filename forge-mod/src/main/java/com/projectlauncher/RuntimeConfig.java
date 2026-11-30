package com.projectlauncher;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Base64;
import net.minecraftforge.fml.loading.FMLPaths;

/**
 * Читает скрытый файл .lostinfog/runtime.dat, который создаёт лаунчер.
 * Содержит адрес сервера, ник игрока и подписанный токен сессии.
 * Ключ кодирования совпадает с ServerConfig.cs в лаунчере (XOR + Base64).
 */
public final class RuntimeConfig {
    private static final String KEY = "LostinfogRuntimeKey2026";
    private static final String FOLDER = ".lostinfog";
    private static final String FILE = "runtime.dat";

    private final String host;
    private final int port;
    private final String user;
    private final String token;

    private RuntimeConfig(String host, int port, String user, String token) {
        this.host = host;
        this.port = port;
        this.user = user;
        this.token = token;
    }

    public String host() {
        return host;
    }

    public int port() {
        return port;
    }

    public String user() {
        return user;
    }

    public String token() {
        return token;
    }

    /** Читает файл заново при каждом вызове: данные всегда актуальны к моменту запуска. */
    public static RuntimeConfig read() {
        Path file = FMLPaths.GAMEDIR.get().resolve(FOLDER).resolve(FILE);
        try {
            if (!Files.isRegularFile(file)) {
                return null;
            }
            String encoded = Files.readString(file).trim();
            byte[] data = Base64.getDecoder().decode(encoded);
            byte[] key = KEY.getBytes(StandardCharsets.UTF_8);
            for (int i = 0; i < data.length; i++) {
                data[i] ^= key[i % key.length];
            }
            JsonObject json = JsonParser
                .parseString(new String(data, StandardCharsets.UTF_8))
                .getAsJsonObject();
            String host = json.get("h").getAsString().trim();
            int port = json.get("p").getAsInt();
            String user = json.has("u") ? json.get("u").getAsString() : "";
            String token = json.has("t") ? json.get("t").getAsString() : "";
            if (host.isBlank() || port < 1 || port > 65535) {
                return null;
            }
            return new RuntimeConfig(host, port, user, token);
        } catch (Exception ignored) {
            return null;
        }
    }
}
