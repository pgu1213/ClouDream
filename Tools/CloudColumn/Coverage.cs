// Read back the actual coarse density field. No dependency on the active camera.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClouDream.LayeredClouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class Coverage
{
    const float Step = .25f; // km

    public static string Run() => Measure(128, null);
    public static string Wide(int seed) => Measure(256, seed);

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
            var cores = new bool[slice * count];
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
                            // Unwrap X and Z from the circular GPU buffer before
                            // computing connected components. Edges do not touch.
                            int localX = (x + size/2) & (size-1);
                            int localZ = (z + size/2) & (size-1);
                            int index = y*slice + localZ*size + localX;
                            cells[index] = solid > 0;
                            // Leave extra room for the five fine billow octaves.
                            cores[index] = value < -.6f * profile.detail;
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
            var extent = Tallest(cells, size);
            var core = Tallest(cores, size);
            string stats = $"seed {profile.seed}, {size*Step}x{size*Step} km, {filled}/{count} occupied planes, {unique} unique masks, " +
                $"from {(first+bottom+.5)*Step:F3} to {(first+top+.5)*Step:F3} km. " +
                $"Tallest face-connected component spans {(extent.top-extent.bottom)*Step:F2} km " +
                $"from {(first+extent.bottom+.5)*Step:F3} to {(first+extent.top+.5)*Step:F3} km. " +
                $"Inside margin {.6f*profile.detail:F2} km, connected span {(core.top-core.bottom)*Step:F2} km.";
            File.WriteAllText(folder + "/continuity.txt", stats);
            if (filled == 0 || (extent.top-extent.bottom)*Step < 100 || unique != filled)
                throw new InvalidOperationException(stats);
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

    // Six-neighbour flood fill over the macro volume, with no diagonal links.
    static (int bottom, int top) Tallest(bool[] occupied, int size)
    {
        int slice = size * size;
        (int bottom, int top) best = (0, 0);
        var queue = new Queue<int>();
        for (int i = 0; i < occupied.Length; i++)
        {
            if (!occupied[i]) continue;
            Visit(i);
            int lowest = i / slice, highest = lowest;
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                int x = cell % size;
                int z = cell / size % size;
                highest = Math.Max(highest, cell / slice);
                if (x > 0) Visit(cell-1);
                if (x+1 < size) Visit(cell+1);
                if (z > 0) Visit(cell-size);
                if (z+1 < size) Visit(cell+size);
                if (cell >= slice) Visit(cell-slice);
                if (cell+slice < occupied.Length) Visit(cell+slice);
            }
            if (highest - lowest > best.top - best.bottom) best = (lowest, highest);
        }
        return best;

        void Visit(int i)
        {
            if (!occupied[i]) return;
            occupied[i] = false;
            queue.Enqueue(i);
        }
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
