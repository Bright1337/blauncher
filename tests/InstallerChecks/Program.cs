using McLauncher.Installation;
using McLauncher.Components;
using McLauncher.Localization;
using McLauncher.ModDex;
using McLauncher.Instances;
using McLauncher.Pages;
using McLauncher.Platform;
using McLauncher.Updates;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Net;
using System.Text.Json;

static void Check(bool success, string message)
{
    if (!success) throw new Exception(message);
}

static async Task<bool> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
        return false;
    }
    catch (TException)
    {
        return true;
    }
}

static HttpResponseMessage PackPageResponse(int firstId, int count, string? next)
{
    var body = JsonSerializer.Serialize(new
    {
        data = Enumerable.Range(firstId, count).Select(id => new { id, name = $"Pack {id}" }),
        links = new { next }
    });
    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
}

var root = Directory.CreateTempSubdirectory("launcher-check-");
try
{
    var source = Path.Combine(root.FullName, "download");
    File.WriteAllText(source, "sample executable");
    var state = Path.Combine(root.FullName, "state");
    var folder = Path.Combine(root.FullName, "custom location");
    var instances = Path.Combine(root.FullName, "external instances");
    var config = new LauncherConfig(folder, instances, JavaPolicy.PreferSystem);
    var starts = new List<string>();
    var service = new InstallationService(source, state, starts.Add);
    Check(service.Read() == null, "First run");
    Check(await service.InstallAsync(config), "Handoff");
    var target = starts.Single();
    Check(File.ReadAllText(target) == "sample executable", "Copy");
    Check(Directory.Exists(instances) && Directory.Exists(Path.Combine(folder, "java")), "Folders");
    Check(service.Read() == config && service.Redirect(config), "Relaunch");
    var installed = new InstallationService(target, state, starts.Add);
    Check(!installed.Redirect(installed.Read()!) && starts.Count == 2, "Redirect loop");

    JavaRuntime[] system = [new("1.8.0", "legacy"), new("21.0.2", "modern")];
    Check(config.ResolveJava(21, system, "java") == "modern", "Matching Java");
    Check(config.ResolveJava(8, system, "java") == "legacy", "Legacy Java");
    Check(config.ResolveJava(17, system, "java") == Path.Combine(folder, "java", "17", "bin", "java"), "Fallback");
    Check((config with { Java = JavaPolicy.SystemOnly }).ResolveJava(17, system, "java") == null, "Missing Java");
    Check((config with { Java = JavaPolicy.ManagedOnly }).ResolveJava(21, system, "java") != "modern", "Managed");

    File.Delete(target);
    Check(service.Read() == null, "Stale marker");
    try
    {
        await service.InstallAsync(config);
        throw new Exception("Overwrote existing config");
    }
    catch (IOException) { }
    Check(!File.Exists(target) && File.Exists(Path.Combine(folder, "config.json")), "Rollback");
    Console.WriteLine("Installer checks passed.");
    foreach (var (body, expected) in new (string, string?)[]
    {
        ("""{"tag_name":"v1.10.0"}""", "v1.10.0"),
        ("""{"tag_name":"2.0.0"}""", "2.0.0"),
        ("""{"tag_name":"v1.9.0"}""", null),
        ("""{"tag_name":"v1.8.9"}""", null),
        ("""{"tag_name":"v2.0.0","prerelease":true}""", null),
        ("""{"tag_name":"v2.0.0","draft":true}""", null),
        ("""{"tag_name":"invalid"}""", null),
        ("bad json", null), ("404", null), ("offline", null)
    })
    {
        var handler = new ReleaseResponse(body);
        using var client = new HttpClient(handler);
        var updates = new GitHubUpdates(client, new Version(1, 9, 0, 0), null);
        Check(await updates.LatestUpdate == expected, body);
        Check(await updates.LatestUpdate == expected && handler.Count == 1, "Cached check");
    }
    Console.WriteLine("Release checks passed.");

    var defaultInstances = Path.Combine(root.FullName, "library-default");
    var customInstances = Path.Combine(root.FullName, "library-custom");
    Directory.CreateDirectory(defaultInstances);
    Directory.CreateDirectory(customInstances);
    File.WriteAllText(Path.Combine(defaultInstances, "default.json"),
        """{"name":"Default instance","icon":"https://example.test/icon.png","game-version":"1.21.1","mods":[]}""");
    File.WriteAllText(Path.Combine(defaultInstances, "broken.json"), "not json");
    File.WriteAllText(Path.Combine(customInstances, "custom.json"), """{"name":"Custom instance","mods":[]}""");
    var instanceRepository = new InstanceRepository(defaultInstances,
        () => new LauncherConfig(folder, customInstances, JavaPolicy.PreferSystem));
    var instanceResult = await instanceRepository.GetInstancesAsync();
    Check(instanceResult.Instances.Select(instance => instance.Name).ToHashSet().SetEquals(
        ["Default instance", "Custom instance"]), "Instances load from default and configured folders");
    Check(instanceResult.HasErrors, "Malformed instance files are reported without hiding valid instances");
    Check(instanceResult.Instances.Single(instance => instance.Name == "Default instance").GameDirectory
            == Path.Combine(defaultInstances, "default")
        && instanceResult.Instances.Single(instance => instance.Name == "Custom instance").GameDirectory
            == Path.Combine(customInstances, "custom"),
        "Each loaded instance gets a stable game directory alongside its own metadata file");

    var duplicatePathRepository = new InstanceRepository(defaultInstances,
        () => new LauncherConfig(folder, defaultInstances, JavaPolicy.PreferSystem));
    var duplicatePathResult = await duplicatePathRepository.GetInstancesAsync();
    Check(duplicatePathResult.Instances.Count == 1, "A shared default and configured folder is scanned once");

    var missingRepository = new InstanceRepository(Path.Combine(root.FullName, "missing-default"),
        () => new LauncherConfig(folder, Path.Combine(root.FullName, "missing-custom"), JavaPolicy.PreferSystem));
    var missingResult = await missingRepository.GetInstancesAsync();
    Check(missingResult.Instances.Count == 0 && !missingResult.HasErrors,
        "Missing instance folders are treated as an empty library");
    var emptyDefault = Path.Combine(root.FullName, "library-empty-default");
    var emptyCustom = Path.Combine(root.FullName, "library-empty-custom");
    Directory.CreateDirectory(emptyDefault);
    Directory.CreateDirectory(emptyCustom);
    var emptyRepository = new InstanceRepository(emptyDefault,
        () => new LauncherConfig(folder, emptyCustom, JavaPolicy.PreferSystem));
    var emptyResult = await emptyRepository.GetInstancesAsync();
    Check(emptyResult.Instances.Count == 0 && !emptyResult.HasErrors,
        "Existing empty instance folders are treated as an empty library");

    const string forgeMetadata = """
        <metadata>
          <versioning>
            <versions>
              <version>1.21.1-52.0.38</version>
              <version>1.21.1-52.1.0</version>
              <version>1.20-46.0.14</version>
              <version>1.7.10-10.13.4.1614-1.7.10</version>
              <version>invalid</version>
            </versions>
          </versioning>
        </metadata>
        """;
    var forgeHandler = new ModDexResponse((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(forgeMetadata)
    }));
    using var forgeClient = new HttpClient(forgeHandler);
    var forgeCatalog = new ForgeVersionCatalog(forgeClient);
    var forgeMinecraftVersions = await forgeCatalog.GetVersionsAsync();
    Check(forgeHandler.Requests.Single().AbsoluteUri == ForgeVersionCatalog.MetadataUrl
        && forgeMinecraftVersions.Select(version => version.MinecraftVersion)
            .SequenceEqual(["1.21.1", "1.20", "1.7.10"]),
        "Forge catalog groups and sorts Minecraft versions with available Forge builds");
    Check(forgeMinecraftVersions[0].ForgeVersions.SequenceEqual(["52.1.0", "52.0.38"])
        && forgeMinecraftVersions[2].ForgeVersions.Single() == "10.13.4.1614-1.7.10",
        "Forge catalog sorts builds and preserves legacy suffixes");

    var failedForgeHandler = new ModDexResponse((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
    using var failedForgeClient = new HttpClient(failedForgeHandler);
    var forgeFailureReported = false;
    try
    {
        await new ForgeVersionCatalog(failedForgeClient).GetVersionsAsync();
    }
    catch (HttpRequestException)
    {
        forgeFailureReported = true;
    }
    Check(forgeFailureReported, "Forge catalog reports HTTP failures for the UI to retry");

    const string neoForgeMetadata = """
        <metadata><versioning><versions>
          <version>26.1.0.5-beta</version>
          <version>26.1.0.5</version>
          <version>21.1.172</version>
          <version>21.0.150</version>
          <version>invalid</version>
        </versions></versioning></metadata>
        """;
    const string legacyNeoForgeMetadata = """
        <metadata><versioning><versions>
          <version>1.20.1-47.1.106</version>
          <version>invalid</version>
        </versions></versioning></metadata>
        """;
    const string loaderJson = """
        [
          {"loader":{"version":"0.20.1","stable":true}},
          {"loader":{"version":"0.20.0","stable":true}},
          {"loader":{"version":"0.20.1","stable":true}}
        ]
        """;
    var loaderHandler = new ModDexResponse((request, _) =>
    {
        var uri = request.RequestUri!;
        var body = uri.AbsoluteUri switch
        {
            LoaderVersionCatalog.NeoForgeMetadataUrl => neoForgeMetadata,
            LoaderVersionCatalog.NeoForgeLegacyMetadataUrl => legacyNeoForgeMetadata,
            LoaderVersionCatalog.FabricGameVersionsUrl => """
                [{"version":"26.1","stable":true},{"version":"26.1-pre-1","stable":false},{"version":"1.21.1","stable":true}]
                """,
            LoaderVersionCatalog.FabricLoaderVersionsUrl + "1.21.1" => loaderJson,
            LoaderVersionCatalog.QuiltGameVersionsUrl => """
                [{"version":"26.1","stable":true},{"version":"1.20.1","stable":false},{"version":"1.20.1","stable":true}]
                """,
            LoaderVersionCatalog.QuiltLoaderVersionsUrl + "26.1" => """
                [{"loader":{"version":"0.30.0-beta.1"}},{"loader":{"version":"0.29.0"}}]
                """,
            LoaderVersionCatalog.QuiltLoaderVersionsUrl + "1.20.1" => "[]",
            LoaderVersionCatalog.VanillaVersionsUrl => """
                {"versions":[{"id":"26.1","type":"release"},{"id":"26.1-snapshot-1","type":"snapshot"},{"id":"1.21.1","type":"release"}]}
                """,
            _ => throw new Exception($"Unexpected loader URL: {uri}")
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    });
    using var loaderClient = new HttpClient(loaderHandler);
    var loaderCatalog = new LoaderVersionCatalog(loaderClient);
    var neoForgeMinecraftVersions = await loaderCatalog.GetMinecraftVersionsAsync(InstanceLoader.NeoForge);
    Check(neoForgeMinecraftVersions.Select(version => version.MinecraftVersion)
            .SequenceEqual(["26.1", "1.21.1", "1.21", "1.20.1"])
        && neoForgeMinecraftVersions[0].LoaderVersions.SequenceEqual(["26.1.0.5", "26.1.0.5-beta"])
        && neoForgeMinecraftVersions[1].LoaderVersions.SequenceEqual(["21.1.172"])
        && neoForgeMinecraftVersions[3].LoaderVersions.SequenceEqual(["1.20.1-47.1.106"]),
        "NeoForge catalog maps modern, legacy, and 1.20.1 artifact versions to compatible Minecraft versions");

    var fabricMinecraftVersions = await loaderCatalog.GetMinecraftVersionsAsync(InstanceLoader.Fabric);
    var fabricLoaderVersions = await loaderCatalog.GetLoaderVersionsAsync(InstanceLoader.Fabric, "1.21.1");
    Check(fabricMinecraftVersions.Select(version => version.MinecraftVersion).SequenceEqual(["26.1", "1.21.1"])
        && fabricLoaderVersions.SequenceEqual(["0.20.1", "0.20.0"])
        && loaderHandler.Requests.Any(request => request.AbsoluteUri == LoaderVersionCatalog.FabricLoaderVersionsUrl + "1.21.1"),
        "Fabric exposes stable game versions and game-specific deduplicated loader versions");

    var quiltMinecraftVersions = await loaderCatalog.GetMinecraftVersionsAsync(InstanceLoader.Quilt);
    var quiltLoaderVersions = await loaderCatalog.GetLoaderVersionsAsync(InstanceLoader.Quilt, "26.1");
    var unavailableQuiltVersions = await loaderCatalog.GetLoaderVersionsAsync(InstanceLoader.Quilt, "1.20.1");
    Check(quiltMinecraftVersions.Select(version => version.MinecraftVersion).SequenceEqual(["26.1", "1.20.1"])
        && quiltLoaderVersions.SequenceEqual(["0.30.0-beta.1", "0.29.0"])
        && unavailableQuiltVersions.Count == 0,
        "Quilt versions are queried for the selected Minecraft version and empty compatibility results are retained");

    var vanillaMinecraftVersions = await loaderCatalog.GetMinecraftVersionsAsync(InstanceLoader.Vanilla);
    Check(vanillaMinecraftVersions.Select(version => version.MinecraftVersion).SequenceEqual(["26.1", "1.21.1"])
        && vanillaMinecraftVersions.All(version => version.LoaderVersions.Count == 0),
        "Vanilla uses Mojang release versions without a separate loader build");
    Check(InstanceLoaderIdentifier.Create(InstanceLoader.Forge, "52.1.0") == "forge-52.1.0"
        && InstanceLoaderIdentifier.Create(InstanceLoader.NeoForge, "21.1.172") == "neoforge-21.1.172"
        && InstanceLoaderIdentifier.Create(InstanceLoader.Fabric, "0.20.1") == "fabric-0.20.1"
        && InstanceLoaderIdentifier.Create(InstanceLoader.Quilt, "0.30.0") == "quilt-0.30.0"
        && InstanceLoaderIdentifier.Create(InstanceLoader.Vanilla, string.Empty) == "vanilla",
        "Each loader persists its identifier and selected version using the agreed format");

    var failedLoaderHandler = new ModDexResponse((_, _) => Task.FromResult(
        new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
    using var failedLoaderClient = new HttpClient(failedLoaderHandler);
    var loaderFailureReported = false;
    try
    {
        await new LoaderVersionCatalog(failedLoaderClient).GetMinecraftVersionsAsync(InstanceLoader.Fabric);
    }
    catch (HttpRequestException)
    {
        loaderFailureReported = true;
    }
    Check(loaderFailureReported, "Loader catalog reports HTTP failures to the form for retry");

    var createdInstance = new InstanceData
    {
        Name = "Forge test instance",
        Icon = new Uri("https://example.test/forge.png"),
        Version = "1.21.1",
        loader = "forge-52.1.0",
        Mods = []
    };
    var saveInstancesPath = Path.Combine(root.FullName, "library-created");
    var saveRepository = new InstanceRepository(defaultInstances,
        () => new LauncherConfig(folder, saveInstancesPath, JavaPolicy.PreferSystem));
    await saveRepository.SaveInstanceAsync(createdInstance);
    await saveRepository.SaveInstanceAsync(createdInstance);
    var savedInstances = (await saveRepository.GetInstancesAsync()).Instances
        .Where(instance => instance.Name == createdInstance.Name).ToArray();
    Check(savedInstances.Length == 2
        && savedInstances.All(instance => instance.Version == "1.21.1"
            && instance.loader == "forge-52.1.0"
            && instance.Icon?.AbsoluteUri == "https://example.test/forge.png"
            && instance.Mods.Length == 0),
        "Instance repository saves optional icons, selected Forge metadata, and empty mods without overwriting");
    Check(savedInstances.All(instance => instance.GameDirectory is not null)
        && !File.ReadAllText(Directory.EnumerateFiles(saveInstancesPath, "*.json").First())
            .Contains("GameDirectory", StringComparison.Ordinal),
        "Game directories are derived at load time and are not serialized into instance metadata");
    Check(InstanceLoaderIdentifier.TryParse("forge-52.1.0", out var parsedLoader, out var parsedLoaderVersion)
        && parsedLoader == InstanceLoader.Forge && parsedLoaderVersion == "52.1.0"
        && InstanceLoaderIdentifier.TryParse("neoforge-26.1.0.5", out parsedLoader, out parsedLoaderVersion)
        && parsedLoader == InstanceLoader.NeoForge && parsedLoaderVersion == "26.1.0.5"
        && InstanceLoaderIdentifier.TryParse("fabric-0.20.1", out parsedLoader, out parsedLoaderVersion)
        && parsedLoader == InstanceLoader.Fabric && parsedLoaderVersion == "0.20.1"
        && InstanceLoaderIdentifier.TryParse("quilt-0.30.0", out parsedLoader, out parsedLoaderVersion)
        && parsedLoader == InstanceLoader.Quilt && parsedLoaderVersion == "0.30.0"
        && InstanceLoaderIdentifier.TryParse("vanilla", out parsedLoader, out parsedLoaderVersion)
        && parsedLoader == InstanceLoader.Vanilla && parsedLoaderVersion.Length == 0
        && !InstanceLoaderIdentifier.TryParse("forge-", out _, out _)
        && !InstanceLoaderIdentifier.TryParse("unknown", out _, out _),
        "Stored loader identifiers select the correct installer and reject incomplete values");
    Check(OfflinePlayerName.IsValid("Player_123")
        && !OfflinePlayerName.IsValid("ab")
        && !OfflinePlayerName.IsValid("Player Name")
        && !OfflinePlayerName.IsValid("Name-1")
        && !OfflinePlayerName.IsValid("ThisNameIsFarTooLong"),
        "Offline player names follow the 3–16 character Minecraft rules");
    Check(MinecraftJavaVersion.RequiredMajor("1.16.5") == 8
        && MinecraftJavaVersion.RequiredMajor("1.17.1") == 16
        && MinecraftJavaVersion.RequiredMajor("1.20.4") == 17
        && MinecraftJavaVersion.RequiredMajor("1.20.5") == 21
        && MinecraftJavaVersion.RequiredMajor("1.21.1") == 21
        && MinecraftJavaVersion.RequiredMajor("26.1") == 25
        && MinecraftJavaVersion.RequiredMajor("26.4.1") == 25,
        "Minecraft versions map to their required Java major versions");

    var javaDirectory = Path.Combine(root.FullName, "managed-java");
    var systemJavaPath = Path.Combine(root.FullName, "system-java", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
    Directory.CreateDirectory(Path.GetDirectoryName(systemJavaPath)!);
    File.WriteAllText(systemJavaPath, "test executable");
    var preferredJavaDiscovery = new TestJavaDiscovery([new JavaRuntime("25.0.1", systemJavaPath)]);
    var unexpectedInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        throw new Exception("A compatible installed Java should be reused."));
    var javaProgressUpdates = new RecordingProgress<LaunchProgressUpdate>();
    var preferredJavaManager = new JavaRuntimeManager(preferredJavaDiscovery, unexpectedInstaller, javaDirectory);
    Check(await preferredJavaManager.ResolveAsync("26.4.1", root.FullName,
            new LauncherConfig(folder, instances, JavaPolicy.PreferSystem), javaProgressUpdates, default)
        == systemJavaPath && unexpectedInstaller.Calls == 0,
        "PreferSystem selects compatible system Java without downloading a managed runtime");

    var managedJavaPath = Path.Combine(root.FullName, "managed-java-test", "runtime", "bin",
        OperatingSystem.IsWindows() ? "java.exe" : "java");
    Directory.CreateDirectory(Path.GetDirectoryName(managedJavaPath)!);
    File.WriteAllText(managedJavaPath, "test executable");
    var managedOnlyDiscovery = new TestJavaDiscovery([new JavaRuntime("25.0.1", systemJavaPath)])
    {
        Managed = [new JavaRuntime("25.0.1", managedJavaPath)]
    };
    var managedOnlyInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        throw new Exception("An installed managed runtime should be reused."));
    var managedOnlyManager = new JavaRuntimeManager(managedOnlyDiscovery, managedOnlyInstaller, javaDirectory);
    Check(await managedOnlyManager.ResolveAsync("26.4.1", root.FullName,
            new LauncherConfig(folder, instances, JavaPolicy.ManagedOnly), javaProgressUpdates, default)
        == managedJavaPath && managedOnlyInstaller.Calls == 0,
        "ManagedOnly ignores system Java and reuses an installed managed runtime");

    var systemOnlyDiscovery = new TestJavaDiscovery();
    var systemOnlyInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        throw new Exception("SystemOnly must not download Java."));
    var systemOnlyManager = new JavaRuntimeManager(systemOnlyDiscovery, systemOnlyInstaller, javaDirectory);
    Check(await ThrowsAsync<FileNotFoundException>(() => systemOnlyManager.ResolveAsync("26.4.1", root.FullName,
            new LauncherConfig(folder, instances, JavaPolicy.SystemOnly), javaProgressUpdates, default))
        && systemOnlyInstaller.Calls == 0,
        "SystemOnly reports missing Java without installing a managed runtime");

    var legacyManagedPath = Path.Combine(folder, "java", "25", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
    Directory.CreateDirectory(Path.GetDirectoryName(legacyManagedPath)!);
    File.WriteAllText(legacyManagedPath, "legacy managed executable");
    var legacyManagedInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        throw new Exception("A configured managed runtime should be reused."));
    var legacyManagedManager = new JavaRuntimeManager(new TestJavaDiscovery(), legacyManagedInstaller, javaDirectory);
    Check(await legacyManagedManager.ResolveAsync("26.4.1", root.FullName,
            new LauncherConfig(folder, instances, JavaPolicy.ManagedOnly), javaProgressUpdates, default)
        == legacyManagedPath && legacyManagedInstaller.Calls == 0,
        "ManagedOnly retains previously configured managed runtimes");

    var installDiscovery = new TestJavaDiscovery();
    var installedJavaPath = Path.Combine(javaDirectory, "runtime", "java-runtime-gamma", "bin",
        OperatingSystem.IsWindows() ? "java.exe" : "java");
    Directory.CreateDirectory(Path.GetDirectoryName(installedJavaPath)!);
    var installCalls = 0;
    var managedInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
    {
        installCalls++;
        File.WriteAllText(installedJavaPath, "installed executable");
        var runtime = new JavaRuntime("25.0.1", installedJavaPath);
        installDiscovery.Managed = [runtime];
        return Task.FromResult(runtime);
    });
    var installManager = new JavaRuntimeManager(installDiscovery, managedInstaller, javaDirectory);
    var freshManagedConfig = new LauncherConfig(Path.Combine(root.FullName, "fresh-install-config"), instances,
        JavaPolicy.ManagedOnly);
    Check(await installManager.ResolveAsync("26.4.1", root.FullName,
            freshManagedConfig, javaProgressUpdates, default)
        == installedJavaPath && installCalls == 1
        && javaProgressUpdates.Updates.Any(update => update.StatusKey == "DownloadingJava"),
        "Missing managed Java is installed into the shared Java folder with progress");
    Check(await installManager.ResolveAsync("26.4.1", root.FullName,
            freshManagedConfig, javaProgressUpdates, default)
        == installedJavaPath && installCalls == 1,
        "A downloaded managed Java runtime is reused on subsequent launches");

    var invalidRuntimePath = Path.Combine(root.FullName, "invalid-java.exe");
    File.WriteAllText(invalidRuntimePath, "wrong version");
    var invalidInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        Task.FromResult(new JavaRuntime("21.0.2", invalidRuntimePath)));
    var invalidManager = new JavaRuntimeManager(new TestJavaDiscovery(), invalidInstaller, javaDirectory);
    Check(await ThrowsAsync<InvalidDataException>(() => invalidManager.ResolveAsync("26.4.1", root.FullName,
            freshManagedConfig, javaProgressUpdates, default)),
        "A downloaded runtime with the wrong Java major is rejected");

    var failingInstaller = new TestManagedJavaInstaller((_, _, _, _) =>
        throw new IOException("Expected Java download failure"));
    var failingManager = new JavaRuntimeManager(new TestJavaDiscovery(), failingInstaller, javaDirectory);
    Check(await ThrowsAsync<IOException>(() => failingManager.ResolveAsync("26.4.1", root.FullName,
            freshManagedConfig, javaProgressUpdates, default)),
        "Managed Java download failures are propagated for retry");

    using (var cancellation = new CancellationTokenSource())
    {
        var installStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingInstaller = new TestManagedJavaInstaller(async (_, _, _, token) =>
        {
            installStarted.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new JavaRuntime("25.0.1", installedJavaPath);
        });
        var cancellationManager = new JavaRuntimeManager(new TestJavaDiscovery(), blockingInstaller, javaDirectory);
        var resolveTask = cancellationManager.ResolveAsync("26.4.1", root.FullName,
            freshManagedConfig, javaProgressUpdates, cancellation.Token);
        await installStarted.Task;
        cancellation.Cancel();
        Check(await ThrowsAsync<OperationCanceledException>(() => resolveTask),
            "Cancellation interrupts a pending managed Java install");
    }

    var discoveredJavaRoot = Path.Combine(root.FullName, "discovered-java");
    var discoveredJavaHome = Path.Combine(discoveredJavaRoot, "runtime", "java-runtime-gamma", "windows-x64", "java-runtime-gamma");
    Directory.CreateDirectory(Path.Combine(discoveredJavaHome, "bin"));
    File.WriteAllText(Path.Combine(discoveredJavaHome, "release"), "JAVA_VERSION=\"25.0.1\"");
    File.WriteAllText(Path.Combine(discoveredJavaHome, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java"), "runtime");
    Check((await new JavaDiscovery().FindManagedAsync(discoveredJavaRoot)).Any(runtime => runtime.Major == 25),
        "Managed Java discovery recognizes CmlLib runtime folders recursively");

    var launchProgress = new DownloadProgressService();
    var controlledRunner = new ControlledGameRunner(blockUntilReleased: true);
    var launchCoordinator = new InstanceLaunchCoordinator(controlledRunner, launchProgress);
    var launchTask = launchCoordinator.LaunchAsync(createdInstance, "Player_123");
    await controlledRunner.Started.Task;
    Check(launchCoordinator.IsBusy && launchProgress.State.IsRunning
        && launchProgress.State.StatusKey == "DownloadingGame" && launchProgress.State.Percent == 35,
        "An active game launch publishes download progress");
    Check(!await launchCoordinator.LaunchAsync(createdInstance, "SecondPlayer"),
        "A second launch is rejected while another install or launch is active");
    controlledRunner.Release.TrySetResult();
    Check(await launchTask && !launchCoordinator.IsBusy
        && !launchProgress.State.IsRunning && launchProgress.State.StatusKey == "GameStarted"
        && launchProgress.State.Percent == 100,
        "A completed launch reports success and releases the launch guard");
    launchProgress.Dismiss();
    Check(!launchProgress.State.IsVisible, "Completed progress can be dismissed");

    var failedProgress = new DownloadProgressService();
    var failedCoordinator = new InstanceLaunchCoordinator(new ControlledGameRunner(fail: true), failedProgress);
    Check(!await failedCoordinator.LaunchAsync(createdInstance, "Player_123")
        && failedProgress.State.StatusKey == "GameLaunchFailed"
        && failedProgress.State.Error == "Expected test failure",
        "Launch errors are surfaced in the progress state");
    Console.WriteLine("Instance repository checks passed.");

    var localizationFolder = Path.Combine(Directory.GetCurrentDirectory(), "src", "McLauncher", "Localization");
    var rendererProgress = new DownloadProgressService();
    var rendererRunner = new TestGameRunner();
    using var componentServices = new ServiceCollection()
        .AddLogging()
        .AddSingleton(new Translations(localizationFolder, "en-US", localizationFolder))
        .AddSingleton<IInstanceRepository>(instanceRepository)
        .AddSingleton<IForgeVersionCatalog>(forgeCatalog)
        .AddSingleton<ILoaderVersionCatalog>(loaderCatalog)
        .AddSingleton(rendererProgress)
        .AddSingleton<IInstanceGameRunner>(rendererRunner)
        .AddSingleton<InstanceLaunchCoordinator>()
        .AddSingleton<IJSRuntime, TestJSRuntime>()
        .BuildServiceProvider();
    await using (var renderer = new HtmlRenderer(componentServices, componentServices.GetRequiredService<ILoggerFactory>()))
    {
        async Task<string> RenderCardAsync(ModPack modPack)
        {
            return await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var component = await renderer.RenderComponentAsync<Card>(
                    ParameterView.FromDictionary(new Dictionary<string, object?>
                    {
                        [nameof(Card.ModPack)] = modPack
                    }));
                return component.ToHtmlString();
            });
        }

        var versionedPack = JsonSerializer.Deserialize<ModPack>("""{"name":"Versioned","minecraft_versions":["1.21.1"]}""")!;
        Check((await RenderCardAsync(versionedPack)).Contains("<span>1.21.1</span>", StringComparison.Ordinal),
            "Versioned modpack card renders its Minecraft version");

        var library = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<Library>();
            return component.ToHtmlString();
        });
        Check(library.Contains("Default instance", StringComparison.Ordinal)
            && library.Contains("Custom instance", StringComparison.Ordinal), "Library renders loaded instances");
        Check(library.Contains("Some instances could not be loaded.", StringComparison.Ordinal)
            && library.Split("class=\"card library-card\"", StringSplitOptions.None).Length - 1 == 2,
            "Library renders partial errors while keeping valid instance cards");
        Check(library.Contains("1.21.1", StringComparison.Ordinal)
            && library.Contains("Create new instance", StringComparison.Ordinal),
            "Library renders optional versions and the create button");
        Check(library.Contains("aria-label=\"Play Default instance\"", StringComparison.Ordinal)
            && library.Contains("id=\"play-instance-dialog\"", StringComparison.Ordinal)
            && library.Contains("Offline play uses this name only on this computer", StringComparison.Ordinal)
            && library.Contains("Offline username", StringComparison.Ordinal),
            "Library cards render accessible play controls and explain offline authentication");
        Check(library.Contains("<dialog id=\"create-instance-dialog\" class=\"library-dialog\" aria-labelledby=\"create-instance-title\">")
            && library.Contains("<h2 id=\"create-instance-title\">Create new instance</h2>")
            && library.Contains("<button class=\"library-secondary library-dialog-close\" type=\"button\">Close</button>", StringComparison.Ordinal),
            "Library renders an accessible create-instance dialog and close control");
        Check(library.Contains("Instance name", StringComparison.Ordinal)
            && library.Contains("Image URL (optional)", StringComparison.Ordinal)
            && library.Contains("NeoForge", StringComparison.Ordinal)
            && library.Contains("Fabric", StringComparison.Ordinal)
            && library.Contains("Quilt", StringComparison.Ordinal)
            && library.Contains("Vanilla", StringComparison.Ordinal)
            && library.Contains("Minecraft version", StringComparison.Ordinal)
            && library.Contains("Loader version", StringComparison.Ordinal),
            "Create-instance dialog renders name, optional image, loader choices, and compatible version fields");

        foreach (var (json, description) in new (string, string)[]
        {
            ("""{"name":"Omitted versions"}""", "omitted"),
            ("""{"name":"Empty versions","minecraft_versions":[]}""", "empty"),
            ("""{"name":"Null versions","minecraft_versions":null}""", "null")
        })
        {
            var pack = JsonSerializer.Deserialize<ModPack>(json)!;
            Check(!(await RenderCardAsync(pack)).Contains("<span>", StringComparison.Ordinal),
                $"Modpack card safely renders {description} Minecraft versions");
        }

        Check(await componentServices.GetRequiredService<InstanceLaunchCoordinator>()
                .LaunchAsync(createdInstance, "Player_123"),
            "Test launch succeeds before rendering the global progress component");
        var progressMarkup = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<DownloadProgressBar>();
            return component.ToHtmlString();
        });
        Check(progressMarkup.Contains("Minecraft started.", StringComparison.Ordinal)
            && progressMarkup.Contains("value=\"100\"", StringComparison.Ordinal)
            && progressMarkup.Contains("Minecraft download progress", StringComparison.Ordinal),
            "Global progress component renders accessible completion status and a full progress bar");
    }
    Console.WriteLine("Modpack card rendering checks passed.");

    var pageHandler = new ModDexResponse((request, _) => Task.FromResult(
        request.RequestUri!.Query.Contains("&page=1&", StringComparison.Ordinal)
            ? PackPageResponse(1, 32, "https://moddex.gg/api/v2/projects?type=modpack&per_page=32&page=2")
            : PackPageResponse(33, 32, null)));
    using (var client = new HttpClient(pageHandler))
    {
        var paginator = new ModPackPaginator(new ConnectorMd(client));
        Check(await paginator.LoadNextPageAsync(), "First modpack page loaded");
        Check(paginator.ModPacks.Count == 32 && paginator.HasMore && paginator.NextPage == 2,
            "First page appended and next page detected");
        Check(await paginator.LoadNextPageAsync(), "Second modpack page loaded");
        Check(paginator.ModPacks.Count == 64 && !paginator.HasMore
            && paginator.ModPacks[0].Name == "Pack 1"
            && paginator.ModPacks[31].Name == "Pack 32"
            && paginator.ModPacks[32].Name == "Pack 33"
            && paginator.ModPacks[63].Name == "Pack 64", "Final page appended in order");
        Check(!await paginator.LoadNextPageAsync() && pageHandler.Requests.Count == 2, "No request after final page");
        Check(pageHandler.Requests.Select(request => request.Query).SequenceEqual(new[]
        {
            "?type=modpack&per_page=32&page=1&sort=bayesian_rating",
            "?type=modpack&per_page=32&page=2&sort=bayesian_rating"
        }), "ModDex page URLs");
    }
    Console.WriteLine("Modpack pagination checks passed.");

    var sortOrders = new (ModPackSortOrder Order, string ApiSort)[]
    {
        (ModPackSortOrder.HighestRanking, "bayesian_rating"),
        (ModPackSortOrder.Newest, "published_at"),
        (ModPackSortOrder.MostDownloaded, "downloads_count"),
        (ModPackSortOrder.RecentlyUpdated, "last_updated_at"),
        (ModPackSortOrder.HighestRated, "average_rating"),
        (ModPackSortOrder.MostRated, "total_ratings")
    };
    var sortingHandler = new ModDexResponse((_, _) => Task.FromResult(PackPageResponse(1, 0, null)));
    using (var client = new HttpClient(sortingHandler))
    {
        var connector = new ConnectorMd(client);
        foreach (var (order, _) in sortOrders)
        {
            await connector.GetPacksPageAsync(1, order);
        }

        Check(sortingHandler.Requests.Select(request => request.Query).SequenceEqual(sortOrders.Select(sort =>
                $"?type=modpack&per_page=32&page=1&sort={sort.ApiSort}")),
            "ModDex sort query values");

        var invalidSortRejected = false;
        try
        {
            await connector.GetPacksPageAsync(1, (ModPackSortOrder)int.MaxValue);
        }
        catch (ArgumentOutOfRangeException)
        {
            invalidSortRejected = true;
        }

        Check(invalidSortRejected && sortingHandler.Requests.Count == sortOrders.Length,
            "Invalid sort order rejected before sending a request");
    }
    Console.WriteLine("Modpack sorting checks passed.");

    const string searchQuery = "Create: Above & Beyond";
    var searchHandler = new ModDexResponse((request, _) => Task.FromResult(
        request.RequestUri!.Query.Contains("page=1&", StringComparison.Ordinal)
            ? PackPageResponse(1, 1, "https://moddex.gg/api/v2/projects?type=modpack&per_page=32&page=2")
            : PackPageResponse(2, 1, null)));
    using (var client = new HttpClient(searchHandler))
    {
        var paginator = new ModPackPaginator(new ConnectorMd(client), ModPackSortOrder.RecentlyUpdated, searchQuery);
        Check(await paginator.LoadNextPageAsync() && await paginator.LoadNextPageAsync(),
            "Search results load across multiple pages");
        Check(searchHandler.Requests.Select(request => request.Query).SequenceEqual(new[]
        {
            "?type=modpack&per_page=32&page=1&sort=last_updated_at&q=Create%3A%20Above%20%26%20Beyond",
            "?type=modpack&per_page=32&page=2&sort=last_updated_at&q=Create%3A%20Above%20%26%20Beyond"
        }), "Search query is encoded and retained with sorting across pages");

        await new ConnectorMd(client).GetPacksPageAsync(1, searchQuery: "   ");
        Check(searchHandler.Requests[^1].Query == "?type=modpack&per_page=32&page=1&sort=bayesian_rating",
            "Empty search query preserves the unfiltered catalog request");
    }
    Console.WriteLine("Modpack search query checks passed.");

    var failedAttempt = 0;
    var retryHandler = new ModDexResponse((_, _) => Task.FromResult(++failedAttempt == 1
        ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        : PackPageResponse(1, 1, null)));
    using (var client = new HttpClient(retryHandler))
    {
        var paginator = new ModPackPaginator(new ConnectorMd(client));
        var failed = false;
        try
        {
            await paginator.LoadNextPageAsync();
        }
        catch (HttpRequestException)
        {
            failed = true;
        }

        Check(failed && paginator.HasError && paginator.NextPage == 1 && paginator.ModPacks.Count == 0,
            "Failed page is retryable without advancing");
        Check(await paginator.LoadNextPageAsync() && !paginator.HasError && paginator.ModPacks.Count == 1,
            "Failed page retry succeeds");
        Check(retryHandler.Requests.Count == 2 && retryHandler.Requests.All(request => request.Query.Contains("&page=1&", StringComparison.Ordinal)),
            "Retry requests the same page");
    }
    Console.WriteLine("Modpack retry checks passed.");

    var requestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseResponse = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var concurrentHandler = new ModDexResponse(async (_, token) =>
    {
        requestStarted.SetResult(true);
        await releaseResponse.Task.WaitAsync(token);
        return PackPageResponse(1, 1, null);
    });
    using (var client = new HttpClient(concurrentHandler))
    {
        var paginator = new ModPackPaginator(new ConnectorMd(client));
        var firstLoad = paginator.LoadNextPageAsync();
        await requestStarted.Task;
        Check(!await paginator.LoadNextPageAsync(), "Concurrent page request ignored");
        releaseResponse.SetResult(true);
        Check(await firstLoad && concurrentHandler.Requests.Count == 1 && paginator.ModPacks.Count == 1,
            "Only one concurrent page request is appended");
    }
    Console.WriteLine("Modpack concurrency checks passed.");

    var oldSortStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseOldSort = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var sortChangeHandler = new ModDexResponse(async (request, token) =>
    {
        if (request.RequestUri!.Query.Contains("sort=bayesian_rating", StringComparison.Ordinal))
        {
            oldSortStarted.SetResult(true);
            await releaseOldSort.Task.WaitAsync(token);
            return PackPageResponse(1, 1, null);
        }

        return PackPageResponse(101, 1, null);
    });
    using (var client = new HttpClient(sortChangeHandler))
    {
        var connector = new ConnectorMd(client);
        var oldPaginator = new ModPackPaginator(connector, ModPackSortOrder.HighestRanking);
        var currentPaginator = oldPaginator;
        var oldLoad = oldPaginator.LoadNextPageAsync();
        await oldSortStarted.Task;

        currentPaginator = new ModPackPaginator(connector, ModPackSortOrder.Newest);
        Check(await currentPaginator.LoadNextPageAsync(), "New sort loads while old request is pending");
        releaseOldSort.SetResult(true);
        Check(await oldLoad, "Old sort request completes independently");
        Check(currentPaginator.ModPacks.Single().Name == "Pack 101"
            && oldPaginator.ModPacks.Single().Name == "Pack 1",
            "Pending old-sort results remain isolated from current results");
        Check(sortChangeHandler.Requests.Select(request => request.Query).SequenceEqual(new[]
        {
            "?type=modpack&per_page=32&page=1&sort=bayesian_rating",
            "?type=modpack&per_page=32&page=1&sort=published_at"
        }), "Sort change starts a fresh first page");
    }
    Console.WriteLine("Modpack sort-change isolation checks passed.");

    var oldSearchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseOldSearch = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var searchChangeHandler = new ModDexResponse(async (request, token) =>
    {
        if (request.RequestUri!.Query.Contains("q=old", StringComparison.Ordinal))
        {
            oldSearchStarted.SetResult(true);
            await releaseOldSearch.Task.WaitAsync(token);
            return PackPageResponse(1, 1, null);
        }

        return PackPageResponse(101, 1, null);
    });
    using (var client = new HttpClient(searchChangeHandler))
    {
        var connector = new ConnectorMd(client);
        var oldPaginator = new ModPackPaginator(connector, searchQuery: "old query");
        var currentPaginator = oldPaginator;
        var oldLoad = oldPaginator.LoadNextPageAsync();
        await oldSearchStarted.Task;

        currentPaginator = new ModPackPaginator(connector, searchQuery: "new query");
        Check(await currentPaginator.LoadNextPageAsync(), "New search loads while the previous query is pending");
        releaseOldSearch.SetResult(true);
        Check(await oldLoad, "Previous search request completes independently");
        Check(currentPaginator.ModPacks.Single().Name == "Pack 101"
            && oldPaginator.ModPacks.Single().Name == "Pack 1",
            "Previous search results remain isolated from the active query");
        Check(searchChangeHandler.Requests.Select(request => request.Query).SequenceEqual(new[]
        {
            "?type=modpack&per_page=32&page=1&sort=bayesian_rating&q=old%20query",
            "?type=modpack&per_page=32&page=1&sort=bayesian_rating&q=new%20query"
        }), "Search changes start fresh, query-specific first pages");
    }
    Console.WriteLine("Modpack search-change isolation checks passed.");
}
finally
{
    root.Delete(recursive: true);
}

