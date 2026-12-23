using CmlLib.Core;
using CmlLib.Core.FileExtractors;
using CmlLib.Core.Java;
using McLauncher.Installation;
using McLauncher.Instances;

namespace McLauncher.Platform;

public sealed class MinecraftHttpClient : IDisposable
{
    public HttpClient Client { get; } = new() { Timeout = TimeSpan.FromMinutes(5) };

    public void Dispose() => Client.Dispose();
}

public interface IManagedJavaInstaller
{
    Task<JavaRuntime> InstallAsync(
        string gameVersion,
        string gameDirectory,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken);
}

public interface IJavaRuntimeManager
{
    Task<string> ResolveAsync(
        string gameVersion,
        string gameDirectory,
        LauncherConfig? configuration,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken);
}

public sealed class JavaRuntimeManager(
    IJavaDiscovery javaDiscovery,
    IManagedJavaInstaller managedJavaInstaller,
    string managedJavaDirectory) : IJavaRuntimeManager
{
    public async Task<string> ResolveAsync(
        string gameVersion,
        string gameDirectory,
        LauncherConfig? configuration,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var requiredMajor = MinecraftJavaVersion.RequiredMajor(gameVersion);
        var policy = configuration?.Java ?? JavaPolicy.PreferSystem;
        var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";

        if (policy != JavaPolicy.ManagedOnly)
        {
            var systemJava = (await javaDiscovery.FindAsync())
                .FirstOrDefault(runtime => runtime.Major == requiredMajor && File.Exists(runtime.Executable));
            if (systemJava is not null) return systemJava.Executable;
        }

        if (policy == JavaPolicy.SystemOnly)
        {
            throw new FileNotFoundException(
                $"Java {requiredMajor} is required to run Minecraft {gameVersion}, but the SystemOnly policy prevents downloading it.");
        }

        var configuredJava = configuration?.ResolveJava(requiredMajor, [], executableName);
        if (!string.IsNullOrWhiteSpace(configuredJava) && File.Exists(configuredJava)) return configuredJava;

        var managedJava = (await javaDiscovery.FindManagedAsync(managedJavaDirectory))
            .FirstOrDefault(runtime => runtime.Major == requiredMajor && File.Exists(runtime.Executable));
        if (managedJava is not null) return managedJava.Executable;

        cancellationToken.ThrowIfCancellationRequested();
        progress.Report(new LaunchProgressUpdate("DownloadingJava", null));
        var installedJava = await managedJavaInstaller.InstallAsync(
            gameVersion, gameDirectory, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (installedJava.Major != requiredMajor || !File.Exists(installedJava.Executable))
        {
            throw new InvalidDataException(
                $"The downloaded Java runtime does not provide the required Java {requiredMajor} executable.");
        }

        return installedJava.Executable;
    }
}

public sealed class CmlLibManagedJavaInstaller(
    MinecraftHttpClient httpClient,
    IJavaDiscovery javaDiscovery,
    string managedJavaDirectory) : IManagedJavaInstaller
{
    public async Task<JavaRuntime> InstallAsync(
        string gameVersion,
        string gameDirectory,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(managedJavaDirectory);
        Directory.CreateDirectory(gameDirectory);
        var path = new MinecraftPath(gameDirectory);
        var launcher = CmlLibLauncherFactory.Create(path, httpClient.Client, managedJavaDirectory, installJava: true);
        launcher.FileProgressChanged += (_, eventArgs) =>
        {
            double? percent = eventArgs.TotalTasks > 0
                ? 100d * eventArgs.ProgressedTasks / eventArgs.TotalTasks
                : null;
            progress.Report(new LaunchProgressUpdate("DownloadingJava", percent));
        };
        launcher.ByteProgressChanged += (_, eventArgs) =>
        {
            var ratio = eventArgs.ToRatio();
            progress.Report(new LaunchProgressUpdate("DownloadingJava", double.IsFinite(ratio) ? ratio * 100 : null));
        };

        await launcher.InstallAsync(gameVersion, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var requiredMajor = MinecraftJavaVersion.RequiredMajor(gameVersion);
        var runtime = (await javaDiscovery.FindManagedAsync(managedJavaDirectory))
            .FirstOrDefault(candidate => candidate.Major == requiredMajor && File.Exists(candidate.Executable));
        return runtime ?? throw new FileNotFoundException(
            $"CmlLib completed installing Minecraft {gameVersion}, but Java {requiredMajor} was not found in the managed runtime folder.");
    }
}

internal static class CmlLibLauncherFactory
{
    public static MinecraftLauncher Create(
        MinecraftPath minecraftPath,
        HttpClient httpClient,
        string javaDirectory,
        bool installJava)
    {
        var parameters = MinecraftLauncherParameters.CreateDefault(minecraftPath, httpClient);
        var javaPath = new MinecraftPath(javaDirectory);
        var javaPathResolver = new MinecraftJavaPathResolver(javaPath);
        parameters.JavaPathResolver = javaPathResolver;
        var extractors = DefaultFileExtractors.CreateDefault(
            parameters.HttpClient, parameters.RulesEvaluator!, javaPathResolver);
        if (!installJava) extractors.Java = null;
        parameters.FileExtractors = extractors.ToExtractorCollection();
        return new MinecraftLauncher(parameters);
    }
}