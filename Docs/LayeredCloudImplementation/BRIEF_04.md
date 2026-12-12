# Brief 04 — Round-3 review: shape fidelity

Supervisor refreshed Unity (no errors; E and F worked: no black frame, files imported), then ran `FitAll()`,
`CaptureAll()` and `measure.py`.

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 1.8 | 4.3 | 3.7 | <= 6 PASS |
| GPU median ms hor / among / high | 2.11 / 0.77 / 1.14 | 2.11 / 1.45 / 1.10 | 2.12 / 1.52 / 1.04 | <= 3.0 PASS (hor is close; keep it under 3.0) |

Wins to keep: the sea is now a continuous surface with large-scale dense/broken structure (A's intent achieved). The
horizon is soft and hazy (C done). The cirrus is good. Grain is lower.

Attached images: the round-3 contact sheet (rows day/sunset/night; cols hor/among/high), and a 2x crop (left: bottom
of `day_among`; right: towers in `sunset_hor`). Also look at your own `tower_shapes.png`.

## Problems (priority order)

### G — Towers became stacked boxes / reels (regression)
Evidence: in `tower_shapes.png` all 8 towers have nearly the same silhouette: a rectangular block made of 3–4
horizontal tiers with pinched waists, vertical sides and a flat top. In captures (`sunset_hor` crop, `*_high`) they
read as rectangular pillars / stacked barrels.
Cause (code): `bake.py::roots()` places **rings of base lobes at fixed radii (2.31/1.65/1.41) per tier**, plus a
crown band at `crown_height-1.08`. Equal-radius rings stacked at regular heights give tiers, and the crown band gives
a flat top. All 8 layouts share the ring template, so the shapes converge.
Target shape (cumulus congestus, as in the concept towers and the round-1/2 hero SDF `Docs/CloudConceptImplementationProbe/scripts/mx/sdf_fractal.bin`):
- **Rounded dome crown**: the top silhouette is a convex cauliflower of 3–7 large bulges at **different heights**,
  never level.
- Body: 1–3 asymmetric "turrets" rising off-centre, so the profile differs strongly from different sides.
  Width:height 0.8–1.4. Lean/offset of the upper body is allowed.
- Flat base only at the very bottom (the bevel). No pinched waists and no horizontal tiers.
- 8 shapes that are **distinct in silhouette** (not one template plus jitter). For example: 2 broad massive, 2 tall
  single-turret, 2 twin-turret, 2 lopsided/leaning.
Direction: drop the ring template. Build each tower from a jittered **vertical spine or 1–3 turret spines**, with lobe
radii driven by a per-shape profile curve (width vs height), and lobes placed with random azimuth and height jitter so
no two share a height. Then use the existing hierarchical child rule for puff-on-puff detail. Re-render
`tower_shapes.png`.
Acceptance: in `tower_shapes.png`, each of the 8 is recognisably different, has a domed bumpy top at uneven heights,
and has no tiers or vertical flat sides. No rectangular tower in any capture.

### H — Large sea banks lost their puff detail; "ice floe" cracks between banks
Evidence (left crop): big banks are smooth, soft, low-frequency blobs, with no small puffs on the surface (compare
round-2 patches, which had crisp puff-on-puff detail). Thin, sharp, sky-coloured crack lines run between adjacent
banks, so the sea looks like snow/ice floes (also `day_high`, `night_high`). In sunset/night the sea forms flat
terraces/plates.
Cause (code): `CloudField.cs` makes the large class by **upscaling one patch instance** (scale up to 5.85x at line
~174/306). That scales the puff detail up 5–6x, so it reads as smooth. The cracks are where two banks' rims meet
without overlapping/merging.
Direction:
- Build large banks as **clusters of normal-scale patches** (scale ≈ 1–1.8x, as in round 2) with real overlap
  (centre spacing < ~0.6 x patch width), not one upscaled instance. Keep the low-frequency coverage field from round
  3 to decide where clusters go. Feature size stays large; puff size stays small.
- Detail must be roughly **constant in world size** across the sea (the smallest visible puffs look the same size
  in a big bank and in a small patch at the same distance).
- Remove cracks: overlap neighbours, and/or smooth-union neighbouring SDFs in the march (take a smooth-min of the two
  nearest distances, k ≈ softness*2), so banks merge.
- Height variation: the top surface should undulate (puffs rising 0.5–1.5 shape units), not form flat plates/terraces.
Acceptance: no crack lines. Big banks show the same puff-on-puff detail as round-2 patches. No flat terraces.

### I — Isolated dark "boulders" on the sea
Evidence: small round dark clumps sit above the sea surface (sunset/night `among`, `high`, `hor`). They read as rocks
or broccoli. They are the small class, raised and isolated, and shadowed on the visible side.
Direction: small patches should sit **in** the surface (lower elevation, partially merged), or be removed; any that
rise above must be lit like the rest (check `LightDepth`/ambient for small isolated instances; they look darker than
the bank they sit on).
Acceptance: no dark isolated balls.

### J — Tower edge quality
At 2x zoom tower silhouettes (`sunset_hor` crop) show a half-res stair-step on vertical edges, and interiors look
over-blurred (the round-3 denoise smeared puff detail). Keep the denoise from crossing puff boundaries
(edge-stopping on key gradient / depth), and apply the sky-silhouette cubic/edge reconstruction to tower edges too.

## Rules (unchanged)
No Unity MCP (supervisor captures). After baking, `icacls ... /reset /T` the outputs. Keep dE <= 6 and GPU <= 3.0 ms,
and keep the round-2/3 wins. No git, no deletions outside your folders, no Packages/ProjectSettings changes. Update
STATUS.md. Final message: changes per G–J, what the supervisor must run, and what is uncertain.
