# Native review: 0.4.41

The six MP4 files in [captures](captures/) were rendered in an isolated Valheim session using the production draft DLL, the native skeleton/player controller, the existing fitted outfit and renderer-only Kvastur geometry. Each frame contains simultaneous front-oblique and side views. All probes were muted from startup. No extracted native models or audio are distributed with the capture assets.

Each shoo sequence has 40 frames, including preparation/recovery; each sweep has 68. Encoding is 12 fps. Shoos sample `Walk New` in place; sweeps sample `IdleTweaked`. This is a controlled pose review, not an autonomous route, crowded-tame test, multiplayer test or proof of natural motion at every speed. The test maid is zero-star; all-tier visual approval remains pending. Broom scale is derived from pose-independent bone lengths and includes the native tier scale.

The first render exposed an unsettled spawn pose, stiff elbow planes, overly periodic gestures, an oversized broom, and wrist targets that were not real grips. Subsequent passes warmed the native controller, authored unequal guiding beats, lowered the elbow planes, fitted the prop to the maid, measured the actual hooked shaft cross sections, curled the fingers and shortened the sweeping strokes. The final pose is retained for review rather than being declared finished.

`captures/measurements.csv` records the palm-fit residual returned by the runtime solver. For visible frames between 0.5 and 4.5 seconds, the largest residual is about 0.50 mm left / 0.29 mm right for the long sweep, 0.27 mm / 0.52 mm for gathering, and 0.26 mm / 28.3 mm for the fan. These are **solver palm-point errors**, before blending, not finger-surface contact, bristle-contact measurements or proof that the mesh does not clip.

**Review especially:** the fan's far-right reach, finger wrap and wrist twist, the hooked top near her head, bristles near the hem, small rug/furniture clearance, and the entry/exit. The fan is kept as a candidate despite its worse reach. Shrunken native bristles retain their original silhouette; whether that silhouette is too busy at this scale is an art-review question. Skeleton sound selection and timing remain pending audible normal-play review because tests are muted.

## Reproducing the capture

`tests/AnimationReviewCapture.cs` supplies the coroutine for an isolated BepInEx test harness after its private world/player loads. It requires a rendered graphics device, uses no foreground input, writes PNGs and measurement CSV under the harness's private config path, and cleans up its staged objects. Link this source into a private probe, then yield its `Run()` method; do not ship the probe or execute it in an established player world. The harness must mute its audio listener in `Awake` and retain zero volume every frame, disable cloud saves, use copied saves/private plugins, refuse a second running game, and preserve/restore user graphics preferences. The existing local probe provided those controls for these recordings.

