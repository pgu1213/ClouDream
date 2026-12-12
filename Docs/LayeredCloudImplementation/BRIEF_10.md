# Brief 10 — A layered cloud world to fly through

Round 9 (sharpness and editor camera) is closed. The supervisor finished the sharpness work directly ("Round 9c" in
STATUS.md): Catmull-Rom coarse upsample (`CubicCloud`), a bounded coverage/key unsharp mask in `DrawDenoise`
(`_CoverageSharpen`, `_KeySharpen`), jittered and accumulated native edge traces in `ClouDreamEdgeRefinement.compute`,
and a distance fade of the refinement (`_RefineFade`). **Keep all of these as they are.** If your changes touch those
functions, preserve their behavior. This round handles the user's third request:

> 구름의 배치가 아직 아쉬워. 게임 유저의 경험을 최대한 살릴 수 있는 방향성으로 구름층이 더 다채로웠으면 좋겠어. 현재는 전체적으로
> 구름층에 대한 높이가 단순화 되어 있는데 (구름 바닥과 멀리 떨어진 곳에 적운 타워 하나 정도) 이걸 높이 노이즈맵 등으로 배치도를 만들어도
> 좋을 것 같아. 아니면 … 기존의 사람들이 선택해보지 않은 비상식적인 시도를 해봐도 좋아.

Today the world is one flat sea of patches (`SeaElevation` ≈ −2.7 ± 1.5 shape units) plus isolated towers. Every view has
the same two altitudes, so a player has nothing to fly *between*, *under* or *through*. The goal is vertical variety a
player can navigate: shelves and canyons in the sea, a floating mid-level archipelago, landmark arches you can fly
through, and, as the unconventional element, a **cloud ceiling**: whole regions where the sky is closed above you, lit
through holes and held up by towers.

The supervisor already modeled the new shapes. **Do not edit `Tools/CloudBake/bake.py` or re-bake any atlas.**

## New atlas (done by the supervisor)
`Assets/ClouDream/LayeredClouds/Textures/Resources/ClouDreamSdf/IsleNear.cloudsdf` and `IsleFar.cloudsdf` are imported
(`CloudSdfAtlas`, 6 shapes, band .4, near 163×121×642, far 82×61×324, 14.3 MB together; library total ≈ 125.6 MB, under the
128 MB cap). The sheet is `Screenshots/LayeredClouds/isle_shapes.png`. Local frame matches the tower atlas (z up; shape units).

| Shape | Kind | Base | Local bounds (min → max) | Intended use |
|---|---|---|---|---|
| 0 | raft, wide | rim-rounded flat underside (bevel at z=.04) | (−5.00,−3.57,−.63) → (5.00,3.57,3.68) | floating deck, ceiling tile |
| 1 | raft, tall crest | same | (−4.77,−3.42,−.51) → (4.77,3.42,4.30) | floating deck, ceiling tile |
| 2 | raft, long and low | same | (−5.00,−3.14,−.70) → (5.00,3.14,3.24) | floating deck, ceiling tile |
| 3 | ridge, crested | sea cut at z=−.23 | (−5.00,−3.49,−.76) → (5.00,3.49,5.16) | shelf-edge wall, canyon wall |
| 4 | ridge, bent | sea cut | (−5.00,−3.67,−.76) → (5.00,3.67,5.79) | shelf-edge wall, canyon wall |
| 5 | arch | sea cut, open underneath | (−5.00,−2.60,−.76) → (5.00,2.60,5.61) | fly-through gate; opening axis is local **y** |

Raft undersides are flat with rounded rims, like real stratocumulus bases. That is deliberate: the ceiling is built
from upright rafts, so it reads correctly from below (flat, lumpy base) and from above (billowy top).

## L1 — Macro altitude map: the sea gets terrain
Add a deterministic CPU layout (a new `CloudLayout` class in Runtime, built in the `CloudField` constructor from
`profile.seed`) with a macro map over the whole field (256² or 512², bilinear lookups):

- `SurfaceAt(p)`: sea surface elevation in shape units. Built from low-frequency fBm (wavelength ≈ 900 units) plus a ridged
  canyon noise (≈ 420 units), **terraced** with smooth steps into levels:
  - **abyss**: no sea at all, you see down to the fog floor. Target 10–15% of the area.
  - **low shelf**: −2.7, today's sea. About 40%.
  - **mid shelf**: about +2.5. About 30%.
  - **high plateau**: about +7. About 15%.

  Canyons, 25–40 units wide, cut from shelves down to the low shelf. Add 6–10 **wells**: round holes 30–60 units across
  through any shelf to the abyss.
- **Sea patches** are placed at `SurfaceAt(p)` plus today's small wave and ripple. `SeaElevation` remains the
  small-scale part only. Abyss cells get none.
- **Cliffs**: wherever the surface drops more than about 1.6 units across one patch spacing, fill the wall. Use extra sea
  patches at intermediate heights (vertical step ≈ 1.8 units), nudged 1–2 units outward with jitter, so a shelf edge is a
  billowing cloud cliff, not a floating lid. Cap the wall fill so no cell overflows (see *Capacity*).
- **Far LOD**: the distant sea must follow the same map. Upload the macro surface (and an abyss mask) as a texture.
  `FarSeaHeight` adds it, and far coverage is zero in the abyss. The near-to-far handoff at `seaEnd` must stay seamless:
  the supervisor will crop it. `_FieldAltitude.zw` and the region and cell bounds already come from the instances; check
  that the sea slab test in `MarchCloudField` is still right when the sea spans −4…+9.
- **Towers** grow from the shelf they stand on (`SurfaceAt` replaces `SeaReferenceTop`/`SeaElevation` in the burial
  math). Use ×1.6 placement chance on mid and high shelves, ×0 in the abyss, and allow at most one tower per well rim.

