using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ProjectLauncher.Services;

/// <summary>Ресурспак (текстурпак) клиента: имя файла/папки, описание, иконка и состояние.</summary>
internal sealed class ResourcePack
{
    public ResourcePack(string name, string displayName, string description, bool enabled, Bitmap? icon)
    {
        Name = name;
        DisplayName = displayName;
        Description = description;
        Enabled = enabled;
        Icon = icon;
    }

    /// <summary>Имя папки или zip-файла в resourcepacks (используется в options.txt).</summary>
    public string Name { get; }

    public string DisplayName { get; }

    public string Description { get; }

    public bool Enabled { get; }

    /// <summary>Иконка pack.png (32×32) или null, если её нет. Владелец — вызывающий код.</summary>
    public Bitmap? Icon { get; }
}

/// <summary>
/// Управление текстурпаками/ресурспаками в изолированной папке клиента:
/// просмотр, добавление, удаление и включение/выключение без ручного входа в игру.
/// </summary>
internal static class ResourcePackService
{
    public static string DirectoryFor(string gameDirectory) =>
        Path.Combine(gameDirectory, "resourcepacks");

    /// <summary>Список установленных ресурспаков с описанием, иконкой и признаком включения.</summary>
    public static IReadOnlyList<ResourcePack> List(string gameDirectory)
    {
        var directory = DirectoryFor(gameDirectory);
        Directory.CreateDirectory(directory);
        var enabled = EnabledNames(gameDirectory);
        var packs = new List<ResourcePack>();

        foreach (var folder in Directory.EnumerateDirectories(directory))
        {
            var name = Path.GetFileName(folder);
            packs.Add(Read(name, folder, null, enabled.Contains(name)));
        }
        foreach (var archive in Directory.EnumerateFiles(directory, "*.zip"))
        {
            var name = Path.GetFileName(archive);
            packs.Add(Read(name, null, archive, enabled.Contains(name)));
        }

        return packs.OrderBy(pack => pack.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Копирует zip-архив ресурспака в папку клиента и возвращает его имя.</summary>
    public static string Import(string gameDirectory, string zipPath)
    {
        var directory = DirectoryFor(gameDirectory);
        Directory.CreateDirectory(directory);
        var name = Path.GetFileName(zipPath);
        var destination = Path.Combine(directory, name);
        File.Copy(zipPath, destination, overwrite: true);
        return name;
    }

    /// <summary>Удаляет ресурспак из папки клиента и убирает его из активных.</summary>
    public static void Remove(string gameDirectory, ResourcePack pack)
    {
        var directory = DirectoryFor(gameDirectory);
        var folder = Path.Combine(directory, pack.Name);
        var archive = Path.Combine(directory, pack.Name);
        if (Directory.Exists(folder))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                    File.SetAttributes(file, FileAttributes.Normal);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Атрибуты «только чтение» не критичны — попробуем удалить как есть.
            }
            Directory.Delete(folder, recursive: true);
        }
        else if (File.Exists(archive))
        {
            File.SetAttributes(archive, FileAttributes.Normal);
            File.Delete(archive);
        }
    }

    /// <summary>Записывает список включённых ресурспаков в options.txt (порядок = приоритет).</summary>
    public static void SetEnabled(string gameDirectory, IEnumerable<string> names)
    {
        var identifiers = new List<string> { "vanilla" };
        identifiers.AddRange(names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => "file/" + name));

