# Brief 07 — Round-6 review: N and O did not take effect visibly

Supervisor refreshed Unity (no errors), ran `FitAll()`, `CaptureAll()` and `measure.py`.

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 2.0 | 4.3 | 3.8 | <= 6 PASS |
| GPU median / p25 ms, hor | 3.00 / 2.66 | 1.70 / 1.27 | 2.69 / 1.65 | |
| GPU median / p25 ms, among | 1.58 / 1.18 | 1.34 / 1.24 | 2.92 / 2.63 | |
| GPU median / p25 ms, high | 1.37 / 1.24 | 2.55 / 2.24 | 2.70 / 2.33 | |

GPU is still bimodal between views with identical samples/ray (1.3 vs 2.9 ms), even with your warm-up. Some views
report `gpuMinMs` 0.02–0.04 ms, which are invalid timer samples. That is acceptable for now (see Measurement).

**Result: round 6 barely changed the image.** The mean absolute difference vs round 5 is 0.2–1.0 / 255 per view. Attached:
round-6 contact sheet, `r6_towers.png` (same crops as round 5) and `r6_far.png` (3x nearest crops: top-left
`day_high` far field, top-right `sunset_high` far field, bottom-left `night_hor` tower base, bottom-right
`sunset_among` tower base).

## N — still failing: straight flat cut under every far tower
Evidence: `r6_far.png` bottom row and `r6_towers.png` top-left are unchanged from round 5. Each tower ends in a ruler-straight
horizontal edge sitting on a flat band.
Likely causes (supervisor's code reading, verify):
1. `MarchCloudField`: `rootHeight = max(rootHeight, baseHeight + rootPuff)`. `rootPuff` varies only weakly
   (.83–1.40, driven by `root.height`). Wherever the relief is low, the max picks `baseHeight + rootPuff`, which is a
   constant plane per tower. That is the straight cut. Relief heights (~.85 ± ~1.3) are probably below
   `baseHeight + rootPuff` for most of each tower footprint, so the max wins almost everywhere.
2. The tower weight removed below `rootHeight` is only replaced where `DistantSea` has body (`surface.body`). Where the
   coverage is a channel/hole or thin, nothing is in front. You see the removed region as air, ending in a flat line.
Direction:
- The clip surface must be **irregular relative to the tower**: add a puff-scale billow term in the tower's own frame
  (cell size ~1.5–3 shape units, amplitude ~1.5–2.5 units, several lobes across the tower width), not only the global
  relief. Never take a max with a flat per-tower constant. If the bevel must be hidden, push the bevel lower, or
  raise the whole irregular surface.
- Guarantee sea **in front of** every tower root: raise far-sea coverage/body around tower roots (e.g. write a skirt into
  `_SeaCoverage` in `GroundTowerRoots`, radius ~1.3x the tower footprint, falling off smoothly), so the analytic sea
  always has body where the tower is clipped.
- Add a supervisor debug image to `CaptureAll` (behind `DebugBuffers`): for `sunset_among` and `night_hor`, write (a) the
  `DistantSea` opacity alone, and (b) a mask of tower weight removed by `distantRoot`. Then the next review can see
  where the junction is.
Acceptance (unchanged): no straight horizontal bottom edge on any tower at 3x. The junction is an irregular puffy line.

## O — still failing: far sea is a flat haze sheet with specks; new striping/plate artefacts
Evidence:
- `sunset_hor`, `night_hor`, `sunset_high`, `night_high`: beyond the near band the sea is still a flat uniform plane, and the
  dark specks in the hand-over band are unchanged (`r6_towers.png` top-left, `r6_far.png` bottom-left).
- **New:** `day_high` top shows a bright elliptical plate/disc with horizontally smeared texture near the horizon
  (`r6_far.png` top-left). A faded ghost tower is also visible above it.
- **New:** `sunset_high` top shows horizontal striping (stretched relief texels at grazing angles, `r6_far.png` top-right).
Likely causes:
- `DrawComposite` fogs the distant sea with `lerp(CloudFog(z), .86, smoothstep(.48·far, 1.26·far, z))` on top of
  `CloudFog` (max .66). So 66–86% of the colour is `_SkyHorizon`, and the relief is invisible. The SDF sea just inside the
  hand-over uses only `CloudFog`. Its key range is also wider than the far `shade` range (`.56 ± small`).
- The mip pick from `footprint * _FarSeaReliefScale.y` is isotropic. At grazing angles the texture is minified strongly
  along the view direction only, so it streaks. Mip selection must use the **oblique** footprint (the larger axis), or
  you can use `SampleGrad` with analytic derivatives.
- The ellipse in `day_high` is probably the bend/edge (`FarSeaBendStart`, `edge`) or the `t < .215·far` cut-in
  boundary being visible. No geometric boundary of the analytic layer may be visible.
Direction:
- At the hand-over distance, match the far sea to the SDF sea in **fog and key distribution** (same fog function, same
  key spread). Measure it offline: the key histogram just inside vs. just outside `seaEnd` should match. Then let fog grow
  smoothly toward the horizon.
- Make the relief read as billows: lit tops and shadowed undersides at a puff scale that shrinks with distance, with
  contrast fading only with fog.
- Remove the dark specks in the 0.29–0.69·far band (the key cross-fade did not remove them visibly). Check that
  `analyticWeight` actually reaches these samples. The specks may be SDF puffs whose `seaFade` is still ~0 (< .29·far).
  If so, start the cross-fade earlier, or treat puff opacity and key together.
- Fix the striping (anisotropic footprint) and the visible ellipse.
Acceptance: `*_hor` and `*_high` read as continuous puffy cloud to the horizon haze, with no flat plane, no specks at
2x, no striping, no ellipse or visible layer boundary. dE <= 6.

## J — tower edges: unchanged 2-px steps (`night_among`, `day_hor` crops). Lowest priority.

## Measurement
Discard GPU samples < 0.2 ms as invalid. Report p25 as the headline value in the log line. Leave the rest as is.

## Rules (unchanged)
No Unity MCP. `icacls ... /reset /T` on new files. Keep dE <= 6, the near/mid sea and tower look, and GPU <= 2.6 ms
(p25). No git, no deletions outside your folders, no Packages/ProjectSettings changes. Update STATUS.md. **Before you
finish, reason explicitly about what each changed term does at the 3 crop locations above. Your round-6 changes were
plausible in code but nearly invisible in the image.** Final message: per item, what changed, why it will be visible,
what the supervisor must run, and what is uncertain.
