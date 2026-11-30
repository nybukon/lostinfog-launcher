namespace ProjectLauncher.Services;

/// <summary>Готовый набор настроек графики под производительность ПК.</summary>
internal sealed record GraphicsPreset(
    string Id,
    string Name,
    string Description,
    IReadOnlyDictionary<string, string> Values);

/// <summary>
/// Пресеты графики «под FPS»: меняют дальность прорисовки, частицы, сглаживание и т.п.
/// Значения пишутся в options.txt игры, поэтому применяются без входа в игровое меню.
/// </summary>
internal static class GraphicsPresets
{
    public static readonly IReadOnlyList<GraphicsPreset> All = new[]
    {
        new GraphicsPreset("fps", "Максимум FPS",
            "Слабые ПК: минимальная дальность, без сглаживания и теней.", new Dictionary<string, string>
            {
                ["graphicsMode"] = "0",
                ["renderDistance"] = "6",
                ["simulationDistance"] = "5",
                ["entityDistanceScaling"] = "0.5",
                ["particles"] = "2",
                ["ao"] = "false",
                ["entityShadows"] = "false",
                ["renderClouds"] = "\"false\"",
                ["biomeBlendRadius"] = "0",
                ["mipmapLevels"] = "0",
                ["maxFps"] = "260",
                ["enableVsync"] = "false",
                ["prioritizeChunkUpdates"] = "1"
            }),
        new GraphicsPreset("balanced", "Сбалансированный",
            "Оптимально для большинства: приятная картинка и стабильный FPS.", new Dictionary<string, string>
            {
                ["graphicsMode"] = "1",
                ["renderDistance"] = "8",
                ["simulationDistance"] = "6",
                ["entityDistanceScaling"] = "1.0",
                ["particles"] = "1",
                ["ao"] = "true",
                ["entityShadows"] = "true",
                ["renderClouds"] = "\"true\"",
                ["biomeBlendRadius"] = "2",
                ["mipmapLevels"] = "4",
                ["maxFps"] = "120",
                ["enableVsync"] = "true",
                ["prioritizeChunkUpdates"] = "0"
            }),
        new GraphicsPreset("quality", "Качество",
            "Мощные ПК: дальняя прорисовка, все частицы и красивые облака.", new Dictionary<string, string>
            {
                ["graphicsMode"] = "2",
                ["renderDistance"] = "12",
                ["simulationDistance"] = "8",
                ["entityDistanceScaling"] = "1.0",
                ["particles"] = "0",
                ["ao"] = "true",
                ["entityShadows"] = "true",
                ["renderClouds"] = "\"true\"",
                ["biomeBlendRadius"] = "5",
                ["mipmapLevels"] = "4",
                ["maxFps"] = "120",
                ["enableVsync"] = "true",
                ["prioritizeChunkUpdates"] = "0"
            })
    };

    public static GraphicsPreset ById(string? id) =>
        All.FirstOrDefault(preset => string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? All[1];

    /// <summary>Применяет пресет к options.txt указанной игровой папки.</summary>
    public static void Apply(string gameDirectory, GraphicsPreset preset)
    {
        var options = GameOptions.Load(gameDirectory);
        options.Backup(); // options.txt.bak перед заменой (п.33).
        options.SetAll(preset.Values);
        options.Save();
    }

    /// <summary>Определяет пресет по текущим настройкам графики (для подсветки активного).</summary>
    public static string? Detect(string gameDirectory)
    {
        var options = GameOptions.Load(gameDirectory);
        var graphics = options.GetInt("graphicsMode", 1);
        var distance = options.GetInt("renderDistance", 8);
        if (graphics == 0 && distance <= 8)
            return "fps";
        if (graphics == 2 && distance >= 12)
            return "quality";
        return "balanced";
    }
}
