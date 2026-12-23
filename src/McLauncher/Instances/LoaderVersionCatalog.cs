using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace McLauncher.Instances;

public enum InstanceLoader
{
    Forge,
    NeoForge,
    Fabric,
    Quilt,
    Vanilla
}

public static class InstanceLoaderIdentifier
{
    private static readonly (string Prefix, InstanceLoader Loader)[] LoaderPrefixes =
    [
        ("forge-", InstanceLoader.Forge),
        ("neoforge-", InstanceLoader.NeoForge),
        ("fabric-", InstanceLoader.Fabric),
        ("quilt-", InstanceLoader.Quilt)
    ];

    public static string Create(InstanceLoader loader, string version) => loader switch
    {
        InstanceLoader.Forge => $"forge-{RequireVersion(version)}",
        InstanceLoader.NeoForge => $"neoforge-{RequireVersion(version)}",
        InstanceLoader.Fabric => $"fabric-{RequireVersion(version)}",
        InstanceLoader.Quilt => $"quilt-{RequireVersion(version)}",
        InstanceLoader.Vanilla => "vanilla",
        _ => throw new ArgumentOutOfRangeException(nameof(loader), loader, null)
    };

    public static bool TryParse(string? identifier, out InstanceLoader loader, out string version)
    {
        loader = default;
        version = string.Empty;
        if (string.Equals(identifier, "vanilla", StringComparison.OrdinalIgnoreCase))
        {
            loader = InstanceLoader.Vanilla;
            return true;
        }

        foreach (var (prefix, parsedLoader) in LoaderPrefixes)
        {
            if (identifier?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) != true) continue;
            var parsedVersion = identifier[prefix.Length..];
            if (string.IsNullOrWhiteSpace(parsedVersion)) return false;

            loader = parsedLoader;
            version = parsedVersion;
            return true;
        }

        return false;
    }

    private static string RequireVersion(string version) =>
        !string.IsNullOrWhiteSpace(version)
            ? version
            : throw new ArgumentException("A loader version is required.", nameof(version));
}

public static class OfflinePlayerName
{
    public static bool IsValid(string? playerName) => playerName is { Length: >= 3 and <= 16 }
        && playerName.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');
}

public static class MinecraftJavaVersion
{
    public static int RequiredMajor(string gameVersion)
    {
        var match = Regex.Match(gameVersion, @"^(?:1\.)?(?<major>\d+)(?:\.(?<minor>\d+))?");
        if (!match.Success || !int.TryParse(match.Groups["major"].Value, out var major))
        {
            throw new InvalidDataException($"Minecraft version '{gameVersion}' is not recognized.");
        }

        if (gameVersion.StartsWith("1.", StringComparison.Ordinal))
        {
            var minorVersion = int.TryParse(match.Groups["minor"].Value, out var parsedMinor)
                ? parsedMinor
                : 0;
            return major switch
            {
                < 17 => 8,
                17 => 16,
                18 or 19 => 17,
                20 when minorVersion < 5 => 17,
                20 => 21,
                _ => 21
            };
        }

        return major >= 26 ? 25 : 21;
    }
}

public sealed record MinecraftLoaderVersion(string MinecraftVersion, IReadOnlyList<string> LoaderVersions);

public interface ILoaderVersionCatalog
{
    Task<IReadOnlyList<MinecraftLoaderVersion>> GetMinecraftVersionsAsync(
        InstanceLoader loader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetLoaderVersionsAsync(
        InstanceLoader loader,
        string minecraftVersion,
        CancellationToken cancellationToken = default);
}

public sealed class LoaderVersionCatalog(HttpClient httpClient) : ILoaderVersionCatalog
{
    public const string NeoForgeMetadataUrl = "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml";
    public const string NeoForgeLegacyMetadataUrl = "https://maven.neoforged.net/releases/net/neoforged/forge/maven-metadata.xml";
    public const string FabricGameVersionsUrl = "https://meta.fabricmc.net/v2/versions/game";
    public const string FabricLoaderVersionsUrl = "https://meta.fabricmc.net/v2/versions/loader/";
    public const string QuiltGameVersionsUrl = "https://meta.quiltmc.org/v3/versions/game";
    public const string QuiltLoaderVersionsUrl = "https://meta.quiltmc.org/v3/versions/loader/";
    public const string VanillaVersionsUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    private static readonly Regex NeoForgeLegacyVersionPattern = new(
        @"^(?<minecraft>1\.\d+(?:\.\d+)?)-(?<loader>.+)$", RegexOptions.CultureInvariant);

