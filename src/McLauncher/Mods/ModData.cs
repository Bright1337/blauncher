using System.Text.Json.Serialization;

namespace McLauncher.Mods;

public class ModData
{
    [JsonPropertyName("name")]
    public string Name { get; set; }
}