package com.projectlauncher;

import net.minecraft.resources.ResourceLocation;
import net.minecraftforge.network.NetworkDirection;
import net.minecraftforge.network.NetworkRegistry;
import net.minecraftforge.network.simple.SimpleChannel;

/**
 * Сетевой канал между клиентом и сервером для передачи токена сессии.
 * Регистрируется на обеих сторонах; используется только в многопользовательской игре.
 */
public final class NetworkHandler {
    private static final String PROTOCOL = "1";

    public static final SimpleChannel CHANNEL = NetworkRegistry.ChannelBuilder
        .named(new ResourceLocation(ProjectLauncherMod.MOD_ID, "session"))
        .networkProtocolVersion(() -> PROTOCOL)
        .clientAcceptedVersions(PROTOCOL::equals)
        .serverAcceptedVersions(PROTOCOL::equals)
        .simpleChannel();

    private NetworkHandler() {}

    public static void register() {
        CHANNEL.messageBuilder(LoginTokenPacket.class, 0, NetworkDirection.PLAY_TO_SERVER)
            .encoder(LoginTokenPacket::encode)
            .decoder(LoginTokenPacket::decode)
            .consumerMainThread(LoginTokenPacket::handle)
            .add();
    }

    /** Отправляет токен сессии на сервер при входе в игру (клиентская сторона). */
    public static void sendTokenToServer(String token) {
        CHANNEL.sendToServer(new LoginTokenPacket(token));
    }
}
