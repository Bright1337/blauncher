using System.Text.Json.Serialization;

namespace McLauncher.ModDex;

public class ModPack
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("logo_url")]
    public Uri? LogoUrl { get; set; }

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";

    [JsonPropertyName("downloads_count")]
    public long DownloadsCount { get; set; }

    [JsonPropertyName("minecraft_versions")]
    public List<string> MinecraftVersions { get; set; } = new();
}

public class ApiResponse<T>
{
    [JsonPropertyName("data")]
    public List<T> Data { get; set; } = new();

    [JsonPropertyName("links")]
    public ApiLinks? Links { get; set; }
}

public class ApiLinks
{
    [JsonPropertyName("next")]
    public string? Next { get; set; }
}

public record ModPackPage(List<ModPack> ModPacks, bool HasNext);