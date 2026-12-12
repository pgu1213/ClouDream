# Brief 02 — Round-1 review: fix list

Supervisor (Claude) ran `FitAll()` + `CaptureAll()` + `measure.py` on your round-1 build. Captures are in
`Screenshots/LayeredClouds/` (look at them: `sunset_hor.png`, `night_hor.png`, `*_among.png`, `*_high.png`).

**What passed:** palette dE (Day 2.0 / Sunset 3.6 / Night 3.1), sea-patch puff-on-puff detail, masks, motion-pair
stability, floor deck. Keep all of that.

**What failed** (ordered by priority). Evidence first, then the code-level cause the supervisor found, then the
direction. You own the exact fix; the acceptance check at the end of each item is what will be measured.

---

## P1 — Blocky 3-px staircase edges + speckle on every cloud (highest priority)
Evidence: every silhouette (sea patches, towers) is a hard 3x3-pixel staircase; tower interiors are covered with
pixel-scale salt-and-pepper speckle (dark/light dots) that reads as "grainy broccoli". See `sunset_hor.png` left half,
`night_hor.png` towers.

Causes found in code:
1. `marchDownsample = 3` + a near-binary density (`extinction 40`, `softness 0.05`) -> the low-res buffer is a hard
   0/1 mask; the upsample can only reproduce 3-px blocks. `Upsample()` in `LayeredClouds.shader` is a 4-tap
   bilinear of opacity with a sceneT-vs-`cloud.w` weight. That weight is meaningless for sky pixels (both = far+1),
   and there is no edge reconstruction.
2. Jitter is a white-noise per-pixel hash + golden-ratio offset (`DrawMarch`), applied only to a single
   `localStep` density re-read (`MarchCloudField` lines ~218-222). That makes key/opacity per low-res pixel noisy.
   `DrawTemporal` rejects history on many pixels (tight disocclusion test `max(.25, expected*.019)`, the
   `oldGeometry.w < expected-.12` test, and `fresh.y < .009` early return). Those pixels show raw noise, and the
   static capture never converges.

Direction (pick what works; verify by image):
- March at **half resolution (2)**, or use a checkerboard/quarter-res-per-frame scheme at full res. Do not stay at a
  1/3 mask.
- Reconstruct edges properly. Store opacity/key/depth at low res and upsample with a joint-bilateral filter keyed
  on **cloud hit depth** (`.z`), not scene depth, plus an edge-aware/bicubic opacity filter. Alternatively store the
  SDF distance at the first hit, and rebuild a full-res anti-aliased edge from `smoothstep(-w, w, sdf)`.
- Blue-noise (or R2 / interleaved-gradient) jitter of the **ray start offset** along the whole march, not only the
  density re-read. Accumulate with trust ~0.9–0.95 when static. Use a neighbourhood clamp in YCoCg or on key/opacity
  with variance clipping, and fix the rejection tests so static frames always accept history.
- The interior speckle must go: key should be spatially smooth inside a puff. Check that the `LightDepth` taps
  (6 taps at doubling steps) are not aliasing against the 0.045 voxel band at LOD switch distance (`lod =
  smoothstep(67,111,t)`).
- Acceptance: at 1920x1080 the zoomed silhouettes of sea and towers look anti-aliased (no stair steps visible at
  2x zoom), tower interiors show smooth light gradation with puff detail, and the motion pair has no smear or
  flicker.

## P2 — Upper cirrus is opaque, white, aliased and covers the whole sky
Evidence: in every view the upper sky is filled with pure-white, hard-edged streak cutouts. They stay white even at
Night and dominate the frame. The concept has thin, softly tinted wisps confined near the horizon / mid sky.
Cause found in code: `Assets/ClouDream/Shaders/Strata/UpperCirrusGraphic.shader` multiplies colours by HDR gains
(`* 3.10`, `* 2.55`) tuned for the old exposure pipeline, and blends with `_ClouDreamSunlitCrestColor` (not set by
the new pass). The coverage threshold/`aaWidth` gives a hard binary alpha. `LayeredCloudPass.DrawCirrus` feeds palette
stops, which are display-referred, so they clip to white.
Direction: give the cirrus a palette-referred path for the layered renderer. Add a keyword or float, set by
`DrawCirrus`, that removes the HDR gains and takes its colours from LUT stops around 0.55–0.8 of the key range, blended
toward `_SkyHorizon` with distance. Soften alpha (wider AA, lower `_CirrusOpacity` ~0.35–0.5), reduce coverage, and
fade it out toward the zenith so it reads as a thin band layer. Do not break the legacy path (Use Legacy Renderer
must still look as before).
Acceptance: cirrus occupies < ~15% of the sky in `*_hor`, is tinted to the time-of-day palette (never pure white at
Night), and has soft edges.

