# 03 — Art Assets, Texture Pipeline & AI Image Generation Prompts

> **Owner**: Flight Navigation, Editor Tooling, Art-Asset Pipeline & Benchmark Engineer (`@flight-tools`)  
> **Target Engine**: Unity 6000.6.2f1 · HDRP 17.7.0  
> **Texture Root**: `Assets/ClouDream/Textures/`  
> **Baker Script**: [ClouDreamTextureBaker.cs](file:///d:/Dev/ClouDream/Assets/ClouDream/Editor/ClouDreamTextureBaker.cs)

---

## 1. Hybrid Procedural + Bespoke AI Painterly Art Pipeline

ClouDream V2 combines **deterministic mathematical 3D volumes** (for zero-seam 3D volumetric cauliflower sculpting) with **AI-generated / hand-painted tileable 2D sheets & lookup textures** (bundled in `Assets/ClouDream/Textures/` for crisp anime/gouache silhouette edges, sweeping cloud-floor cutouts, graphic high-altitude cirrus streaks, and zero-muddy-grey color grading).

### Bundled AI-Painted Textures & Drop-In Override Workflow
Three bespoke AI-generated painterly 2D textures live directly in `Assets/ClouDream/Textures/`:
- `ClouDream_LowerDeckCutout.png` (Lower sweeping cloud-floor cutout sheet)
- `ClouDream_UpperCirrusStreaks.png` (Upper high-altitude graphic anime cirrus wisps)
- `ClouDream_PainterlyBrushTile.png` (Gouache dry-brush edge erosion tile)

`ClouDreamTextureBaker.BakeAllTextures()` and `ClouDreamSceneBuilder.FullResetRebakeAndRebuild()` / `RebuildPreservingAITextures()` **always preserve existing 2D PNGs** in `Assets/ClouDream/Textures/` while rebaking the 3D `ClouDream_CauliflowerDetail3D.asset` & `ClouDream_LightingRampLUT.png`:
1. Replace any target `.png` in `Assets/ClouDream/Textures/` with a freshly generated or hand-painted PNG (matching the channel & resolution specs below).
2. Run **Unity Menu → `ClouDream/Rebuild Scene (Preserve Custom Textures)`** (or `ClouDream/Textures/Bake Missing Textures`).
3. The baker automatically detects the custom PNG, applies the exact Unity `TextureImporter` flags (sRGB vs Linear, Repeat vs Clamp, Mipmaps, Compression, `maxSize = 2048`), and wires it into `ClouDreamSystemConfig` and the Strata components (`LowerCloudDeckController` / `UpperCirrusLayer`).
4. By default, `LowerCloudDeckController` and `UpperCirrusLayer` set `useTextureBlend = 1.0` so the shaders drive their 2-tap rotated multi-octave cutouts directly from `ClouDream_LowerDeckCutout.png` and `ClouDream_UpperCirrusStreaks.png` (making bespoke AI art swap-ins take effect immediately on rebuild!).
5. To revert any 2D PNG back to the deterministic procedural fallback, delete the PNG or explicitly run **`ClouDream/Textures/Force Rebake All Procedural Textures (Overwrite PNGs)`**.

---

## 2. Complete Visual Asset Inventory & Import Specifications

| # | Asset Name & Path | Type | Resolution | Color Space | Wrap / Filter | Mipmaps / Compression | Channel Packing (R / G / B / A) | Consumed By |
|---|---|---|---|---|---|---|---|---|
| 1 | `Assets/ClouDream/Textures/ClouDream_CauliflowerDetail3D.asset` | `Texture3D` | `64×64×64` (or `128³`) | Linear (`RGBA32`) | `Repeat` / `Trilinear` | Off / Uncompressed | **R:** Macro inverted Worley billow (`1-F1`)<br>**G:** Medium nested cauliflower puffs<br>**B:** Dry-brush curl erosion mask<br>**A:** Fine gouache micro-puff detail | `CloudSystemConfig.bakedDetailVolume`, `CumulusHybridMarch.shader`, `CloudImpostorBaker.compute` |
| 2 | `Assets/ClouDream/Textures/ClouDream_LowerDeckCutout.png` | `Texture2D` | `1024×1024` (AI-painted, up to `2048²`) | **Linear** (`sRGB=false`) | `Repeat` / `Trilinear` | On / High Quality | **R:** Signed-distance-normalized `[0..1]` painted island contour (`0.5` on silhouette edge)<br>**G:** Internal core & ridge detail (`[0..1]`)<br>**B:** Mirror (`R`)<br>**A:** `1.0` | `LowerCloudDeckController.DeckPatternTexture` (`_DeckPatternTex`, `useTextureBlend = 1.0`) |
| 3 | `Assets/ClouDream/Textures/ClouDream_UpperCirrusStreaks.png` | `Texture2D` | `1024×1024` (AI-painted, up to `2048²`) | **Linear** (`sRGB=false`) | `Repeat` / `Trilinear` | On / High Quality | **R:** Signed-distance-normalized `[0..1]` graphic anime cirrus contour (`0.5` on edge)<br>**G:** Internal wisp core & bristle detail (`[0..1]`)<br>**B:** Mirror (`R`)<br>**A:** `1.0` | `UpperCirrusLayer.CirrusMaskTexture` (`_CirrusMaskTex`, `useTextureBlend = 1.0`) |
| 4 | `Assets/ClouDream/Textures/ClouDream_PainterlyBrushTile.png` | `Texture2D` | `1024×1024` (AI-painted) | **Linear** (`sRGB=false`) | `Repeat` / `Trilinear` | On / High Quality | **R:** Coarse gouache impasto dabs (`[0.12..0.92]`)<br>**G:** High-pass directional bristle detail<br>**B:** Soft medium FBM warp<br>**A:** `1.0` | Cumulus silhouette brush erosion, Lower Deck & Cirrus edge modulation |
| 5 | `Assets/ClouDream/Textures/ClouDream_LightingRampLUT.png` | `Texture2D` | `256×64` | **sRGB** (`sRGB=true`) | `Clamp` / `Bilinear` | Off / **Uncompressed** | **RGB:** 4-Zone Painterly Color Ramp (`X = wrapped NdotL`, `Y = Crevice AO`)<br>Warm Cream `#FDF2E3` → Peach `#FBEBDF` → Cerulean `#A7D6DE` → Teal AO `#79C1D1` | Reference LUT / optional shader ramp override & artist palette validation |
| 6 | *Runtime / Auto-Baked*: `ClouDream_ImpostorColorAtlas` & `ClouDream_ImpostorNormalAtlas` | `Texture2D` (Compute) | `1536×1536` (`8×8` tiles @ `192px`) | Linear HDR / UNorm | `Clamp` / `Bilinear` | Off / Uncompressed | **Color Atlas:** Pre-lit/normal-encoded albedo + crevice AO + thickness<br>**Normal Atlas:** Smoothed world-space normal + radial depth | `CumulusImpostor.shader` (LOD 2 distant horizon towers, 0 raymarch steps) |
| 7 | *Optional Upgrade*: `Assets/ClouDream/Textures/ClouDream_SunCoronaFlare.png` | `Texture2D` | `512×512` | **sRGB** (`sRGB=true`) | `Clamp` / `Bilinear` | Off / High Quality | **RGB:** Warm creamy-gold radial sun bloom & soft anamorphic rays on pure black<br>**A:** Radial falloff | Optional sky sun disc / crepuscular glow overlay |

---

## 3. Ready-to-Use AI Image Generation Prompts (Bespoke Art Upgrades)

Every prompt below is calibrated to the visual DNA extracted in [01_RawReferenceMetrics.md](file:///d:/Dev/ClouDream/Docs/CloudSystemV2/01_RawReferenceMetrics.md) (Makoto Shinkai / Studio Ghibli / painted gouache sky aesthetic: **zero muddy grey shadows**, **crisp-yet-velvety painted cutouts**, **luminous cerulean-cyan vs warm ivory-cream**).

### Asset A — Lower Cloud-Floor Painted Cutout Sheet (`ClouDream_LowerDeckCutout.png`)
- **Target Specs**: `1024×1024` (or `2048×2048`), seamless tileable, **Linear (`sRGB=false`)**, `WrapMode = Repeat`.
- **How to convert AI output for Unity**: Desaturate/contrast-adjust the white painted cloud islands onto Channel `R` (sharp island mask), a blurred/thickened core onto `G`, and ridge highlights onto `B` (or drop a clean black-and-white mask PNG directly; R=G=B works out of the box if you use a greyscale mask!).
- **AI Prompt (Midjourney / Flux / Imagen / Nano Banana)**:
  > `Seamless tileable 2D alpha mask texture, top-down orthographic view of sweeping stylized anime gouache cloud floor islands, broad diagonal wind-swept cumulus stratocumulus ribbons separated by sharp angular open sky rifts, crisp hand-painted brushwork cutout silhouettes, zero photorealistic noise, zero blurry fog, pure stark white cloud masses on pure pitch black background, high contrast graphic Studio Ghibli and Makoto Shinkai sky painting style, flat orthographic 2D texture map --tile --ar 1:1 --no perspective, horizon, blue sky, grey gradient, photographic clouds, 3d render`

### Asset B — Upper High-Altitude Graphic Cirrus Streaks (`ClouDream_UpperCirrusStreaks.png`)
- **Target Specs**: `1024×1024` (or `2048×2048`), seamless tileable, **Linear (`sRGB=false`)**, `WrapMode = Repeat`.
- **Visual Target**: Crisp flat graphic wind-swept anime cirrus ribbons stretched diagonally across the upper sky (matching the top 25% of both reference images).
- **AI Prompt (Midjourney / Flux / Imagen / Nano Banana)**:
  > `Seamless tileable 2D alpha mask texture, top-down orthographic view of high-altitude anime cirrus cloud wisps, crisp graphic wind-streaked painted brush ribbons sweeping diagonally at 30 degrees, sharp tapered feather tips and clean angular negative-space gaps, pure stark white graphic cloud streaks on pure pitch black background, Makoto Shinkai painted sky art style, crisp cel-shaded gouache edge precision, zero soft Gaussian blur, zero noisy grain --tile --ar 1:1 --no perspective, sun, blue color, soft fog, photorealism`

### Asset C — Painterly Gouache Brush-Edge Erosion Tile (`ClouDream_PainterlyBrushTile.png`)
- **Target Specs**: `512×512` (or `1024×1024`), seamless tileable, **Linear (`sRGB=false`)**, `WrapMode = Repeat`.
- **Purpose**: Modulates cumulus silhouettes and strata cutout edges so curves feel hand-painted with thick gouache bristles rather than pure mathematical SDF spheres.
- **AI Prompt (Midjourney / Flux / Imagen / Nano Banana)**:
  > `Seamless tileable greyscale heightmap texture of thick diagonal gouache and dry-brush acrylic paint strokes, smooth rounded impasto dabs and subtle directional bristle ridges, balanced mid-grey tonal range without harsh black holes, uniform lighting flat orthographic scan, stylized painterly texture tile --tile --ar 1:1 --no text, border, shadows, color, perspective`

### Asset D — 4-Zone Painterly Cloud Lighting Palette Reference / LUT (`ClouDream_LightingRampLUT.png`)
- **Target Specs**: `256×64`, `Clamp`, **sRGB (`sRGB=true`)**, `Uncompressed`, `Mipmaps = Off`.
- **Palette Anchor Values (for programmatic or Photoshop gradient map authoring)**:
  - `U = 0.00` (Deep Crevice AO): `#79C1D1` → `#8ACAD7` (`Lab [76.0, -18.5, -13.9]`, hue `219°`)
  - `U = 0.35` (Shadow Body): `#9FD1DB` → `#A7D6DE` (`Lab [81.8, -13.6, -9.8]`, hue `217°`)
  - `U = 0.52` (Warm Terminator Bounce): `#FBEBDF` (`Lab [93.8, +2.9, +7.2]`, hue `66°`)
  - `U = 1.00` (Sunlit Ivory-Cream Crest): `#FDF2E3` (`Lab [95.4, +1.1, +8.1]`, hue `83°`)
- **Note**: Because `ClouDreamTextureBaker` generates `ClouDream_LightingRampLUT.png` directly from your `CloudLightingProfile` ScriptableObject in linear/sRGB color space, this asset is best edited via `CloudLightingProfile` sliders or a clean 2D gradient ramp in Photoshop/Python rather than a generative diffusion model.

### Asset E — Optional Solar Corona & Crepuscular Glow (`ClouDream_SunCoronaFlare.png`)
- **Target Specs**: `512×512`, **sRGB (`sRGB=true`)**, `Clamp`, `Alpha = Luminance` or additive RGB on pure `#000000`.
- **AI Prompt (Midjourney / Flux / Imagen / Nano Banana)**:
  > `Centered radial warm golden-ivory anime sun corona glow on pure pitch black background, luminous creamy white core (#FEFBE9) fading smoothly into soft apricot-peach halo (#F5E8DF) with delicate painted diagonal crepuscular light rays, soft atmospheric bloom, Makoto Shinkai daytime sky sun flare, zero lens hexagons, zero chromatic aberration rings --ar 1:1 --no blue sky, clouds, text, rainbow flare`

### Asset F — 3D Cauliflower Worley-FBM + Curl Detail Volume (`ClouDream_CauliflowerDetail3D.asset`)
- **Target Specs**: `64×64×64` (or `128×128×128`) `Texture3D`, `RGBA32` Linear, `Repeat`, `Trilinear`.
- **Why Procedural Bake (Not 2D AI)**: True 3D volumetric raymarching requires a **3D tileable voxel volume** `(u, v, w) ∈ [0,1]³` so surface lobes wrap seamlessly around every 3D cumulus sphere without UV seams or planar stretching during 6DOF fly-throughs. `ClouDreamTextureBaker.BakeDetailVolume3D()` generates this deterministically with exact period-wrapped 3D Worley-FBM and divergence-free 3D curl noise.

---

## 4. Pipeline Verification Checklist

Before running captures:
1. Confirm `Assets/ClouDream/Textures/ClouDream_CauliflowerDetail3D.asset` is assigned to `CloudSystemConfig.bakedDetailVolume` (or left null for automatic GPU compute fallback).
2. Confirm `ClouDream_LowerDeckCutout.png`, `ClouDream_UpperCirrusStreaks.png`, and `ClouDream_PainterlyBrushTile.png` are imported as **Linear (`sRGB Texture = Off`)**, **Wrap Mode = Repeat**.
3. Confirm `ClouDream_LightingRampLUT.png` is imported as **sRGB (`sRGB Texture = On`)**, **Wrap Mode = Clamp**, **Compression = None**, **Generate Mip Maps = Off**.
