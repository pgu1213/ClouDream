// Read back the actual coarse density field. No dependency on the active camera.
// Every profile must give finite densities and a distinct mask on each occupied
// plane. In the default -4 to 30 km world each weather stratum must also be
// occupied, the cloud above the ground deck must float free of it, and almost no
// column may hold one unbroken vertical line taller than 8 km above 5 km.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClouDream.LayeredClouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using static System.FormattableString;
using Object = UnityEngine.Object;

public static class Coverage
{
    const float Step = .25f; // km

    // Shape checks hold for this world only. Other limits move the ground deck and the
    // crown roll-off, so custom heights keep the finite and unique mask checks.
    static readonly Vector2 DefaultLimitsKm = new(-4, 30);
    // Distinct weather strata in world km. The fullest plane of each must hold this share.
    static readonly (string name, float lowKm, float highKm)[] Strata =
    {
        ("ground deck", -4, 0),
        ("low cumuli", 0, 8),
        ("cumulus field", 8, 17),
        ("towering cumuli", 17, 25)
    };
    const float MinPlaneShare = .001f;
    // A vertical run that starts above the deck top floats free of the ground.
    const float DeckTopKm = 0, MinSuspendedShare = .8f;
    // Share of columns allowed an unbroken solid line longer than LongRunKm above RunFloorKm.
    const float RunFloorKm = 5, LongRunKm = 8, MaxLongRunShare = .01f;

    public static string Run() => Measure(128, null);
    public static string Wide(int seed) => Measure(256, seed);

    static float Altitude(int first, int plane) => Step * (first + plane + .5f);

