package com.projectlauncher;

import java.util.Map;
import java.util.UUID;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Base64;
import java.util.concurrent.ConcurrentHashMap;
import net.minecraft.network.chat.Component;
import net.minecraft.server.level.ServerPlayer;
import net.minecraftforge.event.TickEvent;
import net.minecraftforge.event.entity.player.PlayerEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.fml.common.Mod;
import net.minecraftforge.fml.loading.FMLPaths;

/**
 * Серверный контроль входа: пропускает только игроков, пришедших через лаунчер Lostinfog,
 * сверяет связку ник + HWID + IP и отсекает забаненных.
 * Работает только на выделенном (dedicated) сервере, чтобы не мешать одиночной игре.
 */
@Mod.EventBusSubscriber(modid = ProjectLauncherMod.MOD_ID, bus = Mod.EventBusSubscriber.Bus.FORGE)
public final class ServerGuard {
    // Столько тиков (секунд × 20) даётся клиенту на отправку токена после входа.
    private static final int VERIFY_TIMEOUT_TICKS = 200;

    private static final Map<UUID, Pending> PENDING = new ConcurrentHashMap<>();
    private static final Map<String, Long> USED_TOKENS = new ConcurrentHashMap<>();
    private static long tickCounter;

    private ServerGuard() {}

    @SubscribeEvent
    public static void onLoggedIn(PlayerEvent.PlayerLoggedInEvent event) {
        if (!(event.getEntity() instanceof ServerPlayer player)) {
            return;
        }
        var server = player.getServer();
        if (server == null || !server.isDedicatedServer()) {
            return;
        }

        String nick = player.getGameProfile().getName();
        String ip = player.getIpAddress();

        // Немедленная проверка по нику/IP: HWID станет известен после токена.
        BanStore.BanEntry ban = BanStore.get().findBan(nick, null, ip);
        if (ban != null) {
            disconnect(player, "Вы забанены на этом сервере. " + ban.reason);
            return;
        }

        PENDING.put(player.getUUID(), new Pending(tickCounter));
        ProjectLauncherMod.LOGGER.info(
            "Lostinfog: {} подключается, ожидаю токен лаунчера", nick);
    }

    @SubscribeEvent
    public static void onServerTick(TickEvent.ServerTickEvent event) {
        if (event.phase != TickEvent.Phase.END || event.getServer() == null) {
            return;
        }
        if (!event.getServer().isDedicatedServer()) {
            return;
        }
        tickCounter++;
        if (PENDING.isEmpty()) {
            return;
        }
        for (var iterator = PENDING.entrySet().iterator(); iterator.hasNext(); ) {
            Map.Entry<UUID, Pending> entry = iterator.next();
            if (tickCounter - entry.getValue().loginTick < VERIFY_TIMEOUT_TICKS) {
                continue;
            }
            iterator.remove();
            ServerPlayer player = event.getServer().getPlayerList().getPlayer(entry.getKey());
            if (player != null) {
                disconnect(player,
                    "Подключение отклонено: игру нужно запускать через лаунчер Lostinfog.");
            }
        }
    }

    /** Вызывается при получении токена от клиента. */
    public static void handleToken(ServerPlayer player, String token) {
        var server = player.getServer();
        if (server == null || !server.isDedicatedServer()) {
            return;
        }

        TokenVerifier.TokenPayload payload = TokenVerifier.verify(token);
        if (payload == null) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Подключение отклонено: недействительный токен лаунчера.");
            return;
        }

        String nick = player.getGameProfile().getName();
        String ip = player.getIpAddress();
        if (!payload.nick().equalsIgnoreCase(nick)) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Подключение отклонено: токен не соответствует нику.");
            return;
        }

        // Привязка HWID: ник, впервые вошедший с одного железа, не может прийти с другого.
        // Это отсекает вход по украденному/чужому аккаунту, но не мешает легитимному игроку.
        BanStore.LoginRecord previous = BanStore.get().latestRecord(nick);
        if (previous != null && previous.hwid != null && !previous.hwid.isBlank()
            && !previous.hwid.equalsIgnoreCase(payload.hwid())) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Подключение отклонено: этот аккаунт привязан к другому устройству.");
            return;
        }

        // Контроль целостности сборки: сервер сверяет отпечаток модов с эталоном, если он задан
        // в config/lostinfog-build.txt. Иначе проверяется только корректность формата отпечатка.
        String expectedBuild = expectedBuildHash();
        if (expectedBuild != null && !expectedBuild.equals(payload.buildHash())) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Подключение отклонено: сборка модов отличается от серверной.");
            return;
        }

        BanStore.BanEntry ban = BanStore.get().findBan(nick, payload.hwid(), ip);
        if (ban != null) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Вы забанены на этом сервере. " + ban.reason);
            return;
        }

        long now = System.currentTimeMillis();
        USED_TOKENS.entrySet().removeIf(entry -> entry.getValue() < now);
        long expiresAt = (payload.issuedAt() + TokenVerifier.MAX_AGE_SECONDS) * 1000L;
        if (USED_TOKENS.putIfAbsent(tokenId(token), expiresAt) != null) {
            PENDING.remove(player.getUUID());
            disconnect(player, "Подключение отклонено: токен уже использован.");
            return;
        }

        PENDING.remove(player.getUUID());
        BanStore.get().recordLogin(nick, payload.hwid(), ip);
        ProjectLauncherMod.LOGGER.info(
            "Lostinfog: {} подтверждён лаунчером (build={}).", nick, payload.buildHash());
    }

    /**
     * Эталонный отпечаток сборки из config/lostinfog-build.txt (64 hex). Если файла нет,
     * проверка по эталону пропускается — сверяется только формат отпечатка в токене.
     */
    private static String expectedBuildHash() {
        try {
            Path file = FMLPaths.CONFIGDIR.get().resolve("lostinfog-build.txt");
            if (!Files.isRegularFile(file)) {
                return null;
            }
            String value = Files.readString(file, StandardCharsets.UTF_8).trim().toLowerCase();
            return value.matches("[0-9a-f]{64}") ? value : null;
        } catch (Exception exception) {
            return null;
        }
    }

    private static String tokenId(String token) {
        try {
            byte[] digest = MessageDigest.getInstance("SHA-256")
                .digest(token.getBytes(StandardCharsets.UTF_8));
            return Base64.getEncoder().encodeToString(digest);
        } catch (NoSuchAlgorithmException exception) {
            throw new IllegalStateException("SHA-256 is unavailable", exception);
        }
    }

    private static void disconnect(ServerPlayer player, String message) {
        player.connection.disconnect(Component.literal(message));
    }

    private static final class Pending {
        private final long loginTick;

        private Pending(long loginTick) {
            this.loginTick = loginTick;
        }
    }
}
