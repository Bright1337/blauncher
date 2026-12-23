using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace McLauncher.Instances;

public sealed record ForgeMinecraftVersion(string MinecraftVersion, IReadOnlyList<string> ForgeVersions);

public interface IForgeVersionCatalog
{
    Task<IReadOnlyList<ForgeMinecraftVersion>> GetVersionsAsync(CancellationToken cancellationToken = default);
}

public sealed class ForgeVersionCatalog(HttpClient httpClient) : IForgeVersionCatalog
{
    public const string MetadataUrl = "https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml";

    private static readonly Regex VersionPattern = new(
        @"^(?<minecraft>\d+(?:\.\d+){1,2})-(?<forge>.+)$", RegexOptions.CultureInvariant);

    public async Task<IReadOnlyList<ForgeMinecraftVersion>> GetVersionsAsync(CancellationToken cancellationToken = default)
    {
        var metadata = await httpClient.GetStringAsync(MetadataUrl, cancellationToken);
        var document = XDocument.Parse(metadata);
        var groupedVersions = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var versionElement in document.Descendants().Where(element => element.Name.LocalName == "version"))
        {
            var version = versionElement.Value.Trim();
            var match = VersionPattern.Match(version);
            if (!match.Success) continue;

            var minecraftVersion = match.Groups["minecraft"].Value;
            var forgeVersion = match.Groups["forge"].Value;
            if (!groupedVersions.TryGetValue(minecraftVersion, out var forgeVersions))
            {
                forgeVersions = [];
                groupedVersions.Add(minecraftVersion, forgeVersions);
            }

            if (!forgeVersions.Contains(forgeVersion, StringComparer.Ordinal))
            {
                forgeVersions.Add(forgeVersion);
            }
        }

        if (groupedVersions.Count == 0)
        {
            throw new InvalidDataException("Forge version metadata contained no supported builds.");
        }

        return groupedVersions
            .OrderByDescending(entry => entry.Key, Comparer<string>.Create(CompareVersions))
            .Select(entry => new ForgeMinecraftVersion(entry.Key,
                entry.Value.OrderByDescending(version => version, Comparer<string>.Create(CompareVersions)).ToArray()))
            .ToArray();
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

        return (left.Length - leftIndex).CompareTo(right.Length - rightIndex);
    }
}