## P3 — Towers: far too dense, repetitive, flat-sided "trees"
Evidence: `*_among` and `*_high` show a forest of towers to the horizon (Lost Skies / Sky reference: a few hero
towers per view, separated by open sea). Many towers read the same, and several show vertical flat sides and a
flat cut top.
Causes found in code (`CloudField.cs`):
- Tower Poisson exclusion = 59 shape units (= 708 m) with `farDistance` 1040 -> roughly 100+ towers in view.
  `chance = InverseLerp(gate,.82,g)*.46` with gate .27 lets most of the map spawn towers.
- Possible clipping: `bake.py` computes a **single shared atlas box** for all shapes (`bake_atlas` low/high over
  the concatenated points), but then check whether any shape's band touches the box faces (flat sides). Check also
  `ReadShape` `outside` handling at the box faces, and the `-.23` base bevel. Verify by rendering one tower
  from 4 sides.
Direction: tower exclusion ~ 160–220 shape units, with clustered placement (1–3 towers per cluster, clusters driven
by the coverage G channel at low frequency) and a much higher gate. Aim for 3–7 towers visible in `among`, 4–10 in
`high`, and 1–3 prominent in `hor`. Vary scale more (0.7x–1.6x of current) and avoid the same shape index within a
neighbourhood (reject a candidate whose nearest 3 neighbours share its shape). Fix any atlas-face clipping. A tower
must have a rounded top and no planar side.
Acceptance: counts above, no two adjacent towers with the same silhouette, no planar faces visible.

## P4 — GPU time over budget (target <= 3.0 ms at 1080p, every view)
Measured (ms, 1/3-res march): Day 2.66 / 6.53 / 7.88, Sunset 6.80 / 2.50 / 8.04, Night 6.73 / 6.47 / 4.89 (hor /
among / high). The spread between identical poses (e.g. hor 2.66 vs 6.80) also suggests the measurement is
noisy. Make `timing.json` report the median of >= 30 frames after warm-up, plus min and max.
Hot spots found in code (`LayeredCloudField.hlsl::MarchCloudField`):
- Every sample loops over all instances in the 24-unit cell with a RayBox and a local-box test, then does
  `ReadShape` (2 texture reads at LOD blend), + 1 re-read + `LightDepth` = 6 more `ReadShape` (each up to 2 reads).
  That is up to ~16 3D fetches per sample, and the budget is 224 samples.
- Sea instances overlap heavily (exclusion 14 vs patch size), so cells carry many instances.
Direction: cut light taps to 3–4 with far LOD only for light. Use a cheaper/precomputed light key for the far field
(e.g. pre-baked per-shape directional occlusion or 2-tap at distance). Stop on transmittance < .05. Cap samples
~64–96 with distance-growing steps. Precompute a per-cell top-height + max-instance bounds so rays above the sea
jump straight to the surface. Reduce per-cell instance count (cell size / overlap). Half-res and better quality
must fit together. If 3.0 ms cannot be met at half-res, use the reprojection to march only 1/4 of pixels per frame.
Acceptance: median GPU <= 3.0 ms in all 9 captures.

---

## Process rules for this round
- **You cannot call Unity MCP tools in this environment** (approval is blocked). Do not try. Make code changes,
  re-run the Blender bake if you change shapes, and keep scripts compiling by reading them carefully (C# 9, Unity
  6000.6, HDRP 17.7). The supervisor will refresh Unity, run `FitAll()` + `CaptureAll()` + `measure.py`, and send
  you results.
- To help the supervisor diagnose, add an optional debug capture to `CaptureAll` (off by default, a static bool
  `LayeredCloudCapture.DebugBuffers`). It writes the raw low-res current buffer and the resolved buffer as PNGs for
  `sunset_hor`.
- Do not edit `ClouDreamSky.unity` by text while Unity has it open. If a scene/asset change is needed, put it in
  an editor menu/static method (e.g. extend `LayeredCloudSetup.Install()`) and say in your final message that the
  supervisor must run it.
- Same rules as Brief 01 (no git, no deletions outside your folders, no Packages/ProjectSettings changes).
  Update STATUS.md.
- Final message: what you changed per P1–P4, what the supervisor must run, and anything you are unsure compiles.
