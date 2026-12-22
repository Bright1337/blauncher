using McLauncher.Installation;

namespace McLauncher.Platform;

// Inspect Java metadata without executing programs found on PATH.
public sealed class JavaDiscovery : IJavaDiscovery
{
    static IEnumerable<string> Homes()
    {
        if (Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home)
            yield return home;

        string[] roots = OperatingSystem.IsWindows()
            ? new[] { "Java", "Microsoft", "Eclipse Adoptium", "Amazon Corretto", "Zulu", "BellSoft" }
                .Select(name => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), name)).ToArray()
            : ["/usr/lib/jvm", "/usr/java", "/opt/java"];
        foreach (var root in roots.Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jdks")))
        {
            string[] children;
            try { children = Directory.GetDirectories(root); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var child in children) yield return child;
        }
    }

    public Task<List<JavaRuntime>> FindAsync() => Task.Run(() =>
    {
        var found = new Dictionary<string, JavaRuntime>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var executable = OperatingSystem.IsWindows() ? "java.exe" : "java";
        var bins = Homes().Select(home => Path.Combine(home, "bin"))
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            .Where(path => Path.IsPathFullyQualified(path));
        foreach (var bin in bins)
        {
            try
            {
                var file = new FileInfo(Path.Combine(bin, executable));
                if (!file.Exists) continue;
                var exe = file.ResolveLinkTarget(true)?.FullName ?? file.FullName;
                var release = Path.Combine(Path.GetDirectoryName(exe)!, "..", "release");
                var version = File.ReadLines(release).FirstOrDefault(s => s.StartsWith("JAVA_VERSION="))
                    ?.Split('=', 2)[1].Trim('"');
                if (!string.IsNullOrEmpty(version)) found[exe] = new(version, exe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return found.Values.OrderByDescending(j => j.Major).ToList();
    });
}
