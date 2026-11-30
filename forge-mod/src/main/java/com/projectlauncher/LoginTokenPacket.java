package com.projectlauncher;

import java.util.function.Supplier;
import net.minecraft.network.FriendlyByteBuf;
import net.minecraft.server.level.ServerPlayer;
import net.minecraftforge.network.NetworkEvent;

/** Пакет «клиент → сервер» с подписанным токеном сессии. */
public final class LoginTokenPacket {
    private static final int MAX_LENGTH = 2048;

    private final String token;

    public LoginTokenPacket(String token) {
        this.token = token == null ? "" : token;
    }

    public static LoginTokenPacket decode(FriendlyByteBuf buffer) {
        return new LoginTokenPacket(buffer.readUtf(MAX_LENGTH));
    }

    public void encode(FriendlyByteBuf buffer) {
        buffer.writeUtf(token, MAX_LENGTH);
    }

    public void handle(Supplier<NetworkEvent.Context> contextSupplier) {
        NetworkEvent.Context context = contextSupplier.get();
        ServerPlayer sender = context.getSender();
        if (sender != null) {
            ServerGuard.handleToken(sender, token);
        }
        context.setPacketHandled(true);
    }
}
