# TrophyPercent upstream integration candidate

Prepared locally for https://github.com/Combifightet/ValheimTrophyPercent, against `master` commit `9af9d553f8ea731c70b31a6eb004f8ed1ebb016b`. No upstream branch or pull request has been pushed or opened. Explicit user instruction is required before doing so.

The adjacent `TrophyPercent.patch` is a complete Git patch rooted at upstream's repository, not at this Valheim workspace. It includes the kill tracking, stale-counter correction, optional MinimalStatusEffects positioning, compact pinned rows and regression tests developed here. It excludes Bonehilda, standalone release and profile installation scripts, personal reference paths, fork artwork, release versions and rebranding. Upstream retains author `Combifightet`, version `1.4.0`, plugin GUID and config file identity. The maintainer can choose a release version when accepting the change; the changelog uses an Unreleased section.

## Review changes

- Replace the old reflection guesses and repeating lifetime-kill estimates with explicitly observed local loot counters. A saved multiplayer counter is not treated as authoritative. Credited kills invalidate previous observations; local loot generation can re-establish them. The display explains the local-owner limitation instead of predicting a remote owner's future drops.
- Keep per-character fallback counts without modifying vanilla achievement statistics. Unlike the shipped standalone build, this candidate uses weak in-memory duplicate-death protection instead of writing a marker to the world ZDO. New fallback keys use the upstream plugin namespace; the standalone namespace remains readable for migration.
- Retain dynamic, optional HUD positioning with no MinimalStatusEffects assembly or manifest dependency. Keep vanilla HUD transforms as the integration boundary.
- Preserve .NET Framework 4.8 and add configurable paths for current game and BepInEx reference libraries. Prefer explicit paths over bundled stale copies and prevent reference libraries from being copied to output. No game DLL changes are included.

The candidate is deliberately separate from the installed 1.6.2 release. This preparation does not replace the user's running plugin or publish a new mod release. The current standalone sources remain under `mods/TrophyPercent`; the patch carries the additional integration cleanup described above. Future changes must update and revalidate this candidate rather than submitting the standalone workspace wholesale.

## Apply and validate

In a clean upstream checkout at the base commit:

```powershell
git apply --check --index /path/to/TrophyPercent.patch
git apply --index /path/to/TrophyPercent.patch
dotnet run --project tests/Tracking.Checks.csproj -c Release
dotnet build ValheimTrophyPercent/ValheimTrophyPercent.csproj -c Release `
  -p:GameManaged="$env:VALHEIM_MANAGED" -p:BepInExCore="$env:BEPINEX_CORE"
```

Set the two environment variables to the installed game's Managed directory and the profile's BepInEx/core directory. See the patch's `docs/DEVELOPMENT.md` for details and the manual gameplay matrix.

Verified on November 29, 2026:

- The patch applies cleanly with `git apply --index` in a fresh clone at the exact base.
- All 30 tracking regression checks pass against the patched production source with API doubles.
- The patched upstream project builds with zero warnings and zero errors using the installed game references.
- The installed-game API audit resolves all 152 references, reflection contracts and Harmony targets in the candidate assembly.
- No proprietary DLL, fork release tooling, absolute machine path or author/version takeover is included in the patch.

These checks do not establish in-game UI or multiplayer correctness. Live observation of the earlier standalone build showed Neck kills increasing from 87 to 89 while its countdown stayed at 31. The patch addresses that stale-counter failure, but gameplay verification after restart, remote ownership, character/world changes, nomap, UI scaling and long localized trophy names remain outstanding. The candidate should not be represented to upstream as fully gameplay-validated yet.
