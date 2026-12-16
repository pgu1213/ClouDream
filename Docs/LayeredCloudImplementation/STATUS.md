# Layered cloud field

> The default renderer in ClouDreamSky now uses the [vertical cloud volume](../CloudColumn/README.md). The notes below describe the earlier baked field, available by clearing Column on ClouDream Layered Clouds.

`ClouDreamSky.unity` uses the layered HDRP pass. **ClouDream Layered Clouds** exposes **Use Legacy Renderer** and a **Time Of Day** slider that blends A6 clear summer (0), D1 golden hour (1) and D4 blue night (2). The **Day Theme** picker replaces the day end with D2, D3 or D5. The look follows [the cloud art style](../CloudArtStyle/README.md).

## Round 15: cloud motion vectors, no motion blur, far simplification tested (supervisor)

After Round 14 the player reported two things:
- The far clouds still waver in flight. The player suspected the distance simplification.
- Climbing or sinking now leaves a heavy smear, like motion blur.

| Item | Change | Player view |
|---|---|---|
| Cloud motion vectors (the smear) | The clouds write no depth and no motion vectors, so HDRP treated them as sky. Its TAA (Medium, after the custom pass) reprojected them as if they were infinitely far away. That is right for turning, but wrong for climbing, sinking or strafing: the history slid against the clouds and HDRP's TAA blended it in. New pass 12 `Cloud motion vectors` (`DrawMotion`) runs after the composite. It writes into HDRP's motion vector buffer when the camera has motion vectors enabled. The value is the screen motion of the composited cloud hit and the far-bank hit, weighted by their opacity, blended over the motion of what lies behind (sky or ground) by total coverage. The composite body moved into `CompositeClouds` so both passes read the same values. | Climbing and sinking keep the clouds below sharp. |
| Motion blur off | HDRP's default volume profile has motion blur at intensity .5. It runs only in play mode (`CoreUtils.AreAnimatedMaterialsEnabled`), so edit-mode probes never showed it. With cloud motion vectors, it would now also blur the clouds whenever the camera climbs or sinks. `Layered Post Effects` (the clouds' own volume, priority 20) now has a `MotionBlur` override with only `intensity` = 0 overridden. `LayeredCloudSetup` adds the same override when the profile lacks one. The main camera's resolved stack reports motion blur inactive. | No blur trail on vertical moves. To bring motion blur back, raise **Motion Blur → Intensity** in `Layered Post Effects`. |

Rise test: from (37.2, 144, 0), pitched down 4°, climbing at 85 m/s. The value is the mean luminance error (0–255) of the last frame against a still render at the same pose. The still render is not fully converged, so the error has a noise floor.

| Case | Error |
|---|---|
| Round 14 | 1.56 |
| Round 14 with the pre-Round 14 (mirrored) history | 1.70 |
| HDRP TAA off | visibly sharp (aliased edges) |
| Round 15 | 1.38 |

With TAA off, the frame was as sharp as the still render. With the clouds' own history off, it stayed blurred. So HDRP's TAA was the smear, not the cloud history. Figure: `Docs/CloudArtStyle/15_unity_rise_motion.jpg`.

The player's hypothesis was tested: does the far simplification cause the wavering? It does not; removing it makes the far band waver more. Probe: forward flight from (37.2, 420, 0), pitched down 7°, 60 frames after 48 warm-up, temp camera at 1920×1080. Band: screen rows 350–650 from the top, measured in 60-row strips. The table uses the farthest strip (rows 350–410).
- d2 is the temporal second difference.
- D12 is the change over 12 frames.
- R12 is D12 after the best integer shift (±3 px) per 24-px tile. It is the change of shape that the image's own sliding does not explain.

| Case, farthest strip | d2 | D12 | R12 |
|---|---|---|---|
| 85 m/s, Round 15 | .51 | 1.00 | .69 |
| 85 m/s, no far simplification (no analytic far key, no sea fade, no far-bank pass) | .67 | 1.64 | 1.02 |
| 221 m/s, Round 15 | .54 | 1.78 | 1.21 |
| 221 m/s, no far simplification | — | — | 1.87 |

Without the far simplification, the far sea is marched at full detail. Its puffs are then smaller than a coarse pixel and alias. Removing only the analytic far key (lower pose at y 144, 85 m/s) also raised R12, from .69 to .98.

Tried and reverted, because the far band changed by 3% or less:
- An anisotropic mip for the far-bank shade and the far key, based on how grazing the ray is.
- Taking the far key at the first hit instead of at the weighted mean distance.
- A vertical low-pass of the key for distant pixels. At 221 m/s the second strip went 1.90 → 1.84, and at 85 m/s .92 → .90.
- Lower history trust (.5, .7) with sub-pixel march jitter.
- HDRP TAA sharpen .5 → 0. R12 went 1.21 / 1.90 → 1.21 / 1.89.
- No far-bank pass at all. At 221 m/s the farthest strip went 1.21 → 1.13, but the banks vanish.

In the edit-mode probe, the far band is now close to the floor (d2 .51–.54, sky .45). A per-pixel d2 map shows the flicker only on a few lit cloud edges at mid distance. At boost speed the thin streaks near the horizon still change shape slowly (R12 1.2–1.9). That comes from coarse sampling of thin grazing shapes, not from the simplification.

Final build after removing the probe toggles: the far band matches the pre-cleanup numbers to .01, and the shader and the refinement compute shader have no messages.

Not measured:
- Motion blur in play mode, and how much of the player's wavering it caused. Before this round it blurred the clouds on every mouse-look turn and dropped out when the view held still. That may have added to the wavering.
- The GPU cost of pass 12. It is one full-resolution pass that repeats the composite reads (upsample, refinement, far bank) plus a depth load.
- 4K, the Game view, and the original field.

Undo: `Tools/CloudStyle/_build/pre_r15/` holds `LayeredClouds.shader`, `LayeredCloudField.hlsl` (unchanged), `LayeredCloudPass.cs` and `Layered Post Effects.asset` from before this round. Undo the `MotionBlur` block in `LayeredCloudSetup.cs` as well.

## Round 14: mirrored flight history, history for the far banks (supervisor)

After Round 13 a 4K flight recording (D1, Large) still showed the far band shimmering. Over 60 frames the band barely moves on screen (phase correlation 0 px from frame to frame), yet the lit edges of the far banks and the rims of the distant towers change shape every frame.

