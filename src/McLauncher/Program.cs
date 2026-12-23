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
