package com.projectlauncher;

import com.mojang.logging.LogUtils;
import net.minecraftforge.fml.common.Mod;
import net.minecraftforge.fml.event.lifecycle.FMLCommonSetupEvent;
import net.minecraftforge.fml.javafmlmod.FMLJavaModLoadingContext;
import org.slf4j.Logger;

@Mod(ProjectLauncherMod.MOD_ID)
public final class ProjectLauncherMod {
    public static final String MOD_ID = "projectlauncher";
    public static final Logger LOGGER = LogUtils.getLogger();

    public ProjectLauncherMod() {
        FMLJavaModLoadingContext.get().getModEventBus().addListener(this::onCommonSetup);
    }

    /** Сетевой канал регистрируется на обеих сторонах: клиент отправляет токен, сервер его проверяет. */
    private void onCommonSetup(FMLCommonSetupEvent event) {
        event.enqueueWork(NetworkHandler::register);
    }
}