## L2 — Isles: a floating archipelago, canyon walls, gates
Integrate the Isle atlas as a third shape family:

- Shape ids are **32 + i** (leave 16–31 for sea). Add `isleNear/isleFar` overrides to `CloudFieldProfile` and include them
  in `Atlases` and `TextureBytes`. Bind `_IsleNear/_IsleFar/_IsleMinimum/_IsleInverseSize/_IsleNearDims/_IsleFarDims`.
  `ReadLocalDistance` gets a third branch and `_ShapeBounds` grows to cover 32 + 6. Isle instances are **tower-class**:
  they go in the upper-byte list, so they are visible past `seaEnd`. Audit every `shape >= 16` and `shape < 16` test in
  `LayeredCloudField.hlsl` and `LayeredClouds.shader` (tower root blending into the sea, the lower-tower fade at
  `local.z < … * .55`, `removedTowerWeight`, `TowerRootHeight`, `SunDensity`/`LightDepth`) and decide per test whether
  isles take the tower path, the sea path or neither. Rafts must **not** get tower root blending: they float.
- **Flotillas** (rafts 0–2): a mid deck at absolute altitude +13…+20. Place them in clusters of 3–7, scale 1.6–3.2, strung
  along a low-frequency "current" flow field, so they form loose streams with 25–45-unit gaps to fly through. A separate
  mask decides where: about 35% of the field. Keep them more than 30 units horizontally from any tower top and above
  every shelf by at least 7 units.
- **Ridges** (3, 4): on mid and high shelf edges, yaw along the cliff tangent (perpendicular to the macro gradient), buried
  about 15%, scale 2.0–3.4. They turn shelf edges into crested walls and canyons into corridors. Use about 1 per 70 units
  of cliff edge, never two touching end-to-end in the same orientation.
- **Arches** (5): landmarks, about one per 180×180-unit area that contains a canyon. Span the canyon with the opening axis
  (local y) along the canyon direction, scale 2.4–3.6, feet buried 10% on the canyon floor. Each arch must leave a clear
  opening a camera can fly through.

## L3 — The unconventional part: cloud ceilings
In 20–25% of the field (a low-frequency mask; patches 600–1000 units across, never covering the origin views below), close
the sky:

- A **ceiling deck** of densely packed upright rafts (shapes 0–2), with tops at absolute +34…+40 and bases near +31…+36,
  overlapping like the sea. The flat raft undersides form a lumpy, flat cloud base seen from below. A fine mask punches
  **light wells** 15–40 units across. Each ceiling region ends in a ragged edge, not a straight line.
- **Pillars**: towers inside a ceiling region are scaled so their tops reach into the ceiling (buried 10–20% into it).
  Through the gaps they look like columns holding up the sky.
- **Under-ceiling light**: this is what sells it. Add a 2D ceiling coverage texture (with wells as zeros, blurred a few
  texels) and, for samples below the ceiling base, attenuate direct sun by looking up that texture at the sample
  position projected along the sun direction to the ceiling altitude. Ambient from above is attenuated too, but less.
  Sea and towers under a ceiling become a dim cave, lit in pools under the wells. Apply it in the near march **and** the
  far sea and its key. Keep it to one texture fetch per sample.
- Optional, behind a profile toggle that is off by default: hang 1–3 inverted sea patches (negative z scale) as mammatus
  pouches from the ceiling underside near wells. Fix the bounds math (min/max z swap) if you try it, and report whether
  lighting was correct.

## Capacity and performance
- Cells are 9 units with `MaxCellInstances = 8` shared by every family. Sea, cliffs, ridges, rafts and the ceiling in one
  column **will** overflow. `AddInstance` silently returns false today. Count rejections per family and log them. The
  accepted outcome is under 1% rejected for every family.
  - Preferred fix: a second **sky grid**, the same cell layout, for instances whose base sits above the sea slab (flotillas,
    ceiling). Give it its own cell and region bounds and an altitude slab, marched after or interleaved with the main
    grid along the ray. Raising the capacity is the fallback only if you show that it is cheaper.
- GPU p25 at most **3.3 ms** in every capture view, measured on the round-9 build. Report the march, far-sea and composite
  split, plus refined-pixel fraction. If you exceed the budget, shrink extent or density, not quality.
- Memory: atlas total under 128 MB. The new textures are small (macro, abyss and ceiling maps, at most 512² each).

## Capture and review aids
- Write `Screenshots/LayeredClouds/layout_map.png` (1024², top-down) whenever the capture runs. Show the macro levels in
  four grey tones with the abyss black, sea patches as faint dots, towers red, rafts cyan, ridges orange, arches yellow,
  the ceiling mask as a blue tint with wells, and the capture view positions as white arrows.
- Add capture views that show the new layers. Pick coordinates by querying the layout, log them, and write them into
  `Data/Capture Poses.asset` (an asset, not the scene). Keep the existing three views unchanged.
  - `canyon`: inside a canyon at shelf height, looking along it toward an arch.
  - `deck`: between the mid shelf and a flotilla, looking across the gaps.
  - `under`: under a ceiling at about +24, looking toward a well and the ceiling edge.
- Add the same spots as preset keys 7–9 on the round-9 `EditorStyleCameraController` if that is simple.

## Rules
Same as before: no Unity MCP, no git. Run `icacls /reset /T` on new files. Do not edit `ClouDreamSky.unity` by text.
No Packages/ or ProjectSettings/ changes. Keep C# and all shader passes compiling offline. Do not touch the Isle `.cloudsdf`
files or `bake.py`. Update STATUS.md with a new "Round 10" section on top. The final message must cover, per item (L1,
L2, L3, capacity): what changed, what the player will see, what the supervisor must run, and what is uncertain.
