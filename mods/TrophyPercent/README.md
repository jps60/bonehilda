# TrophyPercent 1.6.1

Standalone Valheim trophy tracker maintained by **Swiftfingers**, based on Combifightet's TrophyPercent. Replaces the original TrophyPercent DLL; it is not an add-on patch. Requires BepInEx 5 and the current Valheim game assemblies. MinimalStatusEffects is optional and is never bundled.

Pin trophies in the inventory trophy screen or set `General.PinnedTrophies` in `BepInEx/config/Combifightet.TrophyPercent.cfg`. Existing pins and the plugin GUID are preserved. Pinned trophies remain visible even with zero kills.

The HUD and trophy tooltips show lifetime kills recorded by Valheim, with a saved per-character fallback for locally owned enemies killed with your participation. This catches local kills that never reach the game's normal statistics. Other players' unrelated kills are excluded. Remote kills still rely on Valheim's normal statistics; this client mod does not invent a server counter or reconstruct unrecorded historical kills.

For drop chances at or below 30%, the mod reads Valheim's exact local pseudo-drop counter using the game's hash and truncation rule. Zero means the next kill. Star tiers have separate counters: the HUD explicitly reports the zero-star tier, not whichever tier happens to have the smallest count. With no local counter it displays the base drop percentage and `counter unknown`. With pseudo drops disabled it displays the base chance. Kills do not turn independent random drops into a guarantee. This mod never changes drop rates or the game's counters.

With MinimalStatusEffects loaded, the pinned list follows the bottom of its visible status graphics in LateUpdate, including changes in count, position, scale, and spacing. Trophy icons align with the effects' icon column, with compact two-line labels to their right: name and kill count, then drop information. With no effects, it sits below the top of the status list. Configure `HUD.FollowMinimalStatusEffects` and `HUD.EffectGap`; without that mod, `HUD.Position` controls the top-right offset. The overlay does not block mouse clicks.

## Build and install

Run `./build.ps1 -Dotnet C:/path/to/dotnet.exe` here. Override `-GameManaged` and `-BepInExCore` for another installation. Build inputs are local game libraries and are never redistributed. The output is `dist/TrophyPercent-1.6.1.zip` at the repository root.

Import the ZIP into r2modman, removing/disabling the original TrophyPercent first, or replace its `TrophyPercent.dll` with the packaged DLL. Do not enable two copies. Restart Valheim to load it. No server mod or MinimalStatusEffects installation is required.

## Validation and provenance

17 regression checks exercise the production tracking code with game API doubles: missed vanilla stats, delayed vanilla updates, duplicate deaths, ownership, assists, character save/reload, exact counter keys, star isolation, zero counters, flat random drops and NoPseudoDrops. Compilation and an API reference audit target the installed Valheim libraries. A live screenshot of 1.6.0 confirmed displayed kill counts and exposed the incorrect right-aligned HUD; 1.6.1 corrects that layout. In-game visual validation of 1.6.1 remains pending until restart; no second game instance was started.

Original source: https://github.com/Combifightet/ValheimTrophyPercent at commit `9af9d553f8ea731c70b31a6eb004f8ed1ebb016b`. The original trophy catalog, sorting, trophy screen and pin controls are credited to Combifightet. New tracking, optional HUD positioning, build scripts and regression checks are by Swiftfingers. Upstream did not include a license file; no ownership of its original work is claimed.
