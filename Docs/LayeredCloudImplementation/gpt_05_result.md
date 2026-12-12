Implemented **K and L** and updated [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md). **M is deferred** until the supervisor captures confirm GPU headroom.

**K.** The marcher skips out-of-range sea patches, limits smooth union to the two nearest contributing patches, and uses two lighting taps in the far field. Stationary views distribute the same reconstruction resolution over nine frames. `CaptureAll()` now logs cell occupancy and march samples. Offline, mean occupancy went from **6.52 to 6.54** instances per occupied cell, with a maximum of **8** in both rounds.

| Pose | Samples per ray, R4 → R5 | Offline march GPU time, R4 → R5 |
|---|---:|---:|
| Horizon | 26.29 → 22.79 | 0.92 → 0.62 ms |
| Among | 21.73 → 18.77 | 0.83 → 0.62 ms |
| High | 17.11 → 16.25 | 0.79 → 0.40 ms |

**L.** Tower bases sit 18–22% of their height below the local reference sea surface. Local sea puffs surround each root, and the shader blends density and lighting through the join. The original 88,038 sea patches match byte for byte.

C# and shader compilation passed. The supervisor should refresh Unity, run `FitAll()` and then `CaptureAll()`, and run [measure.py](D:/Dev/ClouDream/Tools/CloudBake/measure.py). The nine full HDRP medians still need to meet **≤2.6 ms**, each horizon palette needs **ΔE ≤6**, and the captures need to confirm clean tower joins and stable motion.