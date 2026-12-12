# ClouDream V2 — Hybrid Stylized Volumetric Cloud System Architecture

> **Owner**: Lead Cloud Rendering Architect (`@architect`)  
> **Target Engine**: Unity 6000.6.2f1 · HDRP 17.7.0 · DirectX 11/12 (Shader Model 5.0+)  
> **Priorities**: **#1 Shape Accuracy & Surface Precision**, **#2 Automatic Multi-Strata Distribution**, **#3 Real-Time 60+ FPS Optimization**

---

## 1. Architectural Vision & Anti-Pattern Elimination

To recreate the luminous anime/gouache skyscapes in the reference artwork (stacked bulbous cauliflower cumulus towers, crisp-yet-velvety painted edges, luminous cerulean-cyan shadows, warm peach-apricot terminators, glowing backlit golden-cream rims, sweeping lower cloud floors, and graphic upper cirrus streaks), ClouDream V2 explicitly rejects two common failure modes:

| Rejected Approach | Why It Fails | ClouDream V2 Solution |
|---|---|---|
| **Naive Full-Screen Volumetric Raymarching** | Wastes 60–120 steps marching empty sky, produces mushy/blurry fog silhouettes, ruins FPS (<30 FPS), and lacks artistic stacked-tower control. | **GPU-Instanced Per-Tower Tight Bounding-Proxy Distance-Aided Surface Marching** (`Cull Front`, 100% hardware empty-space skipping, bounded 12–26 steps, 3-tier LOD + baked impostors). |
| **Bare Low-Poly Meshes Only** | Looks faceted/plastic, breaks on close fly-throughs, lacks true volumetric thickness for backlit SSS, and cannot produce lush nested cauliflower lobe crevices. | **Hierarchical Multi-Lobe 3D Smooth-Min SDF + Compute-Baked 3D Multi-Octave Worley Cauliflower Displacement** with smoothed painterly surface normals, 3-tap SDF crevice AO, sunward SDF thickness probes, and seamless interior mist fly-through. |

---

## 2. Three-Strata Sky Architecture & Module Ownership

```mermaid
flowchart TB
    subgraph Core["Assets/ClouDream/Runtime/Core (Shared Data Contracts)"]
        Config[CloudSystemConfig SO]
        Light[CloudLightingProfile SO]
        Arch[CloudArchetypeLibrary\n8 Multi-Lobe Archetypes]
        Reg[CloudSystemRegistry\n& Interfaces]
    end

    subgraph Dist["Distribution & Strata (@strata-world)"]
        DistMgr[Automatic Distribution\nPoisson + Flight Corridors\nICloudTowerProvider]
        Floor[Lower Sweeping\nCloud-Floor Deck]
        Cirrus[Upper High-Altitude\nGraphic Cirrus Wisps]
        Sky[Stylized HDRP Sky\n& Aerial Haze Bridge]
    end

    subgraph Render["Hybrid Cumulus Renderer (@architect)"]
        Mgr[CloudRendererManager\nFrustum Cull + Sort + LOD]
        NoiseBake[CloudNoiseBaker.compute\n64^3 3D Worley+Curl Volume]
        ImpBake[CloudImpostorBaker.compute\n8x8 Multi-Azimuth Atlas]
        Pass[CloudRenderingCustomPass\nHDRP AfterOpaqueAndSky]
        Mist[Interior Fly-Through Mist]
    end

    subgraph Tools["Flight & Editor Tools (@flight-tools)"]
        Flight[6DOF Flight Controller]
        Builder[ClouDreamSceneBuilder]
        Bench[ClouDreamBenchmarkCapture]
    end

    Core --> Dist
    Core --> Render
    Core --> Tools
    DistMgr -->|CloudTowerDescriptor[]| Mgr
    NoiseBake --> Pass
    ImpBake --> Pass
    Mgr --> Pass
    Pass --> Mist
    Mgr -->|CloudRenderTelemetry| Bench
    DistMgr -->|CloudDistributionTelemetry| Bench
```

