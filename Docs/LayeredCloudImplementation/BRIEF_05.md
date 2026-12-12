# Brief 05 — Round-4 review: performance regression + grounded towers

Supervisor refreshed Unity (no errors), ran `FitAll()`, `CaptureAll()` and `measure.py`.

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 2.1 | 4.5 | 3.9 | <= 6 PASS |
| GPU median ms hor / among / high | 4.41 / 1.99 / 4.22 | 4.20 / 2.11 / 4.07 | 4.25 / 4.40 / 4.49 | <= 3.0 **FAIL** (round 3 was ~2.1 / 1.5 / 1.1) |

**Visual verdict: large improvement — keep it.** The sea is now a convincing continuous puffy sea with holes. The
towers are varied, domed cumulus (G solved). There are no ice-floe cracks (H solved) and no boulders (I solved).
Attached: round-4 contact sheet and 2x crop (left `day_among` lower half, right `sunset_hor` towers).

## K — GPU regression (must fix, highest priority)
The round-4 sea (overlapping normal-scale clusters + smooth union) roughly doubled cost in hor/high views.
Get every view to a median **<= 2.6 ms** (leave margin), with no visible change in the sea's look.
Measure first: add a debug stat (editor log in CaptureAll) for the instance count per occupied cell (mean/max) and
the average march samples per pixel, before and after. Candidate directions (your choice):
- Bake **sea-bank tiles**: pre-union several overlapping patches into larger SDF tiles offline (same voxel size, so the
  detail is preserved). The march then visits 1–2 instances instead of many. Watch the 128 MB budget; a tile library
  of ~6–10 tiles at 8-bit is likely to fit if you drop the per-patch atlas, or use a coarser far LOD.
- Cap the smooth-union to the 2 nearest instances, and skip it when the second distance > k.
- Per-cell top-height / per-pixel conservative top map so rays from above jump to the surface directly. Coarser
  steps until within the band, sphere-tracing on the SDF.
- Cheaper light: far-field `LightDepth` with 2 taps and far LOD only, beyond ~150 shape units.

## L — Towers float above the sea
Evidence: in `sunset_hor` (crop) and `night_among`/`night_hor`, the towers end in a **hard flat horizontal bottom
edge hovering above the sea**, with haze visible under them. They read as floating rocks. Real/concept towers grow
**out of** the sea: the base is buried in the sea layer, and the tower merges into the surrounding sea puffs.
Direction: place tower bases below the sea top (bury the bottom 15–25% of the tower). Make sure the sea around each
tower is dense (raise local sea coverage near tower roots, or add a skirt of sea patches around the base), and
smooth-union tower and sea where they meet. The flat bevel must never be visible.
Acceptance: no visible flat tower bottom or gap under a tower in any capture.

## M — Minor polish (only if K and L are done within budget)
- `sunset_hor`/`night_hor` mid-distance sea at 2x zoom still shows fine speckle. Apply the same edge-aware filtering
  used near the camera.
- Towers in sunset/night are a uniform dark slab with little internal shape. Add a little more ambient/multiple
  scattering in shadowed tower interiors (check that the sunset dE stays <= 6), so the crown bulges read.

## Rules (unchanged)
No Unity MCP (supervisor captures). `icacls ... /reset /T` on new bake outputs. Keep dE <= 6 and the round-4 look.
No git, no deletions outside your folders, no Packages/ProjectSettings changes. Update STATUS.md. Final message: what
changed per K–M, the measured stats from your offline estimate, what the supervisor must run, and what is uncertain.
