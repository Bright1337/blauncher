using System.Text.Json;
using McLauncher.Installation;
using McLauncher.Instances;

namespace McLauncher.Platform;

public interface IInstanceRepository
{
    Task<InstanceLoadResult> GetInstancesAsync(CancellationToken cancellationToken = default);
    Task SaveInstanceAsync(InstanceData instance, CancellationToken cancellationToken = default);
}

public sealed record InstanceLoadResult(IReadOnlyList<InstanceData> Instances, bool HasErrors);

public sealed class InstanceRepository(string defaultInstancesPath, Func<LauncherConfig?> getConfiguration) : IInstanceRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public async Task<InstanceLoadResult> GetInstancesAsync(CancellationToken cancellationToken = default)
    {
        var instances = new List<InstanceData>();
        var hasErrors = false;

        foreach (var directory in GetDirectories())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var json = await File.ReadAllTextAsync(file, cancellationToken);
                        var instance = JsonSerializer.Deserialize<InstanceData>(json);
                        if (instance is null || string.IsNullOrWhiteSpace(instance.Name))
                        {
                            hasErrors = true;
                            continue;
                        }

                        instance.GameDirectory = Path.Combine(
                            Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file));
                        instances.Add(instance);
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                    {
                        hasErrors = true;
                    }
                }
            }
            catch (DirectoryNotFoundException)
            {
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                hasErrors = true;
            }
        }

        return new InstanceLoadResult(instances, hasErrors);
    }

    public async Task SaveInstanceAsync(InstanceData instance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (string.IsNullOrWhiteSpace(instance.Name)) throw new ArgumentException("An instance name is required.", nameof(instance));

        var directory = GetWriteDirectory();
        Directory.CreateDirectory(directory);
        var safeName = SanitizeFileName(instance.Name);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var fileName = $"{safeName}-{Guid.NewGuid():N}.json";
            var filePath = Path.Combine(directory, fileName);
            FileStream stream;
            try
            {
                stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    4096, FileOptions.Asynchronous);
            }
            catch (IOException) when (File.Exists(filePath) && attempt < 2)
            {
                continue;
            }

            try
            {
                await using (stream)
                {
                    await JsonSerializer.SerializeAsync(stream, instance, JsonOptions, cancellationToken);
                }

                return;
            }
            catch
            {
                File.Delete(filePath);
                throw;
            }
        }

        throw new IOException("Could not create a unique instance file.");
    }

    private string GetWriteDirectory()
    {
        var configuredPath = getConfiguration()?.InstancesPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath) ? defaultInstancesPath : configuredPath);
    }

    private static string SanitizeFileName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars()
            .Concat("<>:\"/\\|?*".ToCharArray())
            .ToHashSet();
        var safeName = new string(name.Trim().Select(character =>
            char.IsControl(character) || invalidCharacters.Contains(character) ? '_' : character).ToArray()).Trim(' ', '.');
        if (safeName.Length > 80) safeName = safeName[..80].TrimEnd(' ', '.');
        return string.IsNullOrWhiteSpace(safeName) ? "instance" : safeName;
    }

    private IEnumerable<string> GetDirectories()
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seen = new HashSet<string>(comparer);
        var paths = new[] { defaultInstancesPath, getConfiguration()?.InstancesPath };

        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
            {
                continue;
            }

            if (seen.Add(fullPath)) yield return fullPath;
        }
    }
}