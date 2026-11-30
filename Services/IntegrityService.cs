using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>
/// Контроль целостности сборки: белый список модов, проверка на посторонние jar,
/// отпечаток состава сборки (идёт в сессионный токен) и хеш kriticheskikh файлов лаунчера.
/// </summary>
internal static class IntegrityService
{
    /// <summary>Допустимые моды клиентской сборки (имя файла -> ожидаемый SHA-256, пусто = не проверяем содержимое).</summary>
    private static readonly IReadOnlyDictionary<string, string> AllowedMods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["abandoned_structures-1.4.0-forge-1.20.1.jar"] = "",
        ["AdvanceArmy-1.20.1-1.0-beta.jar"] = "",
        ["AI-Improvements-1.20-0.5.2.jar"] = "",
        ["architectury-9.2.14-forge.jar"] = "",
        ["auth-1.0.0.jar"] = "",
        ["berezka_api-1.2.9.4-forge-1.20.1.jar"] = "",
        ["BiomesOPlenty-forge-1.20.1-19.0.0.96.jar"] = "",
        ["BN-Blood-Particles-1.20.1-2.0.0.jar"] = "",
        ["car-forge-1.20.1-1.0.42.jar"] = "",
        ["cloth-config-11.1.136-forge.jar"] = "",
        ["Clumps-forge-1.20.1-12.0.0.4.jar"] = "",
        ["collective-1.20.1-8.25.jar"] = "",
        ["comforts-forge-6.4.0+1.20.1.jar"] = "",
        ["CommandSoldiers-1.0.0.jar"] = "",
        ["coroutil-forge-1.20.1-1.3.7.jar"] = "",
        ["corpse-forge-1.20.1-1.0.23.jar"] = "",
        ["CreativeCore_FORGE_v2.12.38_mc1.20.1.jar"] = "",
        ["curios-forge-5.14.1+1.20.1.jar"] = "",
        ["CustomSkinLoader_Universal-15.0.1.jar"] = "",
        ["dawnoftimebuilder-forge-1.20.1-1.5.52.jar"] = "",
        ["decorative_blocks-forge-1.20.1-4.1.3.jar"] = "",
        ["DustyDecorations_1.20.1Forge_V1.13.jar"] = "",
        ["embeddium-0.3.31+mc1.20.1.jar"] = "",
        ["EnhancedVisuals_FORGE_v1.8.29_mc1.20.1.jar"] = "",
        ["entityculling-forge-1.10.2-mc1.20.1.jar"] = "",
        ["Explorify v1.6.5.mod.jar"] = "",
        ["Explosion-Overhaul-0.2.3.0-forge-.jar"] = "",
        ["exposure-forge-1.20.1-1.9.21.jar"] = "",
        ["fallingleaves-1.20.1-2.1.2.jar"] = "",
        ["ferritecore-6.0.1-forge.jar"] = "",
        ["firstaid-1.20.1-1.1.jar"] = "",
        ["ftb-library-forge-2001.2.13.jar"] = "",
        ["ftb-teams-forge-2001.3.2.jar"] = "",
        ["fusion-1.3.5-forge-mc1.20.1.jar"] = "",
        ["geckolib-forge-1.20.1-4.8.3.jar"] = "",
        ["GlitchCore-forge-1.20.1-0.0.1.1.jar"] = "",
        ["hardcoretruedarkness-4.0.0.jar"] = "",
        ["incapacitated-1.20.1-1.4.4.2.jar"] = "",
        ["jei-1.20.1-forge-15.20.0.132.jar"] = "",
        ["JustEnoughResources-1.20.1-1.4.0.247.jar"] = "",
        ["Kiwi-1.20.1-Forge-11.10.2.jar"] = "",
        ["kotlinforforge-4.12.0-all.jar"] = "",
        ["KryptonReforged-0.2.3.jar"] = "",
        ["Ksyxis-1.4.3.jar"] = "",
        ["lightmanscurrency-1.20.1-2.3.0.4g.jar"] = "",
        ["lostcities-1.20-7.4.13.jar"] = "",
        ["mcw-bridges-3.1.2-mc1.20.1forge.jar"] = "",
        ["military_armor_mod-1.9forge-1.20.1.jar"] = "",
        ["modernfix-forge-5.27.50+mc1.20.1.jar"] = "",
        ["MouseTweaks-forge-mc1.20.1-2.25.1.jar"] = "",
        ["naturalist-5.0pre5+forge-1.20.1.jar"] = "",
        ["noisium-forge-2.3.0+mc1.20-1.20.1.jar"] = "",
        ["Nyctophobia_1.6_(FORGE)_for_1.20+.jar"] = "",
        ["ParCool-1.20.1-3.4.3.3.jar"] = "",
        ["PassableFoliage-1.20.1-forge-8.2.1.jar"] = "",
        ["PresenceFootsteps-1.20.1-1.9.1-beta.1.jar"] = "",
        ["projectlauncher-menu-1.0.0.jar"] = "",
        ["Resourcify (1.20.1-forge)-1.8.3.jar"] = "",
        ["screenshot-to-clipboard-1.0.9-forge.jar"] = "",
        ["SAFX-1.20.1-1.1-beta.jar"] = "",
        ["saturn-mc1.20.1-0.1.3.jar"] = "",
        ["SereneSeasons-forge-1.20.1-9.1.0.2.jar"] = "",
        ["sound-physics-remastered-forge-1.20.1-1.5.1.jar"] = "",
        ["superbwarfare-0.8.9-final-mc1.20.1-6effe4385-all.jar"] = "",
        ["tacz-1.20.1-1.1.8-hotfix.jar"] = "",
        ["takesapillage-1.0.3-1.20.1.jar"] = "",
        ["TerraBlender-forge-1.20.1-3.0.1.10.jar"] = "",
        ["tlc_forge-1.0.3-R-1.20.X.jar"] = "",
        ["tnts_zombie_apocalypse-1.20.1-1.0.0.0.jar"] = "",
        ["ToughAsNails-forge-1.20.1-9.2.0.171.jar"] = "",
        ["treeharvester-1.20.1-9.1.jar"] = "",
        ["visceral-1.20.1-forge-1.1.0.jar"] = "",
        ["voicechat-forge-1.20.1-2.6.20.jar"] = "",
        ["walljump-connector-1.20.1-1.4.4.jar"] = "",
        ["WarMacineLib-1.20.1-1.0-beta.jar"] = "",
        ["xaerominimap-forge-1.20.1-26.1.0.jar"] = "",
        ["xaeroworldmap-forge-1.20.1-1.41.2.jar"] = "",
        ["yet_another_config_lib_v3-3.6.6+1.20.1-forge.jar"] = "",
        ["zombieawareness-1.20.1-1.13.1.jar"] = "",
        ["[1.20.1] SecurityCraft v1.10.1.jar"] = "",
    };

    public static int AllowedModCount => AllowedMods.Count;

    /// <summary>Имена разрешённых модов сборки (для синхронизации папки mods — п.41).</summary>
    public static IReadOnlyCollection<string> AllowedModNames => AllowedMods.Keys.ToArray();

    /// <summary>Проверяет папку модов на посторонние/отсутствующие файлы. Список проблем.</summary>
    public static IReadOnlyList<string> AuditMods(string modsDirectory)
    {
        var problems = new List<string>();
        if (!Directory.Exists(modsDirectory))
        {
            problems.Add("Папка модов отсутствует.");
            return problems;
        }

        var actual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(modsDirectory, "*.jar", SearchOption.TopDirectoryOnly))
        {
            actual.Add(Path.GetFileName(file)!);
        }

        foreach (var name in actual)
        {
            if (!AllowedMods.ContainsKey(name))
                problems.Add($"Посторонний мод: {name}");
        }

        foreach (var expected in AllowedMods.Keys)
        {
            if (!actual.Contains(expected))
                problems.Add($"Отсутствует обязательный мод: {expected}");
        }

        return problems;
    }

    /// <summary>SHA-256 отпечаток состава модов (имя + хеш файла). Идёт в сессионный токен.</summary>
    public static string ComputeBuildHash(string modsDirectory) =>
        MinecraftService.ComputeBuildHash(modsDirectory);

    /// <summary>Хеш файла лаунчера/критической библиотеки для отчёта о целостности.</summary>
    public static string Sha256File(string path)
    {
        try
        {
            if (!File.Exists(path))
                return "missing";
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch
        {
            return "unreadable";
        }
    }

    /// <summary>Хеш HWID для отчёта (само отпечаток железа в сеть не уходит открытым текстом).</summary>
    public static string HwIdHash => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(ClientIdentity.Hwid))).ToLowerInvariant();
}

internal sealed class ModAuditRecord
{
    public string[] Problems { get; set; } = Array.Empty<string>();
    public int ModCount { get; set; }
    public string BuildHash { get; set; } = "";
}
