# Releasing

Sagaro Rules ships as the `Sagaro.Rules` NuGet package. Publishing is **deferred until a feed is chosen** (design.md, Decisions), so a release today is a verified local `.nupkg` plus a git tag.

## Versioning

- **One place:** `VersionPrefix` in the root `Directory.Build.props` (currently `0.1.0`). Semantic Versioning.
- **Prereleases:** add a suffix at pack time, `-VersionSuffix preview.1` → `0.1.0-preview.1`. Leave `VersionSuffix` empty in the file.
- **Why not MinVer / Nerdbank.GitVersioning:** they derive the version from git tags, which needs full-history clones in CI and another build dependency. One release line, released by hand, doesn't need that. Revisit if releases become frequent or automated.
- **Tags:** `v<version>`, e.g. `v0.1.0`, on the commit that was packed.

## Cut a release

1. **Changelog.** In `CHANGELOG.md`, move the `Unreleased` entries into a `## [x.y.z] - YYYY-MM-DD` section (keep an empty `Unreleased`), and update the compare links at the bottom. The package's release notes are taken from this section, so write them for users.
2. **Bump the version.** Set `VersionPrefix` in `Directory.Build.props` to `x.y.z`.
3. **Verify.**
   ```powershell
   dotnet test                     # includes the package tests
   ./tools/pack-and-verify.ps1     # packs artifacts/packages/Sagaro.Rules.x.y.z.nupkg and checks it from a clean consumer
   ```
   For a prerelease: `./tools/pack-and-verify.ps1 -VersionSuffix preview.1`.
4. **Commit and tag.**
   ```powershell
   git commit -am "chore(release): x.y.z"
   git tag -a vx.y.z -m "Sagaro Rules x.y.z"
   ```
5. **Hand out the package.** Share `artifacts/packages/Sagaro.Rules.x.y.z.nupkg` (CI also uploads it as the `Sagaro.Rules-nupkg` artifact). Consumers add the folder that holds it as a package source in their `nuget.config`, as `samples/PackageConsumer/nuget.config` does.

## Later, once a feed is chosen

- Push the tag; a release workflow packs on the tag, runs `tools/pack-and-verify.ps1`, and runs `dotnet nuget push` with the feed's API key from a repository secret.
- Publish the extensions (`artifacts/sagaro-rules-0.1.0.vsix`, `artifacts/Sagaro.Rules.VisualStudio.vsix`) once a Marketplace publisher is chosen. The VS Code publisher id in `extensions/vscode/package.json` (`sagaro`) is a placeholder until then.
