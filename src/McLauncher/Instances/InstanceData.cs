using System.Text.Json.Serialization;
using McLauncher.Mods;

namespace McLauncher.Instances;

public class InstanceData
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public Uri? Icon { get; set; }

    [JsonPropertyName("game-version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("Loader")]
    public string loader { get; set; } = string.Empty;

    [JsonPropertyName("mods")]
    public ModData[] Mods { get; set; } = [];

    [JsonIgnore]
    public string? GameDirectory { get; set; }
}