using System.Globalization;
using McLauncher;
using McLauncher.Instances;
using McLauncher.Installation;
using McLauncher.Localization;
using McLauncher.ModDex;
using McLauncher.Platform;
using McLauncher.Updates;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        var installation = InstallationService.Current();
#if INSTALLABLE
        var config = installation.Read();
        if (config != null && installation.Redirect(config)) return;
        var setup = config == null;
#else
        const bool setup = false;
#endif
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        IoManager.Init();
        var builder = PhotinoBlazorAppBuilder.CreateDefault();
        builder.RootComponents.Add<App>("app");
        builder.Services.AddSingleton(new StartupMode(setup));
        builder.Services.AddSingleton<IInstallation>(installation);
        builder.Services.AddSingleton<IInstanceRepository>(_ =>
            new InstanceRepository(IoManager.InstancesPath, installation.Read));
        builder.Services.AddSingleton<IJavaDiscovery, JavaDiscovery>();
        builder.Services.AddSingleton<MinecraftHttpClient>();
        builder.Services.AddSingleton<IManagedJavaInstaller>(services => new CmlLibManagedJavaInstaller(
            services.GetRequiredService<MinecraftHttpClient>(),
            services.GetRequiredService<IJavaDiscovery>(),
            IoManager.JavaPath));
        builder.Services.AddSingleton<IJavaRuntimeManager>(services => new JavaRuntimeManager(
            services.GetRequiredService<IJavaDiscovery>(),
            services.GetRequiredService<IManagedJavaInstaller>(),
            IoManager.JavaPath));
        builder.Services.AddSingleton<DownloadProgressService>();
        builder.Services.AddSingleton<IInstanceGameRunner>(services => new CmlLibGameRunner(
            services.GetRequiredService<MinecraftHttpClient>(),
            services.GetRequiredService<IJavaRuntimeManager>(),
            installation.Read,
            IoManager.JavaPath));
        builder.Services.AddSingleton<InstanceLaunchCoordinator>();
        builder.Services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(8) });
        builder.Services.AddSingleton<IForgeVersionCatalog>(services =>
            new ForgeVersionCatalog(services.GetRequiredService<HttpClient>()));
        builder.Services.AddSingleton<ILoaderVersionCatalog>(services =>
            new LoaderVersionCatalog(services.GetRequiredService<HttpClient>()));
        builder.Services.AddSingleton(services => new ConnectorMd(services.GetRequiredService<HttpClient>()));
        builder.Services.AddSingleton<IReleaseCheck>(services => new GitHubUpdates(
            services.GetRequiredService<HttpClient>(), typeof(Program).Assembly.GetName().Version!,
            Environment.GetEnvironmentVariable("BLAUNCHER_GITHUB_TOKEN")));
        var executableFolder = Path.GetDirectoryName(Environment.ProcessPath!)!;
        builder.Services.AddSingleton(new Translations("Localization", CultureInfo.CurrentUICulture.Name,
            Path.Combine(executableFolder, "Localization")));
        Photino.NET.PhotinoWindow main = null!;
        builder.Services.AddSingleton<IWindowControls>(_ => new WindowControls(main));
        var app = builder.Build();
        var window = main = app.MainWindow;
        window.SetTitle("BLauncher").SetChromeless(true).SetResizable(true)
            .SetMinSize(360, 320).SetSize(1080, 700).Center();
        app.Run();
    }
}