---

## 3. Hybrid Multi-Lobe SDF Volumetric Cumulus Renderer

### 3.1 Hierarchical Multi-Lobe Representation
- **8 Art-Directed Archetypes** (`CloudArchetypeLibrary.cs`): `CathedralSpire`, `GrandPillar`, `BillowingIsland`, `TwinCrown`, `WideBank`, `CompanionPuff`, `LeaningColumn`, `AnvilTower`.
- Each archetype packs **8–17 sculpted spherical/ellipsoidal lobes** (`CloudLobeGPU`, 32 bytes) in normalized tower space `[-1, 1]^3` with wide clustered bases, stepped mid-shoulders, soaring cauliflower crowns, and slight wind-shear asymmetry.
- Per-tower instances (`CloudTowerGPU`, 80 bytes) support arbitrary world scale, yaw, wind-shear lean, deterministic twist/seed, condensation base flatness, and optional custom per-tower lobes.

### 3.2 Compute-Baked 3D Cauliflower Detail Volume (`CloudNoiseBaker.compute`)
Baked once into a tileable `64³` `RGBA8/R8G8B8A8_UNorm` `Texture3D` (persisted as an asset or lazily baked in <4 ms on GPU):
- **R**: Macro inverted 3D Worley cauliflower billow (`1 - F1` smooth rounded dome profile).
- **G**: Medium nested Worley cauliflower cluster field ("puffs on puffs").
- **B**: Soft painterly dry-brush erosion mask (breaks geometric regularity along silhouettes).
- **A**: Fine gouache surface micro-puff detail.

Because 3D Worley is pre-baked into hardware-interpolated `Texture3D`, each sphere-trace step executes **only 1–2 trilinear texture taps** instead of expensive 27-cell procedural loops!

### 3.3 Distance-Aided Surface Marching (`CumulusHybridMarch.shader`)
- Rendered inside an HDRP `CustomPass` at `CustomPassInjectionPoint.AfterOpaqueAndSky` (writes pre-exposed HDR linear radiance directly before HDRP Bloom & Tonemapping).
- Each visible tower renders a **GPU-Instanced Tight Bounding Box with `Cull Front` (`ZTest Always`)**:
  - Hardware rasterizer skips 100% of empty sky pixels.
  - `Cull Front` guarantees seamless rendering even when the camera flies *directly inside* the bounding box!
  - Analytic ray-box entry/exit `[tEnter, tExit]` clipped against `LoadCameraDepth` (`sceneLinearDepth`) yields clean soft-depth feathering against opaque geometry/aircraft.
- **Lipschitz-Safe Sphere Tracing**:
  - `Hero LOD`: up to 26 adaptive steps + 2 secant/bisection surface refinement steps (`step = max(minStep, sdf * stepRelaxation)`).
  - `Mid LOD`: up to 13 adaptive steps + 1 refinement step (single-octave detail).
  - Exact hit convergence produces **crisp-yet-velvety 1.5px anti-aliased gouache silhouettes** (`silhouetteEdgeSoftness`) — never blurry fog, never aliased polygons.

### 3.4 Priority #1 Surface Shading & 4-Zone Painterly Lighting (`CloudColorRamp.hlsl`)
1. **Smoothed Painterly Normals**: 4-tap tetrahedral SDF gradient evaluated at a curated `normalSmoothness` radius (`~0.048`) so sub-lobes read like sculpted gouache brushstrokes without stipple noise.
2. **Multi-Radius SDF Crevice AO**: Combines nearest-lobe proximity (`lobeCreviceProxy`) with 3 directional SDF probes along the normal & zenith to darken deep lobe joints into saturated aqua-teal.
3. **4-Zone Zero-Grey Color Ramp**:
   - **Sunlit Crest**: Warm cream-ivory (`#FFFDF3`).
   - **Terminator Bounce**: Gaussian peach-apricot band (`#FFE0CA`) routing the light-to-shadow transition *around* grey.
   - **Shadow Body**: High-chroma luminous cerulean-cyan (`#75D0E4`) + upward bounce from the lower cloud floor.
   - **Deep Crevice AO**: Saturated aqua-teal (`#3AA4C8`).
