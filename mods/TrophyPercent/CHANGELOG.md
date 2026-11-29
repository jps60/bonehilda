# 1.6.0

- Record local participating kills independently when vanilla stats miss them; persist the fallback with the character.
- Keep pinned trophies visible at zero kills and show the recorded kill total.
- Read exact zero-star game drop counters, respect NoPseudoDrops, and replace misleading countdown estimates with an explicit base percentage when the counter is unavailable.
- Follow MinimalStatusEffects' live HUD bounds optionally, retaining standalone positioning without that mod.
- Build as one standalone TrophyPercent.dll, preserving the existing plugin GUID and pins.
