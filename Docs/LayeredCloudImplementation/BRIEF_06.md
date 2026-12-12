# Brief 06 — Round-5 review: far-field sea and tower bases

Supervisor refreshed Unity (no errors), ran `FitAll()`, ran `CaptureAll()` **twice**, and ran `measure.py`.

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 2.0 | 4.4 | 3.8 | <= 6 PASS |
| GPU median ms hor / among / high, run 1 | 2.58 / 1.62 / 1.11 | 1.53 / 2.85 / 2.27 | 3.00 / 2.52 / 1.47 | |
| GPU median ms, run 2 | 1.23 / 2.86 / 2.43 | 2.72 / 1.28 / 1.25 | 1.33 / 1.55 / 2.46 | |

**K: PASS.** Views with identical march samples (e.g. all three `*_hor`, 22.26 samples/ray) flip between ~1.2 ms and
~2.8 ms from one run to the next, so the spread is GPU clock/power-state noise. The low mode is 1.1–1.6 ms in every
view (round 4 was ~4.2 ms). Real headroom is ~1.0 ms against the 2.6 ms target. You may spend up to ~0.8 ms of it below.

**Look: keep it.** The near and mid sea and tower shapes are identical to round 4, which was the goal.
**L: partly solved.** Near towers (e.g. `day_hor`) are now buried in the sea. Far towers are not (see N).
Attached: the round-5 contact sheet, and `r5_towers.png` (3x nearest crops: top-left `sunset_hor` towers, top-right
`night_among` tower edge, bottom-left `day_hor` tower, bottom-right `sunset_high` far tower).

## N — Far towers still end in a straight flat cut on a flat plane (highest priority)
Evidence: `sunset_hor` and `sunset_high` crops. Every tower beyond the near band ends in a perfectly straight
horizontal bottom edge, standing on a flat, featureless peach/blue plane. They read as mesas/rocks on a table.
Cause (code, supervisor's reading, verify it):
- `MarchCloudField`: `seaEnd = _FieldSettings.z * .69`, and sea instances are clipped at `seaEnd`
  (`if (shape >= 16) hit.y = min(hit.y, seaEnd)`). The SDF sea also fades out from 0.29·far to 0.69·far
  (`SeaDistanceFade`, and `opacity - fadedSea`). Most towers are farther than that, so nothing occludes their buried
  base. The round-5 root burial (18–22%) and the root-feather `rho = lerp(seaRho, rho, towerBody)` only work where SDF
  sea exists; beyond it `sea = 100`, so the root feather fades the tower to nothing along a horizontal plane.
  That gives the straight cut.
- `DistantSea()` (LayeredClouds.shader) is a flat curved shell composited **behind** the cloud buffer
  (`background * (1 - opacity)`), with no relief and heavy horizon tint. A tower base below the sea top is never
  drawn behind the distant sea.
Direction (your choice of method):
- Far towers must be occluded by the far sea at a **bumpy, billowy** junction, not by a plane. For example, inside the
  march, for samples beyond the SDF sea range, evaluate an analytic "far sea top" height
  `seaTop(p) = base + coverage-driven bank relief + puff-scale noise (world-constant size, fading with distance)`, and
  treat the region below it as sea density (sea key, same lighting model as the distant shell). The tower base then
  disappears into lumpy sea puffs, and the depth order is right. Or give `DistantSea` a depth and composite it **in
  front** of cloud samples that lie below its surface.
- Never let the tower's root feather fade the tower to transparent along a horizontal plane. Where there is no SDF
  sea, the root must turn into sea, not into air.
Acceptance: no straight horizontal bottom edge on any tower in any capture at 3x zoom. Tower bases meet the sea at an
irregular, puffy line.

## O — Far sea is a flat plain sprinkled with dark specks
Evidence: `sunset_hor`, `night_hor`, `sunset_high`, `night_high`. Beyond ~1/3 of the frame height the sea becomes a flat
uniform plane (DistantSea). The SDF puffs fading out in the 0.29–0.69·far band show as small **dark** isolated dots and
blotches on it (this is also M's "mid-distance speckle"). The reference (Sky / Lost Skies / concept) shows a continuous
billowy sea that gets smaller-scale and hazier toward the horizon. It never turns into a flat sheet.
Cause (code): the fade is done on **opacity only** (`saturate(opacity - fadedSea)`), but the key keeps the faded
puffs' dark shadow values. Partial opacity plus a dark key gives dark dots. `DistantSea` has no lighting relief at all.
Direction:
- Cross-fade the SDF sea into the far representation in **key/colour**, not only opacity. In the fade band, faded puffs
  must take the far sea's key, not keep their shadow.
- Give the far sea **relief shading**: large banks and sub-bank lobes lit from the sun direction, using the same
  coverage field (so channels and holes line up). The puffs should look smaller with distance (the frequency rises in
  screen space up to the pixel limit, then fades into haze). The far-sea luminance distribution near the transition
  must match the SDF sea just inside it, so there is no visible band.
- If budget allows (≤ ~0.8 ms extra in the worst view's low mode), push the SDF sea range out (e.g. `seaEnd` to
  ~0.85·far, far LOD only) so the hand-over happens closer to the horizon.
Acceptance: in `*_hor` and `*_high`, the sea reads as continuous puffy cloud to the horizon haze. No flat plane, no
dark isolated specks at 2x zoom, no visible transition band. dE stays <= 6.

## J (carry-over) — tower silhouettes still show 2-px steps
Evidence: `r5_towers.png` top-right (`night_among`) and bottom-left (`day_hor`). Tower edges against the sky are
2-px staircases at 3x zoom. Sea silhouettes are fine. Apply the same silhouette reconstruction to tower-vs-sky edges
(they may fail the sky-silhouette test because the far pixels carry far+1 depth). Low priority after N and O.

## Measurement
Make `CaptureAll` timing robust to GPU power states. Render >= 2 s continuously before sampling each view, and report
the median, p25 and min. Keep the same JSON fields, and add `gpuP25Ms`.

## Rules (unchanged)
No Unity MCP (supervisor captures). `icacls ... /reset /T` on any new bake outputs. Keep dE <= 6, the round-4/5
look, and GPU <= 2.6 ms. No git, no deletions outside your folders, no Packages/ProjectSettings changes. Update
STATUS.md. Final message: what changed per N, O, J and Measurement, what the supervisor must run, and what is
uncertain.
