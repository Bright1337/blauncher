# McLauncher

## Technology
- C# and Photino.Blazor.
- Prefer C#, Razor and CSS over JavaScript.
- Avoid unnecessary dependencies.

## Architecture
- Support Windows and Linux. Keep OS calls in Platform behind injected interfaces.
- Keep layout and feature components separate. Keep file access out of Razor.
- Put visible text and accessible labels in Localization/en-US.json. Preserve header fields and stable keys. Fall back to English for missing strings.
- Check keyboard access, narrow portrait and ultrawide layouts, and both sidebar states when changing the shell.
- Verify native window behavior on both platforms when available. Report untested platforms.

## Git and authorship
- Commit AI-generated changes separately.
- Use the Git author name "Codex".
- Never include existing human changes in AI commits.
- Ask before committing changes of mixed authorship.
- Make small, meaningful commits.
- Run relevant tests before committing.
- Never squash or rewrite existing history without permission.
- Never push without permission.
- Inspect staged changes before committing. Exclude credentials, player data and build output.
