extern alias NeoForgeLib;

using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.FileExtractors;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.Installers;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ModLoaders.QuiltMC;
using CmlLib.Core.ProcessBuilder;
using McLauncher.Installation;
using McLauncher.Instances;
using NeoForgeInstaller = NeoForgeLib::CmlLib.Core.Installer.NeoForge.NeoForgeInstaller;
using NeoForgeInstallOptions = NeoForgeLib::CmlLib.Core.Installer.NeoForge.Installers.NeoForgeInstallOptions;

namespace McLauncher.Platform;

public sealed class CmlLibGameRunner(
    MinecraftHttpClient httpClient,
    IJavaRuntimeManager javaRuntimeManager,
    Func<LauncherConfig?> getConfiguration,
    string managedJavaDirectory) : IInstanceGameRunner
{
    public async Task LaunchAsync(
        InstanceData instance,
        string playerName,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken = default)
    {
        if (!OfflinePlayerName.IsValid(playerName))
            throw new ArgumentException("The offline player name must be 3–16 letters, numbers, or underscores.", nameof(playerName));
        if (string.IsNullOrWhiteSpace(instance.Version))
            throw new InvalidDataException("The instance does not have a Minecraft version.");
        if (string.IsNullOrWhiteSpace(instance.GameDirectory) || !Path.IsPathFullyQualified(instance.GameDirectory))
            throw new InvalidDataException("The instance does not have a valid game directory.");
        if (!InstanceLoaderIdentifier.TryParse(instance.loader, out var loader, out var loaderVersion))
            throw new InvalidDataException("The instance has an unknown or incomplete loader selection.");

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(instance.GameDirectory);
        var javaPath = await javaRuntimeManager.ResolveAsync(
            instance.Version, instance.GameDirectory, getConfiguration(), progress, cancellationToken);
        var path = new MinecraftPath(instance.GameDirectory);
        var launcher = CmlLibLauncherFactory.Create(path, httpClient.Client, managedJavaDirectory, installJava: false);
        launcher.FileProgressChanged += (_, eventArgs) =>
        {
            double? percent = eventArgs.TotalTasks > 0
                ? 100d * eventArgs.ProgressedTasks / eventArgs.TotalTasks
                : null;
            progress.Report(new("DownloadingGame", percent));
        };
        launcher.ByteProgressChanged += (_, eventArgs) =>
        {
            var ratio = eventArgs.ToRatio();
            progress.Report(new("DownloadingGame", double.IsFinite(ratio) ? ratio * 100 : null));
        };

        progress.Report(new("PreparingGame", null));
        string profileId;
        switch (loader)
        {
            case InstanceLoader.Vanilla:
                profileId = instance.Version;
                break;
            case InstanceLoader.Fabric:
                progress.Report(new("InstallingLoader", null));
                profileId = await new FabricInstaller(httpClient.Client)
                    .Install(instance.Version, loaderVersion, path);
                break;
            case InstanceLoader.Quilt:
                progress.Report(new("InstallingLoader", null));
                profileId = await new QuiltInstaller(httpClient.Client)
                    .Install(instance.Version, loaderVersion, path);
                break;
            case InstanceLoader.Forge:
                progress.Report(new("InstallingLoader", null));
                profileId = await new ForgeInstaller(launcher).Install(
                    instance.Version, loaderVersion, new ForgeInstallOptions { JavaPath = javaPath });
                break;
            case InstanceLoader.NeoForge:
                progress.Report(new("InstallingLoader", null));
                profileId = await new NeoForgeInstaller(launcher).Install(
                    instance.Version, loaderVersion, new NeoForgeInstallOptions { JavaPath = javaPath });
                break;
            default:
                throw new InvalidDataException("The instance uses an unsupported loader.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        await launcher.InstallAsync(profileId);
        progress.Report(new("LaunchingGame", null));
        using var process = await launcher.BuildProcessAsync(profileId, new MLaunchOption
        {
            Session = MSession.CreateOfflineSession(playerName),
            JavaPath = javaPath
        });
        if (!process.Start()) throw new InvalidOperationException("The Minecraft process did not start.");
    }
}