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
- Only push within the permissions below.
- Inspect staged changes before committing. Exclude credentials, player data and build output.

## GitHub permissions
- Use https://github.com/Bright1337/blauncher as origin. These permissions apply only to this repository and work requested by the user.
- Fetch and pull changes. Prefer fast-forward pulls and preserve local work.
- Create and push development branches. Ask before pushing directly to main or the default branch.
- Create and manage issues and pull requests. Ask before merging into the default branch.
- Configure GitHub Actions. Keep workflow permissions minimal and never commit secrets.
- Ask before publishing releases, force-pushing or deleting remote branches.
