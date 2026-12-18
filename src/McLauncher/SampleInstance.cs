namespace McLauncher;

public record SampleInstance(string Name, string Version, string Theme)
{
    public static readonly SampleInstance[] Recent =
    [
        new("Evergreen", "Fabric · 1.21.1", "forest"),
        new("Sunset Valley", "Vanilla · 1.21.4", "sunset"),
        new("Amethyst", "NeoForge · 1.21.1", "dusk")
    ];
}
