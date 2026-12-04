# Changelog

## 0.4.47

- Stand dusting keeps going: when a pass ends she may carry straight on with another on the same display instead of stowing the duster. The chance is 60% after the first pass, 33% after the second and 18% after the third, with at most four passes. Later passes run the other way, use a stroke for the same face, and are joined by a lifted move.
- Each stroke family is matched to the display: the zone the feather tip sweeps while touching is laid on the display and scored by how much of it rides real surface, and how little the stroke had to shrink to fit. She picks among the strokes that fit nearly as well as the best one.
- Which strokes she uses is now limited to the ones her posture performs cleanly at that mount, height and size. Every stroke was run on every review display; combinations that brought her hand or elbow into her body are left out:
  - the rim arc on items lying on a stand and around small outlines;
  - flicks across a broad wall face or a wide freestanding front below chest height;
  - the front wipe on items lying flat and on wide round bodies below chest height;
  - the top sweep at chest height;
  - the overhead arc on freestanding carvings.
- Many newer items keep their mesh only on the graphics card. The plan now reads it back once per mesh, so their real surface is dusted instead of the stand's collider. This affected more than half of the items a stand accepts.
- Where the wrist would come close to her face (high strokes on a tall display), the duster swings out to her right and down about the feathers.
- A sudden change in surface depth (a carving's near side giving way to a deeper section) becomes a short ramp, resolved outward.
- Work nearly straight above her shoulder no longer flips the direction of her step and lean from one frame to the next.
- Multiplayer: other clients rebuild the bout from the owner's approach direction and shoulder height. Before, a reframed display (the Raven adornment) or a display near the edge of a height band could play a different motion for them.
- Review tools: a survey stages every hammer piece and every stand item at several heights and scores each stroke on it (`docs/animation-drafts/dust-survey.html`). Recordings now check that a rebuilt plan matches the owner's, and can run every allowed stroke on each display.

## 0.4.46

- Stand dusting reach fit: when the work is beyond a comfortable arm's length, she shifts her weight toward it and bends from the waist instead of locking her arm short of the display.
  - She steps in only for work in front of her, because stepping toward work at her side folds her elbow against her ribs.
  - She dips for low work, but never so far that her lap meets her own hand.
  - When low work comes in under her, she sits her hips back.
  - The waist bend is a pure lean, with no twist into her own arm.
- Displays larger than her stroke window are worked where most of their surface is. On an open carving the centre of its bounds can be empty air.
- Carvings that jut far out from their wall (the Raven adornment) are dusted along their long side, not on the tip.
- Low wall faces are wiped from shin height up, with the usual low-work handle angle.
- The self-clipping body model rounds off the ends of the torso. Before, a hand beyond her neck or a forearm below her hips counted as inside her.
- Recordings check the duster stem against the display's own mesh rather than its bounding box. The box over-reported on skeletons, dressed armor stands and carvings.

## 0.4.45

- The duster loop goes back to her left hip; her hammer hangs on the right.
- Stand dusting draws it with both hands instead of reaching across her pelvis. Her left hand lifts the duster off the loop and offers it handle-first in front of her. Her right hand takes it from her own side and carries it up to the work. Stowing runs the same in reverse.
- The draw and stow take a little longer (1.15 s and 1.0 s) to make room for the handoff.
- While she takes the duster her elbow swings out from her side. The hanging feathers no longer pass through her left thigh.

## 0.4.44

- Stand dusting gives the skeleton room to move:
  - The duster loop moves to her right hip, so she draws and stows it from her own side instead of reaching through her pelvis.
  - The carry lifts straight up off the hip before swinging out to the work.
  - She keeps her front toe clear and stands farther back at most heights.
  - Floor and low displays sit off her right side, so her arm hangs outside her leg.
  - Over-head work: she reaches up and out to the right of her face, angling the duster up rather than holding it like a trumpet at her mouth.
  - At walls she stays upright rather than leaning in.
  - At and above shoulder height her hand drops below the feathers.
  - When she works across her body her torso turns further toward the work.
- The arm solve checks the elbow, forearm, hand and duster against a simple body (oval torso, head, thighs) and swings the elbow outward when they would pass through her.
- Recordings measure self-clipping and whether her own legs stand inside the display. Structural checks now run after the first recording, so they no longer disturb it.

## 0.4.43

- Fix the review recordings: each frame is now its own engine frame. Unity skins meshes once per frame, so the old recorder showed the dress and body lagging the bones and duster, which read as jumpy, separating clothes. Shoo and sweep recordings had the same fault.
- Stand dusting: she reaches across to her belt loop and draws the duster, carries it up and tips it onto the display, then stows it the same way. The duster no longer snaps between belt and hand.
- Strokes follow a spline through their keys instead of stopping dead at each one. Surface tracking samples the feather fan's width and is smoothed; she aims the fan's centre rather than whichever single feather is outermost, which removes sideways wrist hops.
- Short flicks on flat items work steadily along the item and push the dust off the far end, instead of jumping side to side.
- She holds the duster low at a height-specific angle, stands back far enough at table height to extend her arm, and rests her free hand on her hip. Head, torso turn, weight shift and knee dip follow a slow focus path.
- Review page: 30 fps with profile, front three-quarter and top-down views. The table-height sword stand is the fully refined reference clip.
- Private probes: patch Valheim's audio managers to stay silent in rendered runs, mute the probe's Windows mixer session, record an audio timeline, and restore the remembered valheim.exe mixer entries afterwards.

## 0.4.42

- Draft branch only: stand and decoration dusting is playable in game through `bonehilda_dust`. Five reusable families (short flicks, broad sweep, rim follow, vertical wipe, overhead arc) are adapted per target from the displayed model's measured bounds, mount (vertical/horizontal stand, freestanding), shoulder-relative height band and shape.
- Covers item stands (both orientations; floor, low, table, chest and over-head heights), armor stands with equipment, pots, lava lanterns, Asksvin skeletons, wards, Raven/Wolf/Wood Dragon adornments, treasure chests and crystal walls.
- Contact paths follow the visible mesh's outer limit with feather clearance; handles are ray-tested against the display and tilted or lifted rather than clipped. Floor work crouches, overhead work leans back. Swapped items, removed targets, real work and dismissal cancel and restore the pose.
- Native two-angle captures of 15 staged displays with contact-error/handle-clearance measurements (`docs/animation-drafts/dust-review.html`). Automatic dusting does not yet pick these targets; that awaits visual review. Shoo gestures and Kvastur sweeps are unchanged from 0.4.41.
## 0.4.41

- Follow the original housekeeping PR's development process: authored runtime beats, fitted grip/IK, native two-angle captures and measured grip residuals. Add the reproducible private capture routine and native video review player.
- Replace periodic shoo timing with anticipation, an uneven guiding flick, a smaller second invitation and soft recovery; relax elbow planes while preserving native stride.
- Scale Kvastur from each maid's pose-independent skeleton lengths. Fit palms/fingers to measured shaft cross sections, distinguish working strokes from lifted resets, and add a small upper-body lean and gaze toward the rug. Sweeping remains a manual review feature.
- Keep expanded dusting targets and unresolved animation/audio quality in the review queue; stable main remains unchanged.

## 0.4.40

- Draft branch only: three additive upper-body shoo gestures (left, right, both) preserve stride and lower-body animation. Owner-selected pose/start time, native skeleton idle rattles, hammer-hand preference and interaction/dismissal preemption.
- Add bone/pose restoration checks and `bonehilda_shoo left|right|both` for review.
- Add three manual rug-sweeping previews using renderer-only native Kvastur geometry, with no creature/gameplay components. `bonehilda_sweep long|gather|fan [flip]` exposes uncertain tool-end/grip alignment for review. No automatic rug jobs are added.
- Add a reproducible schematic motion catalog: five dusting families across six mount heights and five shape bounds, plus three sweep trajectories. All requested target types and uncertain sound/pose/model combinations are retained in the review queue; new dusting eligibility remains pending.

## 0.4.39

- Merge tested tame avoidance and persistent area shooing into the stable release. Default shoo cone: 4 m, 120 degrees, active for 3 seconds; tames choose alternate safe retreats and can replan when blocked.
- Include the coffin build-HUD capacity fix and cached dress-label reflection that resolved placement-preview slowdown.
- Preserve existing configuration values, including the historically named Experimental section for shoo settings. No new animation or server-only AI mode is introduced.

## 0.4.38

- Cache UI types, properties and tooltip fields used by the Any dress cost label. Previously each preview frame repeatedly scanned loaded assemblies through Harmony's TypeByName helper, creating heavy CPU work while a coffin was selected.
- Keep the 0.4.37 HUD-capacity fix and all recipe/dress-selection behavior. Live placement frame-time validation requires restarting into this version.

## 0.4.37

- Fix repeated build-HUD IndexOutOfRangeException while previewing coffins whose ingredients plus crafting station exceed the native requirement slots. Allocate additional UI entries once, preserving all recipe costs and the station requirement.
- Reuse the expanded entries across preview frames; the native HUD hides unused entries when switching pieces. Add an isolated Unity capacity regression using all three real coffin recipes, including the station-slot bounds and repeated reuse. Rendered HUD validation remains an in-game check.

## 0.4.36

- Flatten crowd bypass movement onto the ground plane and recognize waypoint arrival horizontally, preventing height-only directions from reaching native turning code.
- Preserve facing for maids and tames actively yielding to them when a requested turn has no valid horizontal direction. Leave other creatures' turning behavior unchanged.
- With activity logging enabled, capture up to three guarded-turn traces and three remaining engine-message traces per session. Do not suppress Unity messages or change global logging settings. Live confirmation of the reported spam still requires restarting into this build.
- Add six regressions for zero, negligible, ordinary, NaN, infinite and overflowing planar directions.

## 0.4.35

- Experimental shooing now affects a forward cone (default 4 m / 120 degrees) for a configurable 3 seconds, following the maid and checking for new tames every half-second. Process up to 12 eligible tames per pulse, outermost first, preserving existing retreats and cooldowns.
- Search up to 30 retreat candidates at different angles and distances, avoiding routes through the maid and reserving separate destinations. Keep supported ground, body clearance, ward, work-radius and no-door-crossing checks.
- Retry up to three alternate destinations if an accepted retreat becomes blocked, within its original deadline and 5 m displacement limit.
- Add cone/maid-clearance policy regressions and isolated native fixtures for alternate directions, moving obstructions, groups and late cone entrants.

## 0.4.34

- Experimental branch diagnostics: report the last requested tame, request age and owner-side result in activity snapshots. Distinguish unavailable remote-owner results from actual rejections.
- Log rejected shoo requests with each attempted retreat distance and its blocking collider, floor-support failure, door guard, ward/range restriction, or tame cooldown. Throttle repeated identical rejections.
- Log whether an accepted retreat completes or cancels, including distance moved and the cancellation reason. Keep the existing movement distances, cooldowns, eligibility and enclosure protections.

## 0.4.33

- Experimental branch only: prefer local bypasses around tames, and ask a blocking tame's owning peer for a short straight-away walk when bypasses are expensive or blocked.
- Limit requests to calm, waiting, unridden tames, with supported body-clear destinations, work-radius/ward checks, no door/gate crossings and per-tame cooldowns. Preserve native physics, combat updates and player commands.
- Add separate crowd/bypass/shoo settings and diagnostics. No custom shoo animation, server-run AI or stable-profile installation.

## 0.4.32

- Deliver the release tooling introduced in the unpublished 0.4.31 tag: current-game CI checks, validated version bumping, tagged artwork and automatic GitHub/Thunderstore publishing.
- Normalize Windows paths in downloaded dependency archives for Linux CI, rejecting rooted/traversal paths. Add four extraction regressions. The initial 0.4.31 CI run stopped on Jotunn's backslash ZIP warning before publication; its tag is retained unchanged.

## 0.4.31

- Add a validated one-command version bump for the plugin, project, README, developer guide and changelog. Derived assembly and manifest versions remain generated by the checked build.
- Pin packaged README artwork to the release tag and reject unpinned artwork in package checks.
- Check the pinned build against current public Valheim server libraries in CI using anonymous SteamCMD downloads. This is static API validation, not dedicated-server gameplay validation.
- Add tag/manual-tag GitHub releases with public ZIP hash verification, followed by Thunderstore publishing of the same archive when repository credentials are configured.
- Add regression checks for version tooling and package artwork; pin CI actions to immutable commits.

## 0.4.30

- Allow joining servers without Bonehilda while leaving the mod enabled. Suppress coffin build-menu entries (including no-cost mode), veto coffin placement, and pause maid/coffin gameplay on unsupported servers.
- Show "Bonehilda is not supported on this server." once after login, using Valheim's fading center message.
- Restore availability in local and supported worlds without restarting. Keep exact-version mismatch rejection and require every client to have the mod on supported servers.
- Add isolated native compatibility and session-transition regression checks.

## 0.4.29

- Plan complete routes through up to two closed doors, considering entrances near both ends of the trip. Bent routes no longer fail because their destination lies on the starting side of a door's plane.
- Sample doorway floors at the doorway's height, compare actual walking lengths, and retain validated routes in the native AI path cache while following them.
- Treat `JobTimeout` as time without meaningful progress along a complete route, rather than the total duration of a trip. Door crossings and supply collection start a fresh progress baseline; circling still times out.
- Only select hot-tub seats while their native fire is burning, and leave if it stops.
- Skip unreadable render meshes when building temporary dusting probes, retaining the physical-collider fallback.
- Add regression checks for productive detours, stalled circling, and fresh outbound walks. Validate repeated barley deliveries in an isolated copy of an actual saved base.

## 0.4.28

- All coffin tiers accept one unequipped Hildir dress, across the ten vanilla styles, instead of requiring a tier-specific dress.
- Show one "Any dress" cost with quantity 1, the available dress's icon, and a tooltip identifying the next dress to consume. Selection follows inventory row/column order; worn dresses are protected.
- Consume the selected item instance once, while native building still checks/charges the other materials. A missing selected item rolls back the just-placed coffin before other costs are charged.
- Save the paid dress type on new coffins for native dismantling refunds. New free builds have no dress refund; legacy coffins keep their previous tier-specific refunds. Refunded dresses follow vanilla resource behavior, without preserving item customization/upgrades.
- Add 42 dress eligibility/refund checks and an isolated native-asset/UI integration helper. Startup testing confirmed all ten alternatives, equipped-item protection, knowledge-scope restoration, refund requirement substitution, the native cost label and quantity, and the selected icon. A full in-world placement/payment/refund cycle and multiplayer placement remain unverified.

## 0.4.27

- Validate saved home identity and reciprocal links before a coffin retires a maid, before she works at a loaded home, and before picking up, returning, or delivering supplies. Reused runtime IDs cannot authorize actions at another home.
- Keep a dismissed maid's coffin link until retirement successfully acquires ownership and issues destruction; failed ownership acquisition can retry without clearing her link prematurely.
- Add 18 identity/recovery policy checks, including foreign IDs, legacy distance boundaries, invalid saved positions, and ownership changes during orphan confirmation. These are policy checks, not a native inventory/save-file integration test.
- Extend activity diagnostics with local ownership, home-recovery waits, last-scan age/time, and counters for deferred jobs, reservations, wards, missing station coverage, and missing supplies.
- Reuse a stock-name lookup during each scan, avoid consumer enumeration for critical-only repair searches, reuse station eligibility within selection, and observe shared recent-task history once per frame. Performance changes have not been benchmarked in a live world.
- Automatically validate upload handoff versions, author, AI labels, file inventory, checksums, gallery captions, and Nexus BBCode during upload preparation and CI.

## 0.4.26

- Require an identical Bonehilda patch version on every client and server, preventing mixed saved-data and AI behavior between releases.
- Declare the minimum Jötunn version in the plugin dependency as well as package metadata.
- Prepare a concise mod listing, installation and removal instructions, server compatibility matrix, credits, and publishing guide.
- Validate the packaged manifest, icon, versions, ZIP contents, and plugin checksum during every build. Include the changelog and credits in the package.
- Add a reproducible installed-library check covering game API references, private consumer methods, and Harmony targets. This does not substitute for dedicated-server gameplay testing.

## 0.4.25

- Keep successful supply runs moving between deliveries while stock and capacity remain.
- Recover saved coffin/maid links using persistent identities instead of relying on world-load ZDO IDs.
- Clear stale seated poses and movement state when ownership is acquired.
- Prioritize a bow or kneel before Odin until he disappears, allowing reachable critical repairs to interrupt.

## 0.4.24

- Improve door crossing and swing-clearance handling before closing doors.
- Prefer sheltered idle destinations with outdoor fallback.
- Add native skeleton departure effects for explicit despawns while retaining carried-item drops.

Earlier development releases introduced three coffin tiers, fitted clothing, animated repair and supply work, coordinated queues, door use, terrain assistance, and idle routines. See GitHub releases for their individual notes.
