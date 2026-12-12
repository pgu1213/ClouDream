# Brief 10b — Round 10 review fixes

The supervisor refreshed Unity, compiled and ran `CaptureAll` on the Round 10 build. Everything compiles and capacity is
fine (all families < 1% rejected, 125.57 MB). The arch in `canyon` reads well, and `sunset_under` is excellent: the ceiling
underside looks like a real altocumulus deck. Keep those. Round 9c sharpness code must stay as it is.

The supervisor's review crops are attached (`r10_issues.png`: top = `day_high` right side at 2×, middle = `day_high` far
band at 2×, bottom = `day_deck` far band). Fix the following, in priority order.

## F1 — Cliff walls read as stacked pancakes (top crop)
Wall courses are same-size sea patches stacked at a fixed 1.8-unit step with the same yaw, so a shelf edge reads as a
stack of plates with horizontal stripes. A cliff must read as one billowing wall.
- Use far fewer stacked courses: at most 2 per column, with vertical step jitter ±40%, per-course scale 0.7–1.4×, random yaw,
  and an outward offset that varies 0.5–2.5 units along the wall.
- Put the bulk of each wall on the Isle ridge shapes (3, 4), which were made for that: denser along mid/high shelf edges
  (about 1 per 35–45 units of edge instead of 1 per 70), buried so their crest sits 0.5–1.5 units above the upper shelf.
  Ridges keep yaw along the tangent but alternate shape 3/4 and mirror (negative local y scale or yaw + 180°).
- The result should have no visible horizontal banding at 2× in `day_high`, `day_canyon` and `day_hor`.

## F2 — Bright vertical slabs beside cliffs (top crop, x≈270–470 and x≈870–920 in the crop)
Bright, flat, vertical rectangles appear next to the stacked walls in `day_high`. They look like a key/coverage value that
is wrong over a screen-space rectangle. Use `day_high_refined_mask.png`, `_mask.png` and the debug buffers to find out
whether it is the native edge refinement (wrong accepted trace, sky/ground grid depth mismatch), the coarse upsample, or
the far/near handoff. Fix the cause; report which it was.

## F3 — Far terraces are flat sheets with jagged edges (middle and bottom crops)
Beyond the near field, shelves turn into thin flat plates with hard, aliased, stair-stepped outlines. The abyss shows as a
long flat slot with ruler-straight top and bottom edges. In `day_deck`, the far band breaks into many thin strips.
- Filter the macro surface and abyss mask bilinearly (or bicubically) in the far pass, and soften the terrace and abyss
  transitions in the far map (a wider smooth step, e.g. 3–5 far texels), so far shelf edges become rounded banks, not
  plates.
- Give far shelf edges a cliff profile and the same relief/coverage noise as the tops, so a far shelf reads as cloud, not as a
  sheet with a sharp lip. The abyss edge must look like a cloud bank falling away, with a soft, noisy outline.
- Check the near→far handoff at `seaEnd` still matches.

## F4 — `deck` shows no flotilla
`day_deck` shows only the sea, one tower and far clouds. No raft is visible. Find out whether rafts render at all outside
ceiling regions (sky grid, slab test, region bounds, visibility past `seaEnd`), or whether the pose looks away from them.
Fix the cause, and choose a `deck` pose where 3+ rafts are in the frame, at least one within 60 units, with the mid shelf
visible below and a gap between rafts in the centre of the frame.

## F5 — Canyons are a regular grid of parallel north–south channels
`layout_map.png` shows wavy channels every ~420 units, all running north–south. It reads as artificial from the air.
- Use domain-warped ridged noise (two octaves, warp amplitude ≈ 150–250 units) so channels meander in any direction, branch
  and end, with varying widths 20–45 units. Keep the arches spanning canyons and their clear-lane check.
- Keep the level percentages from Round 10 (± 3%) and keep the origin views valid.

## F6 — Day ceiling underside is a flat, uniform colour (`day_under`)
At noon the underside and pillars under the ceiling are one flat cyan, with no form and no visible light pools.
- Add a weak bounce light from below for samples under a ceiling: the sunlit sea below reflects up (≈ 0.12–0.2 of the sea's
  lit colour), so lumps facing down are lighter than recesses. Use the existing key/density gradient; no new texture.
- Make the light pools visible: under a well, the sea and pillar sides should be clearly brighter than the cave around.
  The ceiling map fetch stays at one per sample.
- Do not change the sunset look (`sunset_under`), which is good. Check ΔE with `measure.py` stays ≤ 6.

## F7 — GPU cost
Round 10 captures (GPT idle) measured GPU p25 4.1–5.9 ms. March is 2.4–3.1 ms and refinement 0.8–1.75 ms. The high views
are the worst (refined fraction .35). The GPU is probably in its slow clock mode, which roughly doubles every stage, but
that is not certain.
- Cap the native refinement work. Limit the fresh trace count per frame to a fixed budget (e.g. ≤ 3% of screen pixels per
  frame). Keep its quality by relying on the accumulation. The high views must not spend more on refinement than the
  horizon views.
- Check that the sky grid adds no march cost to rays that never enter the sky slab (rays going down from above the sky
  slab, and rays below it that point down).
- Report the per-stage split before and after, and state the clock-mode evidence (e.g. compare with the Round 8 numbers in
  STATUS.md).

## Rules
Same as Round 10: no Unity MCP, no git, `icacls /reset /T` on new files, do not edit `ClouDreamSky.unity` by text, no
Packages/ or ProjectSettings/ changes, do not touch `bake.py` or the `.cloudsdf` files. Keep everything compiling offline.
Add a "Round 10b" section on top of STATUS.md. The final message: per item (F1–F7), what changed, what the player will
see, and what is uncertain.
