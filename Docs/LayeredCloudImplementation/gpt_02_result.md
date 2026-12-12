Implemented P1–P4 and updated [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md).

- **P1** Added four-phase half-resolution reconstruction, variance-clipped temporal accumulation, and cloud-depth-aware edge filtering.
- **P2** Gave layered cirrus a soft, palette-tinted horizon band. The legacy shader path retains its existing grading.
- **P3** Spaced tower clusters farther apart and rebaked rounded tower bases. All atlas faces passed clearance checks, and the sea voxel data matched Round 1 byte for byte.
- **P4** Cached ray intersections, reduced march and lighting work, and added median, min, and max GPU timings. `LayeredCloudCapture.DebugBuffers` enables the two optional sunset buffers.

The C# and shader sources compiled offline. The atlases total **117.8 MB**. Visual acceptance, ΔE, and the 3.0 ms GPU target await the supervisor’s Unity captures.

**Supervisor run order:** Refresh Unity, run **Apply Round 2 Settings**, then `FitAll()`, `CaptureAll()`, and `measure.py`.