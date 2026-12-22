using System.Text.Json;

namespace McLauncher.Localization;

public record Header(string Version, string Author, string Language, string Description);
public record Pack(Header Header, Dictionary<string, string> Strings);

public sealed class Translations
{
    readonly Dictionary<string, Pack> packs = new(StringComparer.OrdinalIgnoreCase);
    readonly Pack english;
    public string Language { get; private set; }
    public IEnumerable<Header> Languages => packs.Values.Select(p => p.Header);

    public Translations(string folder, string language, string externalFolder)
    {
        english = Read(Path.Combine(folder, "en-US.json"));
        packs.Add("en-US", english);
        if (Directory.Exists(externalFolder) && Path.GetFullPath(folder) != externalFolder)
            LoadPacks(externalFolder);
        LoadPacks(folder);
        Language = packs.ContainsKey(language) ? language : "en-US";
    }

    void LoadPacks(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order())
        {
            if (Path.GetFileName(file) == "en-US.json") continue;
            try
            {
                var pack = Read(file);
                packs.TryAdd(pack.Header.Language, pack);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Console.Error.WriteLine($"{file}: {ex.Message}");
            }
        }
    }

    static Pack Read(string file)
    {
        var pack = JsonSerializer.Deserialize<Pack>(File.ReadAllText(file), JsonSerializerOptions.Web);
        if (pack?.Header is not { Language.Length: > 0, Author.Length: > 0,
            Description.Length: > 0, Version.Length: > 0 } || pack.Strings is null)
            throw new JsonException("Invalid language file");
        return pack;
    }

    public void Select(string language)
    {
        if (packs.ContainsKey(language)) Language = language;
    }

    public string this[string key] => packs[Language].Strings.GetValueOrDefault(key)
        ?? english.Strings.GetValueOrDefault(key) ?? key;
}
