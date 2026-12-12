using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LayeredClouds
{
    internal sealed class CloudColumnRenderer : IDisposable
    {
        private static RenderTexture Volume(int n, GraphicsFormat format, string label)
        {
            var texture = new RenderTexture(n, n, 0, format)
            {
                dimension = TextureDimension.Tex3D, volumeDepth = n,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat,
                enableRandomWrite = true, name = label, hideFlags = HideFlags.HideAndDontSave
            };
            texture.Create();
            return texture;
        }

        // Ring storage. The address is absolute voxel index modulo resolution,
        // independent of the eye. Only entering slabs need computation.
        private sealed class Grid
        {
            public readonly RenderTexture texture;
            private readonly int n;
            private readonly float spacing;
            private Vector3Int origin;
            private bool valid;

            public Grid(int n, float spacing)
            {
                this.n = n;
                this.spacing = spacing;
                texture = Volume(n, GraphicsFormat.R16_SFloat, "Cloud weather " + spacing + " km");
            }

            public void Update(CommandBuffer cmd, ComputeShader compute, int kernel, Vector3 eye, bool reset)
            {
                Vector3Int next = Vector3Int.FloorToInt(eye / spacing) - Vector3Int.one * (n / 2);
                if (valid && !reset && next == origin) return;
                cmd.SetComputeTextureParam(compute, kernel, "_FieldOut", texture);
                Vector3Int size = Vector3Int.one * n;
                Vector3Int low = Vector3Int.Max(next, origin);
                Vector3Int high = Vector3Int.Min(next, origin) + size;
                if (!valid || reset || low.x >= high.x || low.y >= high.y || low.z >= high.z)
                    Fill(next, size);
                else
                {
                    // Restrict each subsequent axis to the previous axes' overlap.
                    var start = next;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        var extent = size;
                        var entry = start;
                        extent[axis] = Math.Abs(next[axis] - origin[axis]);
                        if (next[axis] > origin[axis]) entry[axis] = high[axis];
                        if (extent[axis] > 0) Fill(entry, extent);
                        start[axis] = low[axis];
                        size[axis] = high[axis] - low[axis];
                    }
                }
                valid = true;
                origin = next;

                void Fill(Vector3Int p, Vector3Int count)
                {
                    cmd.SetComputeVectorParam(compute, "_Region", new Vector4(p.x, p.y, p.z, spacing));
                    cmd.SetComputeVectorParam(compute, "_Span", new Vector4(count.x, count.y, count.z, n));
                    cmd.DispatchCompute(compute, kernel, (count.x + 3) / 4, (count.y + 3) / 4, (count.z + 3) / 4);
                }
            }
        }

        private sealed class View : IDisposable
        {
            public readonly Grid near = new(160, .075f);
            public readonly Grid far = new(192, .375f);
            public RenderTexture trace;
            public CloudColumnProfile profile;
            public int version;
            public int lastFrame;

            public void Resize(int width, int height)
            {
                if (trace != null && trace.width == width && trace.height == height) return;
                CoreUtils.Destroy(trace);
                trace = new RenderTexture(width, height, 0, GraphicsFormat.R16G16B16A16_SFloat)
                {
                    name = "Cloud light, opacity, range, scene", hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                trace.Create();
            }

            public void Dispose()
            {
                CoreUtils.Destroy(near.texture);
                CoreUtils.Destroy(far.texture);
                CoreUtils.Destroy(trace);
            }
        }

        private readonly Dictionary<Camera, View> views = new();
        private readonly List<Camera> expired = new();
        private readonly MaterialPropertyBlock block = new();
        private readonly Vector4[] biomes = new Vector4[CloudColumnProfile.MaxBiomes];
        private readonly ProfilingSampler gpu = new("ClouDream Vertical Clouds");
        private readonly ProfilingSampler fill = new("ClouDream Weather");
        private readonly ProfilingSampler trace = new("ClouDream Trace");
        private readonly ComputeShader compute = Resources.Load<ComputeShader>("CloudColumn");
        private readonly Shader shader = Resources.Load<Shader>("CloudColumnView");
        private Material material;
        private RenderTexture brush;
        private int kernel;

        public bool Render(CustomPassContext ctx, LayeredCloudWorld world)
        {
            if (compute == null || shader == null || !shader.isSupported) return false;
            world.PalettePair(out var a, out var b, out float blend);
            if (a == null || b == null || a.lut == null || b.lut == null) return false;
            var cmd = ctx.cmd;
            var camera = ctx.hdCamera.camera;
            var p = world.column;
            if (material == null) material = CoreUtils.CreateEngineMaterial(shader);
            if (brush == null || !brush.IsCreated())
            {
                CoreUtils.Destroy(brush);
                brush = Volume(128, GraphicsFormat.R8G8B8A8_UNorm, "Cloud billows");
                int bake = compute.FindKernel("MakeBrush");
                cmd.SetComputeTextureParam(compute, bake, "_BrushOut", brush);
                cmd.DispatchCompute(compute, bake, 32,32,32);
                kernel = compute.FindKernel("MakeField");
                foreach (var other in views.Values) other.profile = null;
            }
            expired.Clear();
            foreach (var pair in views)
                if (pair.Key == null || Time.frameCount - pair.Value.lastFrame > 180) expired.Add(pair.Key);
            foreach (var key in expired)
            {
                views[key].Dispose();
                views.Remove(key);
            }
            if (!views.TryGetValue(camera, out var view)) views.Add(camera, view = new View());
            view.lastFrame = Time.frameCount;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            view.Resize(w, h);

            Vector3 wind = new(p.windMetresPerSecond.x, 0, p.windMetresPerSecond.y);
            Vector3 eye = (camera.transform.position - wind * (Application.isPlaying ? Time.time : 0)) * .001f;
            Vector4 bounds = new(p.limitsKm.x, p.limitsKm.y, p.relief, p.detail);
            using var profileScope = new ProfilingScope(cmd, gpu);
            using (new ProfilingScope(cmd, fill))
            {
                int count = Mathf.Min(biomes.Length, p.biomes?.Length ?? 0);
                for (int i = 0; i < count; i++)
                {
                    var item = p.biomes[i].Pack();
                    int j = i;
                    while (j > 0 && item.x < biomes[j - 1].x)
                    {
                        biomes[j] = biomes[j - 1];
                        j--;
                    }
                    biomes[j] = item;
                }
                if (count == 0) biomes[0] = new Vector4(0, .5f, .5f, .3f);
                cmd.SetComputeVectorArrayParam(compute, "_Biomes", biomes);
                cmd.SetComputeIntParam(compute, "_BiomeCount", Math.Max(1, count));
                cmd.SetComputeIntParam(compute, "_Seed", p.seed);
                cmd.SetComputeVectorParam(compute, "_BoundsKm", bounds);
                cmd.SetComputeTextureParam(compute, kernel, "_Brush", brush);
                bool reset = view.profile != p || view.version != p.version;
                view.near.Update(cmd, compute, kernel, eye, reset);
                view.far.Update(cmd, compute, kernel, eye, reset);
                view.profile = p;
                view.version = p.version;
            }

            block.Clear();
            block.SetVector("_ColumnEye", eye);
            block.SetVector("_ColumnWind", wind * (Application.isPlaying ? Time.deltaTime : 0));
            block.SetVector("_BoundsKm", bounds);
            block.SetVector("_OutputSize", new Vector4(w, h, 1f / w, 1f / h));
            block.SetVector("_ViewForward", camera.transform.forward);
            block.SetTexture("_NearField", view.near.texture);
            block.SetTexture("_FarField", view.far.texture);
            block.SetTexture("_Brush", brush);
            block.SetInt("_Technique", (int)p.technique);
            block.SetTexture("_RampA", a.lut);
            block.SetTexture("_RampB", b.lut);
            block.SetFloat("_ThemeBlend", blend);
            block.SetFloat("_Dusk", 1 - Mathf.Abs(world.TimeOfDay - 1));
            block.SetVector("_SunDirCloud", Vector3.Slerp(a.SunDirection, b.SunDirection, blend));
            block.SetVector("_SkyTop", Color.Lerp(a.skyTop, b.skyTop, blend));
            block.SetVector("_SkyMid", Color.Lerp(a.skyMid, b.skyMid, blend));
            block.SetVector("_SkyHorizon", Color.Lerp(a.skyHorizon, b.skyHorizon, blend));
            block.SetVector("_SkySun", Color.Lerp(a.skySun, b.skySun, blend));
            using (new ProfilingScope(cmd, trace))
            {
                cmd.SetRenderTarget(view.trace);
                cmd.SetViewport(new Rect(0, 0, w, h));
                CoreUtils.DrawFullScreen(cmd, material, block, 0);
            }
            block.SetTexture("_ColumnTrace", view.trace);
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            CoreUtils.DrawFullScreen(cmd, material, block, 1);
            if (ctx.cameraMotionVectorsBuffer != null &&
                ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.MotionVectors))
            {
                CoreUtils.SetRenderTarget(cmd, ctx.cameraMotionVectorsBuffer);
                CoreUtils.DrawFullScreen(cmd, material, block, 2);
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }
            return true;
        }

        public void Dispose()
        {
            foreach (var view in views.Values) view.Dispose();
            views.Clear();
            CoreUtils.Destroy(brush);
            CoreUtils.Destroy(material);
            gpu.Dispose();
            fill.Dispose();
            trace.Dispose();
        }
    }
}
