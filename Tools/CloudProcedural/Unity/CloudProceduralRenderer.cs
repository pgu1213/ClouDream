using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Profiling;

namespace CloudTransferStudy.Procedural
{
    [ExecuteAlways]
    public sealed class CloudProceduralRenderer : CloudViewRenderer
    {
        public CloudDistributionFormationProfile Profile;
        public CloudEnvironmentSource Environment;
        public CloudTransferAsset[] Sources;
        public ComputeShader Integrator;
        public Shader DisplayShader;
        public Texture2D Brush;
        public int RuntimeSeed = -1;
        public float BrushWorldSize = 13;
        public float MicroNormalStrength = .13f;
        public float AerialDensity = .00032f;
        public float DensityMultiplier = 1;

        public CloudFormationData Formation { get; private set; }
        public int MaximumBinCount;
        public int GenerationCount;
        public int CacheBuildCount;
        public int LastRaySteps;
        public Vector3 RegionCenter;
        public bool UseDistanceLod;
        public float LodStart = 8000;
        public float VisibilityStep = 12;
        public float SkyEnvironmentBlend;
        public int CacheVerticalResolution = 64;
        public bool EnableTemporalReprojection;
        public bool StableMotionSampling = true;
        [Range(.2f, 1f)] public float SourceStepFraction = .75f;
        public bool SuspendStreaming;
        [Range(0, 1)] public float WorldDetailStrength;

        private static readonly CustomSampler TraceSampler = CustomSampler.Create("CloudSky.TraceGpu", true);
        private static readonly CustomSampler CacheSampler = CustomSampler.Create("CloudSky.CacheGpu", true);
        private static readonly CustomSampler CompositeSampler = CustomSampler.Create("CloudSky.CompositeGpu", true);

        [StructLayout(LayoutKind.Sequential)]
        private struct BinHeader
        {
            public uint Offset;
            public uint Count;
        }

        // GPU stride32: conservative world bounds include source warp and world-billow padding.
        [StructLayout(LayoutKind.Sequential)]
        private struct RayBounds
        {
            public Vector4 Minimum;
            public Vector4 Maximum;
        }

        private ComputeBuffer nodes;
        private ComputeBuffer headers;
        private ComputeBuffer indices;
        private ComputeBuffer rayBounds;
        private ComputeBuffer cameraMedium;
        private Vector3Int binDimensions;
        private Vector3 binSize;
        private Vector3 binMinimum;
        private RenderTexture coarseDensity;
        private RenderTexture visibility;
        private RenderTexture moments;
        private RenderTexture depths;
        private RenderTexture pixelHistory;
        private RenderTexture currentMoments;
        private RenderTexture currentDepths;
        private RenderTexture reprojectionMoments;
        private RenderTexture reprojectionDepth;
        private RenderTexture sceneCopy;
        private Material display;
        private MaterialPropertyBlock properties;
        private Matrix4x4 previousCamera;
        private Vector3 previousPosition;
        private Vector3 previousJitter;
        private int previousHash;
        private int previousSun = -1;
        private bool cacheDirty = true;
        private bool wasMoving;

        /// <summary>Provide environment budgets while preserving every earlier finite-study quality preset.</summary>
        public override void SetQuality(int quality)
        {
            base.SetQuality(quality);
            if (Profile == null || Profile.StreamingQuantum <= 0) { return; }
            // Stable moving rays avoid global stochastic shake; single-depth history remains an explicit opt-in experiment.
            EnableTemporalReprojection = false;
            if (quality == 0)
            {
                ResolutionScale = .4f;
                MovingSteps = 96;
                StillSteps = 192;
            }
            else if (quality == 2)
            {
                ResolutionScale = .75f;
                MovingSteps = 192;
                StillSteps = 384;
                TargetSamples = 48;
            }
            else
            {
                ResolutionScale = .55f;
                MovingSteps = 128;
                StillSteps = 256;
            }
        }

        /// <summary>Expose generated contributors while sharing the established flight/capture controller.</summary>
        public override int InstanceCount
        {
            get
            {
                if (Formation == null) { return 0; }
                return Formation.Nodes.Length;
            }
        }