| Item | Change | Player view |
|---|---|---|
| Mirrored history (the main cause) | `DrawTemporal` and `DrawRefinementResolve` turned the previous clip position into a uv with y flipped (`* float2(.5, -.5)`). `_PreviousViewProjection` is the CPU `projectionMatrix × worldToCameraMatrix`, and HDRP's screen space is y-up like it, so every history read was mirrored about the middle row. Shown with a temporary debug key in the flight probe: the reprojected y was off by more than 10 coarse pixels everywhere except near the middle row, while x was right (mean offset .00). Only 3.5% of the far-band pixels passed the history checks: 83% failed the depth test, and below the horizon 62% found an empty history. A new `PreviousScreen` helper does not flip y. Both passes and the new far-bank pass use it. | In flight the clouds now keep their history. Before, each frame showed its own coarse samples, and near the middle row the mirrored rows' colours were blended in, which is the mirage. |
| Far banks keep a history | The distant sea (pass 7) was drawn once per frame on a fixed coarse grid, with no history. Now each frame samples it at a Halton (2, 3) offset inside the coarse pixel (`DistantOffsets`). A new pass 11 `Distant sea temporal` resolves it: the history is reprojected with the coverage-weighted bank depth of the 3×3 neighbourhood, clamped to the min/max of the fresh 3×3 samples, and blended in (trust .88 → .72 with motion, up to .94 at rest). `LayeredCloudPass` keeps two more coarse RGBAHalf targets per camera (`distantHistory`). A near cloud that passes in front leaves no trail, because the clamp follows the fresh samples. | The lit edges of the far banks stop crawling, in flight and at rest. |

Same pose and probe as Round 13 (temp camera, 1920×1080, D1, 40 frames after 48 warm-up). The value is the mean temporal second difference, on a 0–255 luminance scale. The sky floor is .45.

| Case | Before | Round 14 |
|---|---|---|
| Forward 85 m/s: whole frame, mean / p99 | .883 / 4.06 | .574 / 1.79 |
| Forward: far band (rows 12–16 of 24 from the bottom) | .78 .82 .68 .81 .74 | .51 .54 .52 .53 .52 |
| Forward: lower screen (rows 7–9) | 1.68 1.85 1.59 | .81 .83 .66 |
| At rest: far band (rows 12–15), p99 | .59 .65 .51 .61, 1.15 | .48 .48 .46 .47, .70 |
| Turning 30°/s while flying, mean / p99 | 1.977 / 6.70 | 1.928 / 6.61 |

Without the far-bank history (mirroring fixed only), the far band in flight is .58 .58 .71 .59. The turning case is dominated by the image moving about 30 px per frame. No trails or blur were visible at 1:1 in the turning or forward frames (`Screenshots/Shimmer/r14`).

Tried and reverted, because the far band did not change:
- Shading a far-bank hit on the top of the bank instead of at the refined hit inside it (.75 / .78 → .71 / .81).
- No march jitter in flight.
- More history trust for distant pixels. This was inert while the history was mirrored, and is not needed now.

Figure: `Docs/CloudArtStyle/14_unity_flight_history.jpg` (flight view, flicker map, far band at 1:1).

Not measured:
- The GPU cost of pass 11. It is one coarse full-screen pass with 9 loads and 1 bilinear read.
- The extra memory: two coarse RGBAHalf targets per camera, 8.3 MB at 1080p and 33 MB at 4K.
- The original field, `CaptureAll` and the ΔL ruler were not run again. The change does not depend on the field, but static captures now get anti-aliased far banks.
- Flight in play mode was checked only by the probe camera, not in the Game view.
- The recording had the Game view at 4K with Scale .87×, and that downscale adds some shimmer of its own.

Undo: `Tools/CloudStyle/_build/pre_r14/` holds `LayeredClouds.shader`, `LayeredCloudField.hlsl` (unchanged) and `LayeredCloudPass.cs` from before this round.

## Round 13: steeper hills, hill shade, steady far banks (supervisor)

Only `Cloud Field Large.asset` changes. The original field is unchanged: the layout gives the same placement counts as Round 11b (Tower 108, Sea 77,599 / 74 rejected, Cliff 4,501, Raft 306, Ridge 670, Arch 103, Ceiling 32,609 / 139). In `hor`, `high` and `deck` the cloud volume matches Round 11b. The mean differences (1.2 / 1.0 / .8 of 255) are all in the cirrus, which drifted because the check ran in play mode (`Screenshots/LayeredClouds_Check13`, `diff_a6_hor.png`).

| Item | Change | Player view |
|---|---|---|
| Far-bank shimmer | The distant-sea shading took finite-difference normals and sun occlusion over the height field *with* the hills. Its 2.5-unit step was finer than a relief texel (6.33 units), so the bilinear facets drew contour stripes. The stripes slid and faded with the camera-tied fade band. Ruled out first: 8-bit surface quantization and the log-step march (more steps and refinements changed nothing). Fix: `FarSeaShade` takes the dome normal and occlusion from the height without the hills, then tilts the normal by the smooth hill slope (`HillSlope`, 1.5-texel step). The near sea uses the same tilt. The hills come from a new `_CloudRelief` texture (RGHalf: relief, relief minus a double box blur of .35 wavelength). On the Large field the surface texture is RGBAHalf; R in 8 bits made 1.2 m terraces. | The far banks keep a steady surface in flight. Same pose, 40 frames at 85 m/s, mean temporal second difference in the far band (rows 7–8 of 12): .95 / .94 → .75 / .78. At rest: .72 / .77 → .58 / .57 (sky floor .45). |
| Steeper hills | `hillHeight` 16 → 24, `hillWavelength` 200 → 170. `CloudLayout.Hill` is now a domain-warped, rotated two-octave ridge noise with a tanh-limited crest and a 1.35 power. | Hill slopes about twice as steep (on hills: median .16, 90th percentile .31). The highest relief is unchanged (29.9 units). 55% of the field is on a hill. |
| Hill shade | New `hillShading` (Large 1.5; 0 for the original) feeds `_HillSettings`, `_HillTone` and `_HillShade`. Sea patches on hills tilt their normal by 1.5 × the slope (far banks 2.5 ×). The broad slope light (`HillLight`) and the crest (`HillCrest`, +1 on a crest, −1 in a hollow) only **darken**: they raise the light threshold and lower the lit tone on slopes that face away from the sun and in hollows (`HillShade`). A brighter tone on the sunny side saturated the palette and flattened the puffs, so it was dropped. | At golden hour the away slopes go lavender and the ridges stand out. At noon (A6) a hill reads by the torn shade at its foot. |
| Rafts | A raft rises with .6 of the hill under it only up to 4 units below the ceiling. A raft that would sit in the hill is skipped. | 85 rafts. Smallest gap to the ceiling 3.3, to the clouds below 10.6. |

Large layout: Tower 108, Sea 71,717 placed / 181 rejected (0.25%), Cliff 4,481 / 5, Raft 85, Ridge 667, Arch 103, Ceiling 32,630 / 118.

Captures: `Docs/CloudArtStyle/13_unity_hills_far_band.jpg`. Sources: the D1 flight view (`Screenshots/Shimmer/large`, `r13g`), `high`, the shade with and without (`r13f`, `massif2` pose) and the far band at 1:1. `Screenshots/LayeredClouds_Large13` holds A6 (six views) and D1 `among`, `high`, `hor`. The run stopped there: the Editor ran out of system memory (10.8 GB in play mode) and was closed.

Not measured: march samples per ray and GPU cost after this round. Shading adds texture reads but no march steps: 5 relief reads for a sea point on a hill and up to 11 for a far-bank point. `CaptureAll` and the ΔL ruler (`measure_unity.py`) were not run again.

