Implemented Round 3 A–F.

- **A–B** Built overlapping sea banks at three scales, with channels and a mottled lower deck. Rebaked all eight towers with broad crowns and level bases. [Four-sided tower sheet](D:/Dev/ClouDream/Screenshots/LayeredClouds/tower_shapes.png)
- **C–D** Blended the distant sea into soft horizon haze and added depth-aware denoising to reduce grain during camera motion.
- **E–F** Added material recreation after shader imports and a capture abort for near-black frames. Reset inherited ACLs and verified that all five bake outputs could be read.

Offline C# and shader compilation passed. The atlases total **108.0 MB**, and the offline projection estimated **84%** sea coverage below the horizon in the high view.

**Supervisor run order** — Refresh Unity, run `FitAll()`, wait for it to finish, then run `CaptureAll()` and `measure.py`. The existing Round 2 settings apply. Round 3 visuals, motion, ΔE, GPU timing, and live reload behavior await Unity verification. [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md)