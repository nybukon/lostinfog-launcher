package com.projectlauncher;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.mojang.blaze3d.platform.NativeImage;
import com.mojang.blaze3d.vertex.PoseStack;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.DisconnectedScreen;
import net.minecraft.client.gui.screens.DirectJoinServerScreen;
import net.minecraft.client.gui.screens.OptionsScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.client.gui.screens.multiplayer.JoinMultiplayerScreen;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.renderer.texture.DynamicTexture;
import net.minecraft.network.chat.Component;
import net.minecraft.resources.ResourceLocation;
import net.minecraftforge.api.distmarker.Dist;
import net.minecraftforge.api.distmarker.OnlyIn;
import net.minecraftforge.client.event.ClientPlayerNetworkEvent;
import net.minecraftforge.client.event.ScreenEvent;
import net.minecraftforge.eventbus.api.SubscribeEvent;
import net.minecraftforge.fml.common.Mod;
import net.minecraftforge.fml.loading.FMLPaths;

@OnlyIn(Dist.CLIENT)
@Mod.EventBusSubscriber(modid = ProjectLauncherMod.MOD_ID, bus = Mod.EventBusSubscriber.Bus.FORGE, value = Dist.CLIENT)
public final class ClientMenu {
    private static final ResourceLocation BACKGROUND =
        new ResourceLocation(ProjectLauncherMod.MOD_ID, "custom_background");
    private static boolean backgroundLoaded;
    private static boolean hasBackground;
    private static int backgroundWidth;
    private static int backgroundHeight;

    // Тема/расцветка меню, которую задаёт лаунчер (config/projectlauncher/theme.json).
    private static boolean themeLoaded;
    private static int accent = 0xFF76C57E;
    private static int gradientTop = 0xFF17241B;
    private static int gradientBottom = 0xFF080D0A;
    private static int panelColor = 0xFF192D1D;
    private static int textColor = 0xFFEDF2EB;

    // Язык меню, который задаёт лаунчер (config/projectlauncher/theme.json, поле "lang").
    private static String lang = "en";

    // Тип подсказки на главном экране: подписи локализуются в момент показа,
    // а не при открытии экрана, — тогда язык уже загружен из theme.json.
    private static final int NOTICE_NONE = 0;
    private static final int NOTICE_DISCONNECT = 1;
    private static final int NOTICE_OFFLINE = 2;

    private ClientMenu() {}

    /** Выбор строки по текущему языку: 0 = English, 1 = Čeština, 2 = Русский. */
    private static String tr(String en, String cs, String ru) {
        switch (lang) {
            case "cs":
                return cs;
            case "ru":
                return ru;
            default:
                return en;
        }
    }

    /**
     * Заменяет ванильные экраны: главное меню на Lostinfog, а любой выход из мира/отключение
     * от сервера — строго на главное меню. Список серверов и показ IP/порта заблокированы.
     */
    @SubscribeEvent
    public static void onScreenOpening(ScreenEvent.Opening event) {
        Screen next = event.getNewScreen();
        if (next instanceof TitleScreen) {
            event.setNewScreen(new ProjectTitleScreen(NOTICE_NONE));
        } else if (next instanceof DisconnectedScreen) {
            // Вместо ванильного экрана отключения (со списком/повтором и адресом) — только главное
            // меню с понятной подсказкой. Причина от сервера не показывается, чтобы не светить IP.
            event.setNewScreen(new ProjectTitleScreen(NOTICE_DISCONNECT));
        } else if (next instanceof JoinMultiplayerScreen || next instanceof DirectJoinServerScreen) {
            // Список серверов и прямой ввод адреса недоступны: адрес сервера скрыт.
            event.setNewScreen(new ProjectTitleScreen(NOTICE_NONE));
        }
    }