Undo: set `hillShading` to 0 for no hill shade. The far-bank fix stays on any field with hills. The Round 12 hill shape is not kept as a file. `Tools/CloudStyle/_build/pre_large/` holds the files from before Round 12.

## Round 12: Cloud Field Large (supervisor)

A second field profile, `Data/Cloud Field Large.asset`, spreads the layout out. `Data/Cloud Field.asset` is unchanged and still builds the Round 11b field: same placement counts (Tower 108, Sea 77,599 placed / 74 rejected, Raft 306, …) and the same images within capture noise (mean difference .5–.8 of 255 in `hor`, `high`, `deck`). Switch with the **Field Scale: Original / Large** buttons on `ClouDream Layered Clouds`, or **ClouDream → Layered Clouds → Field Scale**. The scene keeps the original field.

| Item | Change (`CloudFieldProfile` → Large value; default keeps the original) | Player view |
|---|---|---|
| Hills | `hillHeight` 0 → 16, `hillWavelength` 240 → 200, `hillValleyRadius` 40 → 20. `CloudLayout` adds a warped value-noise relief on top of the shelves (zero on canyon floors, flat within 20 units of the origin). Cliffs, ridges and canyons still follow the shelves; the clouds stand on `GroundAt` = shelf + relief. The surface texture and the distant sea carry the relief (`_LayoutSettings`). | The sea rolls in hills, typically up to 13 units (160 m) and at most about 29 (350 m) above the shelf. |
| Leaning sheets | Sea patches on a hill are sheared along its slope: `rotation.zw` of a sea instance holds the slope (`SeaSlope`, `ToLocalDirection`, `ToFieldGradient`). Distances are divided by the shear's largest singular value. Ceilings are now told apart by `IsRoof` (isle shape and `rotation.w`). | Calm sheets follow the hillside as one surface instead of stepping down in terraces. |
| Mounds | `moundScale` 1 → 1.8: pad families are 1.8× farther apart and gather on the hills. Each lead pad (1.34× larger) becomes a mound: 5–7 ring pads and a crown, flattened to .6–.7 of their height. No calm sheet is placed inside a mound's core (the slots go to the sheets around it). | Broad heaps three to four times as wide as they are tall, built of pad-sized puffs. |
| Rafts | `raftScale` 1 → 1.7 (size, stream spacing and gaps), `raftDeckHeight` 18.5–24.5 → 36–48, plus .6 of the hill under the raft. | Fewer, larger rafts high above the sea (85 instead of 306). |
| Ceiling | `ceilingBase` 33 → 62. Pillars under the ceiling widen by √(62 / 33) so their puffs keep their proportions. The `under` pose follows the ceiling (it is now taken from the layout, like `canyon` and `deck`; for the original field it is the same pose as before). | The overcast deck stays above the higher rafts. |

Captured with `CaptureAll` into `Screenshots/LayeredClouds_Large` (`LayeredCloudCapture.Output`). No console errors. Sheet: `Docs/CloudArtStyle/12_unity_large_field.jpg`.

| Value (A6 / D1 / D2 / D3 / D4 / D5) | Original (Round 11b) | Large | Target |
|---|---|---|---|
| Sea ΔL ÷ tree ΔL, `hor` | .37 / .31 / .32 / .37 / .30 / .29 | .36 / .31 / .29 / .37 / **.12** / **.20** | .25–.40 |
| Sea ΔL ÷ tree ΔL, `high` | .33 / .29 / .29 / .34 / .27 / .26 | .33 / .29 / .28 / .35 / .27 / .26 | .25–.40 |
| Large ÷ small pattern, `hor` | 1.52–1.90 | 1.35–1.57 | ≥ 1.3 |
| Large ÷ small pattern, `high` | 1.02–1.24 | **.85–1.10** | ≥ 1.3 |

`Docs/CloudArtStyle/measured_unity_large.json` (`measure_unity.py` takes `CLOUD_CAPTURES` and `CLOUD_MEASURE_OUT`). The raft region of the ruler is a box in the `deck` frame; the Large `deck` pose looks elsewhere, so its raft numbers are not meaningful.

Cost: same atlases (194.3 MB). Sea 71,905 placed, 228 rejected (0.32%). March samples per ray against Round 11b: `hor` +5%, `among` +7%, `high` +10%, `under` +8%, `canyon` −8%, `deck` −50% (a different pose). GPU ms are not comparable (unfocused-Editor clocks).

Open: at night (D4) and in D5 the near hillside in `hor` is lit almost all over (ΔL .12 / .20). The mounds add shade borders, so the large ÷ small pattern from `high` fell to .85–1.10. The distant hills flatten into the haze. The flight speed (`CloudFlightController`, 85 m/s) is unchanged.

Undo: assign `Cloud Field.asset` (the default). The code paths are inactive at the default values. Files before this round: `Tools/CloudStyle/_build/pre_large/`.

## Round 11b: sea from the high view (supervisor)

Rendered with `CaptureAll` (6 themes × 6 views, motion pair, timing). No console errors.

| Item | Change | Player view |
|---|---|---|
| Sea pads | `Tools/CloudBake/tree_forms.py` `SEA_PADS`: every pad gets a second course and a crown pushed to one side, and is fitted to 5.0 high instead of 3.0. Pad tops went from 2.75–3.35 to 3.9–4.5 shape units (about .45 of the pad width above the sheet). `SeaNear`/`SeaFar.cloudsdf` re-baked. | From above, each pad has a lee side in shade, so the sea reads as masses with shadow sides instead of lit domes. |
| Cliff courses | `CloudField.AddCliff`: cliffs reuse the pad shapes, so they are squashed back to a 3.0 top (`CliffPadTop`). A course that covers the floor line of a canyon (floor under -.8) must stay under floor + 3.6, else the next slot is tried. | Canyon walls keep their Round 11 height. The canyon review camera (floor + 4.6) was inside a cliff course with the taller pads; it had cleared the same course by luck before (course top 3.6, camera 2.38). |
| Brush footprint | `PaintCloud` fades the coarse and fine brush noise by its size on screen (`t * _RaySpread / scale`), the fine one first. | Less grain on distant shade borders. |
| Sea distance rule | `reach` 1.75 instead of 3 for sea shapes: a sheet goes flat between t 38 and 163 instead of 22 and 95. | Small effect: about 3% of the `high` view's pixels changed. |
| Palettes | Shade stops (OKLab L): D1 stops 0–4 −.03 and stop 5 −.015; D3 +.015 / +.0075; D4 +.01 / +.005. LUTs re-baked. | D1 sea gets its contrast; D3 sea and rafts drop back toward the range; D4 cloud shade rises above the tree shade by .12. |

Why: Round 11b first blamed the far rule. A test with `reach` .3 (practically no far rule on the sea) hardly changed the `high` view. The cause was the shape: under the 45° sun only a slope steeper than the sun leaves the light, and the flat pads were lit all over.