    public async Task<IReadOnlyList<MinecraftLoaderVersion>> GetMinecraftVersionsAsync(
        InstanceLoader loader,
        CancellationToken cancellationToken = default)
    {
        return loader switch
        {
            InstanceLoader.NeoForge => await GetNeoForgeVersionsAsync(cancellationToken),
            InstanceLoader.Fabric => await GetMetaMinecraftVersionsAsync(
                FabricGameVersionsUrl, cancellationToken),
            InstanceLoader.Quilt => await GetMetaMinecraftVersionsAsync(
                QuiltGameVersionsUrl, cancellationToken),
            InstanceLoader.Vanilla => await GetVanillaVersionsAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(loader), loader, "Forge versions use the Forge catalog.")
        };
    }

    public async Task<IReadOnlyList<string>> GetLoaderVersionsAsync(
        InstanceLoader loader,
        string minecraftVersion,
        CancellationToken cancellationToken = default)
    {
        var url = loader switch
        {
            InstanceLoader.Fabric => FabricLoaderVersionsUrl,
            InstanceLoader.Quilt => QuiltLoaderVersionsUrl,
            _ => throw new ArgumentOutOfRangeException(nameof(loader), loader,
                "Only Fabric and Quilt load versions per Minecraft version.")
        };

        var encodedVersion = Uri.EscapeDataString(minecraftVersion);
        var json = await httpClient.GetStringAsync(url + encodedVersion, cancellationToken);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{loader} loader metadata did not contain a version list.");
        }

        var versions = new List<string>();
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            if (!entry.TryGetProperty("loader", out var loaderElement)
                || !loaderElement.TryGetProperty("version", out var versionElement)
                || versionElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var version = versionElement.GetString();
            if (!string.IsNullOrWhiteSpace(version) && !versions.Contains(version, StringComparer.Ordinal))
            {
                versions.Add(version);
            }
        }