        /// <summary>Show the generation controls that affect the visible world, rather than renderer implementation details.</summary>
        public override string StatusLabel
        {
            get
            {
                if (Profile == null || Formation == null) { return "PROCEDURAL CLOUDS / preparing"; }
                if (Profile.StreamingQuantum > 0)
                {
                    return "SKY ENVIRONMENT / altitude " + (transform.position.y / 1000).ToString("0.00")
                        + " km / position " + (transform.position.x / 1000).ToString("0.0") + ", "
                        + (transform.position.z / 1000).ToString("0.0") + " km";
                }
                return "PROCEDURAL CLOUDS / seed " + Formation.Seed + " / coverage " + Profile.Coverage.ToString("0.00")
                    + " / size " + Profile.SizeMultiplier.ToString("0.00") + "x / " + InstanceCount + " lobes";
            }
        }

        /// <summary>Expose ordinary environment navigation instead of requiring the map overlay to discover controls.</summary>
        public override string ExtraControlHint
        {
            get
            {
                if (Profile != null && Profile.StreamingQuantum > 0)
                {
                    return "\nP cruise on/off   M distribution   N new sky seed   F4 above";
                }
                return string.Empty;
            }
        }

        /// <summary>Combine only real generation controls; no camera position affects the distribution.</summary>
        private int FormationHash()
        {
            unchecked
            {
                int hash = JsonUtility.ToJson(Profile).GetHashCode();
                hash = hash * 397 ^ RuntimeSeed;
                hash = hash * 397 ^ DensityMultiplier.GetHashCode();
                hash = hash * 397 ^ WorldDetailStrength.GetHashCode();
                hash = hash * 397 ^ CacheVerticalResolution;
                hash = hash * 397 ^ Environment.Evaluate(Vector3.zero).CoverageMultiplier.GetHashCode();
                hash = hash * 397 ^ Environment.Evaluate(Vector3.zero).DensityMultiplier.GetHashCode();
                return hash;
            }
        }

        /// <summary>Regenerate after user input/profile edits and retain the common ordinary-frame capture loop.</summary>
        protected override void Update()
        {
            base.Update();
            if (Profile != null && Profile.StreamingQuantum > 0 && !SuspendStreaming)
            {
                float quantum = Profile.StreamingQuantum;
                Vector3 center = new Vector3(Mathf.Floor(transform.position.x / quantum) * quantum,
                    0, Mathf.Floor(transform.position.z / quantum) * quantum);
                if (center != RegionCenter)
                {
                    RegionCenter = center;
                    previousHash = int.MinValue;
                }
            }
            if (Profile != null && Environment != null && Sources != null && Sources.Length == 3)
            {
                int hash = FormationHash();
                if (Formation == null || hash != previousHash)
                {
                    Rebuild();
                }
            }
        }

        /// <summary>Release transient targets while keeping original density, normal and brush assets intact.</summary>
        private static void Release(RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                DestroyImmediate(texture);
            }
        }

        /// <summary>Dispose owned CPU/GPU caches when changing scenes or regenerating the distribution.</summary>
        private void OnDisable()
        {
            ReleaseBuffers();
            Release(moments);
            Release(depths);
            Release(pixelHistory);
            Release(currentMoments);
            Release(currentDepths);
            Release(reprojectionMoments);
            Release(reprojectionDepth);
            Release(sceneCopy);
            moments = null;
            depths = null;
            pixelHistory = null;
            currentMoments = null;
            currentDepths = null;
            reprojectionMoments = null;
            reprojectionDepth = null;
            sceneCopy = null;
            CoreUtils.Destroy(display);
            display = null;
        }

        /// <summary>Discard only geometry-dependent buffers and broad shadow caches.</summary>
        private void ReleaseBuffers()
        {
            if (nodes != null)
            {
                nodes.Release();
                nodes = null;
            }
            if (headers != null)
            {
                headers.Release();
                headers = null;
            }
            if (indices != null)
            {
                indices.Release();
                indices = null;
            }
            if (rayBounds != null)
            {
                rayBounds.Release();
                rayBounds = null;
            }
            if (cameraMedium != null)
            {
                cameraMedium.Release();
                cameraMedium = null;
            }
            Release(coarseDensity);
            Release(visibility);
            coarseDensity = null;
            visibility = null;
            if (Formation != null && Formation.OwnsMap) { DestroyImmediate(Formation.Map); }
            Formation = null;
        }