    static string Measure(int size, int? seed)
    {
        int slice = size * size;
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky in Edit mode, with Cloud Column enabled.");
        var profile = Object.Instantiate(world.column);
        if (seed.HasValue) profile.seed = seed.Value;
        string folder = "Screenshots/Column/Validate" + (seed.HasValue ? $"/wide-{profile.seed}" : "");
        var shader = Object.Instantiate(Resources.Load<ComputeShader>("CloudColumn"));
        var brush = Volume(GraphicsFormat.R8G8B8A8_UNorm, 128);
        var field = Volume(GraphicsFormat.R16_SFloat, size);
        try
        {
            int bake = shader.FindKernel("MakeBrush");
            shader.SetTexture(bake, "_BrushOut", brush);
            shader.Dispatch(bake, 32, 32, 32);
            int fill = shader.FindKernel("MakeField");
            shader.SetTexture(fill, "_Brush", brush);
            shader.SetTexture(fill, "_FieldOut", field);
            var limits = profile.limitsKm;
            using (var cmd = new CommandBuffer())
            {
                profile.BindWeather(cmd, shader);
                Graphics.ExecuteCommandBuffer(cmd);
            }
            shader.SetVector("_Span", new Vector4(size, size, size, size));
            int first = Mathf.FloorToInt(limits.x / Step);
            int count = Mathf.CeilToInt(limits.y / Step) - first;
            var layers = new int[count];
            var cells = new bool[slice * count];
            var checksums = new ulong[count];
            for (int baseY = 0; baseY < count; baseY += size)
            {
                int originY = first + baseY;
                shader.SetVector("_Region", new Vector4(-size/2, originY, -size/2, Step));
                shader.Dispatch(fill, size/4, size/4, size/4);
                var request = AsyncGPUReadback.Request(field, 0, TextureFormat.RFloat);
                request.WaitForCompletion();
                if (request.hasError) throw new InvalidOperationException("Unable to read the cloud volume.");
                for (int z = 0; z < size; z++)
                {
                    var depth = request.GetData<float>(z);
                    for (int j = 0; j < Math.Min(size, count - baseY); j++)
                    {
                        int y = j + baseY;
                        int row = ((originY + j) & (size - 1)) * size;
                        for (int x = 0; x < size; x++)
                        {
                            float value = depth[row + x];
                            if (!float.IsFinite(value)) throw new InvalidOperationException("Invalid density.");
                            int solid = value < 0 ? 1 : 0;
                            // Unwrap X and Z from the circular GPU buffer, so each
                            // column of the readback is one vertical line of weather.
                            int localX = (x + size/2) & (size-1);
                            int localZ = (z + size/2) & (size-1);
                            cells[y*slice + localZ*size + localX] = solid > 0;
                            layers[y] += solid;
                            checksums[y] = unchecked((checksums[y] ^ (uint)solid) * 1099511628211UL);
                        }
                    }
                }
            }
            Directory.CreateDirectory(folder);
            File.WriteAllLines(folder + "/coverage.csv",
                new[] { "altitude_km,occupied_fraction,mask_hash" }.Concat(layers.Select((n, j) =>
                    string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F6},{2:X16}",
                        Step*(first + j + .5), n/(float)slice, checksums[j]))));
            int bottom = Array.FindIndex(layers, n => n > 0);
            int top = Array.FindLastIndex(layers, n => n > 0);
            int filled = layers.Count(x => x > 0);
            int unique = checksums.Where((_, i) => layers[i] > 0).Distinct().Count();
            var report = new List<string>
            {
                Invariant($"seed {profile.seed}, limits {limits.x:g} to {limits.y:g} km, {size*Step:g}x{size*Step:g} km, ") +
                Invariant($"{filled}/{count} occupied planes, {unique} unique masks") +
                (filled > 0 ? Invariant($", from {Altitude(first, bottom):F3} to {Altitude(first, top):F3} km.") : ".")
            };
            var failures = new List<string>();
            if (filled == 0) failures.Add("no occupied plane");
            if (unique != filled) failures.Add($"{filled - unique} repeated masks");
            if (Mathf.Approximately(limits.x, DefaultLimitsKm.x) && Mathf.Approximately(limits.y, DefaultLimitsKm.y))
                Shape(cells, layers, size, first, report, failures);
            else
                report.Add("Custom limits, so only the finite and unique mask checks apply.");
            string stats = string.Join(" ", report) +
                (failures.Count > 0 ? " Failed checks are " + string.Join(", ", failures) + "." : "");
            File.WriteAllText(folder + "/continuity.txt", stats);
            if (failures.Count > 0) throw new InvalidOperationException(stats);
            return stats;
        }
        finally
        {
            Object.DestroyImmediate(profile);
            Object.DestroyImmediate(shader);
            Object.DestroyImmediate(brush);
            Object.DestroyImmediate(field);
        }
    }

    // Strata, ground and suspended weather, and long unbroken vertical lines.
    static void Shape(bool[] cells, int[] layers, int size, int first, List<string> report, List<string> failures)
    {
        int slice = size * size, count = layers.Length;
        foreach (var (name, lowKm, highKm) in Strata)
        {
            int lo = -1, hi = -1, peak = -1;
            for (int j = 0; j < count; j++)
            {
                float y = Altitude(first, j);
                if (y < lowKm || y >= highKm || layers[j] == 0) continue;
                if (lo < 0) lo = j;
                hi = j;
                if (peak < 0 || layers[j] > layers[peak]) peak = j;
            }
            float share = peak < 0 ? 0 : layers[peak] / (float)slice;
            report.Add(peak < 0
                ? Invariant($"The {name} from {lowKm:g} to {highKm:g} km is empty.")
                : Invariant($"The {name} spans {Altitude(first, lo):F3} to {Altitude(first, hi):F3} km, ") +
                  Invariant($"fullest plane {100*share:F2}% at {Altitude(first, peak):F3} km."));
            if (share < MinPlaneShare) failures.Add(Invariant($"{name} under {100*MinPlaneShare:F1}%"));
        }

        // Walk every column bottom up. Only planes above RunFloorKm count toward a line.
        long suspended = 0, rooted = 0;
        int longColumns = 0, longest = 0, longestTop = 0, longestColumn = 0;
        for (int c = 0; c < slice; c++)
        {
            int start = -1, above = 0, best = 0;
            for (int j = 0; j < count; j++)
            {
                if (!cells[j*slice + c])
                {
                    start = -1;
                    above = 0;
                    continue;
                }
                if (start < 0) start = j;
                float y = Altitude(first, j);
                if (y >= DeckTopKm)
                {
                    if (Altitude(first, start) >= DeckTopKm) suspended++;
                    else rooted++;
                }
                if (y < RunFloorKm) continue;
                best = Math.Max(best, ++above);
                if (above > longest) (longest, longestTop, longestColumn) = (above, j, c);
            }
            if (best * Step > LongRunKm) longColumns++;
        }

        float floating = suspended + rooted > 0 ? suspended / (float)(suspended + rooted) : 0;
        report.Add(Invariant($"Above {DeckTopKm:g} km, {100*floating:F1}% of the cloud floats free of the ground deck."));
        if (suspended == 0 || floating < MinSuspendedShare)
            failures.Add(Invariant($"suspended weather under {100*MinSuspendedShare:F0}%"));

        float longShare = longColumns / (float)slice;
        if (longest == 0) report.Add(Invariant($"No cloud above {RunFloorKm:g} km."));
        else
        {
            float x = (longestColumn % size - size/2 + .5f) * Step, z = (longestColumn / size - size/2 + .5f) * Step;
            report.Add(Invariant($"Longest unbroken vertical line above {RunFloorKm:g} km is {longest*Step:F2} km, ") +
                Invariant($"from {Altitude(first, longestTop - longest + 1):F3} to {Altitude(first, longestTop):F3} km at x {x:F2}, z {z:F2} km. ") +
                Invariant($"{100*longShare:F2}% of columns exceed {LongRunKm:g} km."));
        }
        if (longShare > MaxLongRunShare)
            failures.Add(Invariant($"unbroken lines over {LongRunKm:g} km in {100*longShare:F2}% of columns, limit {100*MaxLongRunShare:F0}%"));
    }

    static RenderTexture Volume(GraphicsFormat format, int size)
    {
        var rt = new RenderTexture(size, size, 0, format)
        {
            dimension = TextureDimension.Tex3D, volumeDepth = size,
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat,
            enableRandomWrite = true
        };
        rt.Create();
        return rt;
    }
}