        return versions;
    }

    private async Task<IReadOnlyList<MinecraftLoaderVersion>> GetNeoForgeVersionsAsync(
        CancellationToken cancellationToken)
    {
        var newArtifactTask = httpClient.GetStringAsync(NeoForgeMetadataUrl, cancellationToken);
        var legacyArtifactTask = httpClient.GetStringAsync(NeoForgeLegacyMetadataUrl, cancellationToken);
        await Task.WhenAll(newArtifactTask, legacyArtifactTask);

        var groupedVersions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        AddNeoForgeVersions(XDocument.Parse(await newArtifactTask), groupedVersions, legacy: false);
        AddNeoForgeVersions(XDocument.Parse(await legacyArtifactTask), groupedVersions, legacy: true);
        if (groupedVersions.Count == 0)
        {
            throw new InvalidDataException("NeoForge metadata contained no supported builds.");
        }

        return groupedVersions
            .OrderByDescending(entry => entry.Key, Comparer<string>.Create(CompareVersions))
            .Select(entry => new MinecraftLoaderVersion(entry.Key,
                entry.Value.OrderByDescending(version => version, Comparer<string>.Create(CompareVersions)).ToArray()))
            .ToArray();
    }

    private static void AddNeoForgeVersions(
        XDocument metadata,
        IDictionary<string, List<string>> groupedVersions,
        bool legacy)
    {
        foreach (var versionElement in metadata.Descendants().Where(element => element.Name.LocalName == "version"))
        {
            var version = versionElement.Value.Trim();
            string minecraftVersion;
            string loaderVersion;
            if (legacy)
            {
                var match = NeoForgeLegacyVersionPattern.Match(version);
                if (!match.Success) continue;
                minecraftVersion = match.Groups["minecraft"].Value;
                loaderVersion = version;
            }
            else
            {
                if (!TryGetNeoForgeMinecraftVersion(version, out minecraftVersion)) continue;
                loaderVersion = version;
            }

            if (!groupedVersions.TryGetValue(minecraftVersion, out var loaderVersions))
            {
                loaderVersions = [];
                groupedVersions.Add(minecraftVersion, loaderVersions);
            }

            if (!loaderVersions.Contains(loaderVersion, StringComparer.Ordinal))
            {
                loaderVersions.Add(loaderVersion);
            }
        }
    }

    private static bool TryGetNeoForgeMinecraftVersion(string neoForgeVersion, out string minecraftVersion)
    {
        minecraftVersion = string.Empty;
        var parts = neoForgeVersion.Split('.', 3);
        if (parts.Length < 2 || !int.TryParse(parts[0], out var major)
            || !int.TryParse(parts[1], out var minor))
        {
            return false;
        }

        if (major >= 26)
        {
            minecraftVersion = minor == 0 ? major.ToString() : $"{major}.{minor}";
        }
        else
        {
            minecraftVersion = minor == 0 ? $"1.{major}" : $"1.{major}.{minor}";
        }

        return true;
    }

    private async Task<IReadOnlyList<MinecraftLoaderVersion>> GetMetaMinecraftVersionsAsync(
        string url,
        CancellationToken cancellationToken)
    {
        var json = await httpClient.GetStringAsync(url, cancellationToken);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Loader game metadata did not contain a version list.");
        }

        var versions = document.RootElement.EnumerateArray()
            .Where(entry => entry.TryGetProperty("stable", out var stable) && stable.ValueKind == JsonValueKind.True)
            .Select(entry => entry.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                ? version.GetString()
                : null)
            .Where(version => !string.IsNullOrWhiteSpace(version))
            .Distinct(StringComparer.Ordinal)
            .Select(version => new MinecraftLoaderVersion(version!, []))
            .ToArray();
        if (versions.Length == 0)
        {
            throw new InvalidDataException("Loader game metadata contained no stable Minecraft versions.");
        }

        return versions;
    }

    private async Task<IReadOnlyList<MinecraftLoaderVersion>> GetVanillaVersionsAsync(CancellationToken cancellationToken)
    {
        var json = await httpClient.GetStringAsync(VanillaVersionsUrl, cancellationToken);
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("versions", out var entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Minecraft version manifest did not contain a version list.");
        }

        var versions = entries.EnumerateArray()
            .Where(entry => entry.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String
                && type.GetString() == "release")
            .Select(entry => entry.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null)
            .Where(version => !string.IsNullOrWhiteSpace(version))
            .Distinct(StringComparer.Ordinal)
            .Select(version => new MinecraftLoaderVersion(version!, []))
            .ToArray();
        if (versions.Length == 0)
        {
            throw new InvalidDataException("Minecraft version manifest contained no releases.");
        }

        return versions;
    }

    private static int CompareVersions(string left, string right)
    {
        var leftIndex = 0;
        var rightIndex = 0;
        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            if (char.IsDigit(left[leftIndex]) && char.IsDigit(right[rightIndex]))
            {
                var leftEnd = leftIndex;
                var rightEnd = rightIndex;
                while (leftEnd < left.Length && char.IsDigit(left[leftEnd])) leftEnd++;
                while (rightEnd < right.Length && char.IsDigit(right[rightEnd])) rightEnd++;
                var leftStart = leftIndex;
                var rightStart = rightIndex;
                while (leftStart < leftEnd - 1 && left[leftStart] == '0') leftStart++;
                while (rightStart < rightEnd - 1 && right[rightStart] == '0') rightStart++;
                var leftLength = leftEnd - leftStart;
                var rightLength = rightEnd - rightStart;
                if (leftLength != rightLength) return leftLength.CompareTo(rightLength);
                var numberComparison = string.CompareOrdinal(left, leftStart, right, rightStart, leftLength);
                if (numberComparison != 0) return numberComparison;
                leftIndex = leftEnd;
                rightIndex = rightEnd;
                continue;
            }

            var characterComparison = char.ToUpperInvariant(left[leftIndex]).CompareTo(char.ToUpperInvariant(right[rightIndex]));
            if (characterComparison != 0) return characterComparison;
            leftIndex++;
            rightIndex++;
        }

        var leftRemaining = left.Length - leftIndex;
        var rightRemaining = right.Length - rightIndex;
        if (leftRemaining == 0 && rightRemaining > 0 && right[rightIndex] is '-' or '+') return 1;
        if (rightRemaining == 0 && leftRemaining > 0 && left[leftIndex] is '-' or '+') return -1;
        return leftRemaining.CompareTo(rightRemaining);
    }
}