sealed class ReleaseResponse(string body) : HttpMessageHandler
{
    public int Count { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Count++;
        if (request.RequestUri?.AbsolutePath != "/repos/Bright1337/blauncher/releases/latest")
            throw new Exception("Unexpected release URL");
        if (body == "offline") throw new HttpRequestException();
        return Task.FromResult(new HttpResponseMessage(body == "404"
            ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        });
    }
}

sealed class ModDexResponse(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly List<Uri> _requests = [];

    public IReadOnlyList<Uri> Requests
    {
        get
        {
            lock (_requests) return _requests.ToArray();
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        lock (_requests) _requests.Add(request.RequestUri!);
        return await respond(request, token);
    }
}

sealed class TestJSRuntime : IJSRuntime
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        => ValueTask.FromResult(default(TValue)!);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        => ValueTask.FromResult(default(TValue)!);
}

sealed class TestGameRunner : IInstanceGameRunner
{
    public Task LaunchAsync(
        InstanceData instance,
        string playerName,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken = default)
    {
        progress.Report(new LaunchProgressUpdate("DownloadingGame", 50));
        return Task.CompletedTask;
    }
}

sealed class TestJavaDiscovery(IEnumerable<JavaRuntime>? system = null) : IJavaDiscovery
{
    private readonly List<JavaRuntime> _system = system?.ToList() ?? [];

