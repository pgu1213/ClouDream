# Brief 09 — Sharpness and editor-style camera

Round 8 is closed. The supervisor finished it directly (see STATUS.md "Round 8 changes"). The user has new requests. This
round covers two of them. The third (cloud layout) comes next round, after the supervisor delivers new SDF shapes.

## S — the game view looks blurry ("흐리다")

### What the supervisor measured
`Tools/CloudBake/sharp.py`-style metrics on the lower half of each 1920×1080 capture (luminance in display space):
`grad` = mean gradient magnitude ×1000, `lap` = mean |Laplacian| ×1000. Higher means sharper.

| Configuration | sunset_among grad / lap | night_among grad / lap | motion_b grad / lap | GPU p25 |
|---|---|---|---|---|
| A: current (TAA, Bloom on, half-res march) | 16.2 / 17.3 | 25.8 / 27.1 | 14.0 / 14.4 | 1.1–2.7 ms |
| B: TAA off, Bloom off | 14.5 / 15.6 | 22.7 / 23.6 | 12.7 / 13.4 | — |
| C: `ReconstructionDownsample = 1` (full-res march) | 23.4 / 31.3 | 37.0 / 49.9 | 20.5 / 24.6 | 4.6–5.4 ms |

Conclusions:
1. Post-processing is not the cause. B is *softer* than A (TAA sharpen 0.5 helps). Do not touch Bloom/TAA for this.
2. The half-resolution march plus its upsample and denoise is the cause. Full-res raises grad +40–50% and lap +60–80%
   in every view, but costs ~4× march (march 3.7–4.4 ms). That is not shippable.
3. Motion (`sunset_among_motion_b`, one frame after a move) loses another ~13% in A, B and C alike, so the
   motion path (stride 2 + reprojection) adds its own blur.
4. Game view renders 1920×1080 and is displayed downscaled (0.62) in the editor; that is not a blur source.

### Required
Make the clouds visibly crisper at their silhouettes and puff outlines, close to configuration C, within budget:
- **Edge-refined mixed resolution** (recommended): keep the half-res march for smooth interiors; add a full-resolution
  refinement for pixels where the half-res result is discontinuous (coverage, hit depth or key edge in the 2×2
  neighborhood, or the sky/cloud boundary). Re-march only those pixels at full res (fullscreen pass with an early
  branch, or a compute list); use them directly in the composite. Measure the fraction of refined pixels and report it.
  Temporal amortization of the refinement is fine if it converges within a few frames and survives motion.
- Upsampling: replace any remaining plain bilinear/cubic key upsample with a depth/coverage-guided (joint bilateral)
  upsample so interiors don't smear across puff boundaries.
- A bounded contrast-adaptive sharpen of the cloud *key* in the composite (before the LUT) is allowed as a finishing
  step, not as the main fix. No halos: clamp to the local 3×3 min/max.
- Motion: reduce the extra motion blur. motion_b must lose ≤ 6% grad versus motion_a (currently 13%).

### Acceptance (supervisor will measure)
- grad and lap at least **+30%** over A in all nine views and in motion_b.
- Horizon ΔE ≤ 6 for each palette (measure.py), near/mid look unchanged apart from crispness.
- GPU p25 ≤ **3.0 ms** in all nine views (raised from 2.6 for this request). Report march / far sea / composite split,
  plus any new stage (add a profiling marker for the refinement pass to `LayeredCloudPass.StageMarkers` and to the
  capture's stage timing; keep the existing JSON fields).

## C — editor-style game camera

The user wants the play-mode camera to handle like the **Unity Scene view**. Replace `CloudFlightController` on the
Main Camera with a new `ClouDream.Runtime.Navigation.EditorStyleCameraController` (new file next to it; keep the old
file untouched). Input System only (`activeInputHandler: 1`): use `Mouse.current` / `Keyboard.current`.
- **RMB held** = flythrough: mouse look (yaw/pitch, no roll), **WASD** move, **Q/E** down/up, **Shift** faster,
  speed ramps up the longer a key is held (like the Scene view), **scroll while RMB** changes fly speed (show the
  value briefly in an OnGUI label, like the Scene view's speed popup).
- **MMB drag** = pan (move in the camera plane, scaled by pivot distance).
- **Alt + LMB drag** = orbit around a pivot; **Alt + RMB drag** = dolly. **Scroll (no RMB)** = dolly toward the pivot
  with a step proportional to pivot distance. Pivot = point in front of the camera at the current focus distance.
- **F** = refocus: set the pivot to the first cloud hit under the screen center if you can find it cheaply from the
  CPU-side field data, otherwise to a fixed distance (say 120 m) ahead.
- Cursor is visible except while RMB-flying (hide it then, like the editor). No banking, no inertia beyond a short
  smoothing (≤ 0.08 s), so it feels like the editor.
- Keep the existing integration hooks the old controller calls each frame (e.g. streaming-center updates,
  `CloudInteriorMistController` if present). Keep preset keys 1–6 optional (on by default) since they don't conflict.
- Add an editor menu item `ClouDream/Camera/Use Editor-Style Controller` that, on the open scene's Main Camera,
  disables `CloudFlightController`, adds/enables the new component and marks the scene dirty. The supervisor will run
  it and save the scene. Update `Assets/ClouDream/Editor/ClouDreamSceneBuilder.cs` so new scenes get the new
  controller.
- The capture tool runs in edit mode and positions `Camera.main` directly; the new controller must not fight it
  (do nothing outside play mode).

## Rules (unchanged)
No Unity MCP, no git. `icacls /reset /T` on new files. Do not edit `ClouDreamSky.unity` by text. No Packages/ or
ProjectSettings/ changes. Keep C# and all shader passes compiling offline. Update STATUS.md (new "Round 9" section on
top). Final message: per item, what changed and why it will be visible, what the supervisor must run, what is
uncertain.
