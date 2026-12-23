# Releasing

A release is made by `.github/workflows/release.yml` from a version tag. It builds and verifies every file once, publishes `Sagaro.Rules`, `Sagaro.Rules.Essentials` and the `Sagaro.Rules.Cli` tool to **NuGet.org**, then makes a **GitHub release** with those same files, the VS Code and Visual Studio VSIXs people install by hand, and `SHA256SUMS.txt`. Publishing to the Visual Studio Marketplace or Open VSX is deferred. The Claude Code plugin publishes from the same tag (`release-claude-plugin.yml`, to the `claude-plugin-dist` branch its marketplace points at), as soon as the tag is pushed: it doesn't wait for this workflow or for the approval below.

## Versioning

- **One place:** `VersionPrefix` in the root `Directory.Build.props` (currently `0.2.0`). Semantic Versioning.
- **Prereleases:** add a suffix at pack time, `-VersionSuffix preview.1` → `0.2.0-preview.1`. Leave `VersionSuffix` empty in the file.
- **Why not MinVer / Nerdbank.GitVersioning:** they derive the version from git tags, which needs full-history clones in CI and another build dependency. One release line, released by hand, doesn't need that. Revisit if releases become frequent or automated.
- **Tags:** `v<version>`, e.g. `v0.2.0`, on a commit on `main`. The release workflow fails if the tag isn't on `main` or its version isn't `VersionPrefix`. A suffix (`v0.2.0-preview.1`) packs with that `VersionSuffix` and makes a **GitHub prerelease only**: NuGet.org and the plugin skip it, because a NuGet.org version is permanent and a preview is for trying files out.
- **Everything that ships has the version**: `VersionPrefix` in the root and in `extensions/vs/Directory.Build.props`, `extensions/vscode/package.json`, `extensions/vs/.../source.extension.vsixmanifest`, `extensions/claude/.claude-plugin/plugin.json` and `.claude-plugin/marketplace.json`. (`package-lock.json` follows `package.json`.) `tools/build-release.ps1` fails if one differs.

## Cut a release

1. **Changelog.** In `CHANGELOG.md`, move the `Unreleased` entries into a `## [x.y.z] - YYYY-MM-DD` section (keep an empty `Unreleased`), and update the compare links at the bottom. The package's release notes are taken from this section, so write them for users.
2. **Bump the version.** Set `VersionPrefix` in `Directory.Build.props` to `x.y.z`, and the same version in the other files listed under Versioning. Then update the version in the install steps of `README.md`, `src/Sagaro.Rules.Package/README.md` and `packs/Sagaro.Rules.Essentials/README.md`: the last two ship inside the packages.
3. **Verify.**
   ```powershell
   dotnet test                     # includes the package tests
   ./tools/build-release.ps1       # the packages and the tool, each verified, both VSIXs -> artifacts/release/, notes -> artifacts/release-notes.md
   ```
   `build-release.ps1` needs Windows and Visual Studio 2026 (or Build Tools) for the VS extension. For a prerelease: `-VersionSuffix preview.1`. A dry run in CI: *Actions > Release > Run workflow* (or `gh workflow run release.yml --ref <branch>`) uploads the same files as a workflow artifact and publishes nothing; a PR that changes the release tooling runs it too.
4. **Merge to main, then tag the merge commit and push the tag.**
   ```powershell
   git switch main && git pull
   git tag -a vx.y.z -m "Sagaro Rules x.y.z"
   git push origin vx.y.z
   ```