        var options = GameOptions.Load(gameDirectory);
        options.Set("resourcePacks", JsonSerializer.Serialize(identifiers));
        options.Set("incompatibleResourcePacks", "[]");
        options.SetBool("hideServerAddress", true);
        options.Save();
    }

    /// <summary>Читает из options.txt имена активных ресурспаков (без «vanilla»).</summary>
    public static HashSet<string> EnabledNames(string gameDirectory)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var raw = GameOptions.Load(gameDirectory).Get("resourcePacks");
        if (string.IsNullOrWhiteSpace(raw))
            return result;
        try
        {
            using var document = JsonDocument.Parse(raw);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return result;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var value = element.GetString();
                if (value is null || !value.StartsWith("file/", StringComparison.OrdinalIgnoreCase))
                    continue;
                result.Add(value["file/".Length..]);
            }
        }
        catch (JsonException)
        {
            // Некорректный список — считаем, что активных паков нет.
        }
        return result;
    }

    private static ResourcePack Read(string name, string? folder, string? archive, bool enabled)
    {
        var description = "";
        Bitmap? icon = null;
        try
        {
            var meta = ReadEntry(folder, archive, "pack.mcmeta");
            if (meta is not null)
                description = ParseDescription(Encoding.UTF8.GetString(meta));
            var iconBytes = ReadEntry(folder, archive, "pack.png");
            if (iconBytes is not null)
            {
                icon = CreateIcon(iconBytes, InterpolationMode.HighQualityBicubic);
            }
            else
            {
                // Нет pack.png — показываем образец текстуры самого пака (блок/предмет).
                var textureBytes = ReadFirstTexture(folder, archive);
                if (textureBytes is not null)
                    icon = CreateIcon(textureBytes, InterpolationMode.NearestNeighbor);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or InvalidDataException or ArgumentException)
        {
            // Пак может быть повреждён — покажем его без описания/иконки.
        }

        return new ResourcePack(name, Path.GetFileNameWithoutExtension(name), description, enabled, icon);
    }

    private static byte[]? ReadEntry(string? folder, string? archive, string entryName)
    {
        if (folder is not null)
        {
            var path = Path.Combine(folder, entryName);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        if (archive is null || !File.Exists(archive))
            return null;

        using var zip = ZipFile.OpenRead(archive);
        var entry = zip.Entries.FirstOrDefault(candidate =>
            string.Equals(candidate.FullName, entryName, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
            return null;
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string ParseDescription(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("pack", out var pack) ||
                !pack.TryGetProperty("description", out var description))
                return "";
            return description.ValueKind switch
            {
                JsonValueKind.String => description.GetString() ?? "",
                JsonValueKind.Object when description.TryGetProperty("text", out var text) =>
                    text.GetString() ?? "",
                _ => ""
            };
        }
        catch (JsonException)
        {
            return "";
        }
    }

    private static byte[]? ReadFirstTexture(string? folder, string? archive)
    {
        // Образец текстуры пака: любая текстура блока/предмета, если pack.png отсутствует.
        static bool Matches(string name)
        {
            var normalized = name.Replace('\\', '/');
            return (normalized.Contains("/textures/block/", StringComparison.OrdinalIgnoreCase) ||
                    normalized.Contains("/textures/item/", StringComparison.OrdinalIgnoreCase)) &&
                   normalized.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        }

        if (folder is not null)
        {
            var assets = Path.Combine(folder, "assets");
            if (!Directory.Exists(assets))
                return null;
            var candidate = Directory.EnumerateFiles(assets, "*.png", SearchOption.AllDirectories)
                .Where(Matches)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return candidate is null ? null : File.ReadAllBytes(candidate);
        }

        if (archive is null || !File.Exists(archive))
            return null;
        using var zip = ZipFile.OpenRead(archive);
        var entry = zip.Entries
            .Where(candidate => Matches(candidate.FullName))
            .OrderBy(candidate => candidate.FullName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (entry is null)
            return null;
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static Bitmap? CreateIcon(byte[] bytes, InterpolationMode interpolation)
    {
        using var stream = new MemoryStream(bytes);
        using var decoded = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        const int size = 32;
        var icon = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(icon);
        graphics.InterpolationMode = interpolation;
        // Пиксельные текстуры масштабируем без сглаживания, чтобы рисунок оставался чётким.
        graphics.PixelOffsetMode = interpolation == InterpolationMode.NearestNeighbor
            ? PixelOffsetMode.Half
            : PixelOffsetMode.HighQuality;
        graphics.DrawImage(decoded, new Rectangle(0, 0, size, size));
        return icon;
    }
}
