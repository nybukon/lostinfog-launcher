namespace ProjectLauncher.Services;

/// <summary>
/// Чтение и запись game/options.txt с сохранением всех остальных ключей игры.
/// Позволяет лаунчеру менять окно, графику и ресурспаки, не затирая прогресс и привязки игрока.
/// </summary>
internal sealed class GameOptions
{
    private readonly string _file;
    private readonly List<KeyValuePair<string, string>> _entries = new();
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

    private GameOptions(string file) => _file = file;

    /// <summary>Загружает options.txt игровой папки (если файла нет — пустой набор).</summary>
    public static GameOptions Load(string gameDirectory)
    {
        var file = Path.Combine(gameDirectory, "options.txt");
        var options = new GameOptions(file);
        try
        {
            if (!File.Exists(file))
                return options;
            foreach (var line in File.ReadLines(file))
            {
                var index = line.IndexOf(':');
                if (index <= 0)
                    continue;
                options.Put(line[..index], line[(index + 1)..]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Повреждённый/недоступный файл — работаем с тем, что успели прочитать.
        }
        return options;
    }

    public string? Get(string key) => _index.TryGetValue(key, out var index) ? _entries[index].Value : null;

    public bool GetBool(string key, bool fallback) =>
        Get(key) is "true" ? true : Get(key) is "false" ? false : fallback;

    public int GetInt(string key, int fallback) =>
        int.TryParse(Get(key), out var value) ? value : fallback;

    public void Set(string key, string value) => Put(key, value);

    public void SetBool(string key, bool value) => Put(key, value ? "true" : "false");

    public void SetInt(string key, int value) => Put(key, value.ToString());

    /// <summary>Устанавливает сразу несколько значений (для пресетов графики).</summary>
    public void SetAll(IReadOnlyDictionary<string, string> values)
    {
        foreach (var pair in values)
            Put(pair.Key, pair.Value);
    }

    private void Put(string key, string value)
    {
        if (_index.TryGetValue(key, out var index))
            _entries[index] = new KeyValuePair<string, string>(key, value);
        else
        {
            _index[key] = _entries.Count;
            _entries.Add(new KeyValuePair<string, string>(key, value));
        }
    }

    /// <summary>Копирует текущий options.txt в options.txt.bak перед изменением (п.33).</summary>
    public void Backup()
    {
        try
        {
            if (File.Exists(_file))
                File.Copy(_file, _file + ".bak", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Бэкап не критичен: правку настроек всё равно выполняем.
        }
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(_file);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllLines(_file, _entries.Select(entry => $"{entry.Key}:{entry.Value}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Настройки окна/графики не критичны для запуска игры.
        }
    }
}
