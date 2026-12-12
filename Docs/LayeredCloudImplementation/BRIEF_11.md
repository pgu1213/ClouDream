# Brief 11 — Tree art style: themes, palettes, shading data, importer, capture

The cloud art style was redefined to match the finished Ghibli trees. Read `Docs/CloudArtStyle/README.md` (Korean) and
`Docs/CloudArtStyle/cloud_style.json` first. The supervisor does everything that decides how a cloud looks: the SDF bake,
all `.hlsl/.shader/.compute` files, `CloudField.cs`, `CloudLayout.cs`. **Do not touch those files, `Tools/` or `Docs/CloudArtStyle`.**
You do the C# around them. Work only in the files named here. The C# must compile on its own (the shaders will follow your
uniform names; a uniform that a shader does not use yet is fine).

Rules: no git, no Unity MCP, no Packages/ or ProjectSettings/ changes, do not edit `ClouDreamSky.unity` by text, do not delete
files, run `icacls <file> /reset` on new files. Keep the code style of the folder (concise, no needless comments).

## P1 — 4-channel atlases (`CloudSdfAtlas.cs`, `CloudSdfImporter.cs`)
`.cloudsdf` files keep their header `<4i7f` (x, y, z, shapes, min xyz, max xyz, band). The payload is `x*y*z*shapes` bytes
(R8, as today) **or** 4× that (RGBA8, interleaved). Per-shape bounds (24 bytes per shape) may follow in both cases. Detect the channel count from
the remaining length and reject anything else. One channel → `TextureFormat.R8`, four → `TextureFormat.RGBA32` linear.
Add `public int channels` to the atlas; `TextureBytes` must count them. An atlas asset that was imported before has `channels == 0`: treat as 1.
Bump the importer version.

## P2 — Palettes (`CloudPaletteProfile.cs`, `CloudPaletteEditor.cs`)
- `stops` has 10 entries and `positions` is fixed to `.035 .07 .16 .27 .37 .46 .60 .79 .89 .975` by default. Both stay editable.
- Add `skyMid` (HDR color like the others), `string code`, `string label`.
- Remove `ambientUp`, `ambientDown`, `keyExposure` and every use of them.
- `Evaluate(key)` interpolates **linearly between neighbouring stops in OKLab** (no smoothstep), clamped at both ends. The stops are linear colors. Put the OKLab
  conversion into a small internal static class. `BakeLut` samples `Evaluate` at 2048 texels as today.
- The palette positions are no longer fitted from captures: remove the "Fit stops from horizon light keys" button, the `FitAll` menu and all fit code in
  `LayeredCloudCapture` (fit jobs, `FitStops`, `captureKey` use for fitting). Keep the pass field `captureKey`: the capture can still save the key buffer (see P5).
- Keep the existing `Day/Sunset/Night.asset` files on disk, unused.

## P3 — Shading numbers (new `Runtime/CloudShadingProfile.cs`)
`ScriptableObject` with `[CreateAssetMenu]` and one field per number of `shading` in `cloud_style.json`, with `[Range]` and a short Korean `[Tooltip]`:
`rawNormal .15, puffNormal 1.35, massNormal .50, upNormal .50, wrap .55, threshold .38, puffJitter .16, borderSoft .045, skyOcclusion .42,
puffGap .20, castShadow .86, shadowSoft .16, litLow .58, litHigh .97, shadeLow .05, shadeHigh .36, shadeTwoTone .5, fillTowardsSun .10, rimTowardsSun .30,
brushFrequency 1.7, brushCoarse .30, brushFine .16, brushOnShadow .9, edgeLit .035, edgeShade .20, edgeFoot .55, distanceStart 60, distanceEnd 260,
fogDistance 700, fogAmount .80`.
Method `internal void Bind(MaterialPropertyBlock p)` sets these vectors:

| Uniform | x | y | z | w |
|---|---|---|---|---|
| `_StyleNormals` | raw | puff | mass | up |
| `_StyleEdge` | wrap | threshold | puffJitter | borderSoft |
| `_StyleHide` | skyOcclusion | puffGap | castShadow | shadowSoft |
| `_StyleLit` | litLow | litHigh | shadeTwoTone | 0 |
| `_StyleShade` | shadeLow | shadeHigh | fillTowardsSun | rimTowardsSun |
| `_StyleBrush` | frequency | coarse | fine | onShadow |
| `_StyleOutline` | edgeLit | edgeShade | edgeFoot | 0 |
| `_StyleDistance` | distanceStart | distanceEnd | fogDistance | fogAmount |