Measured with `Tools/CloudStyle/measure_unity.py` (`Docs/CloudArtStyle/measured_unity.json`), sea region of `hor` and `high`, A6 / D1 / D2 / D3 / D4 / D5:

| Value | Round 11 | Round 11b | Target |
|---|---|---|---|
| Sea ΔL ÷ tree ΔL, `hor` | .33 / .20 / .14 / .39 / .13 / .15 | .37 / .31 / .32 / .37 / .30 / .29 | .25–.40 |
| Sea ΔL ÷ tree ΔL, `high` | .29 / .18 / .14 / .36 / .13 / .18 | .33 / .29 / .29 / .34 / .27 / .26 | .25–.40 |
| Large ÷ small pattern, `hor` | 1.11 / 1.55 / 1.22 / 1.31 / 1.27 / 1.19 | 1.55 / 1.90 / 1.58 / 1.77 / 1.68 / 1.52 | ≥ 1.3 |
| Large ÷ small pattern, `high` | .73 / .97 / .70 / .81 / .77 / .67 | 1.14 / 1.24 / 1.07 / 1.20 / 1.09 / 1.02 | ≥ 1.3 |
| Raft ΔL ÷ tree ΔL (`deck`) | .46 / .39 / .46 / .58 / .51 / .53 | .47 / .49 / .46 / .53 / .48 / .53 | .33–.50 |

Cost: cloud textures 180.2 → 194.3 MB (`SeaNear` 42.2 → 51.6 MB, `SeaFar` 21.5 → 26.2 MB). Sea 77,599 placed, 74 rejected (0.10%). March samples per ray are unchanged in `hor`, `among` and `under`; `high` +5%, `deck` +18%, `canyon` −21%. The GPU times in `timing.json` are not comparable between runs: an nvidia-smi log during the capture showed the GPU at 500–1000 MHz for 81% of the samples (P5, maximum 3135 MHz), because the unfocused Editor renders slowly.

Open:
- `high` large ÷ small is still under 1.3. In an A6 build from this round, 81% of the small-band energy sat on 7% of the pixels: the hard shade borders, which the style asks for. The style sheet's own high view also had towers and rafts in frame.
- A few lit puff tops sit inside a shaded hollow and read as rings from above.
- `deck`: a large pad stands in the foreground (the camera flies at ground + 6; pad tops reach ground + 13).
- D3 and D5 rafts are slightly strong (.53).

Undo: copy `Tools/CloudStyle/_build/sea_r11/SeaNear.cloudsdf` and `SeaFar.cloudsdf` (Round 11 atlases) into `Textures/Resources/ClouDreamSdf/`, set `reach` back to 3, undo the palette steps above and re-bake the LUTs. With the Round 11 pads `CliffPadTop` changes nothing (their tops are 2.75–3.35 → squash ≥ .9). The Round 11 captures are in `Tools/CloudStyle/_build/r11_final/`.

## Round 11: tree art style (GPT editor plumbing + supervisor)

GPT 6.2 SOL High built the editor and data side (BRIEF_11: RGBA8 importer, ten-stop palettes, shading profile, installer, capture filters). The supervisor made the shapes, shaders, placement and review.

| Item | Change | Player view |
|---|---|---|
| Shapes | `Tools/CloudBake/tree_forms.py` bakes six RGBA8 atlases: SDF, tuft SDF, mass SDF and a puff id. | Clouds have large masses, pads and a few heads, with quiet surface between them. The even popcorn bumps are gone. |
| Shading | `LayeredCloudField.hlsl` blends the normals with the weights the trees use (own, tuft, mass, up), and turns the light into a lit face, open shade or a hollow with a torn border. | The sunlit side is one broad face and the shade side another. Cast shadows have the same shade color. |
| Palettes | `CloudPaletteProfile` holds ten linear OKLab stops; `Data/Themes` has A6, D1–D5. Sun azimuth and elevation match the trees. | Day shade is blue instead of teal, golden hour is peach and lilac, and the night moon is high. |
| Sky, cirrus and fog | Sky zenith/mid/horizon and cirrus colors come from the theme. Fog goes to the horizon color. | Distant clouds sink into the sky. |
| Lower deck | `DeckHeight` draws a quiet three-tone floor under the canyons and wells. | Canyon floors are calm cloud instead of a flat color. |
| Placement | Rafts sit at 18.5–24.5 and are flattened 1.22 / 1 / .74. Pads and sheets stay out of carved canyons. | Rafts over towers no longer look like mushrooms, and canyons stay open to fly through. |
| Motion | The march stride follows the remaining share of the budget, the shadow stride grows smoothly, and the temporal and refinement history are trusted more tightly. | Most grain on distant shade edges while moving is gone. |

### Round 11 results (final `CaptureAll`, 6 themes × 6 views, no console errors)

- Capacity: Tower 108, Sea 77,633 (0.08% rejected), Cliff 4,511, Raft 306, Ridge 670, Arch 103, Ceiling 32,609 (0.42% rejected). Occupied cells average 6.80 entries and peak at 10 (was 5.59 / 8).
- Cloud textures take 180.2 MB (was 125.6 MB).
- GPU, RTX 4080, Editor, 1920×1080: the 36 view medians have a median of 4.10 ms and a maximum of 6.19 ms. The old build's median was 5.71 ms. **This is not a fair A/B**: the GPU clock mode varies, and the same view has measured 1.5 and 4.6 ms.
- March samples per ray, old → new: hor 24.3 → 16.7, among 21.4 → 13.0, high 17.2 → 15.0, canyon 43.3 → 37.1, deck 18.2 → 17.1, under **17.1 → 20.2**.
- A separate camera of `CameraType.SceneView` (near .1, far 20000) renders sharp clouds. The real Scene window was hidden, so it was not captured.
- The tone, hue and value measurements are in [section 7 of the style document](../CloudArtStyle/README.md).

**Not met / open:**
- A faint lattice remains in distant shade edges while moving. The first frame after a camera jump has almost no refined pixels, as in the old build.
- The far ceiling line is beaded (`a6_hor`, `d4_high`, upper left). Gaps near the horizon still have small stair steps.
- `a6_canyon`, upper left: cliff pieces close to the camera have pointed ends and thin hanging strands.
- A few round dark holes remain on towers. The cirrus shards are unchanged.
- The sea from the `high` pose still has stronger small patterns than large ones (0.67–0.97, target 1.3), about the same as the old build. Only A6 and D3 reach the sea contrast target in `hor` and `high`.
- D1 and D2 towers have less contrast than the style asks for, and D3–D5 rafts have slightly more.
- A player build was not timed. The trees' tone mapping (`11_engine`, `11_asset`) was not compared inside Unity.
- The capture asset still stores the old `canyon` and `deck` poses. The capture picks new ones at run time.

The previous build is in `Backups/LayeredClouds_before_tree_style_20261204.zip`. `Assets/ClouDream` is untracked, so this is the only copy.

## Round 10b (GPT partial + supervisor)

