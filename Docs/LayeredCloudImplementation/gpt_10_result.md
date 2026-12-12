Round 10 is implemented. Runtime and editor C# compiled offline, along with the vertex shader, all 10 fragment entries, and all three compute kernels.

Refresh Unity and run **ClouDream → Layered Clouds → Capture All** in `ClouDreamSky`. It captures 18 views and writes `layout_map.png` and `timing.json`.

| Item | What changed and what the player will see | Supervisor check |
|---|---|---|
| **L1 — Sea terrain** | Near and far clouds share the same terrain map. The sea now has three shelf heights, billowing cliffs, canyons, and eight wells. Towers rise from their local shelf. | Crop `hor` and `high` to verify the rendered near-to-far handoff. |
| **L2 — Isles** | Floating raft streams leave room to fly between them. Ridges trace shelf edges, and offline geometry checks found a clear lane through all 93 arches. | In Play Mode, use **7** for `canyon` and **8** for `deck`. Check how clearly the arch entrance and raft gaps read in motion. |
| **L3 — Ceilings** | Canopies cover 23.55% of the map, with 39 light wells and 28 supporting towers. Projected canopy shadows dim the clouds below. | Use **9** for `under` and check light-pool contrast and pillar silhouettes across day, sunset, and night. |
| **Capacity** | Ground and sky each retain eight slots per cell. Every family stayed below 1% placement rejection for seed `2117`. Atlas payload totals 125.57 MB. | Verify GPU p25 ≤3.3 ms in every view, including the slower clock mode. `timing.json` reports the stage split and refined-pixel fractions. GPU timing remains unmeasured for this round. |

The seeded counts and review coordinates are recorded in [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md).