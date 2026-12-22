using System.Globalization;
using McLauncher;
using McLauncher.Localization;
using McLauncher.Platform;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        var builder = PhotinoBlazorAppBuilder.CreateDefault();
        builder.RootComponents.Add<App>("app");
        var executableFolder = Path.GetDirectoryName(Environment.ProcessPath!)!;
        builder.Services.AddSingleton(new Translations("Localization", CultureInfo.CurrentUICulture.Name,
            Path.Combine(executableFolder, "Localization")));
        Photino.NET.PhotinoWindow main = null!;
        builder.Services.AddSingleton<IWindowControls>(_ => new WindowControls(main));
        var app = builder.Build();
        var window = main = app.MainWindow;
        window.SetTitle("McLauncher").SetChromeless(true).SetResizable(true)
            .SetMinSize(360, 320).SetSize(1080, 700).Center();
        app.Run();
    }
}
