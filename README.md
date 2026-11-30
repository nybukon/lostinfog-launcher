# Lostinfog Launcher

Windows launcher in C# WinForms (`Lostinfog.exe`), with a small client-side
Forge mod for the custom title screen. The launcher has local SQLite accounts
(bcrypt hashes), a RAM slider, and Forge 1.20.1 startup. The server address is
hard-coded in the launcher and never shown in the UI or open config files.

## Requirements

- Windows 10/11 and .NET 8 SDK to build the launcher.
- Java 17. The published executable embeds a portable runtime and extracts it
  on first use, so no separate installation is needed.
- Gradle 8.x and Java 17 to build the Forge menu mod.
- A complete local Minecraft 1.20.1 + Forge installation in the game directory,
  including assets and libraries. The launcher does not download or install
  game files at runtime.

## Configure and run

1. Build the Forge menu mod using the commands below.
2. Publish the launcher after the mod build. The mod JAR is embedded in the
   single-file EXE and copied into `game/mods` on first launch.
3. Start `Lostinfog.exe`. The window opens maximized (full screen). The first
   use creates `%LOCALAPPDATA%\Lostinfog\config.json` and `users.db`.
4. Paths default to the current Windows profile's `%APPDATA%` and are not
   exposed in the UI:

   - `gameDirectory`: `%APPDATA%\.tlauncher\legacy\Minecraft\game`
   - `modsDirectory`: `%APPDATA%\.tlauncher\legacy\Minecraft\game\mods`

   The launcher does not search the disk for mods.
5. Sign in on the «Запуск» tab using the «Вход» / «Регистрация» switch:
   registration creates a local account when the repeated password matches,
   login checks the stored bcrypt hash. Errors appear in the status bar.
6. The configured game directory must already contain the Forge 1.20.1 profile.
   Forge, Minecraft assets, Java, and mod JARs are not downloaded by the launcher.

The «Правила» tab shows the project rules. The «Настройки» tab edits only the
allocated RAM (`ramMb`) via a slider; the value is written to `config.json`.

## Settings file

Only the RAM value and paths are written to `config.json`; there is no server
address, port, Java path, or JVM argument field:

```json
{
  "gameDirectory": "%APPDATA%\\.tlauncher\\legacy\\Minecraft\\game",
  "modsDirectory": "%APPDATA%\\.tlauncher\\legacy\\Minecraft\\game\\mods",
  "ramMb": 4096,
  "minecraftVersion": "1.20.1",
  "forgeVersion": "47.4.0"
}
```

## Server address and hiding

The server host and port are compiled into the launcher and are not printed in
the UI, button logs, or open text configs. Before each launch the launcher
writes the address into a hidden file, `<gameDirectory>\.lostinfog\runtime.dat`,
encoded (XOR + Base64). The Forge menu mod reads and decodes that file to know
where to connect. The `mods` folder and its files are marked hidden. To use a
custom menu background, place a PNG at
`<gameDirectory>\config\projectlauncher\background.png`.

## Build

Build the Forge mod from PowerShell (the project-local Gradle distribution is
used so Gradle does not need to be installed globally):

```powershell
.\.tools\gradle-8.8\bin\gradle.bat -p .\forge-mod build
```

Restore and publish the C# launcher as a self-contained, single-file Windows
executable. The project sends publish output to
`%USERPROFILE%\Downloads\Lostinfog` (one folder, no version-named subfolders).
`runtime-jre17.zip` is embedded in that EXE and extracted locally on first use,
so Java does not need a separate installation:

```powershell
dotnet restore .\ProjectLauncher.csproj
dotnet publish .\ProjectLauncher.csproj -c Release
```

The output is `%USERPROFILE%\Downloads\Lostinfog\Lostinfog.exe`. Run the Gradle
build before publishing so its JAR is embedded in the EXE. The settings tab's
direct-link import accepts HTTPS links to GitHub Release assets (for example,
the asset URL ending in `/releases/download/<tag>/<file>.zip`); download
progress is shown in the launcher and recorded in its Console tab.

## Authentication and server compatibility

`users.db` stores only `username` and a bcrypt `password_hash`. These accounts
are local to this Windows user and are not sent to the Minecraft server.
Minecraft is started with an offline profile; this does not perform Microsoft
account authentication. A server using `online-mode=true` will generally
require a proper Microsoft-authenticated session and will reject this offline
login. Use this build only with a server configured to accept the appropriate
authentication mode.

The Forge menu mod is client-side. It replaces the title screen with a custom
menu (no singleplayer) whose top button «Присоединиться» connects straight to
the server; the disconnect screen offers «Присоединиться» (retry) and
«Выйти в главное меню».
