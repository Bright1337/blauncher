# McLauncher

Run `dotnet run --project src/McLauncher` with the .NET 10 SDK, WebView2 on Windows or GTK 3 and WebKitGTK on Linux. The shell uses sample data. Account sign-in, downloads and game launch are future work.

## Single-file builds

```sh
dotnet publish src/McLauncher -c Release -r win-x64 -p:PublishProfile=SingleFile -o bin/dist/win-x64
dotnet publish src/McLauncher -c Release -r linux-x64 -p:PublishProfile=SingleFile -o bin/dist/linux-x64
```

Each executable includes .NET and extracts files to the runtime cache so Photino can read the web assets. This produces SDK warning NETSDK1244. The system webview is still required. After copying the Linux build from Windows, run `chmod +x McLauncher`.

## First launch

The SingleFile profile enables installation. Development runs skip setup. The wizard defaults to the current user's local application data folder under McLauncher/app. Instances follow the launcher folder until a custom location is entered. Installation copies the executable, creates the instances and java folders, and saves config.json. Existing executable and config files are protected from replacement.

The per-user install.json contains the installed folder path. Windows uses `%LOCALAPPDATA%\McLauncher`. Linux uses `$XDG_DATA_HOME/McLauncher` or `~/.local/share/McLauncher`. Subsequent downloads launch that installed copy. This does not focus a running window.

Java discovery reads release metadata from JAVA_HOME, PATH and common installation directories. The default policy prefers a matching system Java major version. The other policies restrict selection to system or managed Java. Managed paths follow `java/<major>/bin` under the install folder. Runtime downloading and game startup are still pending.

Run `dotnet run --project tests/InstallerChecks` for isolated installation and release checks.

## GitHub builds and updates

The Build launcher workflow produces Windows and Linux x64 artifacts. Extract the executable from the Actions archive. On Linux run `chmod +x McLauncher` after extraction. Tag builds use `vMAJOR.MINOR.PATCH` as the executable version without the v prefix. Untagged builds use the project version (default 1.0.0). The workflow does not publish releases.

The main window checks Bright1337/blauncher once per session for a newer stable GitHub release. While the repository is private, set BLAUNCHER_GITHUB_TOKEN in the launcher process environment to a personal token restricted to read-only Contents access for this repository. Never ship a token in a build. Public releases need no token. Missing access, network failures and unsupported tags leave the badge hidden.

## Translation packs

Copy [the English template](src/McLauncher/Localization/en-US.json) to `Localization/fr-FR.json` beside the executable, creating the folder if needed. English is bundled. For source builds use src/McLauncher/Localization. Keep version as a string, set author, use a unique language tag such as fr-FR and supply a description for the picker. Translate the values under strings and keep the keys. Save as UTF-8 and restart.

Startup uses the system UI language if it matches a pack. Settings changes language for this session. Missing entries use English. Keep the original English file installed.

## Integration

Program.cs wires services into Blazor. App.razor owns navigation, Components contains the shared frame and Platform implements IWindowControls. Replace SampleInstance.Recent with an injected instance provider when connecting the game backend.
