namespace McLauncher.Installation;

public record StartupMode(bool Setup);

public enum JavaPolicy { PreferSystem, SystemOnly, ManagedOnly }

public record JavaRuntime(string Version, string Executable)
{
    public int Major => int.TryParse(Version.StartsWith("1.") ? Version.Split('.')[1]
        : Version.Split('.', '-', '+')[0], out var number) ? number : 0;
}

public record LauncherConfig(string InstallPath, string InstancesPath, JavaPolicy Java)
{
    public string? ResolveJava(int requiredMajor, IEnumerable<JavaRuntime> system, string executableName)
    {
        if (Java != JavaPolicy.ManagedOnly)
        {
            var match = system.FirstOrDefault(j => j.Major == requiredMajor);
            if (match != null) return match.Executable;
        }
        return Java == JavaPolicy.SystemOnly ? null : Path.Combine(InstallPath, "java",
            requiredMajor.ToString(), "bin", executableName);
    }
}

public interface IInstallation
{
    string DefaultPath { get; }
    Task<bool> InstallAsync(LauncherConfig config);
}

public interface IJavaDiscovery
{
    Task<List<JavaRuntime>> FindAsync();
    Task<List<JavaRuntime>> FindManagedAsync(string directory);
}
