# Releasing

A release is a **GitHub release**, made by `.github/workflows/release.yml` from a version tag. It attaches the files people install by hand: the `Sagaro.Rules` and `Sagaro.Rules.Essentials` packages, the `Sagaro.Rules.Cli` tool package, the VS Code and Visual Studio VSIXs, and `SHA256SUMS.txt`. Publishing to NuGet.org, the Visual Studio Marketplace or Open VSX is **deferred** (design.md, Decisions). The Claude Code plugin publishes from the same tag (`release-claude-plugin.yml`, to the `claude-plugin-dist` branch its marketplace points at).

## Versioning

- **One place:** `VersionPrefix` in the root `Directory.Build.props` (currently `0.1.0`). Semantic Versioning.
- **Prereleases:** add a suffix at pack time, `-VersionSuffix preview.1` → `0.1.0-preview.1`. Leave `VersionSuffix` empty in the file.
- **Why not MinVer / Nerdbank.GitVersioning:** they derive the version from git tags, which needs full-history clones in CI and another build dependency. One release line, released by hand, doesn't need that. Revisit if releases become frequent or automated.
- **Tags:** `v<version>`, e.g. `v0.1.0`, on a commit on `main`. The release workflow fails if the tag isn't on `main` or its version isn't `VersionPrefix`. A suffix (`v0.2.0-preview.1`) packs with that `VersionSuffix` and makes a prerelease; the plugin publish skips prerelease tags.
- **Everything that ships has the version**: `VersionPrefix`, `extensions/vscode/package.json`, `extensions/vs/.../source.extension.vsixmanifest`, `extensions/claude/.claude-plugin/plugin.json` and `.claude-plugin/marketplace.json`. `tools/build-release.ps1` fails if one differs.

## Cut a release

1. **Changelog.** In `CHANGELOG.md`, move the `Unreleased` entries into a `## [x.y.z] - YYYY-MM-DD` section (keep an empty `Unreleased`), and update the compare links at the bottom. The package's release notes are taken from this section, so write them for users.
2. **Bump the version.** Set `VersionPrefix` in `Directory.Build.props` to `x.y.z`, and the same version in the four manifests listed under Versioning.
3. **Verify.**
   ```powershell
   dotnet test                     # includes the package tests
   ./tools/build-release.ps1       # pack-and-verify, the CLI tool, both VSIXs -> artifacts/release/, notes -> artifacts/release-notes.md
   ```
   `build-release.ps1` needs Windows and Visual Studio 2026 (or Build Tools) for the VS extension. For a prerelease: `-VersionSuffix preview.1`. A dry run in CI: *Actions > Release > Run workflow* (or `gh workflow run release.yml --ref <branch>`) uploads the same files as a workflow artifact without creating a release; a PR that changes the release tooling runs it too.
4. **Merge to main, then tag the merge commit and push the tag.**
   ```powershell
   git switch main && git pull
   git tag -a vx.y.z -m "Sagaro Rules x.y.z"
   git push origin vx.y.z
   ```
5. **Check the release.** The Release workflow builds everything again on `windows-latest`, verifies the package from a clean consumer, and creates the GitHub release *Sagaro Rules vx.y.z* with the files and the CHANGELOG section as notes. Release Claude Code plugin pushes the plugin to `claude-plugin-dist`. If the run fails before the release exists, delete the tag (`git push origin :refs/tags/vx.y.z`), fix on main and tag again; once a release is published, fix forward with a new patch version.

## Later, once a feed is chosen

- Add a `dotnet nuget push` step to `release.yml` with the feed's API key from a repository secret.
- Publish the extensions (`sagaro-rules-vscode-x.y.z.vsix`, `Sagaro.Rules.VisualStudio-x.y.z.vsix`) once a Marketplace publisher is chosen. The VS Code publisher id in `extensions/vscode/package.json` (`sagaro`) is a placeholder until then.
