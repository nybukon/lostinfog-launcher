package com.projectlauncher;

import com.mojang.brigadier.arguments.StringArgumentType;
import com.mojang.brigadier.context.CommandContext;
import net.minecraft.commands.CommandSourceStack;
import net.minecraft.commands.Commands;
import net.minecraft.network.chat.Component;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerPlayer;
import net.minecraftforge.event.RegisterCommandsEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.fml.common.Mod;

/**
 * Команды администрирования банов: /lostinfog ban|banhwid|banip|unban|list.
 * Доступ только операторам (уровень прав 3).
 */
@Mod.EventBusSubscriber(modid = ProjectLauncherMod.MOD_ID, bus = Mod.EventBusSubscriber.Bus.FORGE)
public final class BanCommands {
    private static final String DEFAULT_REASON = "Нарушение правил проекта";

    private BanCommands() {}

    @SubscribeEvent
    public static void onRegisterCommands(RegisterCommandsEvent event) {
        event.getDispatcher().register(
            Commands.literal("lostinfog")
                .requires(source -> source.hasPermission(3))
                .then(Commands.literal("ban")
                    .then(Commands.argument("nick", StringArgumentType.word())
                        .executes(context -> banByNick(context, DEFAULT_REASON))
                        .then(Commands.argument("reason", StringArgumentType.greedyString())
                            .executes(context -> banByNick(context,
                                StringArgumentType.getString(context, "reason"))))))
                .then(Commands.literal("banhwid")
                    .then(Commands.argument("hwid", StringArgumentType.word())
                        .executes(context -> banSingle(context, "hwid", DEFAULT_REASON))
                        .then(Commands.argument("reason", StringArgumentType.greedyString())
                            .executes(context -> banSingle(context, "hwid",
                                StringArgumentType.getString(context, "reason"))))))
                .then(Commands.literal("banip")
                    .then(Commands.argument("ip", StringArgumentType.word())
                        .executes(context -> banSingle(context, "ip", DEFAULT_REASON))
                        .then(Commands.argument("reason", StringArgumentType.greedyString())
                            .executes(context -> banSingle(context, "ip",
                                StringArgumentType.getString(context, "reason"))))))
                .then(Commands.literal("unban")
                    .then(Commands.argument("value", StringArgumentType.word())
                        .executes(BanCommands::unban)))
                .then(Commands.literal("list").executes(BanCommands::list))
        );
    }

    /** Бан по нику: захватывает последнюю известную связку HWID и IP этого игрока. */
    private static int banByNick(CommandContext<CommandSourceStack> context, String reason) {
        String nick = StringArgumentType.getString(context, "nick");
        BanStore.LoginRecord record = BanStore.get().latestRecord(nick);
        String hwid = record != null ? record.hwid : null;
        String ip = record != null ? record.ip : null;
        BanStore.get().ban(nick, hwid, ip, reason, -1);
        kickMatching(context.getSource().getServer());

        StringBuilder link = new StringBuilder("ник");
        if (hwid != null) {
            link.append(" + HWID");
        }
        if (ip != null) {
            link.append(" + IP");
        }
        String summary = "Забанен " + nick + " (связка: " + link + "). Причина: " + reason;
        context.getSource().sendSuccess(() -> Component.literal(summary), true);
        return 1;
    }

    /** Бан по одному значению — HWID или IP. */
    private static int banSingle(CommandContext<CommandSourceStack> context, String bucket, String reason) {
        String value = StringArgumentType.getString(context, bucket);
        if (bucket.equals("hwid")) {
            BanStore.get().ban(null, value, null, reason, -1);
        } else {
            BanStore.get().ban(null, null, value, reason, -1);
        }
        kickMatching(context.getSource().getServer());

        String summary = "Забанен " + bucket + "=" + value + ". Причина: " + reason;
        context.getSource().sendSuccess(() -> Component.literal(summary), true);
        return 1;
    }

    private static int unban(CommandContext<CommandSourceStack> context) {
        String value = StringArgumentType.getString(context, "value");
        int removed = BanStore.get().unban(value);
        String summary = "Снято банов: " + removed + " (совпадение по нику, HWID или IP).";
        context.getSource().sendSuccess(() -> Component.literal(summary), true);
        return removed;
    }

    private static int list(CommandContext<CommandSourceStack> context) {
        var active = BanStore.get().listBans();
        if (active.isEmpty()) {
            context.getSource().sendSuccess(() -> Component.literal("Активных банов нет."), false);
            return 0;
        }
        context.getSource().sendSuccess(
            () -> Component.literal("Активные баны (" + active.size() + "):"), false);
        for (BanStore.BanEntry ban : active) {
            String line = "- ник=" + orDash(ban.nick)
                + " hwid=" + mask(ban.hwid)
                + " ip=" + orDash(ban.ip)
                + " причина=" + ban.reason;
            context.getSource().sendSuccess(() -> Component.literal(line), false);
        }
        return active.size();
    }

    /** Кикает онлайн-игроков, попавших под активный бан по связке. */
    private static void kickMatching(MinecraftServer server) {
        if (server == null) {
            return;
        }
        for (ServerPlayer player : server.getPlayerList().getPlayers()) {
            String nick = player.getGameProfile().getName();
            String ip = player.getIpAddress();
            BanStore.LoginRecord record = BanStore.get().latestRecord(nick);
            String hwid = record != null ? record.hwid : null;
            BanStore.BanEntry ban = BanStore.get().findBan(nick, hwid, ip);
            if (ban != null) {
                player.connection.disconnect(Component.literal("Вы забанены. " + ban.reason));
            }
        }
    }

    private static String orDash(String value) {
        return value == null || value.isBlank() ? "-" : value;
    }

    private static String mask(String value) {
        if (value == null || value.isBlank()) {
            return "-";
        }
        return value.length() <= 8 ? "****" : value.substring(0, 6) + "…" + value.substring(value.length() - 4);
    }
}
