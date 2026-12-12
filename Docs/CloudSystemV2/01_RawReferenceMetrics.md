# 01 — Raw Reference Metrics & Visual Target Specification

**Source Inputs Analyzed Directly (Zero Summaries):**
- **Reference Image 1** (`1024×576`): `C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535335_1d384228.jpg`
- **Reference Image 2** (`1024×480`): `C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535344_2e7817ea.jpg`
- **Reference Video** (`1280×720`, `24.0 FPS`, `240 frames`, `10.0s`): `C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535016_5f34bd79.mp4`
- **Extracted Video Keyframes (12 evenly spaced PNGs):** `C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/scratch/ref_frames/frame_00_f0000.png` through `frame_11_f0239.png`
- **Raw Machine-Readable Metrics:** [reference_metrics_raw.json](file:///d:/Dev/ClouDream/Tools/ReferenceAnalysis/reference_metrics_raw.json)
- **Objective Verifier Tool:** [verify_cloud_render.py](file:///d:/Dev/ClouDream/Tools/ReferenceAnalysis/verify_cloud_render.py)

---

## 1. Visual Anatomy Synthesis (Images 1 & 2 + 12 Video Frames)

Direct inspection of both stills and the 10-second flight sequence reveals a highly cohesive **painterly stylized 3D sky world** built from three distinct altitude strata with unified color harmony:

1. **Stratum 1 — Lower Sweeping Cloud-Floor Sheets (Low Altitude):**
   - Broad, flat-topped, graphic broken stratocumulus sheets stretching below the flight plane with sweeping perspective rifts revealing cerulean sky underneath (`frame_02`, `frame_08`, `frame_09`, Image 2).
   - Crisp painterly/graphic island silhouettes bathed in warm sunlit butter-cream (`#F6EBE0`–`#FDF0E1`) on top with clean cyan-turquoise undersides/edges (`#8CCBD6`–`#A1D4DC`).
2. **Stratum 2 — Sculpted Cauliflower Cumulus Towers (Mid Altitude / Hero Flight Arena):**
   - Soaring vertical towers composed of stacked, bulbous, overlapping spherical/ellipsoidal **cauliflower lobes** with organic asymmetry, dramatic carved overhangs, and flatter layered bases.
   - Arranged with generous **navigable 3D sky corridors** and occasional narrow dramatic cloud canyons (`frame_04`, `frame_05`) that open into wide sunlit sky arenas (`frame_06`, `frame_08`, `frame_09`, Image 2).
   - **Critical Surface Rule:** Smooth, painterly, luminous lobe interiors (zero volumetric noise grain/stipple) paired with **crisp, velvety curved silhouettes** (neither blurry fog nor faceted polygons).
   - **Critical Shading Rule:** High-key 4-zone stylized ramp — warm sunlit ivory-cream crest → delicate warm peach-apricot bounce terminator → luminous turquoise-cyan shadow body (**ZERO muddy grey!**) → saturated cerulean-teal crevice AO nestled where lobes meet — plus a bright warm golden-cream **backlit SSS silver-lining rim** on towers near the sun (`Image 2`, `frame_09`).
3. **Stratum 3 — High-Altitude Graphic Cirrus Wisps (Upper Altitude):**
   - Crisp, wind-swept, flat-ribbon / anime brush-stroke cirrus streaks cutting diagonally across the upper cerulean sky (`0–30%` vertical band).
   - Sharp graphic edges with cool pale-ice fill (`#BDDDE5`–`#C3D9DE`) and delicate sunlit **warm rose-peach / lavender** edge highlights (`#E0D9EA`–`#F5E2E5`, `a* = +4.6 to +7.1`).
4. **Sky Dome & Sun Atmosphere:**
   - Vibrant cerulean-azure zenith (`#47B4DD`–`#63B8D5`) transitioning smoothly into luminous sky cyan (`#78D4E8`–`#80CBE1`) and misty aqua-cyan horizon haze (`#91D5E8`–`#A8EFF2`).
   - Sun positioned in the upper-right sky (`UV ≈ [0.73–0.77, 0.18]`, roughly elevation `22°–28°`) with a warm creamy-white core (`#FEFBE9`) and soft apricot-gold radial corona + diagonal crepuscular glow.

---

## 2. Exact Color Palette Targets (CIELAB D65, sRGB, Unity Linear RGB)

Use the **Unity Linear RGB** values directly in HLSL / HDRP `Color` profiles (before ACES/Neutral tonemapping calibration; verify final post-tonemap output against the CIELAB / sRGB targets below!).

| Semantic Zone | Ref Img 1 Hex | Ref Img 2 Hex | Target CIELAB `[L*, a*, b*]` | Chroma `C*` | Hue `h°` | Recommended Unity Linear RGB `(R, G, B)` | Notes for Shaders / Lighting |
| :--- | :--- | :--- | :--- | :---: | :---: | :--- | :--- |
| **Sky Zenith** (probe peak) | `#51BBE0` (`#63C1E0` med) | `#5FB7D5` (`#63B8D5` med) | `[71.5, -18.2, -23.5]` | `29.6` | `232°` | `(0.115, 0.500, 0.710)` | Cerulean-azure, NOT navy |
| **Sky Mid** | `#7CCFE5` | `#80CBE1` | `[78.2, -19.2, -17.4]` | `26.2` | `222°` | `(0.209, 0.610, 0.768)` | Luminous sky cyan |
| **Horizon Haze** | `#94D4E9` (`#A8EFF2` glow) | `#91D5E8` | `[81.3, -17.4, -14.3]` | `22.5` | `219°` | `(0.290, 0.662, 0.811)` | Aerial perspective fog tint |
| **Sun Core** | `#FEF9E7` | `#FEFBE9` | `[98.1, -1.4, +9.2]` | `9.3` | `98°` | `(0.991, 0.956, 0.807)` | HDR intensity > 4.0 for bloom |
| **Sun Corona** | `#E0E7E6`–`#F5E8DF` | `#F5E8DF` | `[92.0, -0.5, +5.8]` | `7.2` | `96°` | `(0.900, 0.807, 0.738)` | Soft warm radial sun scatter |
| **Cloud Sunlit Crest (Zone 1)** | `#FDF2E3` | `#FBF0E3` | `[95.4, +1.1, +8.1]` | `8.6` | `83°` | `(0.974, 0.880, 0.768)` | Warm ivory-cream, never clinical white |
| **Cloud Warm Terminator (Zone 2)** | `#FBEBDF` | `#FAEBDF` | `[93.8, +2.9, +7.2]` | `8.3` | `66°` | `(0.960, 0.831, 0.738)` | Subtle peach/apricot scatter band |
| **Cloud Backlit SSS Rim** | `#FBF3E4` | `#FDF2E5` | `[95.9, +0.3, +7.4]` | `8.1` | `86°` | `(0.975, 0.892, 0.780)` | Forward-scatter HG + thin-edge glow |
| **Cloud Shadow Body (Zone 3)** | `#A7D6DE` | `#9FD1DB` | `[81.8, -13.6, -9.8]` | `17.1` | `217°` | `(0.366, 0.655, 0.720)` | **CRITICAL:** Luminous turquoise-cyan! |
| **Cloud Crevice AO (Zone 4)** | `#8ACAD7` (`#63BED3` deep) | `#79C1D1` | `[76.0, -18.5, -13.9]` | `22.7` | `219°` | `(0.223, 0.562, 0.659)` | Saturated teal-cerulean, NEVER dark grey |
| **Lower Deck Top** | `#FDF0E1` | `#F6EBE0` | `[94.4, +1.0, +8.1]` | `8.4` | `88°` | `(0.952, 0.851, 0.749)` | Matches sunlit crest warmth |
| **Lower Deck Shadow** | `#A1D4DC` | `#8CCBD6` | `[79.7, -15.6, -11.2]` | `19.2` | `215°` | `(0.309, 0.628, 0.694)` | Cool pastel aqua-cyan underside |
| **Upper Cirrus Fill** | `#BDDDE5` | `#C3D9DE` | `[85.4, -5.7, -5.7]` | `11.0` | `212°` | `(0.527, 0.709, 0.757)` | Graphic translucent ribbon fill |
| **Upper Cirrus Rose Rim (Accent)** | `#E0D9EA` | `#F5E2E5` | `[89.4, +5.9, -3.0]` | `8.0` | `335°–11°` | `(0.820, 0.730, 0.810)` | Subtle pink-peach sunlit cirrus edge |

### Mathematical Proof: Zero Muddy-Grey Shadows (Key Differentiator)
- **Shadow Hue Separation vs Sky:** Notice that **Sky Zenith** has hue `230°–238°` (`|b*| > |a*|`, azure-blue), while **Cloud Shadow & Crevice AO** sit slightly greener/more turquoise at **`214°–221°`** (`|a*| > |b*|`)! Keeping cloud shadows luminous (`L* ∈ [68, 86]`) and distinctly cyan (`C* ≥ 13.0`, `h° ∈ [190°, 240°]`) prevents them from turning grey OR merging flatly into the sky.
- **Measured Muddy-Grey Fraction (`C* < 8.0` inside cloud shadows):**
  - Image 1: **`2.38%`** (`99.09%` inside cyan sector `180°–255°`)
  - Image 2: **`2.42%`** (`98.31%` inside cyan sector `180°–255°`)
  - Video 12-frame range: **`0.36% – 4.77%`** (median `2.05%`, `98.26% – 99.71%` inside cyan sector)
- **Objective Gate:** Rendered cloud shadows MUST keep `muddy_grey_frac <= 0.15` (15%), `cyan_hue_frac >= 0.82`, `shadow_chroma_median >= 12.0`, and `shadow_hue_deg ∈ [188°, 242°]`.

---

## 3. Silhouette & Surface Edge-Sharpness Profile

Computed on resolution-normalized `1024px`-wide images using `3×3` Sobel gradients on normalized CIELAB (`L*/100`, `a*/100`, `b*/100`) along a 2px cloud-sky boundary band vs eroded (`6px`) interior cloud pixels:

| Metric | Image 1 | Image 2 | Video 12-Frame Range (Med) | Objective Pass Band | What Failure Looks Like |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **Boundary Sobel `L*` P50** | `0.0117` | `0.0102` | `0.0071–0.0164` (`0.0108`) | `[0.005, 0.035]` | `< 0.004` mushy fog |
| **Boundary Sobel `L*` P90** | `0.0558` | `0.0554` | `0.0625–0.0982` (`0.0711`) | **`[0.035, 0.145]`** | `< 0.035` blurry raymarch; `> 0.16` jagged aliasing |
| **Boundary Sobel `L*` P98** | `0.1396` | `0.1309` | `0.1153–0.1670` (`0.1364`) | **`[0.080, 0.240]`** | `< 0.080` soft cotton blur |
| **Boundary Sobel `Lab` P90** | `0.1074` | `0.0945` | `0.0827–0.1378` (`0.0993`) | **`[0.065, 0.190]`** | Measures true color+luma silhouette crispness |
| **Boundary Sobel `Lab` P98** | `0.2039` | `0.1772` | `0.1549–0.2388` (`0.1842`) | `[0.110, 0.300]` | Crisp painterly edge peak |
| **Interior Sobel `Lab` P50** | `0.0224` | `0.0273` | `0.0145–0.0250` (`0.0170`) | **`<= 0.040`** | `> 0.045` noisy raymarch grain/stipple |
| **Boundary / Interior Ratio** (`bnd_lab_p90 / int_lab_p50`) | **`4.79×`** | **`3.46×`** | **`4.65×–8.98×`** (`6.11×`) | **`>= 2.60×`** | `< 2.2×` = either blurry edges OR noisy interior |

**Takeaway for `@architect`:** The cloud shader MUST achieve a **narrow, velvety silhouette alpha ramp** (~`1.5–3.5px` transition at 1080p via SDF distance feathering / painterly brush-erosion edge modulation) while keeping **interior lobe shading smooth** (smoothed analytical/central-diff normals + low-frequency Worley/Perlin displacement, zero per-pixel dither noise left un-resolved).

---

## 4. Multi-Scale Spatial Frequency & Cauliflower Lobe Spectrum

### 4.1 Radial 2D FFT Energy Distribution (Cycles per 1024px Image Width)

| Spatial Scale Band | Cycles / 1024px | Image 1 | Image 2 | Video 12-Frame Range (Med) | Objective Pass Band | Architectural Meaning |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Macro Towers** | `2 – 8` | `37.7%` | `47.1%` | `34.3%–70.7%` (`48.5%`) | `[22%, 75%]` | Overall tower silhouettes & sky corridors |
| **Medium Lobes** | `8 – 24` | `34.6%` | `25.3%` | `16.3%–36.8%` (`26.2%`) | **`[14%, 44%]`** | Primary billowing cumulus spheres/shoulders |
| **Fine Cauliflower** | `24 – 64` | `16.1%` | `15.1%` | `8.2%–18.2%` (`14.0%`) | **`[7.5%, 24%]`** | Secondary scalloped cauliflower bumps (fails if bare smooth spheres!) |
| **Micro Detail** | `64 – 160` | `7.9%` | `7.9%` | `4.0%–8.1%` (`7.1%`) | `[2.5%, 14%]` | Crisp curved contour edges |
| **HF Noise / Stipple** | `160 – 512` | `3.7%` | `4.5%` | `0.9%–3.0%` (`2.1%`) | **`<= 8.5%`** | **Fails** if unsmoothed raymarch dithering / aliasing |
| **Spectral Slope `β`** (`1/f^β`, `4–128`) | — | `2.366` | `2.335` | `2.233–2.661` (`2.465`) | **`[1.85, 2.95]`** | Classic painterly cumulus fractal falloff |

### 4.2 Cloud-Masked 6-Level Laplacian Pyramid Energy Profile

| Pyramid Level (Feature Size @ 1024px) | Image 1 | Image 2 | Video Median | Objective Pass Band |
| :--- | :---: | :---: | :---: | :---: |
| `L0` Micro (`1–2 px`) | `6.1%` | `9.5%` | `3.9%` | `<= 14.0%` |
| `L1` Fine Edge (`2–4 px`) | `7.5%` | `9.9%` | `6.9%` | `[3.0%, 16.0%]` |
| `L2` Fine Cauliflower (`4–8 px`) | `11.4%` | `13.9%` | `11.2%` | `[6.5%, 20.0%]` |
| `L3` Small Lobes (`8–16 px`) | `17.9%` | `19.1%` | `18.3%` | `[11.0%, 26.0%]` |
| `L4` Medium Lobes (`16–32 px`) | `26.1%` | `23.5%` | `26.6%` | `[16.0%, 34.0%]` |
| `L5` Macro Lobes (`32–64 px`) | `30.9%` | `24.1%` | `33.4%` | `[16.0%, 44.0%]` |
| **Cauliflower Mid-Band (`L2 + L3`)** | **`29.4%`** | **`33.0%`** | **`29.5%`** | **`>= 20.0%`** |

---

## 5. Multi-Strata Sky Coverage & Flight Corridor Targets

Measured across vertical screen thirds (for horizon-level / slight-elevation flight cameras):

| Vertical Band | Image 1 Cloud % | Image 2 Cloud % | Video 12-Frame Range (Med) | Target Range (Hero Flight Views) |
| :--- | :---: | :---: | :---: | :---: |
| **Upper Band (`0–30% Y`)** — Sky + Cirrus + Tower Crowns | `42.0%` (Sky `45.6%`) | `42.0%` (Sky `46.8%`) | `34.8%–61.8%` (`51.9%`) | Cloud `12%–68%`, Sky `>= 25%` |
| **Mid Band (`30–70% Y`)** — Cumulus Towers + Corridors | `70.7%` (Sky `29.2%`) | `83.2%` (Sky `16.6%`) | `74.0%–96.0%` (`87.2%`) | Cloud `35%–92%`, Open Corridor present |
| **Lower Band (`70–100% Y`)** — Lower Cloud Floor + Rifts | `92.8%` (Sky `7.2%`) | `82.0%` (Sky `18.0%`) | `78.1%–100.0%` (`92.7%`) | Cloud `45%–98%` (sweeping floor clearly visible) |
| **Mid-Band Max Corridor Width (P90 of scanlines)** | `15.9%` of width | `14.8%` of width | `7.0%–18.7%` (`13.6%`) | `>= 8.0%` on open-corridor views |

### World-Space Automatic Distribution Targets (For `@strata-world` & Telemetry)
To reproduce the visual rhythm of Image 1, Image 2, and the video's fly-through canyons without clumping or uniform grids:
- **Clark-Evans Nearest-Neighbor Spacing Index `R`:** **`1.25 <= R <= 1.75`** (Poisson-disc / blue-noise inhibited distribution — organically spaced, never clumped `R < 1.0`, never rigid grid `R > 1.9`).
- **Navigable Flight Corridor Clearance:** Continuous spline/corridor spine guaranteed with minimum lateral clearance **`>= 60 m`** (or `>= 1.2×` median tower radius) between tower bounding volumes along primary skyways, plus optional dramatic narrow canyon pinch points (`~40–60 m`) like `frame_04`/`frame_05`.
- **Three Distinct Altitude Strata (World Y):**
  - **Lower Cloud-Floor Sheet:** sweeping flat-ish broken stratocumulus islands below flight altitude (e.g., `Y ≈ 0 – 90 m`), `55%–75%` horizontal coverage leaving `25%–45%` sky rifts.
  - **Mid Cumulus Towers:** hero volumetric towers rising from `Y ≈ 80 m` up to `Y ≈ 450 – 850 m` (aspect ratio height:width ≈ `1.1–1.8`, stacked multi-lobe silhouettes).
  - **Upper Graphic Cirrus Layer:** sweeping directional wind-ribbon streaks high overhead (`Y ≈ 1400 – 2400 m`), `15%–30%` sky coverage.

---

## 6. Video Motion, Parallax & 3D Volumetric Stability

Dense Farneback optical flow measured over `Δt = 0.083s` (2 frames @ 24 FPS) at 5 timestamps (`1.5s, 3.5s, 5.5s, 7.5s, 8.8s`) across `media_1795157535016_5f34bd79.mp4`:

| Motion / Parallax Metric | Measured Range (5 Segments) | Mean | Target for ClouDream Flight Sequence |
| :--- | :---: | :---: | :--- |
| **Radial Divergence (Forward Flight)** | `+3.42` to `+8.16 px` | `+5.57 px` | Positive outward FOE during forward flight |
| **Upper Cirrus / Sky Flow Speed** | `1.12 – 2.26 px` | `1.60 px` | Slowest stratum (high altitude / distant) |
| **Mid-Center Tower Flow Speed** | `1.52 – 3.58 px` | `2.41 px` | Intermediate parallax |
| **Lower Cloud-Floor Flow Speed** | `5.34 – 7.93 px` | `6.62 px` | Fast sweeping ground-speed cue |
| **Foreground Tower Edge Flow Speed** | `2.30 – 11.07 px` | `6.97 px` | Strongest close-up depth cue |
| **Foreground-to-Sky Parallax Ratio** | **`1.97× – 7.69×`** | **`4.37×`** | **`>= 1.8×`** (proves genuine 3D world scale) |
| **Lower-Floor-to-Sky Parallax Ratio** | **`2.78× – 6.81×`** | **`4.48×`** | **`>= 1.8×`** (sweeping altitude parallax) |
| **Volumetric Warp Consistency (`1 - MAE`)** | **`97.07% – 99.25%`** | **`97.96%`** | **`>= 95.5%`** (zero billboard popping / noise swimming) |
| **Temporal Palette Drift (`mean ΔE` over 10s)** | `1.30 – 2.79 ΔE` (core zones) | `1.91 ΔE` | **`<= 5.0 ΔE`** (consistent lighting across flight) |

---

## 7. Performance Budget (Priority #3 — RTX 4080 @ 1080p Target)

Validated automatically via `verify_cloud_render.py --telemetry telemetry.json`:
- **Total Frame Rate:** **`>= 60 FPS`** (target `>= 90 FPS` on RTX 4080 @ 1080p; `<= 16.67 ms` total frame time).
- **Cloud Rendering Pass Budget:** **`<= 6.5 ms`** (stretch target `<= 4.0 ms`) — zero naive full-screen raymarching.
- **Draw Calls (Cloud System):** **`<= 25` cloud draw calls** (GPU-instanced bounding proxies + batched impostors + instanced strata).
- **LOD Tiering Active:** Must verify Hero (Full Surface March), Mid (Coarse March), and Far (Impostor/Card) tiers are populated and active across the sky world.

---

## 8. How to Run the Objective Verifier

```bash
# Verify a single Unity capture against the extracted reference metrics:
python Tools/ReferenceAnalysis/verify_cloud_render.py <capture.png> --out-json report.json --out-md report.md

# Verify an entire Unity capture batch + telemetry + motion frames:
python Tools/ReferenceAnalysis/verify_cloud_render.py <captures_dir> \
    --telemetry <captures_dir>/telemetry.json \
    --out-json <captures_dir>/verification_scorecard.json \
    --out-md <captures_dir>/verification_scorecard.md
```