GPT made most of the Brief 10b changes, then hit its usage limit before it reported. The supervisor reviewed the build, fixed the remaining issues and ran the captures.

| Item | Change | Player view |
|---|---|---|
| F1 cliffs | `AddCliff` stacks at most 2 courses per column, with step jitter, per-course scale, random yaw and a variable outward offset. Ridges are placed every 35–45 units of edge, alternate between Isle shapes 3/4 and are mirrored. | Shelf edges read as one billowing wall instead of stacked plates. |
| F2 slabs | The bright vertical slabs came from the plate stacks in F1, and are gone with them. | No flat bright rectangles beside cliffs. |
| F3 far terraces | Far terrace and abyss transitions are wider. The supervisor also fades the coverage sharpen between .22 and .42 × far distance. The supervisor added directional edge AA in `Upsample`, which averages coverage, key and hit depth along a near-horizontal coverage or depth step (±3.5 coarse texels) and never across it. It is gated by grazing view angle (and by distance past .06–.16 × far). | Far plates are softer. The deck-level staircase is only partly reduced (see below). |
| F4 deck | The `deck` pose moved to (−21.04, 11.2, −21.89). | Rafts float above the mid shelf. |
| F5 canyons | Canyons follow domain-warped ridged noise (`primaryRidge`/`secondaryRidge`), and `ShelfCut` solves for the level areas. The supervisor added a **home region** (r 150→280, noisy edge): the origin sits on the low shelf, and the terrain rises behind it, with no sea wells inside. | Channels meander, branch and end. The start views keep the original low sea, with plateaus and abysses in the distance. |
| F6 day ceiling | GPT added `DayCeilingAmount`/`CeilingShadow` and a down-facing bounce. The supervisor lowered the day direct-light cut under the ceiling from 98% to 90%, and made the bounce additive (`key += 1.7·bounce·(1−key)`). | Lumps on the noon underside face the sea and are lighter. `sunset_under` is unchanged. |
| F7 GPU | Native refinement is capped at `width·height·lerp(.016, .009, downward)` fresh traces per frame (`_EdgeTraceBudget`). | High views no longer spend more on refinement than horizon views. |

### Round 10b supervisor captures (final build, r10i)

- Layout capacity: Sea 0.42% and Ceiling 0.29% rejected; Tower, Cliff (4,137), Raft (293), Ridge (669) and Arch (103) have none.
- ΔE horizon zones: 4.0 / 5.9 / 5.1 (≤ 6, pass). Before the home region, the origin views sat on the high plateau and scored 10.8 (sunset) and 8.3 (night).
- Sharpness against configuration A: grad +45 / +61 / +47% by day, +26 / +49 / +33% at sunset and +26 / +49 / +30% at night (hor / among / high). The terrain changed since A, so these ratios are indicative only. Motion B scores 18.1 against motion A's 24.2, which misses the 6% target.
- GPU p25 is 3.98–5.60 ms. The medians are 2.80 ms for march, 1.07 ms for refinement and 0.88 ms for composite.
- **Clock-mode evidence:** `nvidia-smi` was sampled every 2 s during the capture. The GPU stayed in P8/P5 at 615–795 MHz graphics and 405–810 MHz memory, at 15–38% utilization. It never boosted, so every Editor capture so far was timed at about 30% of the RTX 4080's boost clock. The ms numbers are not comparable with the 3.3 ms budget until a player build, or a capture under sustained load, is timed.

**Not met / open:**
- Grazing deck-level sea holes (`day_deck`, `day_hor` band just below the horizon) still show a one-coarse-texel (2 px) staircase. Tests: disabling native refinement leaves it, so it lives in the half-res march. The along-edge AA only softens step corners. The proper fix is a native-resolution trace for the near-horizon band, or a vertical-only 2× march there.
- The far abyss slot in `day_high` still has fairly straight top and bottom edges.
- The GPU budget cannot be judged until it is timed at full clocks (see above).

## Round 10

| Item | Implementation and player view |
| --- | --- |
| L1 | A seeded 512² terrain map drives both the sea patches and the distant height field. Low shelves remain at −2.7, mid shelves rise to +2.5, and plateaus reach +7. Canyons descend to the low shelf and eight wells open through the sea. Wall courses follow shelf edges down in 1.8-unit steps. Towers grow from the local shelf, favor the raised shelves, and occupy one site on each well rim in the default seed. |
| L2 | Isle shapes 32–37 use the supplied near and far SDFs for density and lighting. Floating rafts form streams above the shelves with gaps between them. Buried ridges follow the cliffs, and arches turn their local Y opening down the canyon. Placement keeps towers and ridges away from the gates and lowers any sea puff that would enter a gate's flight lane. Only towers use tower-root optics. Isles remain visible past the sea cutoff. |
| L3 | Densely overlapping rafts form ceiling regions away from the origin. Towers in the solid interiors extend roughly 0.8 units into the ceiling base. The coverage map punches small light wells into the canopy. A sunward projection to +33 uses one coverage fetch to reduce direct light by up to 89% and overhead ambient by up to 43%. The volumetric light key and the analytic sea use that projection. |
| Capacity | Ground and sky each use eight slots per 9-unit cell. The shader skips sky regions and cells outside the raft and ceiling slabs, then marches occupied intervals in ray order. Ground sites retry within the local shelf and share shoreline slots with cliff courses. The far height field reads elevation, abyss, bank coverage and root support in one packed terrain sample. |

### Round 10 offline checks

- Seed `2117` yields 12.63% abyss, 40.27% low shelf, 30.94% mid shelf and 16.16% high plateau. The ceiling mask covers 23.55%. There are eight sea wells, 39 ceiling light wells and 28 towers that reach the ceiling. Scans through the supplied Isle SDF and the generated field found a clear lane in all 93 gates.
- The default field has 107 towers, 67,281 sea patches, 5,671 wall courses, 307 flotilla rafts, 348 ridges, 93 arches and 27,137 ceiling rafts. Capacity rejections are 0.74% for sea, 0.65% for cliff courses, 0.31% for ceiling and 0% for the other families. Occupied bins average 5.59 entries and peak at eight.
- The six atlas payloads total 125,570,394 bytes. The runtime and editor C# assemblies, the shared raster vertex entry, all ten raster fragment entries and all three compute kernels were checked offline against the project and HDRP references. Round 9c reconstruction and native-edge behavior carry through to the new field.

### Round 10 supervisor review

1. Refresh Unity and run **ClouDream → Layered Clouds → Capture All** in `ClouDreamSky`. The three original views and the three new views render under each palette. The capture generates `Screenshots/LayeredClouds/layout_map.png` and logs the queried poses and placement counts.
2. In Play Mode, use **7** for `canyon` at (42.39, 2.04, −73.09), **8** for `deck` at (−40.37, 10.57, 45.29), and **9** for `under` at (−298.76, 24.00, 706.77). Positions are in field units with Y up.
3. Crop the near-to-far shelf handoff in `hor` and `high`. Fly through the `canyon` arch and between the `deck` rafts. Use `under` to review the canopy edge, light-well contrast and pillars in each palette.
4. Check `timing.json` for GPU p25 ≤3.3 ms in all 18 stills, including the slower clock mode. Record the march, far-sea, composite and refinement medians and the accepted and fresh native-pixel fractions. Rendered seam continuity, light-pool contrast and GPU timing await these captures.