## P4 — World and pass (`LayeredCloudWorld.cs`, `LayeredCloudPass.cs`)
- `LayeredCloudWorld` gets `public CloudShadingProfile shading;`, `public CloudPaletteProfile[] dayThemes;` (A6, D2, D3, D5) and `[SerializeField] int dayTheme` (clamped, property `DayTheme`).
  `palettes` stays the 3-entry daily cycle [day, sunset, night]. `TimeOfDay` keeps 0 day, 1 sunset, 2 night. `PalettePair` uses `dayThemes[dayTheme]` in place of `palettes[0]` when it is set.
  Add a custom inspector popup for the day theme that shows `code label` (new `Editor/LayeredCloudWorldEditor.cs`, rest default inspector).
- `ApplySun` uses the same palette pair as before.
- `CloudPaletteProfile.SunDirection` must equal the trees' Unity convention `(-sin a · cos e, sin e, cos a · cos e)` for the tree's `sun_az_el = (a, e)`. The existing formula
  gives that when the asset stores the azimuth as `-a`, so store `-a` (A6 → 100, 45). Keep the formula.
- Pass: a palette change (day theme) must reset the history like a time change does today. Set `_SkyMid`. Set `_MarchSettings.w` to 0. Remove `_AmbientUp`, `_AmbientDown`, `_FloorKeys`, `_FarSeaKeys`
  everywhere, also from `RefinementVectors`. Call `world.shading.Bind(properties)` (return early when `shading` is null) and add all eight `_Style*` names and `_SkyMid` to
  `RefinementVectors`. Cirrus shade = `Evaluate(.40)`, light = `Evaluate(.90)`. `CloudField.Bind` / `BindRefinement` stay as they are.
- The shader keeps 11 passes.

## P5 — Install and capture (`LayeredCloudSetup.cs`, `LayeredCloudCapture.cs`)
- New menu **ClouDream → Layered Clouds → Install Tree Style** (`LayeredCloudSetup.InstallTreeStyle`, public static): reads `Docs/CloudArtStyle/cloud_style.json` (fields `themes.<code>.cloud_linear`, `pos`,
  `sky_top_linear`, `sky_mid_linear`, `sky_low_linear`, `sun_az_el`, `name`), creates or updates `Data/Themes/<code>.asset` for A6 D1 D2 D3 D4 D5 (`skyHorizon` = sky_low) and
  `Data/Cloud Shading.asset` from `shading`, bakes the LUTs, assigns `palettes = [A6, D1, D4]`, `dayThemes = [A6, D2, D3, D5]`, `shading` in the open `ClouDreamSky` scene, marks it dirty and saves scene and assets. JsonUtility cannot read
  the nested arrays; write a minimal parser or use Newtonsoft only if the project already references it. An existing shading asset is kept as it is (the supervisor tunes it), palettes are overwritten.
  `sunRadiance`: A6 (16,15.4,14.1), D1 (16,9.9,4.8), D2 (16,15.6,15), D3 (16,13.2,9.6), D4 (2.75,3.6,5), D5 (10,9.9,9.3). `skySun`: A6 (.30,.30,.26), D1 (.45,.27,.12), D2 (.25,.25,.24), D3 (.35,.28,.18), D4 (.12,.18,.32), D5 (.16,.16,.14).
- Remove the old palette creation path and `ApplyRound2Settings` only if they no longer compile without fit code; otherwise leave them alone.
- Capture: jobs run over **themes** (A6 D1 D2 D3 D4 D5) × views. Theme → (`DayTheme`, `TimeOfDay`): A6/D2/D3/D5 = time 0 with that day theme, D1 = 1, D4 = 2. File names `<code lower>_<view>.png`, e.g. `a6_hor.png`; masks etc. likewise.
  Restore `DayTheme` and `TimeOfDay` at the end. Motion A/B use D1. Debug-buffer names that mention day/sunset/night map to a6/d1/d4.
- Add `public static string[] Themes, Views;` (null = all) to restrict a run, and `public static void CaptureQuick()` + menu **Capture Quick**: 96 warm-up frames, no timing, no masks, no motion, no debug buffers, only the color PNG. Quick must also
  save `<name>_key.png` (the T value as 8-bit grey, captureKey buffer x) when `public static bool SaveKey` is true.
- `Output` stays `Screenshots/LayeredClouds`.

## P6 — Field profile (`CloudFieldProfile.cs`)
Nothing except what P1 needs.

## Check
Compile runtime + editor C# offline against the project references as in earlier rounds. Write `Docs/LayeredCloudImplementation/gpt_11_result.md` (the CLI does it with -o). Do not edit STATUS.md this time.
Final message per item: what changed, what the supervisor must run, what is uncertain.