        /// <summary>Retain bounded buffer capacity across streamed regions; valid entries are defined by current headers rather than unused capacity.</summary>
        private static void EnsureBuffer(ref ComputeBuffer buffer, int count, int stride)
        {
            int capacity = Mathf.NextPowerOfTwo(Mathf.Max(1, count));
            if (buffer != null && buffer.count >= capacity) { return; }
            if (buffer != null) { buffer.Release(); }
            buffer = new ComputeBuffer(capacity, stride);
        }

        /// <summary>Generate the same seed/map in any view, and index every contributor without a silent per-cell cap.</summary>
        public void Rebuild()
        {
            if (Profile == null || Environment == null || Sources == null || Sources.Length != 3) { return; }
            if (Formation != null && Formation.OwnsMap) { DestroyImmediate(Formation.Map); }
            Formation = null;
            CloudDistributionFormationProfile working = Instantiate(Profile);
            if (RuntimeSeed >= 0) { working.Seed = RuntimeSeed; }
            Formation = working.GenerateRegion(Sources, Environment, RegionCenter);
            DestroyImmediate(working);
            float requestedCell = Mathf.Max(80, Profile.CellSpacing);
            // Anchor bin faces in absolute world space so streaming cannot change integration segment boundaries.
            Vector3 minimum = Formation.Bounds.min;
            binMinimum = new Vector3(Mathf.Floor(minimum.x / requestedCell), Mathf.Floor(minimum.y / requestedCell),
                Mathf.Floor(minimum.z / requestedCell)) * requestedCell;
            Vector3 extent = Formation.Bounds.max - binMinimum;
            binDimensions = new Vector3Int(Mathf.CeilToInt(extent.x / requestedCell),
                Mathf.CeilToInt(extent.y / requestedCell), Mathf.CeilToInt(extent.z / requestedCell));
            binSize = Vector3.one * requestedCell;
            int count = binDimensions.x * binDimensions.y * binDimensions.z;
            List<uint>[] bins = new List<uint>[count];
            for (int node = 0; node < Formation.Nodes.Length; node++)
            {
                Bounds bounds = Formation.NodeBounds[node];
                Vector3Int lower = Bin(bounds.min);
                Vector3Int upper = Bin(bounds.max);
                for (int z = lower.z; z <= upper.z; z++)
                {
                    for (int y = lower.y; y <= upper.y; y++)
                    {
                        for (int x = lower.x; x <= upper.x; x++)
                        {
                            int bin = x + binDimensions.x * (y + binDimensions.y * z);
                            if (bins[bin] == null) { bins[bin] = new List<uint>(); }
                            bins[bin].Add((uint)node);
                        }
                    }
                }
            }
            BinHeader[] layout = new BinHeader[count];
            List<uint> all = new List<uint>();
            MaximumBinCount = 0;
            for (int index = 0; index < count; index++)
            {
                layout[index].Offset = (uint)all.Count;
                if (bins[index] != null)
                {
                    layout[index].Count = (uint)bins[index].Count;
                    all.AddRange(bins[index]);
                    MaximumBinCount = Mathf.Max(MaximumBinCount, bins[index].Count);
                }
            }
            EnsureBuffer(ref nodes, Formation.Nodes.Length, 32);
            EnsureBuffer(ref rayBounds, Formation.Nodes.Length, 32);
            RayBounds[] boundsData = new RayBounds[Mathf.Max(1, Formation.Nodes.Length)];
            for (int index = 0; index < Formation.Nodes.Length; index++)
            {
                boundsData[index].Minimum = Formation.NodeBounds[index].min;
                boundsData[index].Maximum = Formation.NodeBounds[index].max;
            }
            rayBounds.SetData(boundsData);
            EnsureBuffer(ref cameraMedium, 1, 8);
            if (Formation.Nodes.Length > 0) { nodes.SetData(Formation.Nodes); }
            else { nodes.SetData(new CloudWorldNode[1]); }
            EnsureBuffer(ref headers, count, 8);
            headers.SetData(layout);
            EnsureBuffer(ref indices, all.Count, 4);
            if (all.Count > 0) { indices.SetData(all.ToArray()); }
            else { indices.SetData(new uint[1]); }
            previousHash = FormationHash();
            cacheDirty = true;
            SampleCount = 0;
            GenerationCount++;
        }