4. **Backlit Golden-Cream SSS & Silver Lining**:
   - 3-tap sunward SDF thickness probe estimates real optical depth toward the sun.
   - Dual-lobe Henyey-Greenstein phase (`g = 0.72`) + grazing Fresnel rim ignites thin outer lobes with HDR golden-cream bloom when flying toward the sun!
5. **Aerial Perspective**: Distance & altitude-aware fade into bright aqua-cyan horizon haze.
6. **Seamless Fly-Through Interior Mist**: When camera enters any tower (`localSDF < 0`), `CloudRendererManager` computes smooth `interiorMistFactor` and blends a dreamy sun-tinted luminous cream-cyan mist screen veil (`CloudInteriorMist.shader`) with zero popping.

### 3.5 Priority #3 Real-Time Optimization & 3-Tier LOD
| LOD Tier | Distance Band | Technique | Cost per Tower |
|---|---|---|---|
| **LOD 0 (Hero)** | `0 – 1,550 m` | Tight `Cull Front` proxy box, 2-octave Worley SDF, 26 max steps + 2 refine, 3-tap AO + 3-tap sun thickness | ~18–26 steps on covered pixels only |
| **LOD 1 (Mid)** | `1,550 – 3,400 m` | Tight `Cull Front` proxy box, 1-octave Worley SDF, 13 max steps + 1 refine, 2-tap AO + 2-tap thickness | ~9–13 steps on small screen footprint |
| **LOD 2 (Far Impostor)** | `3,400 – 7,800 m` | GPU-instanced camera-facing quad sampling **Compute-Baked Multi-Azimuth Impostor Atlas** (`CloudImpostorBaker.compute`, 8 archetypes × 8 azimuth angles) with **live dynamic sun lighting, 4-zone ramp, backlit rim, and aerial haze** | 2 texture taps, **0 raymarch steps** |

- **Zero-GC CPU Culling & Back-to-Front Sorting**: Pre-allocated arrays perform frustum culling, distance classification, and back-to-front sorting in <0.05 ms per frame (`DrawMeshInstancedProcedural` = 3 draw calls total for Hero + Mid + Far Impostors!).
- **Optional Adaptive Resolution Scale** (`resolutionScale` in `[0.5 .. 1.0]`, default `1.0` for maximum crispness) with depth-aware upsample composite (`CloudBilateralComposite.shader`).
- **Built-in Telemetry**: `CloudRenderTelemetry` reports FPS, frame ms, CPU pass ms, GPU timing estimate, visible/LOD tower counts, draw calls, and interior mist status.

---

## 4. Shared Core Contracts Reference (For `@strata-world` & `@flight-tools`)

All shared types reside in namespace `ClouDream.Core` under `Assets/ClouDream/Runtime/Core/`:
- `CloudSystemConfig` (`ScriptableObject`) — Master config & quality presets.
- `CloudLightingProfile` (`ScriptableObject`) — Calibrated palette & `ApplyToCommandBuffer` / `ApplyToGlobalShaders`.
- `CloudTowerDescriptor`, `CloudLobeDescriptor`, `CloudTowerGPU`, `CloudLobeGPU` — Tower & lobe data contracts.
- `CloudArchetypeLibrary` — 8 built-in archetypes & GPU lobe table builder.
- `ICloudTowerProvider`, `ICloudRenderTelemetryProvider`, `ICloudAtmosphereBridge` — Clean cross-module interfaces.
- `CloudSystemRegistry` — Static zero-GC registry connecting Distribution, Renderer, CustomPass, and Telemetry.
- `CloudShaderIDs` — Pre-hashed property IDs matching `Assets/ClouDream/Shaders/Common/CloudCommon.hlsl`.