    public List<JavaRuntime> Managed { get; set; } = [];

    public Task<List<JavaRuntime>> FindAsync() => Task.FromResult(_system.ToList());

    public Task<List<JavaRuntime>> FindManagedAsync(string directory) => Task.FromResult(Managed.ToList());
}

sealed class TestManagedJavaInstaller(
    Func<string, string, IProgress<LaunchProgressUpdate>, CancellationToken, Task<JavaRuntime>> install)
    : IManagedJavaInstaller
{
    public int Calls { get; private set; }

    public Task<JavaRuntime> InstallAsync(
        string gameVersion,
        string gameDirectory,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken)
    {
        Calls++;
        return install(gameVersion, gameDirectory, progress, cancellationToken);
    }
}

sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Updates { get; } = [];

    public void Report(T value) => Updates.Add(value);
}

sealed class ControlledGameRunner(bool blockUntilReleased = false, bool fail = false) : IInstanceGameRunner
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task LaunchAsync(
        InstanceData instance,
        string playerName,
        IProgress<LaunchProgressUpdate> progress,
        CancellationToken cancellationToken = default)
    {
        progress.Report(new LaunchProgressUpdate("DownloadingGame", 35));
        Started.TrySetResult();
        if (blockUntilReleased) await Release.Task.WaitAsync(cancellationToken);
        if (fail) throw new IOException("Expected test failure");
    }
}
