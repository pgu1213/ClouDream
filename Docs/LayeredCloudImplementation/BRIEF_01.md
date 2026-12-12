# Brief 01 — Implement the layered cloud field in the ClouDream project

You are the implementer. A supervisor (Claude) will judge your result from rendered images first, and will
send follow-up briefs if problems are found. Work autonomously to completion; do not stop to ask questions.

## Read first
1. `Docs/CloudConceptImplementationProbe/README.md` — the approach you are implementing (Korean). Key facts:
   - 3 layers, game-style (Lost Skies layer structure + Sky: Children of the Light authored/baked shapes):
     (1) opaque art-directed **cloud floor** deck, (2) **cloud sea** = two stacked fields of flattened baked
     hierarchical-puff SDF instances with a coverage gate, (3) sparse **cumulus towers** = baked hero SDF instances.
   - Shape = Blender-authored hierarchical puffs baked to SDF, rendered as a short volume integration (density =
     saturate(0.5 - sdf/soft) * sigma), sun optical-depth taps, 4-octave multiple-scattering approximation,
     height ambient, SDF-depth occlusion.
   - Colour = physical light **key** -> **6-stop gradient map** from palettes measured on the concept art
     (stop positions = key percentiles 5/20/40/60/80/95). Physical-only lighting fails (sunset mean dE 25).
2. `Docs/CloudApproachProbe/README.md` — why baked hierarchical shapes (not noise) are required.
3. Working prototype you should port, not reinvent: `Docs/CloudConceptImplementationProbe/scripts/`
   - `field.shader` (full-screen march: Inst(), Towers(), sea mode 1, floor, Ramp6), `field.cs` (driver),
     `mkjobs.py` (all parameter values used for the reference renders), `pal.json` (concept palettes, linear RGB
     per luminance zone), `zone.py` (dE measurement), `mx/sdf_fractal.bin` + `mx/sdf_frac_v09.bin` (hero SDF:
     header int32 nx,ny,nz + float32 bmin xyz, bmax xyz, then float16 z-major data, z-up), `mx/pts_fractal.npy`.
   - Blender generation/bake scripts: `Docs/CloudApproachProbe/scripts/exp.py`, `bake.py`, `lobes0.txt`.
4. Concept art (shape + colour only, NOT layout/camera): `Docs/ArtReferences/FinalConcept/{Day,Sunset,Night}.png`.
5. The existing project: `Assets/ClouDream/` (scene `Assets/ClouDream/Scenes/ClouDreamSky.unity`, HDRP custom
   passes, flight controller, lower deck, cirrus layer, lighting profile...). Reuse what fits (flight camera,
   cirrus layer, sky/atmosphere, custom pass plumbing). The old cumulus renderer (analytic lobes + Worley surface
   hit) is being replaced.