        /// <summary>Find a clamped cell for CPU index construction; shader lookup uses the same XYZ order.</summary>
        private Vector3Int Bin(Vector3 world)
        {
            Vector3 value = world - binMinimum;
            return new Vector3Int(Mathf.Clamp(Mathf.FloorToInt(value.x / binSize.x), 0, binDimensions.x - 1),
                Mathf.Clamp(Mathf.FloorToInt(value.y / binSize.y), 0, binDimensions.y - 1),
                Mathf.Clamp(Mathf.FloorToInt(value.z / binSize.z), 0, binDimensions.z - 1));
        }

        /// <summary>Allocate a linear UAV for aggregate density/visibility or optical integration.</summary>
        private static RenderTexture Target(int width, int height, RenderTextureFormat format, int depth)
        {
            RenderTexture texture = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            texture.enableRandomWrite = true;
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            if (depth > 1)
            {
                texture.dimension = TextureDimension.Tex3D;
                texture.volumeDepth = depth;
            }
            texture.Create();
            return texture;
        }

        /// <summary>Bind shared fields and spatial lookup consistently for cache and normal camera ray integration.</summary>
        private void Bind(CommandBuffer commands, int kernel)
        {
            commands.SetComputeBufferParam(Integrator, kernel, "_Nodes", nodes);
            commands.SetComputeBufferParam(Integrator, kernel, "_BinHeaders", headers);
            commands.SetComputeBufferParam(Integrator, kernel, "_BinIndices", indices);
            commands.SetComputeBufferParam(Integrator, kernel, "_RayBounds", rayBounds);
            commands.SetComputeVectorParam(Integrator, "_WorldMinimum", Formation.Bounds.min);
            commands.SetComputeVectorParam(Integrator, "_WorldMaximum", Formation.Bounds.max);
            commands.SetComputeVectorParam(Integrator, "_BinSize", binSize);
            commands.SetComputeVectorParam(Integrator, "_BinMinimum", binMinimum);
            commands.SetComputeIntParams(Integrator, "_BinDimensions", binDimensions.x, binDimensions.y, binDimensions.z);
            commands.SetComputeIntParam(Integrator, "_SunIndex", SunIndex);
            int cacheHeight = Mathf.Clamp((CacheVerticalResolution + 7) / 8 * 8, 8, 256);
            commands.SetComputeIntParams(Integrator, "_CacheDimensions", 128, cacheHeight, 128);
            Vector3 canonical = Sources[2].Sunlight[SunIndex];
            commands.SetComputeVectorParam(Integrator, "_SunDirection", new Vector3(canonical.x, canonical.z, canonical.y).normalized);
            commands.SetComputeFloatParam(Integrator, "_DensityMultiplier", DensityMultiplier);
            commands.SetComputeFloatParam(Integrator, "_ShapeVariation", Profile.ShapeVariation);
            commands.SetComputeFloatParam(Integrator, "_WorldDetailStrength", Mathf.Clamp01(WorldDetailStrength));
            commands.SetComputeFloatParam(Integrator, "_VisibilityStep", VisibilityStep);
            commands.SetComputeFloatParam(Integrator, "_SourceStepFraction", Mathf.Clamp(SourceStepFraction, .2f, 1));
            for (int index = 0; index < 3; index++)
            {
                CloudTransferAsset asset = Sources[index];
                string suffix = index.ToString();
                commands.SetComputeVectorParam(Integrator, "_SourceMinimum" + suffix, asset.Minimum);
                commands.SetComputeVectorParam(Integrator, "_SourceMaximum" + suffix, asset.Maximum);
                commands.SetComputeIntParam(Integrator, "_UnsignedNormals" + suffix, Convert.ToInt32(asset.UnsignedNormals));
                Vector3 sourceSize = asset.Maximum - asset.Minimum;
                float pitch = Mathf.Min(sourceSize.x / asset.FineDensity.width,
                    Mathf.Min(sourceSize.y / asset.FineDensity.height, sourceSize.z / asset.FineDensity.depth));
                commands.SetComputeFloatParam(Integrator, "_SourcePitch" + suffix, pitch);
                Texture3D emptyDistance = asset.EmptySpaceDistanceSquared;
                // A swapped volume or changed canonical extent invalidates its precomputed distance field.
                if (asset.EmptyDistanceFineSource != asset.FineDensity || asset.EmptyDistanceProxySource != asset.ProxyDensity
                    || asset.EmptyDistanceMinimum != asset.Minimum || asset.EmptyDistanceMaximum != asset.Maximum)
                {
                    emptyDistance = null;
                }
                commands.SetComputeIntParam(Integrator, "_HasEmptyDistance" + suffix, Convert.ToInt32(emptyDistance != null));
                if (emptyDistance == null)
                {
                    emptyDistance = asset.FineDensity;
                }
                commands.SetComputeTextureParam(Integrator, kernel, "_EmptyDistance" + suffix, emptyDistance);
                commands.SetComputeIntParam(Integrator, "_DistanceSize" + suffix, emptyDistance.width);
                commands.SetComputeTextureParam(Integrator, kernel, "_Fine" + suffix, asset.FineDensity);
                commands.SetComputeTextureParam(Integrator, kernel, "_Proxy" + suffix, asset.ProxyDensity);
                commands.SetComputeTextureParam(Integrator, kernel, "_BaseNormal" + suffix, asset.BaseNormal);
                commands.SetComputeTextureParam(Integrator, kernel, "_PaintNormal" + suffix, asset.PaintNormal);
                commands.SetComputeTextureParam(Integrator, kernel, "_BaseVisibility" + suffix, asset.BaseVisibility);
                commands.SetComputeTextureParam(Integrator, kernel, "_PaintVisibility" + suffix, asset.PaintVisibility);
            }
        }