## Round 9c (supervisor)

The supervisor finished the sharpness work directly after the 2×/3× crops showed 2-pixel steps along sea holes.

| Change | Where |
|---|---|
| Coarse upsample uses a clamped Catmull-Rom (`CubicCloud`) instead of the B-spline, bounded by the inner 2×2 taps. The tent `detail` blend is disabled. | `LayeredClouds.shader` |
| `DrawDenoise` adds a bounded unsharp mask on coverage (`CoverageSharpen` .55) and a gated key unsharp (`KeySharpen` .7), both over depth-matched neighbors and clamped to the neighborhood range. | `LayeredClouds.shader`, `LayeredCloudPass.cs` |
| Motion trust for unsampled pixels rises (.88→.90, .48→.72). | `DrawTemporal` |
| Edge refinement: per-pixel alpha threshold from the local coarse coverage (removes the 2×2 block accept/reject staircase), R2 + IGN jittered subpixel ray and march offset per visit, and a coverage-weighted EMA of accepted traces (α .2 stationary, .5 moving). | `ClouDreamEdgeRefinement.compute` |
| Refinement fades out between .35 and .5 × far distance (`RefineFade`). | shader + pass |

Results (exp8, against configuration A):

| View | grad | lap |
|---|---|---|
| day hor / among / high | +19 / +25 / +22% | +29 / +44 / +31% |
| sunset hor / among / high | +18 / +18 / +28% | +38 / +39 / +61% |
| night hor / among / high | +18 / +19 / +28% | +40 / +42 / +62% |
| motion B | +9% | +10% |

