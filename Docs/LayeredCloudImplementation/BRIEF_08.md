# Brief 08 — Round-7 review

Your round-7 turn ended on a usage limit while you were writing STATUS.md. The code edits and the last offline compile
(exit 0) were complete. The supervisor refreshed Unity (no errors), then ran `FitAll()`, `CaptureAll()` with
`DebugBuffers = true`, and `measure.py`.

| | Day | Sunset | Night | Target |
|---|---|---|---|---|
| mean zone dE (hor) | 2.1 | 4.2 | 3.6 | <= 6 PASS |
| GPU p25 ms hor / among / high | 2.64 / 2.62 / 2.43 | 2.67 / 2.61 / 2.39 | 1.14 / 1.22 / 2.28 | <= 2.6 borderline |

GPU: 7 of 9 views now sit in the ~2.6 ms mode (round 6 had about half in the ~1.2 mode), so round 7 may have added real
cost (the half-res far pass). Add a split timing (march / far-sea / reconstruction+composite) to `timing.json`, so the
supervisor can tell a real cost from clock noise.

Attached: round-7 contact sheet, `r7_far.png` (same 3x crops as `r6_far.png`), `r7_towers.png`, and `r7_debug.png`
(top: `sunset_among`, bottom: `night_hor`; left: distant-sea opacity, right: tower removed weight).

## What improved — keep
At 1x, the far field in `*_high` and `*_hor` now reads as cloud continuing to the horizon (no flat sheet), and the
`day_high` ellipse is gone. The dark specks in the hand-over band are reduced.

## N — still failing (third round). Debug buffers show why.
- `*_tower_removed_weight` (right column of `r7_debug.png`) is non-zero only in **thin slivers a few pixels tall** at
  the very bottom of each tower. The clip surface sits at the bevel, not 15–25% up the tower. The visible tower
  therefore still ends at its own flat base: `r7_far.png` bottom row is unchanged.
- `*_distant_sea_opacity` (left column) is a horizon band plus patches. The visible far-sea top lies **below** the
  tower bases, so the towers stand on the sea instead of rising out of it.
Required (no more indirect tuning): far towers must be **visibly sunk**. The sea surface must cross the tower **at
15–25% of its visible height**, on an irregular line. Concretely, either lower far-tower placement so the base is
1.5–3 units below the visible far-sea top, or raise the far-sea body locally (the skirt) by that much around each
root, so that the sea occludes the base. The junction must use a puff-scale bumpy height in the tower frame. Verify
with the debug buffer: removed weight (or sea-in-front coverage) must cover the bottom ~20% of each tower silhouette
with an irregular top edge.

## O2 — the new far relief is streaked
At 3x (`r7_far.png` top row), the far sea is made of long horizontal smears and stripes (`sunset_high` worst), with a
bright smear at the right edge of `sunset_high`/`night_high` (contact sheet, right edge just below the horizon), and a
vertical light smear below the tower in `night_hor` (`r7_far.png` bottom-left). A slope-shaded height map seen at a
grazing angle can only produce stripes. Billows at grazing angles read through **occlusion**: rounded tops overlap the
ones behind them and form bumpy silhouettes. Ray-march the relief as a height field (a few steps against the
max-height map, with the first hit plus soft shadowing), or extend the SDF far LOD instead, whichever fits the budget.
Fix the right-edge smear and the vertical smear.
Acceptance: at 3x, the far sea shows overlapping rounded tops (small and soft with distance), not horizontal streaks.

## J — unchanged (low priority)

## Rules (unchanged)
No Unity MCP. `icacls /reset /T` on new files. Keep dE <= 6, the near/mid look, and GPU p25 <= 2.6 ms. No git, no
deletions outside your folders. Update STATUS.md, including the round-7 section you could not finish. Final
message: per item, what changed and why it will be visible, what the supervisor must run, and what is uncertain.