After the probe exits:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/animation-drafts/encode-captures.ps1 -InputDirectory <private-config>/animation-review -FfmpegPath <ffmpeg.exe>
```

This generates six silent MP4s, preserves the CSV and rebuilds the self-contained `native-review.html` player. `ShooAnimationRuntimeChecks.cs` separately verifies arm masks, lower-body preservation, restoration, dismissal, native prop safety and stature fitting. These structural checks complement the visual review.

# Native review: 0.4.42 stand and decoration dusting

`dust-review.html` holds 15 muted two-angle recordings: a profile from her right, and a three-quarter view from behind-left. `tests/StandDustCapture.cs` staged real pieces and real equipment in the isolated probe, placed the zero-star maid at the planned stance and played the production `StandDustDraft` code at 12 fps. `captures/dust-plans.txt` lists each classification; `captures/dust-measurements.csv` lists per-frame touch, feather-to-goal error and handle points inside the display bounds.

Structural checks in the same run passed. The pose is applied and every body bone restored. A finished bout returns the duster to its belt loop. Dismissal cancels. Swapping the displayed item cancels the stale trajectory.

The probe confirmed the installed prefab names: wards `guard_stone` and `dverger_guardstone`; adornments `darkwood_raven`, `darkwood_wolf` and `wood_dragon1`. The installed `ItemStand`/`ArmorStand` store hashed item names, so the draft reads `m_currentItemName`.

Three passes. The first showed the maid crowding chest-height displays and the handle folding over her shoulder. Skinned armor and lantern meshes were mis-scaled, so the feathers floated. Rim arcs overreached on wide pieces, and swords lying flat were worked from the tip. The fixes: stance distance by height band, bake-matrix selection checked against renderer bounds, reach-limited rim arcs, long-side framing, handles aimed at a relaxed grip below the shoulder, and overhead targets capped at reachable height.

Final pass, feather-to-goal error while touching (median / max). Wall sword, wall shield, overhead wall shield, horizontal shield, horizontal sword and head-height helmet: **≤ 2.1 cm max** (0 median). Floor axe 0.7 / 7 cm. Ward 0 / 4 cm. Pot 0 / 16 cm at the far end of the rim arc. Crystal wall 2.6 / 19 cm. Lava lantern 4.5 / 20 cm. Asksvin skeleton 0 / 54 cm (huge outline). Armor stand 9.6 / 22 cm. Treasure chest 13.9 / 29 cm. Raven adornment 18.8 / 77 cm.

**Needs your review / not yet good:** armor stand reach and handle-in-bounds frames (26, partly the box metric around the cape); treasure chest (the duster is hidden by her shin in the profile; the open lid and contents are native to the piece, which she never opens); the raven adornment, which projects far from the wall and sits above comfortable reach; crystal-wall crouch depth; wrist twist when the handle tilts steeply; all three tiers; and audio. The handle metric is a conservative bounding box, not mesh clipping.

## 0.4.43 stand dusting repair

The 0.4.42 recordings rendered eight poses per engine frame. Unity skins each renderer once per frame, so the dress and body mesh lagged the bones, duster and rigid parts by up to eight frames. That made the clips look jumpy, with the clothes separating from the skeleton. The recorder now advances one engine frame per video frame at 30 fps. The shoo/sweep recorder had the same fault and is fixed too.

The table-height sword stand is the fully refined reference clip. Measured over one bout:
- Feather-to-surface error while touching: median 0, max 1 cm.
- No handle points inside the display bounds.
- Hand peak 3.3 m/s, reached while reaching to the belt.
- Head peak 0.33 m/s.
- Hand height 0.97–1.47 m. The top of the range is the carry arc; during strokes it stays at chest height.

Other displays after the shared fixes (median / max error while touching):
- Every item stand, the ward, the lava lantern and the crystal wall: within 1 cm.
- Pot: 0 / 6 cm.
- Treasure chest: 0 / 14 cm.
- Armor stand: 1 / 13 cm. The conservative handle metric touches its bounds.
- Asksvin skeleton: 7 / 32 cm. Same handle metric issue.
- Raven adornment: 1 / 17 cm. Same handle metric issue.
Those last three still need dedicated passes.

## 0.4.44 room to move

Review feedback on 0.4.43:
- The floor axe arm went into her body.
- The over-head helmet pose looked wrong.
- The lava lantern clipped.
- Most displays reached through the pelvis for the duster.

Fixes: the loop moved to the right hip, she stands clear of her front toe, low work sits to her right, the over-head reach was rebuilt, walls are dusted upright, and the arm solve avoids her body. Each frame now records arm/duster points inside a simple body model, using the format `point@part` + depth in cm, where T = torso, H = head, R/L = thigh.

Per display:
- **Helmet:** clean.
- **Table sword, floor axe, low shield, lava lantern, pot:** at most one point, mostly her hand resting on her hip at the loop.
- **Wall shield and wall sword:** hand grazes the chest by up to 5–6 cm, briefly, as the first stroke begins.
- **Over-head wall shield:** upper arm brushes the chest in part of the stroke.

Still open:
- **Crystal wall:** reach falls short (median contact error 12 cm).
- **Armor stand, Asksvin skeleton, Raven adornment:** handle near the display bounds; need dedicated passes.

## 0.4.45 left-hip handoff

Review feedback on 0.4.44: the duster belongs on her left hip, because her hammer hangs on the right.

The loop is back on the left hip. Her left hand lifts the duster out and offers it in front of her belly, and her right hand takes it there, so no arm crosses her pelvis. A cross-body draw with the right hand alone was measured first: the forearm, elbow and hanging feathers went 5–10 cm into her torso and left thigh, so it was dropped.

Measured in the full muted run (all 15 displays; structural checks passed; no sound while unmuted):
- **Draw and stow:** no duster points inside her legs on any display. While she takes the duster her elbow comes within 2–3 cm of the side of the torso model. The top of her upper arm still registers 4–6 cm against the shoulder end of the oval; it does that in her idle pose too, so it is a limit of the model.
- **Work:** unchanged from 0.4.44. Contact error is about 0 on the stands, helmet, ward, lava lantern and pot.
- **Still open:** crystal wall reach (median 12 cm), and dedicated passes for the armor stand, Asksvin skeleton and Raven adornment.

## 0.4.46 reach fit and remaining displays

Most remaining contact errors had one cause: the stroke was beyond her arm. Her lean and crouch were fixed per height band, so her arm locked straight short of the display. A per-frame reach fit now shifts her weight toward work that is out of reach, dips for low work and bends from the waist.

Measurements during the change found these problems, each now fixed:
- A sideways step slid her torso under her own arm.
- At table height the sit-back pulled her arm across her body.
- A twisting waist bend turned her chest into her upper arm.
- A dip sat her lap on her own hand.

The Raven adornment juts 3 m out from its wall, so it is now dusted along its side. On a display larger than the stroke window, the window moves to where most of the surface is, which keeps the strokes off empty air. The torso model's ends are rounded; they had reported a hand beyond her neck as inside her (22 cm on the Asksvin skeleton). The recorder checks the duster stem against the display mesh; the old bounding-box count over-reported on open shapes.

Measured in the full muted run (all 15 displays; structural checks passed; no sound while unmuted):
- **Contact:** median error 0 cm on every display. The largest single-frame errors are 4.4 cm (Asksvin skeleton) and 3.8 cm (wall shield).
  - Before: crystal wall 12 / 22 cm, Raven 14 / 34 cm, armor stand 6 / 17 cm, treasure chest 0 / 16 cm.
- **Duster stem through the display mesh:** none, on any display.
- **Self-clipping:** 6 cm or less everywhere, all brief. The table sword's handoff elbow reads 6 cm. Treasure chest feathers pass her left thigh by 6 cm for 2 frames on its far-left stroke.

## 0.4.47 stroke matching, posture gate and chained passes

Each stroke family's tip zone (the path the feathers travel while touching, laid on the display's reachable window) is scored against the display: the share of it that rides real surface, times how little the stroke had to shrink to fit. `tests/StandDustSurvey.cs` staged every hammer piece outside the structural pieces (174) and every item a stand accepts (594) at several heights. That is 5,235 placements; see `dust-survey.html` and `captures/dust-survey.csv`.

- More than half of the stand items keep their mesh only on the graphics card, so the plan had been probing the stand's collider instead of the item. Positions and triangles are now read back once per mesh (349 meshes, no failures).
- Matching is geometry only. Running every family on every review display (all muted, metrics only) showed which combinations her posture handles. The rim arc on items lying flat or around small outlines put her hand 10–17 cm into her torso. So did flicks across a broad wall face or a wide freestanding front, and the front wipe on a sword lying flat. Those combinations are now excluded; everything still allowed is 6 cm or less.
- High strokes on the 1.95 m Asksvin skeleton brought her hand up to her face (7–10 cm); the handle now swings out and down about the feathers there.
- A bout can chain up to four passes on one display. The chance to continue is 60%, then 33%, then 18%. Later passes alternate direction and stay on the same face.
- The Raven recording showed 15–20 cm jumps of her whole body: a plan rebuilt from the network data differed from the owner's. The rebuild framed the reframed carving from its side, and the live shoulder height flipped the height band. Bouts now store the raw approach direction and the owner's shoulder height, and every recording checks that the rebuild matches the owner's path to within 1 mm.

Measured in the final muted run (all 15 displays with automatic choice; 19 checks passed; no signal while unmuted):
- **Contact:** median 0 on every display.
- **Self-clipping:** 6 cm or less (table sword handoff, armor stand, treasure chest).
- **Duster stem through the display:** none.
- **Largest single-frame move:** 5 cm for the head and 16 cm for the hand. The 16 cm is the fast lifted reset of the overhead arc, unchanged from 0.4.46.
- **Chains:** 7 of the 15 bouts continued past the first pass.

Survey findings:
- **Good fit:** at least one allowed stroke scores 0.6 or more on 74% of piece placements, and 0.45 or more on 91%. Large solid pieces (tables, chests, thrones, crafting stations, bar stacks, rugs) fit almost everything.
- **Weakest stroke:** the overhead arc fits 19% of its allowed placements.
- **Stand items with no good fit:** 28–31% of placements. They cluster in four shapes, and need a new stroke rather than a better match:
  - small objects (trinkets 78%, helmets 51%, trophies 45%);
  - long thin ones (bows 73%, axes, atgeirs, crossbows).
