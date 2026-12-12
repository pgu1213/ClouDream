Implemented Round 6 and updated [STATUS.md](D:/Dev/ClouDream/Docs/LayeredCloudImplementation/STATUS.md).

- **N** uses the same billow height for distant sea and tower roots. The sea now has a depth and can composite in front of submerged tower bases. All 44,550 offline bevel samples fell below the full occlusion threshold.
- **O** blends fading SDF puffs into the distant sea’s lighting key. Sunlit relief follows the existing bank coverage and softens into horizon haze. The analytic layer takes over by 0.69× the far distance.
- **J** uses an exact sky-depth marker and cubic reconstruction that tapers across tower silhouettes.
- **Measurement** warms each timed view for at least two seconds and 144 frames. `CaptureAll()` adds `gpuP25Ms` and reports median, p25, and minimum alongside the existing timing fields.

C# and all six shader entry points compiled offline. The supervisor should refresh Unity, run `FitAll()`, then `CaptureAll()`, then [measure.py](D:/Dev/ClouDream/Tools/CloudBake/measure.py).

The captures still need to confirm **≤2.6 ms** in all nine views, **horizon ΔE ≤6** for every palette, irregular tower joins and smooth silhouettes at 3×, and a continuous sea handoff at 2×.