        /// <summary>Generate combined low-frequency extinction and directional group occlusion after distribution changes.</summary>
        private void Bake(CommandBuffer commands)
        {
            commands.BeginSample(CacheSampler);
            int cacheHeight = Mathf.Clamp((CacheVerticalResolution + 7) / 8 * 8, 8, 256);
            if (coarseDensity != null && coarseDensity.height != cacheHeight)
            {
                Release(coarseDensity);
                Release(visibility);
                coarseDensity = null;
                visibility = null;
            }
            if (coarseDensity == null) { coarseDensity = Target(128, cacheHeight, RenderTextureFormat.RHalf, 128); }
            if (visibility == null) { visibility = Target(128, cacheHeight, RenderTextureFormat.RHalf, 128); }
            int densityKernel = Integrator.FindKernel("BakeDensity");
            Bind(commands, densityKernel);
            commands.SetComputeTextureParam(Integrator, densityKernel, "_DensityCacheWrite", coarseDensity);
            commands.DispatchCompute(Integrator, densityKernel, 16, cacheHeight / 8, 16);
            int lightKernel = Integrator.FindKernel("BakeVisibility");
            Bind(commands, lightKernel);
            commands.SetComputeTextureParam(Integrator, lightKernel, "_DensityCache", coarseDensity);
            commands.SetComputeTextureParam(Integrator, lightKernel, "_VisibilityWrite", visibility);
            commands.DispatchCompute(Integrator, lightKernel, 16, cacheHeight / 8, 16);
            commands.EndSample(CacheSampler);
            cacheDirty = false;
            previousSun = SunIndex;
            CacheBuildCount++;
        }

        /// <summary>Use low-discrepancy sampling without retaining screen-space history from a different camera pose.</summary>
        private static float Halton(int index, int basis)
        {
            float value = 0;
            float fraction = 1;
            while (index > 0)
            {
                fraction /= basis;
                value += fraction * (index % basis);
                index /= basis;
            }
            return value;
        }