5. **Approve the upload.** The Release workflow builds everything again on `windows-latest` and verifies the packages and the tool in clean projects. Then *Publish to NuGet.org* waits for the `nuget` environment's reviewer. This is the last point where nothing is permanent: check the build job's summary, and its artifact if in doubt, then approve.
6. **Check the release.** The job pushes the three packages and waits until NuGet.org serves them, usually under 15 minutes. Then the workflow creates the GitHub release *Sagaro Rules vx.y.z* with the files and the CHANGELOG section as notes. Release Claude Code plugin pushes the plugin to `claude-plugin-dist`.
7. **Check this repo with it.** In a pull request, set `SagaroSelfCheckVersion` in `src/SelfCheck.targets` to `x.y.z`, once NuGet.org serves it ([packaging.md](packaging.md#this-repo-checks-itself)).

## One-time setup

The workflow uses NuGet.org's [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): GitHub proves which repo, workflow and environment is running, and NuGet.org answers with a key that lasts an hour. No API key is stored, so none can leak or expire. The policy belongs to an owner and can allow new package ids, so it covers the first upload too.

**GitHub**, *Settings > Environments > New environment*, named `nuget`:

- Required reviewers: the maintainer. Leave *Prevent self-review* off if you are the only one.
- Deployment branches and tags: *Selected branches and tags*, with one rule of type **Tag**: `v*.*.*`.
- Environment variables: `NUGET_USER`, the NuGet.org **profile name** (not the email address) of the account that creates the policy below.

**NuGet.org**, *your user name > Trusted Publishing*, a new policy:

| Field | Value |
|---|---|
| Policy Name | `sagaro-rules release` |
| Package Owner | The account or organization that will own the packages |
| CI/CD Provider | GitHub Actions |
| Repository Owner | `KhaiStimpson` |
| Repository | `sagaro-rules` |
| Workflow File | `release.yml` |
| Environment | `nuget` |
| Select Scopes | *Push*, with *Push new packages and package versions* |
| Glob Patterns and Packages | `Sagaro.Rules`, `Sagaro.Rules.Essentials` and `Sagaro.Rules.Cli`, on separate lines |

If the policy says it is active for 7 days only, release within that time or activate it again; the first use makes it permanent. After the first release the scope can be narrowed to *Push only new package versions*.

## When publishing fails

A version on NuGet.org can be unlisted, but never replaced or deleted. So the packages go up first and the GitHub release is only made once NuGet.org serves all three. `tools/publish-nuget.ps1` looks before it pushes, skips what is already there with the same content, and stops if the content differs, so running it again is safe.

**Use *Re-run failed jobs*, not *Re-run all jobs*.** It uses the files that were already built and verified; a rebuild may differ from what NuGet.org has.

| What happened | Do |
|---|---|
| The build failed | Nothing is published. Delete the tag (`git push origin :refs/tags/vx.y.z` and `git tag -d vx.y.z`), fix on main, tag again. The plugin may already be out; the new tag replaces it. |
| *Get a short-lived NuGet.org key* failed | Nothing is published. Compare the policy and `NUGET_USER` with the tables above, then *Re-run failed jobs*. |
| Some packages went up, others didn't | *Re-run failed jobs*: it skips the ones that are up and pushes the rest. They go up in the order `Sagaro.Rules`, `Sagaro.Rules.Essentials`, `Sagaro.Rules.Cli`. |
| The job timed out waiting for NuGet.org | Check [status.nuget.org](https://status.nuget.org) and the package's page. *Re-run failed jobs* once it is there. |
| The push output says the package ID is reserved, or answers 403 | Someone else owns the id or prefix, or the policy's owner or packages are wrong (each package must be listed, so one can fail after another went up). Fix that, then *Re-run failed jobs*. |
| All packages are up, but there is no GitHub release | *Re-run failed jobs*. It leaves a release that exists alone. |
| "different content", or a published package is wrong | Never move the tag. Unlist the bad version on NuGet.org (*Manage package > Listing*) and release a new patch version. |
| More than 90 days passed, so the build artifact is gone | If anything reached NuGet.org, release a new patch version. |

## Later

- Publish the extensions (`sagaro-rules-vscode-x.y.z.vsix`, `Sagaro.Rules.VisualStudio-x.y.z.vsix`) once a Marketplace publisher is chosen. The VS Code publisher id in `extensions/vscode/package.json` (`sagaro`) is a placeholder until then.