- Silhouettes and hole edges are smooth at 3×; the block staircase is gone.
- Horizon zone ΔE 1.9 / 3.8 / 3.5 (≤ 6, pass).
- **Not met:** grad +30% in every view (reached +18–28%), and motion B within 6% of motion A (15.2 vs 19.1, −20%; motion B is still sharper than A's 14.0). Pushing the unsharp further produced halos, so it stops here.

## Round 9

| Item | Changes |
| --- | --- |
| S | The half-resolution field supplies edge candidates from a 2×2 neighborhood. Coverage, first-hit depth and lighting-key changes qualify pixels for a native-resolution ray. Each ray starts near the coarse hit and has a bounded distance window and 32-step budget. A packed trace pass covers one of nine stationary edge phases or one of four moving phases. A separate full-resolution pass resolves those rays and retains depth-validated detail. The stationary coarse march uses 16 phases to free time for refinement. |
| S reconstruction | A valid native-pixel result supplies the composite directly. The fallback uses depth and coverage to guide the key and hit depth for both the SDF and far sea. Cubic filtering supplies SDF silhouette coverage. A bounded key boost stays within the extrema of the compatible neighborhood taps. Motion uses point-sampled, depth-checked history and lower weight on freshly marched pixels, with lighter key denoising. |
| S measurement | `timing.json` adds `refinementMs`, `refinedPixelFraction`, and `freshRefinedPixelFraction` alongside the existing march, far sea and composite medians. The fraction fields track accepted native-pixel results and accepted rays marched on the saved frame. `motionARefinement` and `motionBRefinement` report the same counts for the movement check. The refinement marker includes the packed trace and full-resolution resolve. |
| C | Editor-style navigation uses the Input System for RMB flight, Shift boost, wheel fly-speed control, MMB pan, Alt orbit and dolly, and pivot-relative wheel dolly. F resets the pivot 120 m ahead. Presets 1–6 are enabled by default. The controller updates the streaming center each play-mode frame and interior mist samples the camera in LateUpdate. The editor migration keeps the legacy component disabled and carries over the presets. New scenes use the editor-style controller. |

### Round 9 offline checks

`sharp.py` reproduced the supervisor's A and C reference measurements. For Sunset Among, grad/lap were 16.2/17.3 in A and 23.4/31.3 in C. The first frame after the move was 14.0/14.4 in A and 20.5/24.6 in C. Across the saved reference views, the rendered C gradient improvement ranged from about 28% to 52%.

The coverage, key and depth selector was exercised on a downsampled copy of the full-resolution Sunset Horizon debug buffer. It flagged 25.3% of the screen and 38.1% of the lower half. This corresponds to 2.8% of the screen scheduled for a fresh trace per stationary frame. Nine-view estimates using coverage and display luminance without depth flagged 14.5–29.7% of the screen. These are offline estimates from existing images. The runtime mask and acceptance metrics come from the next capture.

Runtime and editor C# compiled offline against the project references. DXC and FXC compiled all ten shader entry points against the HDRP includes.

### Round 9 supervisor steps

1. Refresh Unity. In the open scene, run **ClouDream → Camera → Use Editor-Style Controller** and save the scene. Enter Play Mode to check the fly, pan, orbit, dolly, F and preset controls.
2. Run `LayeredCloudCapture.FitAll()` and then `LayeredCloudCapture.CaptureAll()`. Use the same capture settings as the saved configuration A. Compare A with the new output using `Tools/CloudBake/sharp.py` with absolute paths, then run `Tools/CloudBake/measure.py`.
3. Check grad and lap for at least +30% in each view and in `sunset_among_motion_b`. Check that motion B loses at most 6% grad from motion A, horizon ΔE is at most 6 per palette, and GPU p25 is at most 3.0 ms in every view. Check the four stage medians and the two refinement fractions in `timing.json`.

### Round 9b

Round 9 passed the motion check at a 5.7% gradient loss, horizon ΔE at 2.0 / 4.2 / 3.6, and the camera migration. The 2× crops showed new steps along sea holes and distant puff outlines. The slow GPU mode also exceeded the 3.0 ms p25 target.

- The SDF fallback reconstructs premultiplied opacity, key and depth with a positive cubic filter in open sky. In compatible banks it blends in a narrower tent, and at opaque scene boundaries it uses spatial weights and a continuously weighted depth reference. The far sea again uses the wider Round 8 tent. Native results fade in as neighboring native support increases, using coverage-weighted blending.
- The selector examines a 3×3 coarse neighborhood and uses relative coverage thresholds for faint edges. It appends qualifying pixels to a GPU work list, then traces the compact list with shorter depth windows and budgets of 20, 15 or 11 steps by distance. Stationary frames scatter only the scheduled phase into the persistent cache. Moving frames reproject validated detail before writing their scheduled native rays.
- `LayeredCloudCapture.DebugBuffers = true` adds `<view>_refined_mask.png` for each still and both motion frames. Brightness represents the native contribution to the composite. The timing JSON retains the existing stage and fraction fields. Diagnostic passes run outside the timed frames.
- On the saved Sunset Horizon key, opacity and depth buffer, the offline selector flagged 35.45% of the screen across nine phases versus 21.82% in Round 9. Distant candidates increased from 68,320 to 107,988. A 32-lane model counted 22,976 compact trace groups versus 32,718 active groups in the former packed raster. The configured mean candidate cap was 17.39 steps versus 32. These are work estimates. HDRP captures will establish the actual reduction.
- Refresh Unity, then run `FitAll()` and `CaptureAll()` with `DebugBuffers = true`. Compare the 2× crops and masks, run `sharp.py` against configuration A and run `measure.py`. Check for the previous sharpness and motion gains, a refinement-stage reduction of at least 40% in the matching clock mode, and total GPU p25 at or below 3.0 ms.

## Round 8 changes

The supervisor finished Round 8 directly after the delegated worker hit its usage limit.

| Item | Implementation and verified effect |
| --- | --- |
| N | `TowerRootHeight` places the junction 19% up each tower's visible height, measured from the far-sea datum, then adds two octaves of puff-scale lobes in the tower frame. The root gate now covers the lower 55% of the shape. Submerged weight turns 97% into sea scatter, and the key darkens toward the bottom of the submerged part with a coarser mip, so the stump reads as a sea bank instead of a striped curtain. The `night_hor` debug buffer shows removed weight covering roughly the bottom 20% of every far tower, with a lumpy top edge. |
| O2 | The slope-shaded far layer was replaced with a ray-marched height field: 26 geometric steps between 0.20 and 1.48 × far, two secant refinements, and soft sun shadows from three taps on the same height map. Rounded tops now occlude the ones behind them. A direct skirt test runs just in front of far towers that the grazing march stepped over. The composite reads the half-resolution result through a four-tap tent, which softens the two-pixel staircase on dome outlines. The right-edge and vertical smears are gone. |
| J | Unchanged. Two-pixel steps remain visible on `day_hor` tower outlines at 3×. |
| Measurement | `timing.json` now also reports `marchMs`, `farSeaMs` and `compositeMs` per view (medians of nested GPU profiling scopes over the same frames). The composite stage includes the temporal resolve and key denoise. |

### Round 8 supervisor results

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone ΔE (hor) | 1.9 | 4.1 | 3.6 | ≤ 6 PASS |
| GPU p25 ms hor / among / high | 1.36 / 2.66 / 2.52 | 2.08 / 2.63 / 1.25 | 1.12 / 1.28 / 2.47 | ≤ 2.6, 2 views over by ≤ 0.07 |
| march / far sea / composite ms, range | 1.02–2.36 / 0.02–0.08 / 0.11–0.30 | | | |

The far-sea pass costs at most 0.08 ms, so Round 7's half-resolution far pass did not cause the ~2.6 ms mode. In the slow views, march and composite both take about twice as long as in the fast views (march 2.33 vs 1.15 ms, composite 0.26 vs 0.14 ms in the earlier Round 8 capture). That uniform ratio points to a GPU clock state, not added work. In the fast mode, the full pass runs in 1.1–1.4 ms.

## Round 7 supervisor results

Mean horizon ΔE was 2.1, 4.2, and 3.6 for Day, Sunset, and Night. GPU p25 was 2.64 / 2.62 / 2.43 (Day), 2.67 / 2.61 / 2.39 (Sunset), and 1.14 / 1.22 / 2.28 ms (Night), with seven of nine views in the ~2.6 ms mode. The debug buffers showed tower removal only in thin slivers at the bevel and a far-sea top below the tower bases, and the slope-shaded far relief produced horizontal streaks. These prompted Round 8.

## Round 7 changes

| Item | Implementation and expected effect in the review crops |
| --- | --- |
| N | The root handoff reaches full strength by 175 shape units. It now reaches the main `sunset_among` tower, whose center is approximately 192 units away. At the `night_hor` and `sunset_hor` towers near 350 units, each junction follows 2.5-unit lobes in the tower frame. Submerged tower weight becomes sea scatter. The expanded coverage skirt also supplies a foreground layer in channels and between the four distant volume samples. |
| O | The `day_high` ellipse came from a distant surface with a bend, tangent envelope, and projected cutoff. The new half-resolution pass integrates four depths through a shallow volume with continuous distance envelopes. Longitude-aware mip selection averages the projected footprint in `sunset_high`, where the former surface compressed its detail into horizontal rows. Thin SDF puff rays start sharing the far key at 135 units, ahead of the 302-unit SDF opacity fade. The two layers use the same fog at the handoff. |
| J | A sky-edge marker records silhouette support one half-resolution texel out. The full cubic kernel runs before the empty-central-quad rejection, so the `night_among` and `day_hor` silhouettes retain coverage through the two-pixel lattice boundaries. |
| Measurement | Ignore GPU query results under 0.2 ms. The editor logs p25 first and retains the existing JSON fields. |

### Round 7 offline checks

The placement check found the prominent `sunset_among` tower inside Round 6's 198-unit handoff threshold. At 350 units the old distant layer could supply at most 9.6% opacity, before applying its coverage mask. The planar guard did not win in any of 24,750 root footprint probes at that distance. All 24,750 probes now have at least 0.99996 skirt coverage. The tower-frame junction varies by a median of 1.69 shape units per footprint and stays at least 2.11 units above the bevel at the start of full attenuation.

The offline Sunset key comparison used the runtime relief and coverage maps, the far SDF atlas, and rays in the three capture poses. It measured keys immediately inside and outside the 717.6-unit SDF cutoff. Fog and scene composition are evaluated in HDRP.

| Side | Rays | Mean | p10 / p50 / p90 |
| --- | ---: | ---: | --- |
| SDF inside | 1,696 | 0.880 | 0.771 / 0.888 / 0.981 |
| Analytic outside | 2,109 | 0.880 | 0.771 / 0.884 / 0.982 |

C# runtime and editor assemblies and all eight shader entry points compiled offline. The supervisor captures will determine the final appearance at 2× and 3×, horizon ΔE, and full-pass GPU p25.

## Round 6 changes

| Item | Implementation |
| --- | --- |
| N | Tower roots and the distant sea use the same world-space billow height. Far roots merge into that height over an irregular band, including in relief valleys. The distant layer supplies coverage and a depth so it can also composite in front of the volume. |
| O | As SDF sea coverage fades, its remaining lighting key blends into the distant sea key. The distant layer uses the original sea coverage, sun-facing billow slopes, and progressively filtered world-scale relief. Shared fog blends the surface into the horizon. The volumetric sea still ends at 0.69 of the cloud far distance. |
| J | An exact binary16 sky depth marker enables cubic reconstruction at open-sky edges. Coverage, key, and cloud depth follow the same edge. The filter tapers at low and full coverage and checks for opaque geometry across the full kernel. |
| Measurement | Each timed view renders for at least two seconds and 144 frames before starting its GPU recorder. The existing timing fields are retained and `gpuP25Ms` is added. The editor prints median, p25, min, max, and sample count. |

The 512² mipmapped relief texture is built at runtime from the cloud field seed. It uses about 1.33 MiB, and the SDF atlas payload is 111,287,580 bytes. The offline geometry check used the actual placement and runtime relief map. All 44,550 base-plane samples across 110 towers and five far distances sat below the full occlusion threshold. The median range of junction heights across a 16-by-16 shape-unit footprint was 1.56 shape units. C# and all six shader entry points compiled offline against the project's Unity and HDRP references.

Round 5 supervisor captures measured mean horizon ΔE of 2.0, 4.4, and 3.8 for Day, Sunset, and Night. The two runs showed a low GPU timing mode of 1.1–1.6 ms. Round 6 supervisor captures measured horizon ΔE of 2.0, 4.3, and 3.8. GPU p25 was 1.18–2.66 ms. The far tower cuts and sea handoff prompted Round 7.

## Round 5 changes

| Item | Implementation |
| --- | --- |
| K | The marcher skips sea candidates outside their altitude and distance range, keeps one integration sequence across candidate exits, and limits smooth union to the two nearest sea patches where they can contribute density. Lighting uses two far-atlas taps from 155 shape units onward. Stationary views update one of nine phases per frame at the same reconstructed resolution. Moving views use four phases. The compositor skips zero-opacity floor and distant sea evaluations. |
| L | Tower condensation planes sit 18–22% of the tower height below the local reference sea surface. A local skirt fills gaps in the patch field around each tower and increases coverage for the distant sea. The root blends density and lighting with neighboring puffs, and its bottom feathers through any remaining holes. |
| M | Deferred until the complete HDRP pass demonstrates headroom at 2.6 ms and the captures confirm that tower roots read as part of the sea. |

### Round 5 offline measurements

The RTX 4080 Direct3D 11 benchmark ran the actual field marcher and SDF atlases at the three capture poses with sky depth. It measured march-only dispatches. The Unity HDRP profiling marker also includes cirrus, reconstruction, denoising, and compositing.

| Pose | Density samples per ray, R4 → R5 | Samples per 1080p output pixel per stationary frame, R4 → R5 | March-only GPU ms per stationary frame, R4 → R5 |
| --- | ---: | ---: | ---: |
| Horizon | 26.29 → 22.79 | 1.64 → 0.63 | 0.92 → 0.62 |
| Among | 21.73 → 18.77 | 1.36 → 0.52 | 0.83 → 0.62 |
| High | 17.11 → 16.25 | 1.07 → 0.45 | 0.79 → 0.40 |

The occupied-cell mean went from 6.52 to 6.54, with a maximum of eight in both fields. The original 88,038 sea patches match byte for byte and the tower skirts add 233 patches. All 110 towers have two or more sea patch centers within 12 shape units. Projected overlap of the near-atlas root footprint with sea voxels has a median of 88%. The root fade feathers through the remaining exposed parts of the bevel. In the offline views, the percentage of rays with opacity over 0.5 shifted by at most 0.72 percentage points. The atlas payload is 111,287,580 bytes.

C# runtime and editor assemblies compiled against the project's Unity references. DXC and FXC compiled the shader entry points against the HDRP includes. The supervisor confirmed K and observed that the distant tower joins still needed work.

## Round 4 changes

| Item | Implementation |
| --- | --- |
| G | Eight authored sets of spine profiles produce two broad masses, two tall single turrets, two twin turrets, and two leaning forms. Body and crown lobes follow the spine widths at staggered heights and independent azimuths. Every tower retains the bevel at the condensation base. The [tower sheet](../../Screenshots/LayeredClouds/tower_shapes.png) contains all eight shapes from four sides. |
| H | The existing coverage field sets the outline of each sea bank. Overlapping, normal-scale SDF patches supply the surface, with shared height variation and a softness-driven smooth union along their joins. Narrower cell bounds and a coarse height grid help the marcher skip empty space. |
| I | The separate raised accent layer was removed. All sea puffs use the same height field and lighting path. |
| J | Tighter depth, opacity, and key-gradient tests keep denoising inside puff boundaries. Cubic reconstruction now filters coverage-weighted key and hit depth at cloud-on-cloud boundaries too, including towers in front of opaque sea. |

## Supervisor capture

Refresh Unity to import the updated scripts and shaders. Run `LayeredCloudCapture.FitAll()`, wait for the completion log, then run `LayeredCloudCapture.CaptureAll()` and the zone comparison wrapper.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe' -b --python-exit-code 1 --python Tools/CloudBake/measure.py
```

Both entry points are under `ClouDream.LayeredClouds.Editor`. Set `LayeredCloudCapture.DebugBuffers = true` before `CaptureAll()`. It writes `_distant_sea_opacity.png` and `_tower_removed_weight.png` for `sunset_among` and `night_hor`, outside the timed frames. It also writes `sunset_hor_current.png` and `sunset_hor_resolved.png`. Their RGB channels show light key, opacity, and normalized hit distance.

`timing.json` reports GPU median, min, max, valid sample count, and the march / far-sea / composite stage medians per view. Each timed view renders for at least two seconds and 16 cycles of the stationary coarse march before recording. The tool targets 48 timing samples and reports p25 as `gpuP25Ms`. At least 30 valid samples are required. The editor log and `timing.json` also report occupied-cell mean and max plus density samples per ray and per output pixel per frame. The density diagnostics run once per capture after the timed frames. Use the acceptance targets in the current round above. Inspect far tower bases and sky silhouettes at 3×, and the sea handoff at 2× in the horizon and high views.

## Bake

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe' -b --python-exit-code 1 --python Tools/CloudBake/bake.py
```

The default bake writes four R8 Texture3D sources and `Screenshots/LayeredClouds/tower_shapes.png`. The near and far atlases use 0.045 and 0.090 shape-unit voxels with a ±0.4 narrow band. The sea voxel payload matches the previous bake. The script resets ACLs with `icacls /reset /T` and opens each output for a plain binary read. The sheet lists shapes 1–8 from top to bottom and +X, +Y, −X, −Y from left to right.

## Verification

| Metric | Result |
| --- | --- |
| Round 3 mean zone ΔE, Day / Sunset / Night | 1.8 / 4.3 / 3.7 |
| Round 3 GPU median at 1080p | 0.77–2.12 ms across nine shots |
| Round 4 atlas payload | 111,287,580 bytes (111.3 MB) |
| Round 4 tower projections | 32 views reviewed, with width-to-height ratios from 0.87 to 1.15 |
| Round 4 offline sea coverage estimate | 87% in dense regions, 52% in broken regions, and 82% below the horizon in the high view |
| Round 4 mean horizon ΔE, Day / Sunset / Night | 2.1 / 4.5 / 3.9 |
| Round 4 Unity GPU median at 1080p | 1.99–4.49 ms across nine shots |

The offline coverage estimate uses ground footprints and projected SDF roof heights from the seeded field. Runtime and editor C# compiled with the project's C# 9 response files. DXC and FXC compiled the changed fragment entry points against the project's HDRP includes. All bake outputs have inherited ACLs and passed a plain read.