    /**
     * При входе на сервер отправляет на него подписанный токен сессии.
     * Сервер сверяет подпись, ник, HWID и IP и кикает, если проверка не пройдена.
     */
    @SubscribeEvent
    public static void onClientLogin(ClientPlayerNetworkEvent.LoggingIn event) {
        RuntimeConfig config = RuntimeConfig.read();
        if (config == null || config.token() == null || config.token().isBlank()) {
            return;
        }
        NetworkHandler.sendTokenToServer(config.token());
    }

    private static void connect(Screen parent, Minecraft minecraft) {
        RuntimeConfig config = RuntimeConfig.read();
        if (config == null) {
            minecraft.setScreen(new ProjectTitleScreen(NOTICE_OFFLINE));
            return;
        }
        ServerData server = new ServerData("Lostinfog",
            config.host() + ":" + config.port(), false);
        ConnectScreen.startConnecting(parent, minecraft,
            ServerAddress.parseString(server.ip), server, false);
    }

    private static void loadTheme() {
        if (themeLoaded) return;
        themeLoaded = true;
        Path file = FMLPaths.CONFIGDIR.get()
            .resolve("projectlauncher")
            .resolve("theme.json");
        if (!Files.isRegularFile(file)) return;
        try {
            JsonObject json = JsonParser
                .parseString(Files.readString(file, StandardCharsets.UTF_8))
                .getAsJsonObject();
            accent = parseColor(json, "accent", accent);
            gradientTop = parseColor(json, "gradientTop", gradientTop);
            gradientBottom = parseColor(json, "gradientBottom", gradientBottom);
            panelColor = parseColor(json, "panel", panelColor);
            textColor = parseColor(json, "text", textColor);
            parseLanguage(json, "lang");
        } catch (Exception exception) {
            ProjectLauncherMod.LOGGER.warn("Could not load menu theme: {}", file, exception);
        }
    }

    private static int parseColor(JsonObject json, String key, int fallback) {
        try {
            if (!json.has(key)) return fallback;
            String value = json.get(key).getAsString().trim();
            if (value.startsWith("#")) value = value.substring(1);
            return (int) (0xFF000000L | Long.parseLong(value, 16));
        } catch (Exception exception) {
            return fallback;
        }
    }

    /** Читает код языка меню (en/cs/ru) из theme.json; неизвестное значение игнорируется. */
    private static void parseLanguage(JsonObject json, String key) {
        try {
            if (!json.has(key)) return;
            String value = json.get(key).getAsString().trim().toLowerCase();
            if (value.equals("en") || value.equals("cs") || value.equals("ru"))
                lang = value;
        } catch (Exception exception) {
            // Оставляем прежний язык.
        }
    }

    private static void loadBackground() {
        if (backgroundLoaded) return;
        backgroundLoaded = true;
        Path imagePath = FMLPaths.CONFIGDIR.get()
            .resolve("projectlauncher")
            .resolve("background.png");
        if (!Files.isRegularFile(imagePath)) return;

        try (InputStream input = Files.newInputStream(imagePath)) {
            NativeImage image = NativeImage.read(input);
            backgroundWidth = image.getWidth();
            backgroundHeight = image.getHeight();
            Minecraft.getInstance().getTextureManager()
                .register(BACKGROUND, new DynamicTexture(image));
            hasBackground = true;
        } catch (Exception exception) {
            ProjectLauncherMod.LOGGER.warn("Could not load project menu background: {}", imagePath, exception);
        }
    }

    private static void drawBackdrop(GuiGraphics graphics, int width, int height) {
        loadTheme();
        loadBackground();
        if (hasBackground) {
            graphics.blit(BACKGROUND, 0, 0, 0, 0, width, height, backgroundWidth, backgroundHeight);
            graphics.fill(0, 0, width, height, 0x60000000);
        } else {
            graphics.fillGradient(0, 0, width, height, gradientTop, gradientBottom);
        }
        graphics.fill(0, 0, width, 90, 0x77000000);
    }

