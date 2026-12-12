# Brief 03 — Round-2 review: art direction + robustness

Supervisor ran Apply Round 2 Settings, `FitAll()`, `CaptureAll()` and `measure.py` on your round-2 build.

## Round-2 result
| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 2.5 | 4.9 | 4.0 | <= 6 PASS |
| GPU median ms hor / among / high | 1.19 / 0.50 / 1.13 | 1.12 / 0.55 / 1.08 | 1.21 / 1.00 / 1.09 | <= 3.0 PASS |

Fixed: the 3-px staircase (silhouettes are now clean at 1x), the white cirrus (now soft tinted wisps), and the tower forest
(3–6 towers per view). The motion pair is stable. Keep all of this. You have ~1.8 ms of GPU headroom to spend.
Contact sheet of the 9 views: attached image (rows day/sunset/night, columns hor/among/high).

## Problems to fix this round (priority order)

### A — The cloud sea reads as scattered islands ("polka dots") on a flat plain
Evidence: `*_high` (right column) shows hundreds of separate, similar-size, similarly elongated pancake patches on an
even grid-like spacing, with the flat floor visible between them everywhere. `*_hor` reads the same nearer the camera.
In Lost Skies and Sky, the sea of clouds is a **mostly continuous billowy surface**. It has large-scale structure:
dense merged regions several km across, occasional holes and channels where the floor/deck shows through, and thinner
broken edges between regions. The concept art has the same continuous puffy surface.
Direction:
- Drive sea coverage with a **low-frequency** field (feature size 1.5–6 km world) plus a mid-frequency breakup, not a
  near-uniform gate. Target ~75–90% sea coverage in dense regions and ~30–50% in broken regions. Holes and channels
  should be visible but be the minority in a typical view.
- In dense regions, instances must **overlap and merge** into one surface (smooth-min/union of neighbouring SDFs,
  or larger flattened patches tiled with overlap), so you do not see each patch's rim.
- Multi-scale patch sizes (at least 3 size classes, the largest ~3–4x the current). Randomise the elongation axis per
  instance: in `*_high` the patches currently share a similar elongation and orientation.
- The floor between patches should read as a lower cloud deck (soft mottled cloud), not a flat matte plane. Check
  `CloudFloor` colour/contrast against the sea.
- Acceptance: in `*_high`, no read of discrete repeated patches. Visible floor < ~35% of the below-horizon area.
  The view shows large-scale variation (dense / broken areas), and holes look like openings in a sea, not gaps
  between islands.

### B — Tower silhouettes are conical ("Christmas trees")
Evidence: several towers (e.g. right tower in `day_hor`/`night_hor`, centre-right in `*_high`) taper to a pointed apex
with a triangular outline. Concept/reference cumulus congestus have **broad rounded cauliflower crowns**. Their
width:height is roughly 0.8–1.4, the upper part is often as wide as or wider than the middle, and the base is flat.
Direction: in `Tools/CloudBake/bake.py` (generator), bias child lobes so upper tiers stay wide (do not shrink lobe
radius with height so strongly). Add 2–4 large crown lobes at the top tier, and include some broad "massive"
variants and a few tall ones. Re-bake. Check every tower shape from 4 sides in a debug sheet you generate in Blender
(save to `Screenshots/LayeredClouds/tower_shapes.png`).
Acceptance: no tower with a pointed/triangular outline in any capture.

### C — Horizon band is noisy
Evidence: the far sea near the horizon (`sunset_hor`, `night_hor` lower-middle, at 2x zoom) is a band of
high-frequency speckle and half-res stair-steps. The horizon line itself is a hard straight edge.
Direction: prefilter the far field (far LOD + wider softness / lower-frequency density with distance, or a cheap
analytic far "sea surface" beyond ~X km that the march blends into), and fade aerial perspective so that the
horizon is soft. Keep the floor without a visible band.
Acceptance: no speckle band at 2x zoom. Horizon reads as a soft hazy line.

### D — Residual grain
Tower interiors still show fine grain at 2x zoom, and `sunset_among_motion_b` is visibly grainier than `_a`, so
there is less convergence under motion. Reduce it (spatial denoise of key inside a puff, better jitter distribution,
longer accumulation in disoccluded-but-stable regions).

### E — Robustness bug: whole frame renders black after a shader/script reload
What happened: after your round-2 files were imported, every colour capture was pure black (0,0,0), although the mask
and the debug buffers were correct. Toggling the CustomPassVolume off/on fixed it. So `LayeredCloudPass` kept a
material created before the shader was recompiled (`Setup` only). Fix: in `Execute`, recreate the material if it is
null, if `material.shader != shader`, or if the shader was reimported. Also make `CaptureAll` fail loudly
(LogError + abort) if a colour capture's max brightness is ~0.

### F — File permissions (important)
The `.cloudsdf` files you re-baked in round 2 were written with a restrictive ACL (only SYSTEM/Administrators/OWNER
RIGHTS), so Unity could not import them ("Access denied"). The supervisor had to reset them. After any bake (or any
file you create with Blender/Python), run `icacls <file-or-dir> /reset /T` on the outputs so they inherit the
folder's permissions. Check it with a plain read.

## Process rules (unchanged)
- You cannot use Unity MCP. Make code changes and re-bake. The supervisor refreshes Unity, runs your setup method
  (name it in your final message if scene/asset values must change, as you did with ApplyRound2Settings), then
  `FitAll()`, `CaptureAll()` and `measure.py`.
- Keep dE <= 6 and GPU <= 3.0 ms. Keep the round-2 wins (no staircase, soft tinted cirrus, sparse towers, stable motion).
- No git, no deletions outside your folders, no Packages/ProjectSettings changes. Update STATUS.md.
- Final message: what changed per A–F, what the supervisor must run, and anything uncertain.
