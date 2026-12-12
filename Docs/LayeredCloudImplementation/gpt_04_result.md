Implemented Round 4 G–J.

- **G** Rebuilt the eight towers from distinct spine profiles with rounded, uneven crowns. Reviewed all 32 projections. [Tower sheet](D:/Dev/ClouDream/Screenshots/LayeredClouds/tower_shapes.png)
- **H** Rebuilt the sea banks from overlapping normal-scale patches, with an undulating surface and smooth joins.
- **I** Removed the separate raised accent layer that produced isolated dark clumps.
- **J** Tightened denoising at puff boundaries and extended cubic reconstruction to tower edges against the sea.

Offline C# and shader compilation passed. The atlas payload is **111.3 MB**, and all five bake outputs passed a plain read with inherited ACLs.

**Supervisor run order** — Refresh Unity, keep the existing Round 2 settings, then run `FitAll()`, `CaptureAll()`, and `measure.py`. The 2× edge quality, sea joins, motion stability, ΔE, and GPU timing await Unity captures. [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md)