        /// <summary>Render all overlapping contributions through one physical camera-ray extinction budget.</summary>
        public void Render(CustomPassContext context)
        {
            Camera camera = context.hdCamera.camera;
            if (camera != GetComponent<Camera>() || camera.cameraType != CameraType.Game || Formation == null || Integrator == null) { return; }
            RenderFrames++;
            int outputWidth = context.hdCamera.actualWidth;
            int outputHeight = context.hdCamera.actualHeight;
            int width = Mathf.Max(32, Mathf.RoundToInt(outputWidth * ResolutionScale));
            int height = Mathf.Max(32, Mathf.RoundToInt(outputHeight * ResolutionScale));
            bool resized = moments == null || moments.width != width || moments.height != height;
            if (resized)
            {
                Release(moments);
                Release(depths);
                Release(pixelHistory);
                Release(currentMoments);
                Release(currentDepths);
                Release(reprojectionMoments);
                Release(reprojectionDepth);
                moments = Target(width, height, RenderTextureFormat.ARGBFloat, 1);
                depths = Target(width, height, RenderTextureFormat.RFloat, 1);
                pixelHistory = Target(width, height, RenderTextureFormat.RGFloat, 1);
                currentMoments = Target(width, height, RenderTextureFormat.ARGBFloat, 1);
                currentDepths = Target(width, height, RenderTextureFormat.RFloat, 1);
                reprojectionMoments = Target(width, height, RenderTextureFormat.ARGBFloat, 1);
                reprojectionDepth = Target(width, height, RenderTextureFormat.RFloat, 1);
            }
            if (sceneCopy == null || sceneCopy.width != outputWidth || sceneCopy.height != outputHeight)
            {
                Release(sceneCopy);
                sceneCopy = Target(outputWidth, outputHeight, RenderTextureFormat.ARGBHalf, 1);
            }
            Matrix4x4 current = camera.projectionMatrix * camera.worldToCameraMatrix;
            CameraMoving = current != previousCamera;
            bool canReproject = EnableTemporalReprojection && CameraMoving && !resized && !cacheDirty
                && previousSun == SunIndex && previousCamera != Matrix4x4.zero
                && Vector3.Distance(camera.transform.position, previousPosition) < 800;
            Matrix4x4 historyMatrix = previousCamera;
            Vector3 historyPosition = previousPosition;
            Vector3 historyJitter = previousJitter;
            if (CameraMoving || wasMoving || resized || cacheDirty || previousSun != SunIndex) { SampleCount = 0; }
            wasMoving = CameraMoving;
            previousCamera = current;
            previousPosition = camera.transform.position;
            CommandBuffer commands = context.cmd;
            if (cacheDirty || previousSun != SunIndex) { Bake(commands); }
            if (canReproject)
            {
                commands.CopyTexture(moments, reprojectionMoments);
                commands.CopyTexture(depths, reprojectionDepth);
            }
            // Every frame checks depth changes; completed pixels return before ray integration, including in mixed dynamic scenes.
            {
                commands.BeginSample(TraceSampler);
                int cameraKernel = Integrator.FindKernel("ProbeCamera");
                Bind(commands, cameraKernel);
                commands.SetComputeVectorParam(Integrator, "_CameraPosition", camera.transform.position);
                commands.SetComputeBufferParam(Integrator, cameraKernel, "_CameraMedium", cameraMedium);
                commands.DispatchCompute(Integrator, cameraKernel, 1, 1, 1);
                int kernel = Integrator.FindKernel("RenderWorld");
                Bind(commands, kernel);
                commands.SetComputeTextureParam(Integrator, kernel, "_DensityCache", coarseDensity);
                commands.SetComputeTextureParam(Integrator, kernel, "_Visibility", visibility);
                commands.SetComputeBufferParam(Integrator, kernel, "_CameraMedium", cameraMedium);
                commands.SetComputeIntParam(Integrator, "_EnableCoreFog", Convert.ToInt32(Profile.StreamingQuantum > 0));
                commands.SetComputeTextureParam(Integrator, kernel, "_Moments", moments);
                commands.SetComputeTextureParam(Integrator, kernel, "_DepthMoments", depths);
                commands.SetComputeTextureParam(Integrator, kernel, "_PixelHistory", pixelHistory);
                commands.SetComputeTextureParam(Integrator, kernel, "_CurrentMoments", currentMoments);
                commands.SetComputeTextureParam(Integrator, kernel, "_CurrentDepths", currentDepths);
                commands.SetComputeTextureParam(Integrator, kernel, "_ReprojectHistory", reprojectionMoments);
                commands.SetComputeTextureParam(Integrator, kernel, "_ReprojectDepth", reprojectionDepth);
                commands.SetComputeMatrixParam(Integrator, "_PreviousViewProjection", historyMatrix);
                commands.SetComputeVectorParam(Integrator, "_PreviousCameraPosition", historyPosition);
                commands.SetComputeVectorParam(Integrator, "_PreviousJitter", historyJitter);
                commands.SetComputeIntParam(Integrator, "_CanReproject", Convert.ToInt32(canReproject));
                commands.SetComputeTextureParam(Integrator, kernel, "_OpaqueDepth", context.cameraDepthBuffer);
                commands.SetComputeTextureParam(Integrator, kernel, "_Brush", Brush);
                commands.SetComputeIntParams(Integrator, "_Resolution", width, height);
                commands.SetComputeIntParams(Integrator, "_OutputResolution", outputWidth, outputHeight);
                commands.SetComputeVectorParam(Integrator, "_CameraPosition", camera.transform.position);
                commands.SetComputeVectorParam(Integrator, "_CameraForward", camera.transform.forward);
                commands.SetComputeVectorParam(Integrator, "_CameraRight", camera.transform.right);
                commands.SetComputeVectorParam(Integrator, "_CameraUp", camera.transform.up);
                float tangent = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
                commands.SetComputeVectorParam(Integrator, "_PerspectiveTan", new Vector4(tangent * width / height, tangent, 0, 0));
                commands.SetComputeVectorParam(Integrator, "_ClipPlanes", new Vector4(camera.nearClipPlane, camera.farClipPlane, 0, 0));
                commands.SetComputeIntParam(Integrator, "_ReversedZ", Convert.ToInt32(SystemInfo.usesReversedZBuffer));
                LastRaySteps = StillSteps;
                if (CameraMoving) { LastRaySteps = MovingSteps; }
                commands.SetComputeIntParam(Integrator, "_RaySteps", LastRaySteps);
                commands.SetComputeIntParam(Integrator, "_SampleIndex", SampleCount);
                commands.SetComputeIntParam(Integrator, "_TargetSamples", TargetSamples);
                commands.SetComputeIntParam(Integrator, "_UseDistanceLod", Convert.ToInt32(UseDistanceLod));
                commands.SetComputeFloatParam(Integrator, "_LodStart", LodStart);
                commands.SetComputeFloatParam(Integrator, "_TraceLimit", Profile.TraceDistance);
                int sample = RenderFrames % 1024 + 1;
                if (!CameraMoving && Profile.StreamingQuantum > 0)
                {
                    sample = SampleCount + 1;
                }
                Vector3 jitter = new Vector3(Halton(sample, 2), Halton(sample, 3), Halton(sample, 5));
                // Moving rays use fixed subpixel/segment centers instead of globally shaking the image every frame.
                if (StableMotionSampling && (CameraMoving || SampleCount == 0))
                {
                    jitter = Vector3.one * .5f;
                }
                previousJitter = jitter;
                commands.SetComputeVectorParam(Integrator, "_Jitter", jitter);
                commands.SetComputeFloatParam(Integrator, "_BrushSize", BrushWorldSize);
                commands.SetComputeFloatParam(Integrator, "_MicroNormalStrength", MicroNormalStrength);
                commands.DispatchCompute(Integrator, kernel, (width + 7) / 8, (height + 7) / 8, 1);
                // A separate dispatch observes completed current-frame neighbors, avoiding cross-thread UAV races.
                int resolve = Integrator.FindKernel("ResolveWorld");
                commands.SetComputeTextureParam(Integrator, resolve, "_CurrentMoments", currentMoments);
                commands.SetComputeTextureParam(Integrator, resolve, "_CurrentDepths", currentDepths);
                commands.SetComputeTextureParam(Integrator, resolve, "_Moments", moments);
                commands.SetComputeTextureParam(Integrator, resolve, "_DepthMoments", depths);
                commands.SetComputeTextureParam(Integrator, resolve, "_PixelHistory", pixelHistory);
                commands.SetComputeTextureParam(Integrator, resolve, "_OpaqueDepth", context.cameraDepthBuffer);
                commands.SetComputeTextureParam(Integrator, resolve, "_ReprojectHistory", reprojectionMoments);
                commands.SetComputeTextureParam(Integrator, resolve, "_ReprojectDepth", reprojectionDepth);
                commands.DispatchCompute(Integrator, resolve, (width + 7) / 8, (height + 7) / 8, 1);
                commands.EndSample(TraceSampler);
                SampleCount = Mathf.Min(SampleCount + 1, TargetSamples);
            }
            if (display == null) { display = CoreUtils.CreateEngineMaterial(DisplayShader); }
            if (properties == null) { properties = new MaterialPropertyBlock(); }
            int copyKernel = Integrator.FindKernel("CopyScene");
            commands.BeginSample(CompositeSampler);
            commands.SetComputeIntParams(Integrator, "_OutputResolution", outputWidth, outputHeight);
            commands.SetComputeTextureParam(Integrator, copyKernel, "_SceneColorInput", context.cameraColorBuffer);
            commands.SetComputeTextureParam(Integrator, copyKernel, "_SceneCopy", sceneCopy);
            commands.DispatchCompute(Integrator, copyKernel, (outputWidth + 7) / 8, (outputHeight + 7) / 8, 1);
            commands.SetRenderTarget(context.cameraColorBuffer);
            commands.SetViewport(new Rect(0, 0, outputWidth, outputHeight));
            properties.Clear();
            properties.SetTexture("_CloudMoments", moments);
            properties.SetTexture("_CloudDepthMoments", depths);
            properties.SetTexture("_SceneColor", sceneCopy);
            properties.SetTexture("_SceneDepth", context.cameraDepthBuffer.rt);
            properties.SetVector("_OutputSize", new Vector4(outputWidth, outputHeight, 0, 0));
            properties.SetFloat("_AerialDensity", AerialDensity);
            properties.SetFloat("_SkyEnvironmentBlend", SkyEnvironmentBlend);
            Vector3 sourceSun = Sources[2].Sunlight[SunIndex];
            properties.SetVector("_SunDirection", new Vector3(sourceSun.x, sourceSun.z, sourceSun.y));
            properties.SetInt("_ReversedZ", Convert.ToInt32(SystemInfo.usesReversedZBuffer));
            properties.SetVector("_SkyForward", camera.transform.forward);
            properties.SetVector("_SkyRight", camera.transform.right);
            properties.SetVector("_SkyUp", camera.transform.up);
            float skyTangent = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            properties.SetVector("_SkyTan", new Vector4(skyTangent * outputWidth / outputHeight, skyTangent, 0, 0));
            CoreUtils.DrawFullScreen(commands, display, properties);
            commands.EndSample(CompositeSampler);
            VisibleCount = InstanceCount;
        }