    private static final class ProjectTitleScreen extends Screen {
        // Плавное появление меню: кнопки мягко «поднимаются» на место, картинка плавно
        // проявляется. Прогресс считается по реальному времени — анимация одинаковая
        // на любом FPS и не дёргается.
        private static final long FADE_DURATION_MS = 180;
        private static final float ENTRANCE_OFFSET = 16.0f;
        private final int noticeType;
        private String notice = "";
        private long openedAtMillis;

        private ProjectTitleScreen(int noticeType) {
            super(Component.literal("Lostinfog"));
            this.noticeType = noticeType;
        }

        @Override
        protected void init() {
            openedAtMillis = System.currentTimeMillis();
            loadTheme();
            // Подсказку собираем после загрузки языка из theme.json.
            notice = resolveNotice();
            int centerX = width / 2;
            int top = Math.max(80, height / 4);
            addRenderableWidget(Button.builder(Component.literal(tr("Join", "Připojit se", "Присоединиться")),
                    button -> connect(this, Minecraft.getInstance()))
                .bounds(centerX - 110, top, 220, 30).build());
            addRenderableWidget(Button.builder(Component.literal(tr("Settings", "Nastavení", "Настройки")),
                    button -> Minecraft.getInstance().setScreen(
                        new OptionsScreen(this, Minecraft.getInstance().options)))
                .bounds(centerX - 110, top + 40, 220, 20).build());
            addRenderableWidget(Button.builder(Component.literal(tr("Quit", "Ukončit hru", "Выход")),
                    button -> Minecraft.getInstance().stop())
                .bounds(centerX - 110, top + 66, 220, 20).build());
        }

        /** Локализованная подсказка в зависимости от причины показа экрана. */
        private String resolveNotice() {
            switch (noticeType) {
                case NOTICE_DISCONNECT:
                    return tr(
                        "Could not connect to the server. Check your internet connection and try again.",
                        "Nepodařilo se připojit k serveru. Zkontrolujte připojení k internetu a zkuste to znovu.",
                        "Не удалось подключиться к серверу. Проверьте интернет и повторите попытку.");
                case NOTICE_OFFLINE:
                    return tr(
                        "The server is temporarily unavailable.",
                        "Server je dočasně nedostupný.",
                        "Сервер временно недоступен.");
                default:
                    return "";
            }
        }

        @Override
        public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
            drawBackdrop(graphics, width, height);
            graphics.fill(0, 0, width, 1, panelColor);

            long elapsed = System.currentTimeMillis() - openedAtMillis;
            float progress = (float) Math.min(1.0, elapsed / (double) FADE_DURATION_MS);
            float eased = 1.0f - (1.0f - progress) * (1.0f - progress) * (1.0f - progress);
            float offset = (1.0f - eased) * ENTRANCE_OFFSET;

            // Кнопки плавно «подъезжают» снизу; координату мыши корректируем на ту же
            // величину, чтобы подсветка совпадала с тем, что видит игрок.
            PoseStack pose = graphics.pose();
            pose.pushPose();
            pose.translate(0.0f, offset, 0.0f);
            super.render(graphics, mouseX, (int) (mouseY - offset), partialTick);
            pose.popPose();

            graphics.drawCenteredString(font, Component.literal("LOSTINFOG"), width / 2, 42, accent);
            if (!notice.isBlank())
                graphics.drawCenteredString(font, Component.literal(notice),
                    width / 2, height / 4 + 110, textColor);
            graphics.drawCenteredString(font, Component.literal("Forge 1.20.1"),
                width / 2, height - 24, textColor);
            int fadeAlpha = (int) (255 * (1.0f - eased));
            if (fadeAlpha > 0)
                graphics.fill(0, 0, width, height, fadeAlpha << 24);
        }

        // Меню — это замена главного экрана: Esc не должен закрывать его (иначе получится
        // «пустой» экран и сбой перехода), а фон не должен затемняться как у паузы.
        @Override
        public boolean shouldCloseOnEsc() {
            return false;
        }

        @Override
        public boolean isPauseScreen() {
            return false;
        }
    }
}
