using System.Globalization;

namespace ProjectLauncher.Services;

/// <summary>
/// Мультиязычность лаунчера: английский (en), чешский (cs) и русский (ru).
/// Все пользовательские строки проходят через <see cref="T(string)"/>: строка ищется
/// в таблице по ключу, с откатом на английский, а затем на сам ключ.
/// </summary>
internal static class Localization
{
    // Порядок языков в таблице: 0 = English, 1 = Čeština, 2 = Русский.
    public const int English = 0;
    public const int Czech = 1;
    public const int Russian = 2;

    public static readonly string[] Languages = { "en", "cs", "ru" };

    private static int _index = English;

    /// <summary>Текущий код языка: "en", "cs" или "ru".</summary>
    public static string Current => Languages[_index];

    /// <summary>Человекочитаемое название языка (для переключателя).</summary>
    public static string DisplayName(string code) => code switch
    {
        "cs" => "Čeština",
        "ru" => "Русский",
        _ => "English"
    };

    /// <summary>Устанавливает язык по коду; неизвестный код трактуется как английский.</summary>
    public static void SetLanguage(string? code)
    {
        var normalized = (code ?? "").Trim().ToLowerInvariant();
        _index = Array.IndexOf(Languages, normalized);
        if (_index < 0)
            _index = English;
    }

    /// <summary>Локализованная строка по ключу.</summary>
    public static string T(string key)
    {
        if (Table.TryGetValue(key, out var values))
        {
            var value = values[_index];
            if (!string.IsNullOrEmpty(value))
                return value;
            if (!string.IsNullOrEmpty(values[English]))
                return values[English];
        }
        return key;
    }

    /// <summary>Локализованная строка с подстановкой аргументов ({0}, {1}, ...).</summary>
    public static string T(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(key), args);

    /// <summary>Локализованное название расцветки по её идентификатору.</summary>
    public static string ThemeName(string id) => T("theme." + id);

    /// <summary>Локализованное название пресета графики по его идентификатору.</summary>
    public static string PresetName(string id) => T("preset." + id + ".name");

    /// <summary>Локализованное описание пресета графики по его идентификатору.</summary>
    public static string PresetDescription(string id) => T("preset." + id + ".desc");

