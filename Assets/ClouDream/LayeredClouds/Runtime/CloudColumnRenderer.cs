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
            public float WidthKm => n * spacing;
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

            private Vector3Int Origin(Vector3 eye) => Vector3Int.FloorToInt(eye / spacing) - Vector3Int.one * (n / 2);

            public bool NeedsUpdate(Vector3 eye) => !valid || !texture.IsCreated() || Origin(eye) != origin;

            public void Invalidate() => valid = false;

            public void Update(CommandBuffer cmd, ComputeShader compute, int kernel, Vector3 eye, bool reset)
            {
                if (!texture.IsCreated())
                {
                    texture.Create();
                    valid = false;
                }
                Vector3Int next = Origin(eye);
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

        // Everything that changes the traced field or its lattice. Any difference
        // restarts a camera's interleaved reconstruction from a full trace.
        private struct TraceKey
        {
            public CloudColumnProfile profile;
            public CloudGeographyProfile geography;
            public Material variant;
            public Vector4 bounds, size;
            public int version, seed, geographyVersion;
            public float fronts, nearVapour;
            public CloudTechnique technique;

            public bool Matches(in TraceKey o) =>
                profile == o.profile && geography == o.geography && variant == o.variant && bounds == o.bounds &&
                size == o.size && version == o.version && seed == o.seed && geographyVersion == o.geographyVersion &&
                fronts == o.fronts && nearVapour == o.nearVapour && technique == o.technique;
        }

        private sealed class View : IDisposable
        {
            public readonly Grid near = new(160, .075f);
            public readonly Grid far = new(192, .375f);
            // Coarse ring for the far tier, allocated only near a fixed geography.
            public Grid ultra;
            public RenderTexture trace;
            // Interleaved reconstruction, allocated only while this camera uses it.
            // history is the ping-pong partner of trace, compact holds one phase.
            public RenderTexture history, compact;
            // Fast only. The primary target remains the complete cloud for the
            // full-screen composite. Its companion holds just the front interval.
            public RenderTexture front, frontWrite, frontCompact;
            private bool frontValid;
            public CloudColumnProfile profile;
            public int version, seed;
            public Vector4 bounds;
            public float connectedFronts;
            public int lastFrame;
            private Vector3 wind, origin;
            private bool hasPrevious;
            private int smallFrames;

            // Each offset is visited once. Spread successive rays across the tile.
            public int Stride { get; private set; }
            // Rows of the active lattice. Fast interleaves 6 rows, or 5 while the camera
            // translates rapidly. The compact targets always hold the larger 5-row phase.
            public int Rows { get; private set; }
            private static int StaticRows(int stride) => Mathf.Min(6, stride);
            private static int CapacityRows(int stride) => stride >= 6 ? 5 : StaticRows(stride);
            // Camera travel without wind, in world metres across origin rebases.
            private Vector3 flightWorld;
            private bool hasFlight, rapid;
            private static readonly int[] order5 = { 0, 7, 14, 21, 3, 10, 17, 24, 6, 13, 20, 2, 9, 16, 23, 5, 12, 19, 1, 8, 15, 22, 4, 11, 18 };
            private static readonly int[] order6 = {
                0, 21, 10, 25, 14, 35, 3, 18, 7, 28, 17, 32,
                2, 23, 6, 27, 16, 31, 5, 20, 9, 24, 13, 34,
                4, 19, 8, 29, 12, 33, 1, 22, 11, 26, 15, 30
            };
            private static readonly Vector2[] phases = { new(0, 0), new(1, 1), new(1, 0), new(0, 1) };
            private RenderTexture resolved;
            private TraceKey key;
            private Matrix4x4 previousProjection;
            private Vector3 position, sun;
            private Quaternion rotation;
            private float fov;
            private int phase, temporalFrame;

            public Vector3 Motion(LayeredCloudWorld world)
            {
                // A camera may render intermittently, or the game may rebase its origin.
                // Project from the last weather transform seen by this particular camera.
                var delta = (world.WindOffset - wind) - (world.OriginOffsetMetres - origin);
                wind = world.WindOffset;
                origin = world.OriginOffsetMetres;
                if (hasPrevious) return delta;
                hasPrevious = true;
                return Vector3.zero;
            }

            public void Resize(int width, int height)
            {
                if (trace != null && trace.IsCreated() && trace.width >= width && trace.height >= height)
                {
                    // Dynamic resolution oscillates. Reuse a larger target and clamp to
                    // the live texel rectangle until the smaller size persists.
                    if (2 * width * height >= trace.width * trace.height) smallFrames = 0;
                    else smallFrames++;
                    if (smallFrames < 120) return;
                }
                smallFrames = 0;
                width = (width + 31) & ~31;
                height = (height + 15) & ~15;
                CoreUtils.Destroy(trace);
                trace = Target(width, height, "Cloud light, opacity, range, scene", FilterMode.Bilinear);
            }

            private static RenderTexture Target(int width, int height, string label, FilterMode filter)
            {
                var texture = new RenderTexture(width, height, 0, GraphicsFormat.R16G16B16A16_SFloat)
                {
                    name = label, hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = filter
                };
                texture.Create();
                return texture;
            }

            // False when the targets were (re)allocated and hold no history.
            private bool Allocate(int stride)
            {
                bool split = stride >= 6 && SystemInfo.supportedRenderTargetCount >= 2;
                if ((!split || (front && front.IsCreated() && frontWrite && frontWrite.IsCreated() &&
                    frontCompact && frontCompact.IsCreated())) &&
                    history != null && history.IsCreated() && compact != null && compact.IsCreated() &&
                    history.width == trace.width && history.height == trace.height && Stride == stride) return true;
                ReleaseTemporal();
                history = Target(trace.width, trace.height, "Cloud light, opacity, range, scene", FilterMode.Bilinear);
                Stride = stride;
                Rows = StaticRows(stride);
                rapid = false;
                phase = 0;
                int capacity = CapacityRows(stride);
                compact = Target((trace.width + stride - 1) / stride, (trace.height + capacity - 1) / capacity,
                    "Cloud interleaved phase", FilterMode.Point);
                if (split)
                {
                    front = Target(trace.width, trace.height, "Cloud front interval", FilterMode.Bilinear);
                    frontWrite = Target(trace.width, trace.height, "Cloud front interval write", FilterMode.Bilinear);
                    frontCompact = Target(compact.width, compact.height, "Cloud front phase", FilterMode.Point);
                }
                return false;
            }

            public void ReleaseTemporal()
            {
                if (history == null && compact == null) return;
                CoreUtils.Destroy(history);
                CoreUtils.Destroy(compact);
                history = compact = null;
                CoreUtils.Destroy(front);
                CoreUtils.Destroy(frontWrite);
                CoreUtils.Destroy(frontCompact);
                front = frontWrite = frontCompact = null;
                frontValid = false;
                resolved = null;
            }

            // Reprojection needs an unbroken sequence on one lattice. A cut, teleport,
            // zoom, sun jump, resize, lost target, long gap or any change of the traced
            // field restarts it with a full trace, which is also exact history.
            public bool Continue(in TraceKey next, Vector3 eyeKm, Vector3 worldMetres, HDCamera hd, Vector3 light,
                MaterialPropertyBlock block)
            {
                var camera = hd.camera;
                var orientation = camera.transform.rotation;
                Vector3 delta = eyeKm - position;
                float travelKm = delta.magnitude;
                // Metres per game frame, measured once per frame, so a second render
                // in the same update or an intermittent camera cannot toggle the lattice.
                bool newFrame = Time.frameCount != temporalFrame;
                float flight = hasFlight ? (worldMetres - flightWorld).magnitude /
                    Mathf.Max(1, Time.frameCount - temporalFrame) : 0;
                flightWorld = worldMetres;
                hasFlight = true;
                int stride = next.profile.sampling switch
                {
                    CloudSampling.Classic => 2,
                    CloudSampling.Balanced => 5,
                    // When at least 2.5 output pixels share each axis of a trace
                    // site, distribute the new rays over 7x6 instead of 6x6.
                    _ => next.size.x >= 2.5f * next.size.z && next.size.y >= 2.5f * next.size.w ? 7 : 6
                };
                bool kept = Allocate(stride) && resolved == trace && next.Matches(key) &&
                    (uint)(Time.frameCount - temporalFrame) <= 4 && travelKm < .25f &&
                    Quaternion.Angle(orientation, rotation) < 40 && Mathf.Abs(camera.fieldOfView - fov) < 5 &&
                    Vector3.Angle(light, sun) < 2;
                if (!kept) frontValid = false;
                // Fast only: 5 rows while the camera itself translates rapidly. Enter at
                // 14 m per frame, leave at 6. A restart returns to the static lattice;
                // a toggle changes only the schedule, never the history or the trace.
                if (!kept || stride < 6) rapid = false;
                else if (newFrame) rapid = flight >= (rapid ? 6f : 14f);
                int rows = rapid ? 5 : StaticRows(stride);
                Rows = rows;
                if (kept)
                {
                    // One step per frame on the active cycle, which a toggle rewraps.
                    phase = (phase + 1) % (stride * rows);
                    var order = stride == 5 ? order5 : order6;
                    // 3p mod 7 visits every column. The independent 6-row
                    // permutation visits 0,3,1,4,2,5, giving 42 unique pairs. With 5
                    // rows, 2p mod 5 against a period of 7 or 6 columns gives 35 or 30.
                    var offset = rapid ? new Vector2(stride == 7 ? 3 * phase % 7 : phase / 2 % 3 + 3 * (phase & 1), 2 * phase % 5) :
                        stride == 7 ? new Vector2(3 * phase % 7, phase / 2 % 3 + 3 * (phase & 1)) :
                        stride == 2 ? phases[phase] : new Vector2(order[phase] % stride, order[phase] / stride);
                    block.SetVector("_Interleave", new Vector4(offset.x, offset.y, travelKm, stride));
                    // w: rows of the active lattice for trace and resolve addressing.
                    block.SetVector("_CloudDelta", new Vector4(delta.x, delta.y, delta.z, rows));
                    block.SetFloat("_FrontValid", frontValid ? 1 : 0);
                    block.SetMatrix("_PreviousCloudProjection", previousProjection);
                }
                // The history lattice stays on unjittered rays. The scene depth and
                // final composite still use the actual HDRP projection.
                var projection = hd.mainViewConstants.projMatrix;
                var stable = hd.mainViewConstants.nonJitteredProjMatrix;
                float ySign = SystemInfo.graphicsUVStartsAtTop ? -1f : 1f;
                block.SetVector("_LatticeShift", new Vector4(
                    .5f * (stable.m02 - projection.m02) * hd.actualWidth,
                    .5f * (stable.m12 - projection.m12) * hd.actualHeight * ySign, 0, 0));
                var view = hd.mainViewConstants.viewMatrix;
                view.SetColumn(3, new Vector4(0, 0, 0, 1));
                previousProjection = stable * view;
                key = next;
                position = eyeKm;
                rotation = orientation;
                fov = camera.fieldOfView;
                sun = light;
                temporalFrame = Time.frameCount;
                return kept;
            }

            public void Swap()
            {
                (trace, history) = (history, trace);
                if (front == null) return;
                (front, frontWrite) = (frontWrite, front);
                frontValid = true;
            }

            // trace now holds this frame's complete lattice, the next frame's history.
            public void Resolved() => resolved = trace;

            public void Dispose()
            {
                CoreUtils.Destroy(near.texture);
                CoreUtils.Destroy(far.texture);
                if (ultra != null) CoreUtils.Destroy(ultra.texture);
                ReleaseTemporal();
                CoreUtils.Destroy(trace);
            }
        }

        private readonly Dictionary<Camera, View> views = new();
        private readonly List<Camera> expired = new();
        private readonly MaterialPropertyBlock block = new();
        private readonly RenderTargetIdentifier[] targets = new RenderTargetIdentifier[2];
        private const int MaxClearings = 8;
        private readonly Vector4[] clearings = new Vector4[MaxClearings];
        private readonly float[] distances = new float[MaxClearings];
        private readonly ProfilingSampler gpu = new("ClouDream Vertical Clouds");
        private readonly ProfilingSampler fill = new("ClouDream Weather");
        private readonly ProfilingSampler trace = new("ClouDream Trace");
        private readonly ProfilingSampler resolve = new("ClouDream Temporal Resolve");
        private readonly ComputeShader compute = Resources.Load<ComputeShader>("CloudColumn");
        private readonly Shader shader = Resources.Load<Shader>("CloudColumnView");
        private Material material;
        // Trace variants: bit 0 clearings, bit 1 world-fixed geography.
        private readonly Material[] variants = new Material[4];
        private RenderTexture brush, geography;
        private CloudGeographyProfile geographySource;
        private int kernel, geographyVersion;

        private Material Variant(int index)
        {
            if (index == 0) return material;
            if (variants[index] == null)
            {
                variants[index] = CoreUtils.CreateEngineMaterial(shader);
                if ((index & 1) != 0) variants[index].EnableKeyword("CLOUD_CLEARINGS");
                if ((index & 2) != 0) variants[index].EnableKeyword("CLOUD_GEOGRAPHY");
            }
            return variants[index];
        }

        // Reconstruct the trace from successive phases. Only Game quality under
        // HDRP TAA uses it, where TAA resolves what remains. Without TAA, in XR and at
        // every other quality, each lattice site is traced every frame as before.
        private static bool UsesInterleave(HDCamera hdCamera, CloudColumnProfile p) =>
            p.temporalReconstruction && p.quality == CloudQuality.Game && p.technique == CloudTechnique.Sculpted &&
            hdCamera.camera.cameraType == CameraType.Game && !hdCamera.camera.orthographic &&
            !hdCamera.camera.stereoEnabled && hdCamera.taaJitter != Vector4.zero &&
            hdCamera.frameSettings.IsEnabled(FrameSettingsField.Postprocess) &&
            hdCamera.camera.TryGetComponent<HDAdditionalCameraData>(out var data) &&
            data.antialiasing == HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;

        // Bake once per profile edit. The weather rings are not refilled.
        private bool BakeGeography(CommandBuffer cmd, CloudGeographyProfile geo)
        {
            if (geo == null || !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_SFloat, GraphicsFormatUsage.LoadStore)) return false;
            var size = geo.Resolution;
            bool fresh = geography != null && geography.IsCreated() && geography.width == size.x &&
                         geography.height == size.y && geography.volumeDepth == size.z;
            if (fresh && geographySource == geo && geographyVersion == geo.version) return true;
            if (!fresh)
            {
                CoreUtils.Destroy(geography);
                geography = new RenderTexture(size.x, size.y, 0, GraphicsFormat.R16G16_SFloat)
                {
                    dimension = TextureDimension.Tex3D, volumeDepth = size.z, enableRandomWrite = true,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                    name = "Cloud geography", hideFlags = HideFlags.HideAndDontSave
                };
                geography.Create();
            }
            geo.Bake(cmd, compute, geography);
            geographySource = geo;
            geographyVersion = geo.version;
            return true;
        }

        // Anchor islands in scene space, independent of the advected weather.
        // Pack only the nearest spheres intersecting the view distance.
        private Material TraceMaterial(LayeredCloudWorld world, Vector3 camera, bool fixedGeography)
        {
            int variant = fixedGeography ? 2 : 0;
            int count = 0;
            foreach (var clearing in world.clearings ?? Array.Empty<LayeredCloudWorld.Clearing>())
            {
                if (!clearing.centre || clearing.radiusMetres <= 0) continue;
                Vector3 relative = (clearing.centre.position - camera) * .001f;
                float radius = clearing.radiusMetres * .001f;
                float distance = relative.magnitude - radius;
                if (distance > 31.5f || (count == MaxClearings && distance >= distances[count - 1])) continue;
                int j = Math.Min(count, MaxClearings - 1);
                while (j > 0 && distance < distances[j - 1])
                {
                    distances[j] = distances[j - 1];
                    clearings[j] = clearings[j - 1];
                    j--;
                }
                distances[j] = distance;
                clearings[j] = new Vector4(relative.x, relative.y, relative.z, radius);
                count = Math.Min(count + 1, MaxClearings);
            }
            if (count == 0) return Variant(variant);
            block.SetInt("_ClearingCount", count);
            block.SetVectorArray("_Clearings", clearings);
            return Variant(variant | 1);
        }

        private void BindCloudTargets(CommandBuffer cmd, RenderTexture full, RenderTexture front)
        {
            if (front == null)
            {
                cmd.SetRenderTarget(full);
                return;
            }
            targets[0] = full;
            targets[1] = front;
            cmd.SetRenderTarget(targets, BuiltinRenderTextureType.None);
        }

        public bool Render(CustomPassContext ctx, LayeredCloudWorld world)
        {
            if (compute == null || shader == null || !shader.isSupported ||
                !SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, GraphicsFormatUsage.LoadStore) ||
                !SystemInfo.IsFormatSupported(GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormatUsage.LoadStore)) return false;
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
            bool reference = p.quality == CloudQuality.Reference;
            float scale = p.TraceScale(w, h);
            int tw = Mathf.CeilToInt(w * scale), th = Mathf.CeilToInt(h * scale);
            view.Resize(tw, th);

            Vector3 eye = (camera.transform.position + world.OriginOffsetMetres - world.WindOffset) * .001f;
            Vector4 bounds = new(p.limitsKm.x, p.limitsKm.y, p.relief, p.detail);
            // The fixed geography and its far tier exist only near the authored district.
            // Farther away the trace is the unchanged default, at the default cost.
            var geo = p.geography;
            float reach = 31;
            bool district = false;
            if (geo != null)
            {
                float outside = geo.DistanceKm((camera.transform.position + world.OriginOffsetMetres) * .001f);
                float f = Mathf.Clamp01(outside / 20);
                district = outside < 32;
                reach = Mathf.Lerp(Mathf.Max(31, geo.farReachKm), 31, f * f * (3 - 2 * f));
            }
            bool farTier = district && reach > 31.5f;
            if (farTier && view.ultra == null) view.ultra = new Grid(128, .95f);
            using var profileScope = new ProfilingScope(cmd, gpu);
            bool reset = view.profile != p || view.version != p.version || view.seed != p.seed ||
                view.bounds != bounds || view.connectedFronts != p.connectedFronts;
            if (reset || view.near.NeedsUpdate(eye) || view.far.NeedsUpdate(eye) || (farTier && view.ultra.NeedsUpdate(eye)))
            {
                using var fillScope = new ProfilingScope(cmd, fill);
                p.BindWeather(cmd, compute);
                cmd.SetComputeTextureParam(compute, kernel, "_Brush", brush);
                view.near.Update(cmd, compute, kernel, eye, reset);
                view.far.Update(cmd, compute, kernel, eye, reset);
                if (farTier) view.ultra.Update(cmd, compute, kernel, eye, reset);
                else if (reset) view.ultra?.Invalidate();
                view.profile = p;
                view.version = p.version;
                view.seed = p.seed;
                view.bounds = bounds;
                view.connectedFronts = p.connectedFronts;
            }

            block.Clear();
            block.SetVector("_LatticeShift", Vector4.zero);
            bool fixedGeography = district && BakeGeography(cmd, geo);
            var march = TraceMaterial(world, camera.transform.position, fixedGeography);
            if (fixedGeography)
            {
                block.SetTexture("_Geography", geography);
                block.SetVector("_GeoBoxMin", geo.minKm);
                block.SetVector("_GeoBoxInv", geo.InverseExtent);
                // Weather km plus the wind travelled gives fixed world km.
                block.SetVector("_GeoShift", world.WindOffset * .001f);
                block.SetFloat("_FarReach", farTier ? reach : 31);
                block.SetFloat("_FarCeiling", geo.farCeilingKm);
                block.SetTexture("_UltraField", farTier ? view.ultra.texture : view.far.texture);
            }
            Vector3 sun = Vector3.Slerp(a.SunDirection, b.SunDirection, blend);
            p.BindVapour(block, world.WindOffset);
            block.SetVector("_ColumnEye", eye);
            block.SetVector("_ColumnWind", view.Motion(world));
            block.SetVector("_GridKm", new Vector4(view.near.WidthKm, view.far.WidthKm, farTier ? view.ultra.WidthKm : view.far.WidthKm, 0));
            block.SetVector("_BoundsKm", bounds);
            block.SetVector("_OutputSize", new Vector4(w, h, 1f / w, 1f / h));
            block.SetVector("_MarchSize", new Vector4(tw, th, 1f / tw, 1f / th));
            block.SetVector("_TraceTexel", new Vector4(1f / view.trace.width, 1f / view.trace.height, 0, 0));
            block.SetVector("_ViewForward", camera.transform.forward);
            block.SetTexture("_NearField", view.near.texture);
            block.SetTexture("_FarField", view.far.texture);
            block.SetTexture("_Brush", brush);
            block.SetInt("_Technique", (int)p.technique);
            block.SetTexture("_RampA", a.lut);
            block.SetTexture("_RampB", b.lut);
            block.SetFloat("_ThemeBlend", blend);
            block.SetFloat("_Dusk", 1 - Mathf.Abs(world.TimeOfDay - 1));
            block.SetVector("_SunDirCloud", sun);
            block.SetVector("_SkyTop", Color.Lerp(a.skyTop, b.skyTop, blend));
            block.SetVector("_SkyMid", Color.Lerp(a.skyMid, b.skyMid, blend));
            block.SetVector("_SkyHorizon", Color.Lerp(a.skyHorizon, b.skyHorizon, blend));
            block.SetVector("_SkySun", Color.Lerp(a.skySun, b.skySun, blend));
            // Game quality under HDRP TAA traces one phase of the lattice per frame
            // and rebuilds the rest from history. A restart traces the full lattice.
            bool temporal = UsesInterleave(ctx.hdCamera, p), interleave = false;
            if (temporal)
            {
                var next = new TraceKey
                {
                    profile = p, geography = fixedGeography ? geo : null, variant = march, bounds = bounds,
                    size = new Vector4(w, h, tw, th), version = p.version, seed = p.seed,
                    geographyVersion = fixedGeography ? geo.version : 0, fronts = p.connectedFronts,
                    nearVapour = p.nearVapour, technique = p.technique
                };
                interleave = view.Continue(next, eye, camera.transform.position + world.OriginOffsetMetres,
                    ctx.hdCamera, sun, block);
            }
            else view.ReleaseTemporal();
            using (new ProfilingScope(cmd, trace))
            {
                if (interleave)
                {
                    BindCloudTargets(cmd, view.compact, view.frontCompact);
                    int step = view.Stride;
                    cmd.SetViewport(new Rect(0, 0, (tw + step - 1) / step, (th + view.Rows - 1) / view.Rows));
                    CoreUtils.DrawFullScreen(cmd, march, block, view.front != null ? 9 : step == 2 ? 7 : 5);
                }
                else
                {
                    cmd.SetRenderTarget(view.trace);
                    cmd.SetViewport(new Rect(0, 0, tw, th));
                    CoreUtils.DrawFullScreen(cmd, march, block, reference ? 3 : 0);
                }
            }
            if (interleave)
            {
                using (new ProfilingScope(cmd, resolve))
                {
                    block.SetTexture("_Compact", view.compact);
                    block.SetTexture("_History", view.trace);
                    if (view.front != null)
                    {
                        block.SetTexture("_FrontCompact", view.frontCompact);
                        block.SetTexture("_FrontHistory", view.front);
                    }
                    BindCloudTargets(cmd, view.history, view.frontWrite);
                    cmd.SetViewport(new Rect(0, 0, tw, th));
                    CoreUtils.DrawFullScreen(cmd, march, block, view.front != null ? 10 : view.Stride == 2 ? 8 : 6);
                }
                view.Swap();
            }
            if (temporal) view.Resolved();
            block.SetTexture("_ColumnTrace", view.trace);
            // Fast only: the front interval this frame's resolve just wrote on the same
            // lattice (Swap made it view.front). Classic, Balanced and a restart, whose
            // full trace has no intervals, leave the composite on the single range.
            bool layered = interleave && view.front != null;
            block.SetTexture("_ColumnFront", layered ? view.front : view.trace);
            block.SetFloat("_FrontLayer", layered ? 1 : 0);
            var motion = ctx.cameraMotionVectorsBuffer;
            var color = ctx.cameraColorBuffer;
            bool writeMotion = motion != null && ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.MotionVectors);
            // Share depth-aware upsampling and ray reconstruction across both outputs.
            var depth = ctx.cameraDepthBuffer;
            if (writeMotion && SystemInfo.supportsSeparatedRenderTargetsBlend && SystemInfo.supportedRenderTargetCount >= 2 &&
                color.rt && motion.rt && depth != null && depth.rt && color.rt.width == motion.rt.width &&
                color.rt.height == motion.rt.height && color.rt.antiAliasing == motion.rt.antiAliasing &&
                color.rt.width == depth.rt.width && color.rt.height == depth.rt.height &&
                color.rt.antiAliasing == depth.rt.antiAliasing)
            {
                targets[0] = color.nameID;
                targets[1] = motion.nameID;
                // A null depth attachment can clip MRT writes to the editor backbuffer.
                // Scene depth is read from the separate HDRP depth pyramid.
                CoreUtils.SetRenderTarget(cmd, targets, depth);
                CoreUtils.DrawFullScreen(cmd, material, block, 4);
                CoreUtils.SetRenderTarget(cmd, color);
                return true;
            }
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            CoreUtils.DrawFullScreen(cmd, material, block, 1);
            if (writeMotion)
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
            for (int i = 1; i < variants.Length; i++) CoreUtils.Destroy(variants[i]);
            CoreUtils.Destroy(geography);
            gpu.Dispose();
            fill.Dispose();
            trace.Dispose();
            resolve.Dispose();
        }
    }
}
