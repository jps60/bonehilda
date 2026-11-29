# Project scope

This is a Valheim workspace for mod development, gameplay tools, configuration, assets, and experiments. Bonehilda is one mod within that broader scope. Follow the user's requested Valheim task without assuming every change belongs to Bonehilda.

Keep each mod's identity, versions, dependencies, and release artifacts separate. The Bonehilda delivery workflow below applies to requested Bonehilda builds; unrelated Valheim work should use its own appropriate checks and packaging.

## TrophyPercent upstream compatibility

Keep TrophyPercent fixes suitable for integration into https://github.com/Combifightet/ValheimTrophyPercent. Preserve upstream's author, version ownership, plugin identity and project layout in the upstream proposal; keep standalone packaging and profile installation separate. Maintain the reviewed patch and validation notes in `docs/upstream` when changing the proposed integration.

Do not create or push a TrophyPercent pull request until the user explicitly instructs you to. Preparing and checking a local patch does not authorize publishing it.

# Bonehilda delivery instructions

The user has authorized the following standing workflow for every requested build:

- Build and check the completed change, then commit and push its source to GitHub.
- Publish a GitHub release for the matching version with the built `Bonehilda-<version>.zip` attached. Verify the public download matches the local archive.
- Install the completed build in the user's existing r2modman profile when working in their installed environment.

Use `scripts/build.ps1` for the checked build and package. Use `scripts/publish-release.ps1` after committing and pushing. Keep the plugin constant, project version, README, and release version aligned.

Use **Swiftfingers** as the author displayed in mod managers for all future versions. Keep the project Authors metadata, generated package author, and installed profile authorName aligned.

Never stop the user's Valheim or r2modman process. Never start another Valheim instance while one is running. Isolated headless probes must preserve the user's graphics settings and use private saves and plugins.

Mute every headless game probe from startup using the private probe's audio listener; preserve the user's normal audio settings. Do not run audible headless tests.
