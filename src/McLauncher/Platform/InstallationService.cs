using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using McLauncher.Installation;

namespace McLauncher.Platform;

public sealed class InstallationService(string source, string stateFolder, Action<string> start) : IInstallation
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<JavaPolicy>() }
    };
    static string Executable(string folder) =>
        Path.Combine(folder, OperatingSystem.IsWindows() ? "McLauncher.exe" : "McLauncher");
    static string Config(string folder) => Path.Combine(folder, "config.json");
    string Marker => Path.Combine(stateFolder, "install.json");
    public string DefaultPath => Path.Combine(stateFolder, "app");

    public static InstallationService Current() => new(Environment.ProcessPath!,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "McLauncher"), Start);

    static bool Same(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    public LauncherConfig? Read()
    {
        try
        {
            if (!File.Exists(Marker)) return null;
            var folder = JsonSerializer.Deserialize<string>(File.ReadAllText(Marker), Json);
            if (!Path.IsPathFullyQualified(folder ?? "") || !File.Exists(Executable(folder!))) return null;
            var config = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(Config(folder!)), Json);
            return config != null && Same(folder!, config.InstallPath) &&
                Path.IsPathFullyQualified(config.InstancesPath) && Enum.IsDefined(config.Java) ? config : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    public bool Redirect(LauncherConfig config)
    {
        var target = Executable(config.InstallPath);
        if (Same(source, target)) return false;
        start(target);
        return true;
    }

    static void Start(string target)
    {
        using var child = Process.Start(new ProcessStartInfo(target)
        {
            WorkingDirectory = Path.GetDirectoryName(target)!,
            UseShellExecute = false
        }) ?? throw new IOException(target);
    }

    public Task<bool> InstallAsync(LauncherConfig config) => Task.Run(() =>
    {
        if (!Path.IsPathFullyQualified(config.InstallPath) || !Path.IsPathFullyQualified(config.InstancesPath))
            throw new ArgumentException();

        var folder = Path.GetFullPath(config.InstallPath);
        config = config with { InstallPath = folder, InstancesPath = Path.GetFullPath(config.InstancesPath) };
        Directory.CreateDirectory(stateFolder);
        using var installLock = File.Open(Path.Combine(stateFolder, "install.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Read() is { } existing)
        {
            return Redirect(existing);
        }

        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(config.InstancesPath);
        Directory.CreateDirectory(Path.Combine(folder, "java"));
        var target = Executable(folder);
        var inPlace = Same(source, target);
        var staged = Path.Combine(folder, Path.GetRandomFileName());
        var settings = staged + ".json";
        var pointer = Path.Combine(stateFolder, Path.GetRandomFileName());
        bool copied = false, configured = false, registered = false;
        try
        {
            if (!inPlace)
            {
                File.Copy(source, staged);
                if (OperatingSystem.IsLinux())
                    File.SetUnixFileMode(staged, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                File.Move(staged, target);
                copied = true;
            }
            File.WriteAllText(settings, JsonSerializer.Serialize(config, Json));
            File.Move(settings, Config(folder));
            configured = true;
            File.WriteAllText(pointer, JsonSerializer.Serialize(folder, Json));
            File.Move(pointer, Marker, true);
            registered = true;
            return Redirect(config);
        }
        catch
        {
            if (registered) File.Delete(Marker);
            if (configured) File.Delete(Config(folder));
            if (copied) File.Delete(target);
            throw;
        }
        finally
        {
            File.Delete(staged);
            File.Delete(settings);
            File.Delete(pointer);
        }
    });

}