    private static readonly Dictionary<string, string[]> Table = new(StringComparer.Ordinal)
    {
        // ── Навигация ──
        ["nav.launch"] = new[] { "Launch", "Spuštění", "Запуск" },
        ["nav.rules"] = new[] { "Rules", "Pravidla", "Правила" },
        ["nav.settings"] = new[] { "Settings", "Nastavení", "Настройки" },
        ["nav.custom"] = new[] { "Customization", "Vzhled", "Кастомизация" },

        // ── Авторизация ──
        ["auth.title"] = new[] { "Sign in to the project", "Přihlášení do projektu", "Вход в проект" },
        ["auth.mode.login"] = new[] { "Sign in", "Přihlášení", "Вход" },
        ["auth.mode.register"] = new[] { "Register", "Registrace", "Регистрация" },
        ["auth.field.nick"] = new[] { "Nickname", "Přezdívka", "Ник" },
        ["auth.field.password"] = new[] { "Password", "Heslo", "Пароль" },
        ["auth.field.repeat"] = new[] { "Repeat password", "Zopakujte heslo", "Повторите пароль" },
        ["auth.button.login"] = new[] { "Sign in", "Přihlásit se", "Войти" },
        ["auth.button.register"] = new[] { "Create account", "Zaregistrovat se", "Зарегистрироваться" },
        ["launch.button"] = new[] { "Play", "Hrát", "Запустить игру" },
        ["launch.button.busy"] = new[] { "Launching…", "Spouštění…", "Запуск…" },

        // ── Ошибки авторизации ──
        ["auth.error.notRegistered"] = new[]
        {
            "This nickname is not registered. Switch to \"Register\".",
            "Tato přezdívka není zaregistrována. Přepněte na „Registrace\".",
            "Этот ник не зарегистрирован. Переключитесь на «Регистрация»."
        },
        ["auth.error.badPassword"] = new[] { "Wrong password.", "Nesprávné heslo.", "Неверный пароль." },
        ["auth.error.repeat"] = new[] { "Repeat the password.", "Zopakujte heslo.", "Повторите пароль." },
        ["auth.error.mismatch"] = new[] { "Passwords do not match.", "Hesla se neshodují.", "Пароли не совпадают." },
        ["auth.error.taken"] = new[]
        {
            "This nickname is already taken. Sign in with the password.",
            "Tato přezdívka je již obsazena. Přihlaste se heslem.",
            "Этот ник уже зарегистрирован. Войдите с паролем."
        },
        ["auth.error.banned"] = new[]
        {
            "Access blocked. {0} {1}", "Přístup zablokován. {0} {1}", "Доступ заблокирован. {0} {1}"
        },
        ["auth.error.username"] = new[]
        {
            "Nickname must be 3–16 characters: A–Z, 0–9 or _.",
            "Přezdívka musí mít 3–16 znaků: A–Z, 0–9 nebo _.",
            "Ник должен содержать 3–16 символов A–Z, 0–9 или _."
        },
        ["auth.error.emptyPassword"] = new[] { "Enter the password.", "Zadejte heslo.", "Введите пароль." },
        ["auth.error.passwordLong"] = new[]
        {
            "Password exceeds the bcrypt limit of 72 bytes.",
            "Heslo překračuje limit bcrypt 72 bajtů.",
            "Пароль превышает лимит bcrypt в 72 байта."
        },
        ["auth.error.banNeedValue"] = new[]
        {
            "Provide at least a nickname, HWID or IP to ban.",
            "Zadejte alespoň přezdívku, HWID nebo IP pro ban.",
            "Укажите хотя бы ник, HWID или IP для бана."
        },
        ["auth.ban.defaultReason"] = new[]
        {
            "Project rules violation.", "Porušení pravidel projektu.", "Нарушение правил проекта."
        },
        ["auth.ban.permanent"] = new[] { "The ban is permanent.", "Blokace je trvalá.", "Блокировка бессрочная." },
        ["auth.ban.until"] = new[] { "Ban until {0} UTC.", "Blokace do {0} UTC.", "Блокировка до {0} UTC." },
        ["auth.ban.foreverShort"] = new[] { "permanent", "trvale", "бессрочно" },
        ["auth.ban.line"] = new[]
        {
            "[{0}] user={1} hwid={2} ip={3} reason=\"{4}\" until={5}",
            "[{0}] uživatel={1} hwid={2} ip={3} důvod=\"{4}\" do={5}",
            "[{0}] ник={1} hwid={2} ip={3} причина=\"{4}\" до={5}"
        },

        // ── Правила ──
        ["rules.title"] = new[] { "Project rules", "Pravidla projektu", "Правила проекта" },
        ["rules.body"] = new[]
        {
            "1. Any cheats and third-party software giving an advantage are forbidden: kill-aura, fly, X-Ray,\r\n" +
            "   auto-clickers, macros, bots and other modifications affecting fair play.\r\n\r\n" +
            "2. Third-person view (F5 camera) is forbidden in PvP and any combat situations.\r\n\r\n" +
            "3. Bug abuse and item duplication are forbidden. Report found bugs to the staff\r\n" +
            "   instead of using them for your own benefit.\r\n\r\n" +
            "4. Griefing is forbidden: destroying, stealing and damaging other players' builds\r\n" +
            "   and territories without the owner's permission.\r\n\r\n" +
            "5. Insults, harassment, threats, spam and flooding are forbidden. Keep communication respectful.\r\n\r\n" +
            "6. Respect other players and the staff. Staff instructions must be followed.\r\n\r\n" +
            "7. Every player is personally responsible for their account and password. All actions\r\n" +
            "   performed from an account are considered actions of its owner.\r\n\r\n" +
            "8. Advertising, begging and scamming other players are forbidden.\r\n\r\n" +
            "9. Ignorance of the rules does not excuse you. Violation results in an account\r\n" +
            "   ban without warning.",

            "1. Jakékoli cheaty a software třetích stran poskytující výhodu jsou zakázány: kill-aura, fly, X-Ray,\r\n" +
            "   auto-clickery, makra, boti a další modifikace ovlivňující férovou hru.\r\n\r\n" +
            "2. Pohled třetí osoby (kamera F5) je zakázán v PvP a v jakýchkoli bojových situacích.\r\n\r\n" +
            "3. Zneužívání chyb a duplikace předmětů jsou zakázány. Nalezené chyby hlaste\r\n" +
            "   administraci, nezneužívejte je ve svůj prospěch.\r\n\r\n" +
            "4. Griefing je zakázán: ničení, krádež a poškozování cizích staveb\r\n" +
            "   a území bez souhlasu vlastníka.\r\n\r\n" +
            "5. Urážky, šikana, vyhrožování, spam a flood jsou zakázány. Komunikujte s úctou.\r\n\r\n" +
            "6. Respektujte ostatní hráče a administraci. Pokyny administrace je nutné dodržovat.\r\n\r\n" +
            "7. Každý hráč je osobně odpovědný za svůj účet a heslo. Všechny akce\r\n" +
            "   provedené z účtu se považují za akce jeho majitele.\r\n\r\n" +
            "8. Reklama, žebrání a podvádění ostatních hráčů jsou zakázány.\r\n\r\n" +
            "9. Neznalost pravidel neomlouvá. Za porušení následuje ban účtu\r\n" +
            "   bez varování.",

            "1. Запрещены любые читы и стороннее ПО, дающее преимущество: kill-aura, fly, X-Ray,\r\n" +
            "   авто-кликеры, макросы, боты и иные модификации, влияющие на честность игры.\r\n\r\n" +
            "2. Запрещена игра от третьего лица (камера F5) в PvP и любых боевых ситуациях.\r\n\r\n" +
            "3. Запрещён багоюз и дюп предметов. Об обнаруженных ошибках сообщайте администрации,\r\n" +
            "   а не используйте их в своих интересах.\r\n\r\n" +
            "4. Запрещено гриферство: разрушение, кража и порча чужих построек и территорий\r\n" +
            "   без разрешения их владельца.\r\n\r\n" +
            "5. Запрещены оскорбления, травля, угрозы, спам и флуд. Общение должно быть уважительным.\r\n\r\n" +
            "6. Уважайте других игроков и администрацию. Указания администрации обязательны\r\n" +
            "   к исполнению.\r\n\r\n" +
            "7. Каждый игрок несёт личную ответственность за свой аккаунт и пароль. Все действия,\r\n" +
            "   совершённые с аккаунта, считаются действиями его владельца.\r\n\r\n" +
            "8. Запрещены реклама, попрошайничество и обман других игроков.\r\n\r\n" +
            "9. Незнание правил не освобождает от ответственности. За нарушение — блокировка\r\n" +
            "   аккаунта без предупреждения."
        },

        // ── Настройки ──
        ["settings.title"] = new[] { "Settings", "Nastavení", "Настройки" },
        ["settings.language"] = new[] { "Interface language", "Jazyk rozhraní", "Язык интерфейса" },
        ["settings.ram.label"] = new[]
        {
            "Memory allocated to Minecraft", "Paměť přidělená Minecraftu",
            "Выделяемая оперативная память для Minecraft"
        },
        ["settings.ram.value"] = new[] { "{0} MB  ({1} GB)", "{0} MB  ({1} GB)", "{0} МБ  ({1} ГБ)" },
        ["settings.ram.hint"] = new[]
        {
            "Keep at least 2 GB of memory free for the system.",
            "Ponechte systému alespoň 2 GB volné paměti.",
            "Оставьте системе не менее 2 ГБ свободной памяти."
        },
        ["settings.java.label"] = new[] { "Java used to run the game", "Java pro spuštění hry", "Java для запуска игры" },
        ["settings.java.browse"] = new[] { "Browse…", "Procházet…", "Обзор…" },
        ["settings.java.check"] = new[] { "Test", "Otestovat", "Проверить" },
        ["settings.java.bundled"] = new[]
        {
            "Bundled Java 17 (recommended)", "Přibalená Java 17 (doporučeno)", "Встроенная Java 17 (рекомендуется)"
        },
        ["settings.java.unknown"] = new[] { "unknown version", "neznámá verze", "неизвестная версия" },
        ["settings.window.label"] = new[] { "Game window", "Okno hry", "Окно игры" },
        ["settings.window.width"] = new[] { "Width", "Šířka", "Ширина" },
        ["settings.window.height"] = new[] { "Height", "Výška", "Высота" },
        ["settings.window.fullscreen"] = new[] { "Fullscreen", "Celá obrazovka", "На весь экран" },
        ["settings.window.custom"] = new[] { "Custom (fields)", "Vlastní (pole)", "Своё (поля)" },
        ["settings.presets.label"] = new[]
        {
            "Graphics presets — pick one for your PC",
            "Grafické presety — vyberte podle svého PC",
            "Пресеты графики — подберите под свой компьютер"
        },
        ["settings.presets.hint"] = new[]
        {
            "The preset changes render distance, particles and smoothing. Applied in-game right away.",
            "Preset mění vzdálenost vykreslování, částice a vyhlazování. Použije se hned ve hře.",
            "Пресет меняет дальность прорисовки, частицы и сглаживание. Применяется сразу в игре."
        },
        ["settings.jvm.label"] = new[]
        {
            "Extra launch parameters (JVM), optional",
            "Dodatečné parametry spuštění (JVM), volitelné",
            "Дополнительные параметры запуска (JVM), необязательно"
        },
        ["settings.packs.label"] = new[]
        {
            "Client resource packs", "Klientské resource packy", "Ресурспаки клиента"
        },
        ["settings.packs.add"] = new[] { "Add pack…", "Přidat pack…", "Добавить пак…" },
        ["settings.packs.open"] = new[] { "Open folder", "Otevřít složku", "Открыть папку" },
        ["settings.packs.refresh"] = new[] { "Refresh", "Obnovit", "Обновить" },
        ["settings.packs.hint"] = new[]
        {
            "Tick the packs you need — they apply on the next launch (top to bottom).",
            "Zaškrtněte potřebné packy — použijí se při příštím spuštění (shora dolů).",
            "Отметьте нужные паки — они применятся при следующем запуске игры (порядок сверху вниз)."
        },
        ["settings.packs.loading"] = new[] { "Loading resource packs…", "Načítání resource packů…", "Загрузка текстурпаков…" },
        ["settings.packs.empty"] = new[]
        {
            "No resource packs yet. Click \"Add pack…\" and pick a zip file.",
            "Zatím žádné resource packy. Klikněte na „Přidat pack…\" a vyberte zip.",
            "Пока нет текстурпаков. Нажмите «Добавить пак…» и выберите zip-файл."
        },
        ["settings.packs.pending"] = new[]
        {
            "The resource pack list loads when you open the tab.",
            "Seznam resource packů se načte při otevření záložky.",
            "Список текстурпаков загрузится при открытии вкладки."
        },
        ["settings.packs.remove"] = new[] { "Remove", "Odebrat", "Удалить" },
        ["settings.maintenance.label"] = new[] { "Maintenance", "Údržba", "Обслуживание" },
        ["settings.search"] = new[]
        {
            "Search settings…", "Hledat v nastavení…", "Поиск по настройкам…"
        },
        ["settings.reset"] = new[]
        {
            "Reset all settings", "Obnovit všechna nastavení", "Сбросить все настройки"
        },
        ["settings.reset.confirm"] = new[]
        {
            "Reset all launcher settings to factory defaults? Accounts and game files will be kept.",
            "Obnovit nastavení launcheru? Účty a soubory hry zůstanou zachovány.",
            "Сбросить настройки лаунчера до заводских? Аккаунты и файлы игры сохранятся."
        },
        ["settings.maintenance.install"] = new[]
        {
            "Install / update game", "Nainstalovat / aktualizovat hru", "Установить / обновить игру"
        },
        ["settings.maintenance.verify"] = new[] { "Verify integrity", "Ověřit integritu", "Проверить целостность" },
        ["settings.maintenance.cache"] = new[] { "Clear cache", "Vymazat cache", "Очистить кэш" },
        ["settings.maintenance.hint"] = new[]
        {
            "If the game won't start: first \"Clear cache\", then \"Verify integrity\".",
            "Pokud se hra nespustí: nejprve „Vymazat cache\", potom „Ověřit integritu\".",
            "Если игра не запускается: сначала «Очистить кэш», затем «Проверить целостность»."
        },
        ["settings.files.label"] = new[] { "Game files", "Soubory hry", "Файлы игры" },
        ["settings.files.logs"] = new[] { "Open logs", "Otevřít logy", "Открыть логи" },

        // ── Кастомизация ──
        ["custom.title"] = new[] { "Customization", "Vzhled", "Кастомизация" },
        ["custom.link"] = new[]
        {
            "Link launcher and game theme", "Propojit téma launcheru a hry", "Связать тему лаунчера и игры"
        },
        ["custom.launcher.section"] = new[]
        {
            "Launcher — window background and style", "Launcher — pozadí a vzhled okna",
            "Лаунчер — фон и оформление окна"
        },
        ["custom.game.section"] = new[]
        {
            "Game — menu wallpaper and colors", "Hra — tapeta a barvy menu", "Игра — обои и расцветка меню"
        },
        ["custom.choose"] = new[] { "Choose wallpaper…", "Vybrat tapetu…", "Выбрать обои…" },
        ["custom.reset"] = new[] { "Remove wallpaper", "Odebrat tapetu", "Убрать обои" },
        ["custom.chip.game"] = new[] { "Game · ", "Hra · ", "Игра · " },
        ["custom.chip.launcher"] = new[] { "Launcher · ", "Launcher · ", "Лаунчер · " },
        ["custom.preview.join"] = new[] { "Join", "Připojit se", "Присоединиться" },
        ["custom.preview.settings"] = new[] { "Settings", "Nastavení", "Настройки" },
        ["custom.preview.exit"] = new[] { "Exit", "Konec", "Выход" },
        ["custom.preview.play"] = new[] { "Play", "Hrát", "Запустить игру" },

        // ── Расцветки ──
        ["theme.green"] = new[] { "Emerald", "Smaragd", "Изумруд" },
        ["theme.red"] = new[] { "Scarlet", "Šarlatová", "Алый" },
        ["theme.burgundy"] = new[] { "Burgundy", "Bordó", "Бордовый" },
        ["theme.crimson"] = new[] { "Crimson", "Karmínová", "Багровый" },
        ["theme.blue"] = new[] { "Azure", "Azurová", "Лазурный" },
        ["theme.purple"] = new[] { "Amethyst", "Ametyst", "Аметист" },
        ["theme.gold"] = new[] { "Gold", "Zlato", "Золото" },
        ["theme.teal"] = new[] { "Teal", "Tyrkysová", "Бирюза" },

        // ── Пресеты графики ──
        ["preset.fps.name"] = new[] { "Max FPS", "Max FPS", "Максимум FPS" },
        ["preset.fps.desc"] = new[]
        {
            "Low-end PCs: minimal distance, no smoothing or shadows.",
            "Slabé PC: minimální vzdálenost, bez vyhlazování a stínů.",
            "Слабые ПК: минимальная дальность, без сглаживания и теней."
        },
        ["preset.balanced.name"] = new[] { "Balanced", "Vyvážený", "Сбалансированный" },
        ["preset.balanced.desc"] = new[]
        {
            "Best for most: a nice image and steady FPS.",
            "Nejlepší pro většinu: pěkný obraz a stabilní FPS.",
            "Оптимально для большинства: приятная картинка и стабильный FPS."
        },
        ["preset.quality.name"] = new[] { "Quality", "Kvalita", "Качество" },
        ["preset.quality.desc"] = new[]
        {
            "High-end PCs: far distance, all particles, nice clouds.",
            "Výkonné PC: velká vzdálenost, všechny částice, hezké mraky.",
            "Мощные ПК: дальняя прорисовка, все частицы и красивые облака."
        },

        // ── Статусы ──
        ["status.preset.applied"] = new[]
        {
            "Graphics preset \"{0}\" applied. {1}", "Grafický preset „{0}\" použit. {1}",
            "Пресет графики «{0}» применён. {1}"
        },
        ["status.packs.failed"] = new[]
        {
            "Could not read the resource pack folder.",
            "Nepodařilo se přečíst složku resource packů.",
            "Не удалось прочитать папку текстурпаков."
        },
        ["status.pack.added"] = new[]
        {
            "Resource pack \"{0}\" added. Tick it to enable.",
            "Resource pack „{0}\" přidán. Zaškrtněte pro zapnutí.",
            "Текстурпак «{0}» добавлен. Отметьте его, чтобы включить."
        },
        ["status.pack.removed"] = new[]
        {
            "Resource pack \"{0}\" removed.", "Resource pack „{0}\" odebrán.", "Текстурпак «{0}» удалён."
        },
        ["status.pack.removeFailed"] = new[]
        {
            "Could not remove the pack: {0}", "Nepodařilo se odebrat pack: {0}", "Не удалось удалить пак: {0}"
        },
        ["status.pack.addFailed"] = new[]
        {
            "Could not add the pack: {0}", "Nepodařilo se přidat pack: {0}", "Не удалось добавить пак: {0}"
        },
        ["status.folder.failed"] = new[]
        {
            "Could not open the folder: {0}", "Nepodařilo se otevřít složku: {0}", "Не удалось открыть папку: {0}"
        },
        ["status.image.processing"] = new[]
        {
            "Processing the image…", "Zpracovávám obrázek…", "Обрабатываю изображение…"
        },
        ["status.image.failed"] = new[]
        {
            "Could not read the image (too large or unknown format).",
            "Nepodařilo se přečíst obrázek (příliš velký nebo neznámý formát).",
            "Не удалось прочитать изображение (слишком большой файл или неизвестный формат)."
        },
        ["status.wallpaper.updated"] = new[] { "Wallpaper updated.", "Tapeta aktualizována.", "Обои обновлены." },
        ["status.java.dead"] = new[]
        {
            "Java does not respond at {0}. Pick another Java.",
            "Java neodpovídá na cestě {0}. Vyberte jinou Javu.",
            "Java не отвечает по пути {0}. Выберите другую Java."
        },
        ["status.java.ok"] = new[]
        {
            "Java works: {0} ({1}).", "Java funguje: {0} ({1}).", "Java работает: {0} ({1})."
        },
        ["status.verify"] = new[]
        {
            "Verifying game files…", "Ověřování souborů hry…", "Проверка целостности файлов игры…"
        },
        ["status.install"] = new[]
        {
            "Installing / updating the client…", "Instalace / aktualizace klienta…", "Установка/обновление клиента…"
        },
        ["status.install.done"] = new[]
        {
            "Done: the Minecraft client, Forge and the mod are in place.",
            "Hotovo: klient Minecraft, Forge a mod jsou na místě.",
            "Готово: клиент Minecraft, Forge и мод на месте."
        },
        ["status.cache.cleared"] = new[]
        {
            "Download cache and extracted natives cleared.",
            "Cache stahování a rozbalené natives vymazány.",
            "Кэш загрузок и распакованные natives очищены."
        },
        ["status.cache.failed"] = new[]
        {
            "Could not clear the cache: {0}", "Nepodařilo se vymazat cache: {0}", "Не удалось очистить кэш: {0}"
        },
        ["status.account.created"] = new[]
        {
            "Account {0} created. Press \"Play\".",
            "Účet {0} vytvořen. Stiskněte „Hrát\".",
            "Аккаунт {0} создан. Нажмите «Запустить игру»."
        },
        ["status.login.done"] = new[]
        {
            "Signed in: {0}. Press \"Play\".", "Přihlášeno: {0}. Stiskněte „Hrát\".",
            "Вход выполнен: {0}. Нажмите «Запустить игру»."
        },
        ["status.launching"] = new[]
        {
            "Game is starting for {0}. The launcher will minimize automatically.",
            "Hra se spouští pro {0}. Launcher se automaticky minimalizuje.",
            "Игра запускается для {0}. Лаунчер свернётся автоматически."
        },
        ["status.java.prepare"] = new[]
        {
            "Preparing the game runtime (Java)...",
            "Příprava běhového prostředí hry (Java)...",
            "Готовим игровую среду (Java)…"
        },
        ["status.game.closed"] = new[] { "Minecraft client closed.", "Klient Minecraft ukončen.", "Клиент Minecraft закрыт." },
        ["status.game.crashed"] = new[]
        {
            "The game crashed (code {0}). Quick repair done — launch it again. Report: {1}",
            "Hra spadla (kód {0}). Provedena rychlá oprava — spusťte znovu. Report: {1}",
            "Игра завершилась аварийно (код {0}). Выполнено быстрое восстановление — запустите игру ещё раз. Отчёт: {1}"
        },
        ["status.language.changed"] = new[]
        {
            "Language changed. Restarting…", "Jazyk změněn. Restartuji…", "Язык изменён. Перезапуск…"
        },

        // ── Диалоги ──
        ["dialog.pack.title"] = new[] { "Choose a resource pack", "Vyberte resource pack", "Выберите текстурпак" },
        ["dialog.pack.filter"] = new[] { "Minecraft resource pack", "Minecraft resource pack", "Ресурспак Minecraft" },
        ["dialog.image.title"] = new[] { "Choose an image", "Vyberte obrázek", "Выберите изображение" },
        ["dialog.image.filter"] = new[] { "Images", "Obrázky", "Изображения" },
        ["dialog.java.title"] = new[]
        {
            "Choose java.exe or javaw.exe", "Vyberte java.exe nebo javaw.exe", "Выберите java.exe или javaw.exe"
        },
        ["dialog.java.filter"] = new[] { "Java", "Java", "Java" },

        // ── Экран ожидания сервера ──
        ["wait.title"] = new[] { "Connecting…", "Připojování…", "Подключение…" },
        ["wait.subtitle"] = new[]
        {
            "The server is starting, please wait about a minute.",
            "Server se spouští, počkejte prosím asi minutu.",
            "Сервер запускается, подождите примерно минуту."
        },
        ["wait.countdown"] = new[]
        {
            "Auto-connect in {0} s", "Automatické připojení za {0} s", "Автоподключение через {0} с"
        },
        ["wait.checking"] = new[]
        {
            "Checking server availability…", "Kontrola dostupnosti serveru…", "Проверка готовности сервера…"
        },
        ["wait.online"] = new[] { "Server is up! Joining…", "Server je online! Připojuji se…", "Сервер поднялся! Подключаемся…" },
        ["wait.offline"] = new[] { "Server is still starting…", "Server se stále spouští…", "Сервер ещё запускается…" },

        // ── Отчёт о сбое ──
        ["report.title"] = new[]
        {
            "Lostinfog — game launch crash report", "Lostinfog — zpráva o selhání spuštění hry",
            "Lostinfog — отчёт о сбое запуска игры"
        },
        ["report.time"] = new[] { "Time", "Čas", "Время" },
        ["report.exitCode"] = new[]
        {
            "Java process exit code", "Ukončovací kód procesu Java", "Код выхода процесса Java"
        },
        ["report.launchLog"] = new[] { "Launch log", "Log spuštění", "Лог запуска" },
        ["report.processOutput"] = new[] { "Process output", "Výstup procesu", "Вывод процесса запуска" },
        ["report.mcLog"] = new[] { "Minecraft log (latest.log)", "Log Minecraftu (latest.log)", "Лог Minecraft (latest.log)" },
        ["report.crash"] = new[]
        {
            "Minecraft crash report ({0})", "Crash report Minecraftu ({0})", "Краш-отчёт Minecraft ({0})"
        },
        ["report.missing"] = new[] { "(file is missing)", "(soubor chybí)", "(файл отсутствует)" },
        ["report.readFailed"] = new[] { "(could not read: {0})", "(nelze přečíst: {0})", "(не удалось прочитать: {0})" },
        ["report.logsFailed"] = new[]
        {
            "(could not read the game logs: {0})", "(nelze přečíst logy hry: {0})", "(не удалось прочитать логи игры: {0})"
        },
        ["report.saveFailed"] = new[]
        {
            "could not save the report ({0})", "nelze uložit zprávu ({0})", "не удалось сохранить отчёт ({0})"
        },

        // ── Сервис игры ──
        ["svc.launchingMc"] = new[] { "Launching Minecraft…", "Spouštění Minecraftu…", "Запуск Minecraft…" },
        ["svc.logHeader"] = new[]
        {
            "# Lostinfog: game launch {0}", "# Lostinfog: spuštění hry {0}", "# Lostinfog: запуск игры {0}"
        },
        ["svc.javaFailed"] = new[]
        {
            "Could not create the Java process.", "Nelze vytvořit proces Java.", "Не удалось создать процесс Java."
        },
        ["svc.notInstalled"] = new[]
        {
            "The game client is not installed yet. Open \"Settings\" and press \"Install / update game\" — " +
            "the launcher will download Minecraft and Forge into the isolated project folder.",
            "Klient hry ještě není nainstalován. Otevřete „Nastavení\" a stiskněte „Nainstalovat / aktualizovat hru\" — " +
            "launcher stáhne Minecraft a Forge do izolované složky projektu.",
            "Игровой клиент ещё не установлен. Откройте «Настройки» и нажмите «Установить / обновить игру» — " +
            "лаунчер докачает Minecraft и Forge в изолированную папку проекта."
        },
        ["svc.preparingForge"] = new[]
        {
            "Preparing Forge profile {0}…", "Příprava profilu Forge {0}…", "Подготовка профиля Forge {0}…"
        },
        ["svc.menuJarMissing"] = new[]
        {
            "The custom menu JAR is not embedded in the EXE. Build forge-mod first, then publish the launcher again.",
            "JAR vlastního menu není vložen do EXE. Nejprve sestavte forge-mod, potom znovu publikujte launcher.",
            "В EXE не встроен JAR кастомного меню. Сначала соберите forge-mod, затем повторно опубликуйте лаунчер."
        },
        ["svc.forgeProfileMissing"] = new[]
        {
            "Forge profile JSON not found.", "JSON profilu Forge nenalezen.", "Не найден JSON профиля Forge."
        },
        ["svc.baseJarMissing"] = new[]
        {
            "Minecraft client library not found. First install Minecraft 1.20.1 into the game folder with the official launcher.",
            "Knihovna klienta Minecraft nenalezena. Nejprve nainstalujte Minecraft 1.20.1 do herní složky oficiálním launcher.",
            "Не найдена клиентская библиотека Minecraft. Сначала установите Minecraft 1.20.1 в указанную игровую папку официальным лаунчером."
        },
        ["svc.noAssetIndex"] = new[]
        {
            "The game profile has no asset index id.",
            "Profil hry neobsahuje identifikátor asset index.",
            "В профиле игры отсутствует идентификатор asset index."
        },
        ["svc.assetIndexMissing"] = new[]
        {
            "Minecraft asset index not found ({0}). Install the base game version with the official launcher.",
            "Index prostředků Minecraft nenalezen ({0}). Nainstalujte základní verzi hry oficiálním launcher.",
            "Не найден индекс ресурсов Minecraft ({0}). Установите базовую версию игры официальным лаунчером."
        },
        ["svc.noClasspath"] = new[]
        {
            "Forge classpath not found in the profile.",
            "Classpath Forge nenalezen v profilu.",
            "В профиле не найден classpath Forge."
        },
        ["svc.noMainClass"] = new[]
        {
            "mainClass is missing in the Forge profile.",
            "V profilu Forge chybí mainClass.",
            "В профиле Forge отсутствует mainClass."
        },
        ["svc.cyclic"] = new[]
        {
            "Cyclic inheritsFrom reference in Minecraft profiles.",
            "Cyklický odkaz inheritsFrom v profilech Minecraft.",
            "Циклическая ссылка inheritsFrom в профилях Minecraft."
        },
        ["svc.missingBaseVersion"] = new[]
        {
            "The Forge profile references a missing base version {0}.",
            "Profil Forge odkazuje na chybějící základní verzi {0}.",
            "Профиль Forge ссылается на отсутствующую базовую версию {0}."
        },
        ["svc.libraryMissing"] = new[]
        {
            "Forge library not found: {0}. Reinstall the Forge profile.",
            "Knihovna Forge nenalezena: {0}. Přeinstalujte profil Forge.",
            "Не найдена библиотека Forge: {0}. Повторно установите профиль Forge."
        },
        ["svc.nativeMissing"] = new[]
        {
            "Native library not found: {0}", "Nativní knihovna nenalezena: {0}", "Не найдена native-библиотека: {0}"
        },
        ["svc.badMaven"] = new[]
        {
            "Invalid Maven coordinate: {0}", "Neplatná Maven koordináta: {0}", "Некорректная Maven-координата: {0}"
        },

        // ── Установщик игры ──
        ["installer.clientFailed"] = new[]
        {
            "Could not install the game client: {0} Check your internet connection and free disk space, then try again.",
            "Nepodařilo se nainstalovat klienta hry: {0} Zkontrolujte připojení k internetu a volné místo na disku, poté to zkuste znovu.",
            "Не удалось установить игровой клиент: {0} Проверьте подключение к интернету и свободное место на диске, затем повторите."
        },
        ["installer.badAssetName"] = new[]
        {
            "The Minecraft profile contains an invalid asset index name.",
            "Profil Minecraft obsahuje neplatný název indexu prostředků.",
            "Профиль Minecraft содержит некорректное имя индекса ресурсов."
        },
        ["installer.clientReady"] = new[] { "Minecraft client ready.", "Klient Minecraft připraven.", "Клиент Minecraft готов." },
        ["installer.fetchVersions"] = new[]
        {
            "Fetching the Minecraft version list…", "Načítání seznamu verzí Minecraft…", "Получение списка версий Minecraft…"
        },
        ["installer.versionMissing"] = new[]
        {
            "Minecraft version {0} not found in the official list.",
            "Verze Minecraft {0} není v oficiálním seznamu.",
            "Версия Minecraft {0} не найдена в официальном списке."
        },
        ["installer.noManifestUrl"] = new[]
        {
            "The official manifest has no version link.",
            "Oficiální manifest neobsahuje odkaz na verzi.",
            "В официальном манифесте отсутствует ссылка на версию."
        },
        ["installer.downloadAssets"] = new[]
        {
            "Downloading Minecraft resources ({0}/{1})…", "Stahování prostředků Minecraft ({0}/{1})…",
            "Загрузка ресурсов Minecraft ({0}/{1})…"
        },
        ["installer.forgeInstall"] = new[]
        {
            "Installing Forge {0}…", "Instalace Forge {0}…", "Установка Forge {0}…"
        },
        ["installer.forgeStartFailed"] = new[]
        {
            "Could not start the Forge installer.", "Nelze spustit instalátor Forge.", "Не удалось запустить установщик Forge."
        },
        ["installer.forgeFailed"] = new[]
        {
            "The Forge installer failed (code {0}). Log: {1}", "Instalátor Forge selhal (kód {0}). Log: {1}",
            "Установщик Forge завершился с ошибкой (код {0}). Лог: {1}"
        },
        ["installer.forgeInstalled"] = new[] { "Forge {0} installed.", "Forge {0} nainstalován.", "Forge {0} установлен." },
        ["installer.insecure"] = new[]
        {
            "Downloads are only allowed over HTTPS.", "Stahování je povoleno pouze přes HTTPS.",
            "Загрузка разрешена только по HTTPS."
        },
        ["installer.badChecksum"] = new[]
        {
            "The download list contains an invalid checksum.",
            "Seznam stahování obsahuje neplatný kontrolní součet.",
            "Список загрузки содержит некорректную контрольную сумму."
        },
        ["installer.checksumFailed"] = new[]
        {
            "The downloaded file failed the integrity check.",
            "Stažený soubor neprošel kontrolou integrity.",
            "Скачанный файл не прошёл проверку целостности."
        },
        ["installer.absolutePath"] = new[]
        {
            "The download list contains an absolute path.",
            "Seznam stahování obsahuje absolutní cestu.",
            "Список загрузки содержит абсолютный путь."
        },
        ["installer.outsidePath"] = new[]
        {
            "The download list escapes the game folder.",
            "Seznam stahování přesahuje herní složku.",
            "Список загрузки выходит за пределы игровой папки."
        },
        // ── Язык интерфейса ──
        ["settings.language.apply"] = new[]
        {
            "Apply language", "Použít jazyk", "Применить язык"
        },
        ["settings.language.restart"] = new[]
        {
            "The interface language will change after restarting the launcher.",
            "Jazyk rozhraní se změní po restartu launcheru.",
            "Язык интерфейса изменится после перезапуска лаунчера."
        },

        // ── Анимации ──
        ["settings.animations.title"] = new[]
        {
            "Animations", "Animace", "Анимации"
        },
        ["settings.animations.style"] = new[]
        {
            "Animation style", "Styl animace", "Стиль анимаций"
        },
        ["settings.animations.style.spring"] = new[]
        {
            "Spring", "Pružina", "Пружина"
        },
        ["settings.animations.style.gentle"] = new[]
        {
            "Smooth", "Plynulé", "Плавно"
        },
        ["settings.animations.style.fast"] = new[]
        {
            "Fast", "Rychlé", "Быстро"
        },
        ["settings.animations.style.off"] = new[]
        {
            "Off", "Vypnuto", "Выкл"
        },
        ["settings.animations.speed"] = new[]
        {
            "Speed", "Rychlost", "Скорость"
        },
        ["settings.animations.intensity"] = new[]
        {
            "Intensity", "Intenzita", "Интенсивность"
        },
        ["settings.animations.sound"] = new[]
        {
            "Sound feedback", "Zvuková zpětná vazba", "Звуковая обратная связь"
        },
        ["settings.animations.clicks"] = new[]
        {
            "Click and hover sounds", "Zvuky kliknutí a přejetí", "Звуки кликов и наведения"
        },
        ["settings.animations.volume"] = new[]
        {
            "Sound volume", "Hlasitost zvuku", "Громкость звука"
        },

        // ── Оформление ──
        ["custom.appearance.title"] = new[]
        {
            "Appearance", "Vzhled", "Оформление"
        },
        ["custom.accent.color"] = new[]
        {
            "Accent color", "Akcentová barva", "Акцентный цвет"
        },
        ["custom.gradient"] = new[]
        {
            "Gradient theme", "Gradientový motiv", "Градиентная тема"
        },
        ["custom.roundness"] = new[]
        {
            "Corner roundness", "Zaoblení rohů", "Скругление углов"
        },
        ["custom.wallpaper"] = new[]
        {
            "Wallpaper", "Tapeta", "Обои"
        },

        // ── Папки ──
        ["settings.folder.game"] = new[]
        {
            "Open game folder", "Otevřít složku hry", "Открыть папку игры"
        },
        ["settings.folder.mods"] = new[]
        {
            "Mods folder is hidden", "Složka modů je skrytá", "Папка модов скрыта"
        },

        // ── Экран ожидания сервера ──
        ["wait.pinging"] = new[]
        {
            "Pinging server…", "Pingování serveru…", "Пинг сервера…"
        },
        ["wait.triggered"] = new[]
        {
            "Server start requested.", "Požadavek na spuštění serveru odeslán.", "Запрос на запуск сервера отправлен."
        },
        ["wait.failed"] = new[]
        {
            "Server still unavailable. Retrying…", "Server stále nedostupný. Opakování…", "Сервер всё ещё недоступен. Повтор…"
        },
        ["wait.cancel"] = new[] { "Cancel", "Zrušit", "Отмена" },

        // ── Защита / сессия ──
        ["dialog.singleInstance.title"] = new[]
        {
            "Already running", "Již běží", "Уже запущен"
        },
        ["dialog.singleInstance.text"] = new[]
        {
            "Lostinfog is already running on this device.",
            "Lostinfog již běží na tomto zařízení.",
            "Lostinfog уже запущен на этом устройстве."
        },
        ["status.integrity.ok"] = new[]
        {
            "Integrity check passed: {0} mods.", "Kontrola integrity prošla: {0} модů.",
            "Проверка целостности пройдена: {0} модов."
        },
        ["status.integrity.failed"] = new[]
        {
            "Integrity check failed: {0}", "Kontrola integrity selhala: {0}",
            "Проверка целостности не пройдена: {0}"
        },
        ["status.java.diagnosed"] = new[]
        {
            "Java {0} ready, {1} MB RAM allocated.", "Java {0} připravena, {1} MB RAM přiděleno.",
            "Java {0} готова, выделено {1} МБ ОЗУ."
        },
        ["err.mods.tampered"] = new[]
        {
            "Game build was tampered with. Reinstall the client.",
            "Sestavení hry bylo změněno. Přeinstalujte klienta.",
            "Сборка игры была изменена. Переустановите клиента."
        },
        ["err.launch.blocked"] = new[]
        {
            "Launch blocked by integrity check.", "Spuštění blokováno kontrolou integrity.",
            "Запуск заблокирован проверкой целостности."
        },
        ["err.server.unreachable"] = new[]
        {
            "Server is unreachable. Make sure you are online.", "Server není dostupný. Zkontrolujte připojení.",
            "Сервер недоступен. Проверьте подключение к интернету."
        },
        ["err.discord.missing"] = new[]
        {
            "Discord integration is not configured. Add reports.json with your webhook URL.",
            "Integrace s Discodem není nakonfigurována. Přidejte reports.json s URL webhook.",
            "Интеграция с Discord не настроена. Добавьте reports.json с URL вебхука."
        },
        ["theme.link"] = new[]
        {
            "Link game menu language with launcher", "Propojit jazyk menu hry s launcherem",
            "Связать язык меню игры с лаунчером"
        },
        ["status.report.sent"] = new[]
        {
            "Launch report sent to Discord.", "Zpráva o spuštění odeslána do Discordu.",
            "Отчёт о запуске отправлен в Discord."
        },
        ["status.report.skipped"] = new[]
        {
            "Discord report skipped (not configured).", "Zpráva do Discordu přeskočena (není nastaveno).",
            "Отчёт в Discord пропущен (не настроен)."
        },
        ["btn.launch.play"] = new[]
        {
            "Play", "Hrát", "Играть"
        },
        ["btn.launch.connect"] = new[]
        {
            "Connect", "Připojit se", "Подключиться"
        },

        // ── Расцветки (4 пресета + свой HEX) ──
        ["theme.mist"] = new[] { "Burgundy Mist", "Bordó mlha", "Бордовый туман" },
        ["theme.cyber"] = new[] { "Cyberpunk", "Kyberpunk", "Киберпанк" },
        ["theme.emerald"] = new[] { "Emerald", "Smaragd", "Изумруд" },
        ["theme.mono"] = new[] { "Monochrome", "Monochrom", "Монохром" },
        ["custom.hex.label"] = new[] { "Custom accent (HEX)", "Vlastní akcent (HEX)", "Свой акцент (HEX)" },
        ["custom.hex.apply"] = new[] { "Apply", "Použít", "Применить" },
        ["custom.hex.hint"] = new[] { "e.g. #B0314A", "např. #B0314A", "например #B0314A" },
        ["custom.hex.invalid"] = new[] { "Invalid HEX color.", "Neplatná barva HEX.", "Неверный HEX-цвет." },

        // ── Оперативная память ──
        ["settings.ram.auto"] = new[] { "Auto", "Auto", "Авто" },
        ["settings.ram.warn"] = new[]
        {
            "Warning: more than 85% of system memory is allocated to the game.",
            "Pozor: hře je přiděleno více než 85% paměti systému.",
            "Внимание: игре выделено более 85% памяти компьютера."
        },

        // ── Быстрый доступ к папкам ──
        ["folders.button"] = new[] { "Folders", "Složky", "Папки" },
        ["folders.screenshots"] = new[] { "Screenshots", "Snímky", "Скриншоты" },
        ["folders.mods"] = new[] { "Mods", "Mody", "Моды" },
        ["folders.resourcepacks"] = new[] { "Resource packs", "Balíčky zdrojů", "Ресурспаки" },
        ["folders.logs"] = new[] { "Logs", "Logy", "Логи" },
        ["folders.tooltip"] = new[]
        {
            "Quick access to game folders", "Rychlý přístup ke složkám hry",
            "Быстрый доступ к папкам игры"
        },

        // ── Обслуживание логов ──
        ["settings.logs.clean"] = new[]
        {
            "Clean logs and cache", "Vyčistit logy a cache", "Очистить логи и кэш"
        },
        ["status.logs.cleaned"] = new[]
        {
            "Old logs removed: {0}.", "Staré logy odstraněny: {0}.", "Старые логи удалены: {0}."
        },

        // ── Соцсети проекта ──
        ["social.discord"] = new[] { "Discord", "Discord", "Discord" },
        ["social.telegram"] = new[] { "Telegram", "Telegram", "Telegram" },
        ["social.wiki"] = new[] { "Wiki", "Wiki", "Wiki" },
        ["social.tooltip"] = new[]
        {
            "Project links — support: @tngs_on", "Odkazy projektu — podpora: @tngs_on",
            "Ссылки проекта — поддержка: @tngs_on"
        },

        // ── Статус сервера (пинг и онлайн) ──
        ["status.server.online"] = new[]
        {
            "Online {0} • {1} ms", "Online {0} • {1} ms", "Онлайн {0} • {1} мс"
        },
        ["status.server.offline"] = new[]
        {
            "Server offline", "Server offline", "Сервер офлайн"
        },
        ["status.server.checking"] = new[]
        {
            "Checking server…", "Kontrola serveru…", "Проверка сервера…"
        },
        ["status.server.refresh"] = new[]
        {
            "Refresh status (F5)", "Obnovit stav (F5)", "Обновить статус (F5)"
        },
        ["status.server.hint"] = new[]
        {
            "Server status updates every 30 seconds", "Stav serveru se aktualizuje každých 30 sekund",
            "Статус сервера обновляется каждые 30 секунд"
        },
        ["status.server.playersUnavailable"] = new[]
        {
            "Player names are not provided by the server",
            "Server neposkytuje jména hráčů",
            "Сервер не передаёт список ников"
        },

        // ── Масштаб интерфейса ──
        ["settings.scale.label"] = new[]
        {
            "Interface scale", "Měřítko rozhraní", "Масштаб интерфейса"
        },
        ["settings.scale.hint"] = new[]
        {
            "For small laptops and 2K/4K displays.", "Pro malé notebooky a 2K/4K monitory.",
            "Для маленьких ноутбуков и 2K/4K мониторов."
        },
        ["settings.scale.restart"] = new[]
        {
            "Restart the launcher to apply the new scale.",
            "Restartujte launcher pro použití nového měřítka.",
            "Перезапустите лаунчер, чтобы применить новый масштаб."
        },

        // ── Системная информация ──
        ["settings.sysinfo.label"] = new[]
        {
            "System information", "Systémové informace", "Системная информация"
        },
        ["settings.sysinfo.copy"] = new[]
        {
            "Copy PC config", "Kopírovat konfiguraci PC", "Скопировать конфиг ПК"
        },
        ["settings.sysinfo.copied"] = new[]
        {
            "PC configuration copied.", "Konfigurace PC zkopírována.", "Конфиг ПК скопирован."
        },

        // ── Горячие клавиши ──
        ["hotkey.launch"] = new[]
        {
            "Play [Enter]", "Hrát [Enter]", "Играть [Enter]"
        },
        ["hotkey.settings"] = new[]
        {
            "Settings [Ctrl+,]", "Nastavení [Ctrl+,]", "Настройки [Ctrl+,]"
        },
        ["hotkey.refresh"] = new[]
        {
            "Refresh status [F5]", "Obnovit stav [F5]", "Обновить статус [F5]"
        },

        // ── Наигранное время ──
        ["profile.playtime"] = new[]
        {
            "Played: {0} h {1} min", "Odehráno: {0} h {1} min", "Наиграно: {0} ч. {1} мин."
        },
        ["profile.playtime.badge"] = new[]
        {
            "Played {0} h {1} m", "Odehráno {0} h {1} m", "Наиграно {0} ч. {1} мин."
        },
        ["profile.playtime.session"] = new[]
        {
            "Last session: {0} h {1} min", "Poslední sezení: {0} h {1} min",
            "Последняя сессия: {0} ч. {1} мин."
        },

        // ── Прогресс загрузки клиента (п.4) ──
        ["progress.title"] = new[]
        {
            "Downloading…", "Stahování…", "Загрузка…"
        },
        ["progress.details"] = new[]
        {
            "{0} / {1} MB • {2} MB/s • left {3}", "{0} / {1} MB • {2} MB/s • zbývá {3}",
            "{0} / {1} МБ • {2} МБ/с • осталось {3}"
        },
        ["progress.eta.unknown"] = new[]
        {
            "—", "—", "—"
        },

        // ── Трей и системная интеграция (п.31, 39, 57, 58) ──
        ["tray.open"] = new[] { "Open launcher", "Otevřít launcher", "Открыть лаунчер" },
        ["tray.play"] = new[] { "Launch game", "Spustit hru", "Запустить игру" },
        ["tray.kill"] = new[] { "Kill and restart game", "Ukončit a restartovat hru", "Убить и перезапустить игру" },
        ["tray.exit"] = new[] { "Exit", "Ukončit", "Выход" },
        ["tray.hint"] = new[]
        {
            "Lostinfog is minimized to tray", "Lostinfog je minimalizován do lišty",
            "Lostinfog свёрнут в трей"
        },
        ["tray.hint.settings"] = new[]
        {
            "Minimize to tray when launching the game", "Minimalizovat do lišty při spuštění hry",
            "Сворачивать в трей при запуске игры"
        },
        ["tray.killed"] = new[]
        {
            "Game process terminated", "Proces hry ukončen", "Процесс игры завершён"
        },

        ["settings.autostart.label"] = new[]
        {
            "Start Lostinfog with Windows", "Spouštět Lostinfog s Windows",
            "Запускать Lostinfog вместе с Windows"
        },
        ["settings.autostart.hint"] = new[]
        {
            "Silently checks build updates in tray (disabled by default).",
            "Tiše kontroluje aktualizace sestavy v liště (vypnuto).",
            "Тихо проверяет обновления сборки в трее (выключено по умолчанию)."
        },
        ["settings.power.label"] = new[]
        {
            "Power saving on battery", "Úspora energie na baterii",
            "Энергосбережение на батарее"
        },
        ["settings.power.hint"] = new[]
        {
            "Turns off launcher animations when the laptop is on battery.",
            "Vypne animace launcheru při napájení z baterie.",
            "Отключает анимации лаунчера при работе от батареи."
        },
        ["settings.telemetry.label"] = new[]
        {
            "Show performance summary after session", "Zobrazit souhrn výkonu po sezení",
            "Показывать сводку после сессии"
        },
        ["telemetry.title"] = new[] { "Session summary", "Souhrn sezení", "Итоги сессии" },
        ["telemetry.body"] = new[]
        {
            "Duration: {0} h {1} min • RAM limit: {2} MB",
            "Trvání: {0} h {1} min • Limit RAM: {2} MB",
            "Длительность: {0} ч. {1} мин. • Лимит ОЗУ: {2} МБ"
        },

        // ── Экспорт/импорт настроек (п.59) ──
        ["settings.backup.label"] = new[]
        {
            "Backup of settings", "Záloha nastavení", "Резервная копия настроек"
        },
        ["settings.backup.export"] = new[] { "Export", "Exportovat", "Экспорт" },
        ["settings.backup.import"] = new[] { "Import", "Importovat", "Импорт" },
        ["settings.backup.exported"] = new[]
        {
            "Settings exported.", "Nastavení exportováno.", "Настройки экспортированы."
        },
        ["settings.backup.imported"] = new[]
        {
            "Settings imported. Restart the launcher.", "Nastavení importováno. Restartujte launcher.",
            "Настройки импортированы. Перезапустите лаунчер."
        },
        ["settings.backup.failed"] = new[]
        {
            "Import failed: {0}", "Import selhal: {0}", "Не удалось импортировать: {0}"
        },

        // ── Диагностика сети (п.53) ──
        ["diag.label"] = new[] { "Network diagnostics", "Diagnostika sítě", "Диагностика сети" },
        ["diag.ping"] = new[] { "Ping server", "Ping serveru", "Пингер сервера" },
        ["diag.trace"] = new[] { "Traceroute", "Trasování", "Трассировка" },
        ["diag.copy"] = new[] { "Copy result", "Kopírovat výsledek", "Скопировать результат" },
        ["diag.copied"] = new[] { "Diagnostics copied.", "Diagnostika zkopírována.", "Результат скопирован." },
        ["diag.running"] = new[] { "Running diagnostics…", "Probíhá diagnostika…", "Выполняется диагностика…" },

        // ── Пасхалка (п.54) ──
        ["egg.caption"] = new[] { "Lostinfog", "Lostinfog", "Lostinfog" },
        ["egg.message"] = new[]
        {
            "Secret fog mode unlocked", "Tajný mlžný režim odemčen", "Открыт секретный режим тумана"
        },
        ["egg.off"] = new[]
        {
            "Secret mode disabled", "Tajný režim vypnut", "Секретный режим выключен"
        },

        // ── Мастер первого запуска (п.17) ──
        ["onboarding.step1.title"] = new[]
        {
            "Step 1 — Memory for the game", "Krok 1 — Paměť pro hru", "Шаг 1 — Память для игры"
        },
        ["onboarding.step1.hint"] = new[]
        {
            "We picked a safe value for your PC. You can change it later.",
            "Vybrali jsme bezpečnou hodnotu pro váš PC. Později ji můžete změnit.",
            "Мы подобрали безопасное значение под ваш ПК. Позже можно изменить."
        },
        ["onboarding.step2.title"] = new[]
        {
            "Step 2 — Game folder", "Krok 2 — Složka hry", "Шаг 2 — Папка игры"
        },
        ["onboarding.step2.hint"] = new[]
        {
            "The client will be installed here on first launch.",
            "Klient se sem nainstaluje při prvním spuštění.",
            "Клиент установится сюда при первом запуске."
        },
        ["onboarding.path.ok"] = new[]
        {
            "Folder is available", "Složka je dostupná", "Папка доступна"
        },
        ["onboarding.path.check"] = new[]
        {
            "Check folder", "Zkontrolovat složku", "Проверить папку"
        },
        ["onboarding.next"] = new[] { "Next", "Další", "Далее" },
        ["onboarding.finish"] = new[] { "Finish", "Dokončit", "Начать" },
        ["onboarding.skip"] = new[]
        {
            "Skip (auto setup)", "Přeskočit (auto)", "Пропустить (автонастройка)"
        },
        ["onboarding.title"] = new[]
        {
            "Welcome to Lostinfog", "Vítejte v Lostinfog", "Добро пожаловать в Lostinfog"
        },

        // ── Новости и консоль (п.6, 13) ──
        ["nav.news"] = new[] { "News", "Novinky", "Новости" },
        ["nav.console"] = new[] { "Console", "Konzole", "Консоль" },
        ["news.title"] = new[] { "Project news", "Novinky projektu", "Новости проекта" },
        ["news.tag.update"] = new[] { "Update", "Aktualizace", "Обнова" },
        ["news.tag.fix"] = new[] { "Fix", "Oprava", "Фикс" },
        ["console.title"] = new[] { "Launcher and game logs", "Logy launcheru a hry", "Логи лаунчера и игры" },
        ["console.empty"] = new[]
        {
            "No log yet. Launch the game to see the output.",
            "Zatím žádný log. Spusťte hru.", "Лог пуст. Запустите игру."
        },
        ["console.copy"] = new[] { "Copy crash report", "Kopírovat crash report", "Скопировать краш-репорт" },
        ["console.copied"] = new[]
        {
            "Report copied.", "Report zkopírován.", "Отчёт скопирован."
        },
        ["console.errorShort"] = new[]
        {
            "Short summary of errors copied.", "Krátké shrnutí chyb zkopírováno.",
            "Краткая суть ошибки скопирована."
        },
        ["console.reason.ram"] = new[]
        {
            "Likely cause: not enough RAM for the game.",
            "Pravděpodobná příčina: nedostatek RAM pro hru.",
            "Вероятная причина: игре не хватило оперативной памяти."
        },
        ["console.reason.java"] = new[]
        {
            "Likely cause: incompatible or outdated Java runtime.",
            "Pravděpodobná příčina: nekompatibilní nebo zastaralá Java.",
            "Вероятная причина: несовместимая или устаревшая версия Java."
        },
        ["console.reason.mods"] = new[]
        {
            "Likely cause: a mod conflict or a broken mod.",
            "Pravděpodobná příčina: konflikt nebo poškozený mod.",
            "Вероятная причина: конфликт или повреждение мода."
        },
        ["console.reason.generic"] = new[]
        {
            "The log contains an exception; inspect the error lines below.",
            "Log obsahuje výjimku; zkontrolujte chybové řádky níže.",
            "В логе есть исключение; смотрите строки ошибок ниже."
        },
        ["console.reason.none"] = new[]
        {
            "No crash signature found in the current log.",
            "V aktuálním logu nebyla nalezena příčina pádu.",
            "В текущем логе не найдена явная причина сбоя."
        },
        ["console.reason.label"] = new[]
        {
            "Crash summary: {0}", "Shrnutí pádu: {0}", "Суть сбоя: {0}"
        },

        // ── Партия 5: обои, оптимизации, сборка, аккаунты ──
        ["custom.brightness.label"] = new[]
        {
            "Wallpaper brightness", "Jas tapety", "Яркость обоев"
        },
        ["custom.builtin.label"] = new[]
        {
            "Built-in backgrounds", "Vestavěné tapety", "Встроенные обои Lostinfog"
        },
        ["custom.video.button"] = new[]
        {
            "Choose MP4 background", "Vybrat MP4 tapetu", "Загрузить MP4-фон"
        },
        ["custom.video.title"] = new[]
        {
            "Choose a video background", "Vyberte video tapetu", "Выберите видео-фон"
        },
        ["custom.video.filter"] = new[]
        {
            "Video (*.mp4)", "Video (*.mp4)", "Видео (*.mp4)"
        },
        ["custom.video.unsupported"] = new[]
        {
            "Video playback is not available; a still frame will be used.",
            "Přehrávání videa není dostupné; použije se statický snímek.",
            "Воспроизведение видео недоступно; используется статичный кадр."
        },
        ["settings.boost.label"] = new[]
        {
            "Game boost (high priority + RAM flush)", "Game boost (vyšší priorita + úklid RAM)",
            "Игровой буст (высокий приоритет + очистка ОЗУ)"
        },
        ["settings.telemetry37.label"] = new[]
        {
            "Disable Mojang telemetry on launch", "Vypnout telemetrii Mojang při spuštění",
            "Отключать телеметрию Mojang при запуске"
        },
        ["settings.telemetry37.hint"] = new[]
        {
            "Adds JVM flags that block background analytics requests to speed up the menu.",
            "Přidá JVM parametry blokující telemetrii a zrychlí načtení menu.",
            "Добавляет JVM-флаги, блокирующие фоновые запросы аналитики — меню грузится быстрее."
        },
        ["settings.lowram.title"] = new[]
        {
            "Low free memory", "Málo volné paměti", "Мало свободной памяти"
        },
        ["settings.lowram.body"] = new[]
        {
            "Free RAM is less than the amount allocated for the game. Close heavy apps.",
            "Volná RAM je menší než paměť přidělená hře. Zavřete náročné aplikace.",
            "Свободной ОЗУ меньше, чем выделено под игру. Закройте тяжёлые программы."
        },
        ["settings.buildsync.label"] = new[]
        {
            "Server mods sync", "Synchronizace modů serveru", "Автосинхронизация модов сервера"
        },
        ["settings.buildsync.button"] = new[]
        {
            "Sync mods with manifest", "Synchronizovat mody", "Сверить моды со сборкой"
        },
        ["settings.buildsync.done"] = new[]
        {
            "Mods synced. Quarantined: {0}, restored: {1}.",
            "Mody synchronizovány. Karanténa: {0}, obnoveno: {1}.",
            "Моды синхронизированы. В карантин: {0}, восстановлено: {1}."
        },
        ["settings.buildsync.hint"] = new[]
        {
            "Extra mods are moved to quarantine_mods instead of being deleted.",
            "Nadbytečné mody se přesunou do quarantine_mods, ne smažou.",
            "Лишние моды перемещаются в quarantine_mods (не удаляются)."
        },
        ["settings.buildexport.label"] = new[]
        {
            "Build config (.zip export / import)",
            "Konfigurace sestavení (.zip export / import)",
            "Конфигурация сборки (экспорт / импорт .zip)"
        },
        ["settings.buildexport.export"] = new[]
        {
            "Export build", "Exportovat sestavení", "Экспорт сборки"
        },
        ["settings.buildexport.import"] = new[]
        {
            "Import build", "Importovat sestavení", "Импорт сборки"
        },
        ["settings.buildexport.done"] = new[]
        {
            "Build config saved: {0}", "Konfigurace uložena: {0}", "Конфигурация сохранена: {0}"
        },
        ["settings.buildexport.imported"] = new[]
        {
            "Build config imported.", "Konfigurace importována.", "Конфигурация сборки импортирована."
        },
        ["settings.changelog.label"] = new[]
        {
            "Build changelog", "Seznam změn sestavení", "Список изменений сборки"
        },
        ["settings.changelog.button"] = new[]
        {
            "What's new", "Co je nového", "Список изменений"
        },
        ["settings.shots.label"] = new[]
        {
            "Screenshots", "Snímky obrazovky", "Скриншоты"
        },
        ["settings.shots.open"] = new[]
        {
            "Open screenshot gallery", "Otevřít galerii snímků", "Открыть галерею скриншотов"
        },
        ["settings.voice.label"] = new[]
        {
            "Voice chat (Simple Voice Chat)", "Hlasový chat (Simple Voice Chat)",
            "Голосовой чат (Simple Voice Chat)"
        },
        ["settings.voice.alwaysOn"] = new[]
        {
            "Required by the server — always enabled",
            "Server vyžaduje — vždy zapnuto",
            "Обязателен для сервера — всегда включён"
        },
        ["settings.voice.hint"] = new[]
        {
            "Enabled in the modpack by default. Mic test is available in game.",
            "V modpacku zapnuto ve výchozím stavu. Test mikrofonu je ve hře.",
            "В сборке включён по умолчанию. Проверка микрофона — в игре (тест устройства)."
        },
        ["settings.importurl.label"] = new[]
        {
            "Import pack or map by link", "Import balíčku/mapy odkazem", "Импорт ресурспака или карты по ссылке"
        },
        ["settings.importurl.button"] = new[]
        {
            "Download from link", "Stáhnout z odkazu", "Скачать по ссылке"
        },
        ["settings.importurl.prompt"] = new[]
        {
            "Paste a direct HTTPS link to a .zip pack/map or GitHub Release asset:",
            "Vložte přímý HTTPS odkaz na .zip balíček/mapu nebo asset z GitHub Releases:",
            "Вставьте прямую HTTPS-ссылку на .zip ресурспак/карту или файл из GitHub Releases:"
        },
        ["settings.importurl.done"] = new[]
        {
            "Imported ({0}): {1}", "Importováno ({0}): {1}", "Импортировано ({0}): {1}"
        },
        ["settings.importurl.failed"] = new[]
        {
            "Import failed: {0}", "Import selhal: {0}", "Импорт не удался: {0}"
        },
        ["settings.cloud.label"] = new[]
        {
            "Sync settings with account", "Synchronizovat nastavení s účtem",
            "Синхронизация настроек с аккаунтом"
        },
        ["settings.cloud.hint"] = new[]
        {
            "Theme and mods sync to your profile. RAM stays local to each PC.",
            "Motiv a mody se synchronizují s profilem. RAM zůstává lokálně.",
            "Тема и моды синхронизируются с профилем. ОЗУ всегда локально для каждого ПК."
        },
        ["settings.shared.button"] = new[]
        {
            "Reuse shared resources", "Sdílet společné soubory", "Общие ресурсы (симлинки)"
        },
        ["settings.shared.hint"] = new[]
        {
            "Moves libraries and assets to a shared cache and links them back (saves disk).",
            "Přesune libraries a assets do společné cache a propojí je zpět (šetří disk).",
            "Переносит libraries и assets в общий кэш и подключает их обратно (экономит диск)."
        },
        ["settings.shared.working"] = new[]
        {
            "Moving shared resources...", "Přesouvám společné soubory...", "Переношу общие ресурсы…"
        },
        ["settings.shared.done"] = new[]
        {
            "Shared linked: {0}.", "Sdíleno: {0}.", "Подключено через ссылку: {0}."
        },
        ["settings.shared.none"] = new[]
        {
            "Nothing to share (already linked or missing).",
            "Není co sdílet (již propojeno nebo chybí).",
            "Нечего расшаривать (уже подключено или папок нет)."
        },
        ["settings.shared.failed"] = new[]
        {
            "Shared resources failed: {0}", "Chyba sdílení: {0}", "Ошибка общих ресурсов: {0}"
        },
        ["settings.streamer.label"] = new[]
        {
            "Streamer mode (hide personal data)", "Streamer režim (skrýt osobní údaje)",
            "Режим стримера (скрыть личные данные)"
        },
        ["settings.streamer.hint"] = new[]
        {
            "Hides nickname/e-mail, server IP and folder paths on screen.",
            "Skryje přezdívku/e-mail, IP serveru a cesty ke složkám.",
            "Скрывает логин/почту, IP сервера и имена папок на экране."
        },
        ["settings.streamer.on"] = new[]
        {
            "Streamer mode enabled", "Streamer režim zapnut", "Режим стримера включён"
        },
        ["settings.discordrpc.label"] = new[]
        {
            "Discord Rich Presence", "Discord Rich Presence", "Статус в Discord (Rich Presence)"
        },
        ["settings.discordrpc.hint"] = new[]
        {
            "Shows \"Playing Lostinfog\" with nickname and session timer in your Discord profile.",
            "Zobrazí \"Hraje Lostinfog\" s přezdívkou a časovačem.",
            "Показывает «Играет в Lostinfog» с ником и таймером сессии в профиле Discord."
        },
        ["skin.title"] = new[]
        {
            "Your character", "Vaše postava", "Ваш персонаж"
        },
        ["skin.hint"] = new[]
        {
            "Drag to rotate • Enter nickname to load your skin",
            "Tažením otáčejte • Zadejte přezdívku pro načtení skinu",
            "Тяните мышью для вращения • Введите ник, чтобы подгрузить скин"
        },
        ["update.available"] = new[]
        {
            "Update {0} available — downloading…", "Dostupná aktualizace {0} — stahuji…",
            "Доступно обновление {0} — скачиваю…"
        },
        ["update.applied"] = new[]
        {
            "Update downloaded. Restarting…", "Aktualizace stažena. Restartuji…",
            "Обновление скачано. Перезапуск…"
        },
        ["update.failed"] = new[]
        {
            "Update check failed.", "Kontrola aktualizací selhala.", "Не удалось проверить обновление."
        },
        ["gallery.title"] = new[]
        {
            "Screenshots — Lostinfog", "Snímky — Lostinfog", "Скриншоты — Lostinfog"
        },
        ["gallery.empty"] = new[]
        {
            "No screenshots yet. Press F2 in game to capture.",
            "Zatím žádné snímky. Ve hře stiskněte F2.",
            "Скриншотов пока нет. В игре нажмите F2."
        },
        ["gallery.copy"] = new[]
        {
            "Copy to clipboard", "Kopírovat do schránky", "Скопировать в буфер"
        },
        ["gallery.copied"] = new[]
        {
            "Image copied to clipboard.", "Obrázek zkopírován.", "Картинка скопирована в буфер."
        },
        ["gallery.open"] = new[]
        {
            "Open file", "Otevřít soubor", "Открыть файл"
        },
        ["gallery.count"] = new[]
        {
            "{0} screenshot(s)", "{0} snímků", "Скриншотов: {0}"
        },
        ["status.export.processing"] = new[]
        {
            "Saving build config…", "Ukládám konfiguraci…", "Сохраняю конфигурацию сборки…"
        },
        ["status.import.processing"] = new[]
        {
            "Importing…", "Importuji…", "Импортирую…"
        },
        ["discordrpc.ingame"] = new[]
        {
            "Playing on the server", "Hraje na serveru", "Играет на сервере"
        },
        ["discordrpc.menu"] = new[]
        {
            "In the launcher", "V launcheru", "В лаунчере"
        },
        ["discordrpc.server"] = new[]
        {
            "Lostinfog", "Lostinfog", "Lostinfog"
        },
        ["discordrpc.hidden"] = new[]
        {
            "Hidden", "Skryto", "Скрыто"
        },
    };
}
