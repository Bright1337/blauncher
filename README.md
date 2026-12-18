# McLauncher

Run `dotnet run --project src/McLauncher` with the .NET 10 SDK, WebView2 on Windows or GTK 3 and WebKitGTK on Linux. The shell uses sample data. Account sign-in, downloads and game launch are future work.

## Translation packs

Copy Localization/en-US.json beside the executable into the same folder under a new name such as fr-FR.json. For source builds use src/McLauncher/Localization. Keep version as a string, set author, use a unique language tag such as fr-FR and supply a description for the picker. Translate the values under strings and keep the keys. Save as UTF-8 and restart.

Startup uses the system UI language if it matches a pack. Settings changes language for this session. Missing entries use English. Keep the original English file installed.

## Integration

Program.cs wires services into Blazor. App.razor owns navigation, Components contains the shared frame and Platform implements IWindowControls. Replace SampleInstance.Recent with an injected instance provider when connecting the game backend.
