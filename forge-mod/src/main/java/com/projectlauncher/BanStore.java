package com.projectlauncher;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;
import net.minecraftforge.fml.loading.FMLPaths;

/**
 * Серверное хранилище банов и истории входов по связке ник + HWID + IP.
 * Данные лежат в config/lostinfog-bans.json, чтобы выживать при перезапуске.
 */
public final class BanStore {
    private static final Gson GSON = new GsonBuilder().setPrettyPrinting().create();
    private static BanStore instance;

    private final Path file;
    private final List<BanEntry> bans = new ArrayList<>();
    private final List<LoginRecord> history = new ArrayList<>();

    private BanStore(Path file) {
        this.file = file;
        load();
    }

    public static synchronized BanStore get() {
        if (instance == null) {
            instance = new BanStore(FMLPaths.CONFIGDIR.get().resolve("lostinfog-bans.json"));
        }
        return instance;
    }

    /** Находит активный бан, совпадающий с любым из переданных значений. */
    public synchronized BanEntry findBan(String nick, String hwid, String ip) {
        long now = System.currentTimeMillis();
        for (BanEntry ban : bans) {
            if (ban.expiresAt > 0 && ban.expiresAt <= now) {
                continue;
            }
            if (matches(ban.nick, nick) || matches(ban.hwid, hwid) || matches(ban.ip, ip)) {
                return ban;
            }
        }
        return null;
    }

    public synchronized boolean isBanned(String nick, String hwid, String ip) {
        return findBan(nick, hwid, ip) != null;
    }

    /** Добавляет бан по связке. Пустые значения сохраняются как null. */
    public synchronized void ban(String nick, String hwid, String ip, String reason, long expiresAt) {
        BanEntry entry = new BanEntry();
        entry.nick = blankToNull(nick);
        entry.hwid = blankToNull(hwid);
        entry.ip = blankToNull(ip);
        entry.reason = reason == null || reason.isBlank() ? "Нарушение правил проекта" : reason;
        entry.expiresAt = expiresAt;
        entry.createdAt = System.currentTimeMillis();
        bans.add(entry);
        save();
    }

    /** Снимает все баны, совпадающие с ником, HWID или IP. Возвращает число снятых. */
    public synchronized int unban(String value) {
        if (value == null || value.isBlank()) {
            return 0;
        }
        int removed = 0;
        for (int i = bans.size() - 1; i >= 0; i--) {
            BanEntry ban = bans.get(i);
            if (matches(ban.nick, value) || matches(ban.hwid, value) || matches(ban.ip, value)) {
                bans.remove(i);
                removed++;
            }
        }
        if (removed > 0) {
            save();
        }
        return removed;
    }

    public synchronized List<BanEntry> listBans() {
        long now = System.currentTimeMillis();
        List<BanEntry> active = new ArrayList<>();
        for (BanEntry ban : bans) {
            if (ban.expiresAt <= 0 || ban.expiresAt > now) {
                active.add(ban);
            }
        }
        return active;
    }

    /** Записывает успешный вход и запоминает последнюю связку игрока. */
    public synchronized void recordLogin(String nick, String hwid, String ip) {
        LoginRecord record = new LoginRecord();
        record.nick = nick;
        record.hwid = hwid;
        record.ip = ip;
        record.at = System.currentTimeMillis();
        history.add(record);
        if (history.size() > 5000) {
            history.subList(0, history.size() - 5000).clear();
        }
        save();
    }

    /** Последняя известная связка игрока по нику (для бана онлайн-игрока целиком). */
    public synchronized LoginRecord latestRecord(String nick) {
        for (int i = history.size() - 1; i >= 0; i--) {
            LoginRecord record = history.get(i);
            if (record.nick != null && record.nick.equalsIgnoreCase(nick)) {
                return record;
            }
        }
        return null;
    }

    private static boolean matches(String stored, String value) {
        return stored != null && !stored.isBlank()
            && value != null && !value.isBlank()
            && stored.equalsIgnoreCase(value);
    }

    private static String blankToNull(String value) {
        return value == null || value.isBlank() ? null : value;
    }

    private void load() {
        try {
            if (!Files.isRegularFile(file)) {
                return;
            }
            String json = Files.readString(file, StandardCharsets.UTF_8);
            StoreData data = GSON.fromJson(json, StoreData.class);
            if (data != null) {
                if (data.bans != null) {
                    bans.addAll(data.bans);
                }
                if (data.history != null) {
                    history.addAll(data.history);
                }
            }
        } catch (Exception exception) {
            ProjectLauncherMod.LOGGER.warn("Не удалось прочитать {}: {}", file, exception.toString());
        }
    }

    private void save() {
        StoreData data = new StoreData();
        data.bans = new ArrayList<>(bans);
        data.history = new ArrayList<>(history);
        try {
            Files.createDirectories(file.getParent());
            Files.writeString(file, GSON.toJson(data), StandardCharsets.UTF_8);
        } catch (IOException exception) {
            ProjectLauncherMod.LOGGER.warn("Не удалось сохранить {}: {}", file, exception.toString());
        }
    }

    /** Запись бана: любое из полей может быть null. */
    public static final class BanEntry {
        public String nick;
        public String hwid;
        public String ip;
        public String reason;
        public long expiresAt;
        public long createdAt;
    }

    /** Запись истории входов. */
    public static final class LoginRecord {
        public String nick;
        public String hwid;
        public String ip;
        public long at;
    }

    private static final class StoreData {
        List<BanEntry> bans;
        List<LoginRecord> history;
    }
}