## Environment
- Unity 6000.6.7f1, HDRP 17.7, open in the editor. Unity MCP server is configured for you (`unityMCP`,
  http://127.0.0.1:8080/mcp) — use it to refresh/compile, run editor code, enter play mode, capture.
- Blender 5.2: `C:/Program Files/Blender Foundation/Blender 5.2/blender.exe -b --python <script> -- <args>` (has numpy).
- GPU: RTX 4080. Windows.

## What to build
Put new code/assets under `Assets/ClouDream/LayeredClouds/` (Runtime/, Editor/, Shaders/, Data/, Textures/).

1. **Shape library (Blender -> Unity)** — `Tools/CloudBake/`
   - At least 8 distinct hero tower shapes and 4 distinct flattened sea-patch shapes, generated with the
     hierarchical rule from exp.py (children attached to parent surface, size proportional to parent, upward bias,
     flat-ish base), varying the root lobe layout per shape (do not just reuse lobes0 with a new seed).
   - Bake narrow-band SDF -> Unity Texture3D assets. Keep the smallest-puff detail of the 0.045-voxel reference
     (0.09 voxels visibly lose it — see CloudApproachProbe §3). Provide a far LOD (~2x coarser).
   - Memory budget for all cloud 3D textures: <= 128 MB GPU. 8-bit (R8/BC4) narrow band is fine
     (±0.4 range); atlas/brick packing is your choice.
   - Make the bake reproducible (one command documented in STATUS.md).
2. **Layer data** — a ScriptableObject + 2D coverage map texture (R = sea coverage, G = tower density,
   painted/generated, world-scale configurable). Instance placement derived from the map with blue-noise /
   Poisson-style placement: **no visible grid rows from any altitude**. Per-instance: shape index, position,
   yaw/mirror, scale, anisotropy. Upload as a cell-index texture / StructuredBuffer so the march only visits
   nearby instances (keep the prototype's safe "step to cell exit" idea or an equivalent acceleration).
3. **Renderer** — HDRP CustomPass (or extend the existing CloudRenderingCustomPass), full-screen:
   - Half-resolution (or lower) march + temporal reprojection/accumulation + depth-aware upsample.
   - Correct depth compositing with opaque geometry and the existing sky; aerial fog to horizon colour.
   - Cloud floor deck below the sea (Lost Skies CloudFloor), fading to horizon without a visible flat band.
   - Empty-space skipping for the sea layer (e.g. 2D top-height map so rays jump to the sea top) — in the
     prototype the sea was ~90% of cost.
4. **Colour** — `CloudPaletteProfile` asset per time of day (Day / Sunset / Night) with 6 stop colours
   initialised from `pal.json` zones (shadow_0_10, shade_10_30, mid_30_50, mid_50_70, light_70_90, lit_90_100)
   and the sky top/horizon colours; stop positions auto-fitted (editor button) from key percentiles; baked to a
   1D LUT; runtime time-of-day switch/blend. Sun direction/colour per time of day as in mkjobs.py.
5. **Scene** — make `ClouDreamSky.unity` use the new layered clouds. Disable (don't delete) the old cumulus
   renderer objects; keep a single toggle to switch back. Flying through/among the layers must work.
6. **Capture/verification tool** — editor static method
   `ClouDream.LayeredClouds.Editor.LayeredCloudCapture.CaptureAll()` (callable from MCP execute_code) that:
   - for each time of day {day, sunset, night} x view {hor, among, high} (define fixed camera poses in an asset;
     hor = just above sea top looking at horizon, among = between towers, high = well above looking down ~16deg),
     renders the scene Main Camera at 1920x1080 after enough frames for temporal accumulation to converge,
   - writes `Screenshots/LayeredClouds/<tod>_<view>.png` and `<tod>_<view>_mask.png` (cloud opacity, white = cloud),
   - writes `Screenshots/LayeredClouds/timing.json` with **GPU** ms of the cloud pass at 1920x1080 per view
     (use GPU timers / ProfilingSampler GPU time, not CPU wall-clock), and total memory of cloud textures,
   - also writes a 2-frame motion pair `sunset_among_motion_a/b.png` (camera moved slightly) to check temporal stability.
   Then run it and run `zone.py` on the captures:
   `blender -b --python Docs/CloudConceptImplementationProbe/scripts/zone.py -- <dir> name=Sunset ...`
   (zone.py expects `<dir>/fx/<name>.png` and `<dir>/fx/<name>_a.png`; adapt with a copy step or a flag, don't
   break the original).

## Acceptance targets (supervisor will check images; these are the numbers)
- Mean zone dE vs concept <= 6 for each time of day (hor view).
- Cloud pass GPU time <= 3.0 ms at 1920x1080 output, all three views.
- Same tower shape not obviously repeated within one frame; no grid rows; no floor band at the horizon;
  no boxy/LOD seams; no temporal smearing or flicker in the motion pair.
- Puff-on-puff detail at the level of the prototype renders (`Docs/CloudConceptImplementationProbe/renders/r6_*.png`).

## Rules
- Do not commit, push, or run any git command that changes state. Do not delete existing project files outside
  `Assets/ClouDream/LayeredClouds/` and `Tools/CloudBake/`; disable instead.
- Do not modify Packages/ or ProjectSettings/ unless strictly required; list any such change in STATUS.md.
- Keep `Docs/LayeredCloudImplementation/STATUS.md` updated: what exists, how to bake, how to capture, latest
  measured dE/GPU ms/memory, known issues.
- Leave Unity compiled with no errors and the scene saved.
- Final message: short summary — files created/changed, latest metrics, known issues.