        /// <summary>Derive near/side inspection points from generated extents, never from reference-specific cloud positions.</summary>
        public override bool TryGetViewPose(int view, out Vector3 position, out Vector3 target)
        {
            position = Vector3.zero;
            target = Vector3.zero;
            if (Formation == null || view == 0) { return false; }
            if (Profile.StreamingQuantum > 0 && view == 3)
            {
                target = new Vector3(transform.position.x, Profile.SeaAltitude + 2000, transform.position.z);
                position = new Vector3(target.x, Profile.SeaAltitude + 16000, target.z);
                return true;
            }
            if (Profile.StreamingQuantum > 0 && view == 2)
            {
                target = transform.position;
                position = target + new Vector3(Profile.TraceDistance * .4f, 4000, 0);
                return true;
            }
            if (view == 3)
            {
                target = Formation.Bounds.center;
                position = target + Vector3.up * Formation.Bounds.size.x * .65f;
            }
            else if (view == 1 && Formation.NodeBounds.Length > 0)
            {
                int selected = 0;
                for (int index = 1; index < Formation.NodeBounds.Length; index++)
                {
                    if (Profile.StreamingQuantum > 0)
                    {
                        Vector3 a = Formation.NodeBounds[index].center - transform.position;
                        Vector3 b = Formation.NodeBounds[selected].center - transform.position;
                        if (a.x * a.x + a.z * a.z < b.x * b.x + b.z * b.z) { selected = index; }
                    }
                    else if (Formation.NodeBounds[index].max.y > Formation.NodeBounds[selected].max.y)
                    {
                        selected = index;
                    }
                }
                Bounds box = Formation.NodeBounds[selected];
                target = box.center + Vector3.up * box.size.y * .12f;
                position = target + new Vector3(-box.size.x * .55f, box.size.y * .1f, -box.size.z * .75f);
            }
            else
            {
                target = Formation.Bounds.center;
                position = target + new Vector3(Formation.Bounds.size.x * .62f, Formation.Bounds.size.y * .65f, 0);
            }
            return true;
        }
    }

    [Serializable]
    public sealed class CloudProceduralPass : CustomPass
    {
        public CloudProceduralRenderer Renderer;

        /// <summary>Use the ordinary HDRP pass for world-ray rendering and opaque scene composition.</summary>
        protected override void Execute(CustomPassContext context)
        {
            if (Renderer != null) { Renderer.Render(context); }
        }
    }
}
