using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LayeredClouds
{
    [Serializable]
    public sealed class LayeredCloudPass : CustomPass
    {
        private sealed class CameraHistory : IDisposable
        {
            public readonly RenderTexture current;
            public readonly RenderTexture currentStationary;
            public readonly RenderTexture[] history;
            public readonly RenderTexture filtered;
            public readonly RenderTexture distant;
            public readonly RenderTexture[] distantHistory;
            public readonly RenderTexture[] refinement;
            public readonly ComputeBuffer edgeList, edgeCount, edgeDispatch;
            public int refinementIndex;
            public int edgeTraceBudget;
            public readonly int outputWidth, outputHeight;
            public Matrix4x4 previousProjection;
            public Vector3 previousPosition;
            public Quaternion previousRotation;
            public float previousFov;
            public float previousTimeOfDay = -1;
            public CloudPaletteProfile previousPaletteA, previousPaletteB;
            public int sequence;
            public int lastFrame;
            public bool wasStationary;

            public CameraHistory(int width, int height, int outputWidth, int outputHeight, bool refine)
            {
                this.outputWidth = outputWidth;
                this.outputHeight = outputHeight;
                current = Allocate((width + 1) / 2, (height + 1) / 2, "Layered clouds current phase");
                currentStationary = Allocate((width + StationaryStride - 1) / StationaryStride,
                    (height + StationaryStride - 1) / StationaryStride, "Layered clouds stationary phase");
                history = new[] { Allocate(width, height, "Layered clouds history A"),
                    Allocate(width, height, "Layered clouds history B") };
                filtered = Allocate(width, height, "Layered clouds filtered key");
                distant = Allocate(width, height, "Layered clouds distant sea");
                distantHistory = new[] { Allocate(width, height, "Layered clouds distant sea history A"),
                    Allocate(width, height, "Layered clouds distant sea history B") };
                if (refine)
                {
                    refinement = new[] { Allocate(outputWidth, outputHeight, "Layered cloud edges A", true),
                        Allocate(outputWidth, outputHeight, "Layered cloud edges B", true) };
                    int maxSites = ((outputWidth + 1) / 2) * ((outputHeight + 1) / 2);
                    edgeList = new ComputeBuffer(maxSites, 6 * sizeof(float), ComputeBufferType.Append);
                    edgeCount = new ComputeBuffer(1, sizeof(uint), ComputeBufferType.Raw);
                    edgeDispatch = new ComputeBuffer(3, sizeof(uint), ComputeBufferType.Raw | ComputeBufferType.IndirectArguments);
                }
            }

            private static RenderTexture Allocate(int width, int height, string name, bool randomWrite = false)
            {
                var texture = new RenderTexture(width, height, 0, GraphicsFormat.R16G16B16A16_SFloat)
                {
                    name = name,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    enableRandomWrite = randomWrite,
                    hideFlags = HideFlags.HideAndDontSave
                };
                texture.Create();
                return texture;
            }

            public void Dispose()
            {
                CoreUtils.Destroy(current);
                CoreUtils.Destroy(currentStationary);
                CoreUtils.Destroy(filtered);
                CoreUtils.Destroy(distant);
                edgeList?.Dispose();
                edgeCount?.Dispose();
                edgeDispatch?.Dispose();
                foreach (RenderTexture texture in history) CoreUtils.Destroy(texture);
                foreach (RenderTexture texture in distantHistory) CoreUtils.Destroy(texture);
                if (refinement != null)
                    foreach (RenderTexture texture in refinement) CoreUtils.Destroy(texture);
            }
        }

        public LayeredCloudWorld world;
        public Shader shader;
        [NonSerialized] public RenderTexture captureTarget;
        [NonSerialized] public RenderTexture captureMarchSamples;
        [NonSerialized] public RenderTexture captureJunction;
        [NonSerialized] public RenderTexture captureRefinement;
        [NonSerialized] public bool captureKey;
        [NonSerialized] public Camera captureCamera;

        public const string GpuMarker = "ClouDream Layered Cloud Pass";
        // Free coarse-march work for the native-pixel edge phases.
        public const int StationaryStride = 4;
        // Bounded unsharp mask on the coarse buffer (see DrawDenoise).
        public static float CoverageSharpen = .55f, KeySharpen = .7f;
        // Native edge refinement fades out between these fractions of farDistance.
        public static Vector2 RefineFade = new Vector2(.35f, .5f);
        private const int EdgeStationaryStride = 3;
        public const int RefinementStageIndex = 3;
        private const int MotionPass = 12;
        // Nested GPU stages, in the order of StageSamplers.
        public static readonly string[] StageMarkers =
        {
            "ClouDream Layered March", "ClouDream Layered Far Sea", "ClouDream Layered Composite",
            "ClouDream Layered Edge Refinement"
        };
        private ProfilingSampler sampler;
        private ProfilingSampler[] stageSamplers;
        private ComputeShader refinementShader;
        private int classifyEdges, prepareEdgeDispatch, traceEdges;
        private Material material;
        private MaterialPropertyBlock properties;
        private MaterialPropertyBlock cirrusProperties;
        private CloudField field;
        private CloudColumnRenderer column;
        private CloudFieldProfile boundProfile;
        private int boundRevision;
        private uint boundCoverageVersion;
        private readonly Dictionary<Camera, CameraHistory> histories = new();
        private readonly List<Camera> expired = new();
#if UNITY_EDITOR
        private static uint shaderImportRevision;
        private uint materialImportRevision, columnImportRevision;

        public static void NotifyShaderImport() => shaderImportRevision++;
#endif

        public ProfilingSampler Sampler => sampler;
        public float MeanOccupiedCellInstances => field?.MeanOccupiedCellInstances ?? 0;
        public int MaxOccupiedCellInstances => field?.MaxOccupiedCellInstances ?? 0;
        public string LayoutCapacitySummary => field?.CapacitySummary;
        public byte[] CaptureLayoutMap(CloudCapturePoses.Pose[] poses) => field?.LayoutMapPng(poses);
        public CloudCapturePoses.Pose[] FindLayoutReviewPoses() => field?.FindReviewPoses() ?? Array.Empty<CloudCapturePoses.Pose>();

        public bool TryGetLayoutReviewPose(string name, out CloudCapturePoses.Pose pose)
        {
            foreach (var candidate in FindLayoutReviewPoses())
            {
                if (candidate.name != name) continue;
                pose = candidate;
                return true;
            }
            pose = default;
            return false;
        }

        protected override void Setup(ScriptableRenderContext context, CommandBuffer cmd)
        {
            sampler = new ProfilingSampler(GpuMarker);
            stageSamplers = new ProfilingSampler[StageMarkers.Length];
            for (int i = 0; i < StageMarkers.Length; i++) stageSamplers[i] = new ProfilingSampler(StageMarkers[i]);
            properties = new MaterialPropertyBlock();
            cirrusProperties = new MaterialPropertyBlock();
            if (SystemInfo.supportsComputeShaders &&
                SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore))
                refinementShader = Resources.Load<ComputeShader>("ClouDreamEdgeRefinement");
            if (refinementShader != null)
            {
                classifyEdges = refinementShader.FindKernel("Classify");
                prepareEdgeDispatch = refinementShader.FindKernel("PrepareDispatch");
                traceEdges = refinementShader.FindKernel("Trace");
            }
        }

        public void ResetHistory(Camera camera)
        {
            if (histories.TryGetValue(camera, out var history))
                history.sequence = 0;
        }

        public bool TryGetDebugBuffers(Camera camera, out RenderTexture current, out RenderTexture resolved)
        {
            current = resolved = null;
            if (!histories.TryGetValue(camera, out var history) || history.sequence == 0)
                return false;
            current = history.wasStationary ? history.currentStationary : history.current;
            resolved = history.filtered;
            return true;
        }

        private bool EnsureMaterial()
        {
            if (shader == null || !shader.isSupported || shader.passCount <= MotionPass) return false;
#if UNITY_EDITOR
            bool reimported = materialImportRevision != shaderImportRevision;
#else
            const bool reimported = false;
#endif
            if (material != null && material.shader == shader && !reimported) return true;

            CoreUtils.Destroy(material);
            material = CoreUtils.CreateEngineMaterial(shader);
#if UNITY_EDITOR
            materialImportRevision = shaderImportRevision;
#endif
            foreach (CameraHistory history in histories.Values) history.sequence = 0;
            return material != null;
        }

        protected override void Execute(CustomPassContext ctx)
        {
            Camera camera = ctx.hdCamera.camera;
            // Legacy atlas diagnostics explicitly supply captureCamera.
            if (world != null && !world.UseLegacyRenderer && world.column != null && captureCamera == null &&
                SystemInfo.supportsComputeShaders)
            {
                if (camera.cameraType is CameraType.Preview or CameraType.Reflection) return;
#if UNITY_EDITOR
                // A changed compute kernel invalidates the retained clipmap slabs.
                if (columnImportRevision != shaderImportRevision)
                {
                    column?.Dispose();
                    column = null;
                    columnImportRevision = shaderImportRevision;
                }
#endif
                column ??= new CloudColumnRenderer();
                if (column.Render(ctx, world))
                {
                    if (field != null) ReleaseBakedField();
                    return;
                }
            }
            else if (column != null && (world == null || world.column == null || world.UseLegacyRenderer))
            {
                column.Dispose();
                column = null;
            }
            if (world == null || world.UseLegacyRenderer || world.field == null || world.shading == null ||
                camera.cameraType is CameraType.Preview or CameraType.Reflection ||
                (captureCamera != null && camera != captureCamera) || !EnsureMaterial())
                return;

            CloudFieldProfile profile = world.field;
            if (boundProfile != profile || boundRevision != profile.Revision ||
                boundCoverageVersion != profile.coverage.updateCount)
            {
                field?.Dispose();
                field = new CloudField(profile);
                boundProfile = profile;
                boundRevision = profile.Revision;
                boundCoverageVersion = profile.coverage.updateCount;
                foreach (CameraHistory history in histories.Values) history.sequence = 0;
            }

            int width = ctx.hdCamera.actualWidth, height = ctx.hdCamera.actualHeight;
            const int reduction = CloudFieldProfile.ReconstructionDownsample;
            int lowWidth = (width + reduction - 1) / reduction;
            int lowHeight = (height + reduction - 1) / reduction;
            bool refine = refinementShader != null && !camera.stereoEnabled && (lowWidth != width || lowHeight != height);
            CameraHistory state = History(camera, lowWidth, lowHeight, width, height, refine);
            world.PalettePair(out var a, out var b, out float blend);
            if (a == null || b == null || a.lut == null || b.lut == null) return;

            var cmd = ctx.cmd;
            properties.Clear();
            field.Bind(properties);
            world.shading.Bind(properties);
            properties.SetVector("_CloudOutputSize", new Vector4(width, height, 1f / width, 1f / height));
            properties.SetVector("_CloudSize", new Vector4(lowWidth, lowHeight, 1f / lowWidth, 1f / lowHeight));
            properties.SetVector("_CameraForward", camera.transform.forward);
            properties.SetVector("_FieldSettings", new Vector4(1f / profile.worldUnitsPerShapeUnit,
                profile.seaWorldAltitude, profile.farDistance, profile.floorAltitude));
            properties.SetVector("_MarchSettings", new Vector4(profile.extinction, profile.softness, profile.minimumStep, 0));
            properties.SetFloat("_RaySpread", 2f * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) / lowHeight);
            properties.SetTexture("_CloudLutA", a.lut);
            properties.SetTexture("_CloudLutB", b.lut);
            properties.SetVector("_LutParameters", new Vector4(1f / a.lut.width, 1f / b.lut.width, 0, 0));
            properties.SetFloat("_CloudBlend", blend);
            Vector3 sun = Vector3.Slerp(a.SunDirection, b.SunDirection, blend);
            properties.SetVector("_SunDirection", sun);
            properties.SetVector("_SunRadiance", Color.Lerp(a.sunRadiance, b.sunRadiance, blend));
            properties.SetVector("_SkySun", Color.Lerp(a.skySun, b.skySun, blend));
            properties.SetVector("_SkyTop", Color.Lerp(a.skyTop, b.skyTop, blend));
            properties.SetVector("_SkyMid", Color.Lerp(a.skyMid, b.skyMid, blend));
            properties.SetVector("_SkyHorizon", Color.Lerp(a.skyHorizon, b.skyHorizon, blend));

            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            float positionDelta = (position - state.previousPosition).sqrMagnitude;
            float rotationDelta = Quaternion.Angle(rotation, state.previousRotation);
            float fovDelta = Mathf.Abs(camera.fieldOfView - state.previousFov);
            float timeDelta = Mathf.Abs(state.previousTimeOfDay - world.TimeOfDay);
            bool valid = state.sequence != 0 && timeDelta < .075f &&
                         a == state.previousPaletteA && b == state.previousPaletteB &&
                         positionDelta < Mathf.Pow(profile.worldUnitsPerShapeUnit * 7, 2) &&
                         rotationDelta < 19 && fovDelta < 4f;
            bool stationary = valid && positionDelta < .00001f && rotationDelta < .015f &&
                              fovDelta < .001f && timeDelta < .00001f;
            if (!valid) state.sequence = 0;
            properties.SetFloat("_HistoryValid", valid ? 1f : 0f);
            properties.SetFloat("_HistoryStatic", stationary ? 1f : 0f);
            properties.SetInt("_MarchStride", stationary ? StationaryStride : 2);
            properties.SetFloat("_UseRefinement", state.refinement != null ? 1f : 0f);
            properties.SetFloat("_CoverageSharpen", CoverageSharpen);
            properties.SetFloat("_KeySharpen", KeySharpen);
            properties.SetVector("_RefineFade", RefineFade);
            properties.SetFloat("_FrameSequence", state.sequence);
            properties.SetMatrix("_PreviousViewProjection", state.previousProjection);
            Vector3 previous = (state.previousPosition - Vector3.up * profile.seaWorldAltitude) / profile.worldUnitsPerShapeUnit;
            properties.SetVector("_PreviousCameraField", new Vector3(previous.x, previous.z, previous.y));
            RenderTexture resolved = state.history[state.sequence & 1];
            RenderTexture current = stationary ? state.currentStationary : state.current;

            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            CoreUtils.DrawFullScreen(cmd, material, properties, 0);
            using (new ProfilingScope(cmd, sampler))
            {
                DrawCirrus(ctx, a, b, blend, sun);
                using (new ProfilingScope(cmd, stageSamplers[0]))
                {
                    cmd.SetRenderTarget(current);
                    cmd.SetViewport(new Rect(0, 0, current.width, current.height));
                    CoreUtils.DrawFullScreen(cmd, material, properties, 1);
                }
                using (new ProfilingScope(cmd, stageSamplers[2]))
                {
                    properties.SetTexture("_CloudCurrent", current);
                    properties.SetTexture("_CloudHistory", state.history[(state.sequence + 1) & 1]);
                    cmd.SetRenderTarget(resolved);
                    cmd.SetViewport(new Rect(0, 0, lowWidth, lowHeight));
                    CoreUtils.DrawFullScreen(cmd, material, properties, 2);
                    properties.SetTexture("_CloudResolved", resolved);
                    cmd.SetRenderTarget(state.filtered);
                    cmd.SetViewport(new Rect(0, 0, lowWidth, lowHeight));
                    CoreUtils.DrawFullScreen(cmd, material, properties, 5);
                    properties.SetTexture("_CloudResolved", state.filtered);
                }
                using (new ProfilingScope(cmd, stageSamplers[1]))
                {
                    cmd.SetRenderTarget(state.distant);
                    cmd.SetViewport(new Rect(0, 0, lowWidth, lowHeight));
                    CoreUtils.DrawFullScreen(cmd, material, properties, 7);
                    // The far banks keep their own history (see DrawDistantTemporal).
                    RenderTexture distant = state.distantHistory[state.sequence & 1];
                    properties.SetTexture("_CloudDistantCurrent", state.distant);
                    properties.SetTexture("_CloudDistantHistory", state.distantHistory[(state.sequence + 1) & 1]);
                    cmd.SetRenderTarget(distant);
                    cmd.SetViewport(new Rect(0, 0, lowWidth, lowHeight));
                    CoreUtils.DrawFullScreen(cmd, material, properties, 11);
                    properties.SetTexture("_CloudDistant", distant);
                }
                if (state.refinement != null)
                {
                    using var refinementScope = new ProfilingScope(cmd, stageSamplers[RefinementStageIndex]);
                    RefineEdges(ctx, state, valid, stationary);
                }
                using (new ProfilingScope(cmd, stageSamplers[2]))
                {
                    CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
                    properties.SetFloat("_CaptureMode", 0);
                    CoreUtils.DrawFullScreen(cmd, material, properties, 3);
                    // HDRP's TAA and motion blur read the clouds' own motion (see DrawMotion).
                    if (ctx.cameraMotionVectorsBuffer != null &&
                        ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.MotionVectors))
                    {
                        CoreUtils.SetRenderTarget(cmd, ctx.cameraMotionVectorsBuffer);
                        CoreUtils.DrawFullScreen(cmd, material, properties, MotionPass);
                        CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
                    }
                }
            }

            if (captureTarget != null && camera == captureCamera)
            {
                cmd.SetRenderTarget(captureTarget);
                cmd.SetViewport(new Rect(0, 0, captureTarget.width, captureTarget.height));
                properties.SetFloat("_CaptureMode", captureKey ? 2 : 1);
                CoreUtils.DrawFullScreen(cmd, material, properties, 4);
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }
            if (captureMarchSamples != null && camera == captureCamera)
            {
                cmd.SetRenderTarget(captureMarchSamples);
                cmd.SetViewport(new Rect(0, 0, captureMarchSamples.width, captureMarchSamples.height));
                CoreUtils.DrawFullScreen(cmd, material, properties, 6);
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }
            if (captureJunction != null && camera == captureCamera)
            {
                cmd.SetRenderTarget(captureJunction);
                cmd.SetViewport(new Rect(0, 0, captureJunction.width, captureJunction.height));
                CoreUtils.DrawFullScreen(cmd, material, properties, 8);
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }
            if (captureRefinement != null && camera == captureCamera)
            {
                cmd.SetRenderTarget(captureRefinement);
                cmd.SetViewport(new Rect(0, 0, captureRefinement.width, captureRefinement.height));
                CoreUtils.DrawFullScreen(cmd, material, properties, 10);
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }
            state.sequence++;
            state.lastFrame = Time.frameCount;
            state.wasStationary = stationary;
            state.previousProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
            state.previousPosition = position;
            state.previousRotation = rotation;
            state.previousFov = camera.fieldOfView;
            state.previousTimeOfDay = world.TimeOfDay;
            state.previousPaletteA = a;
            state.previousPaletteB = b;
        }

        private void RefineEdges(CustomPassContext ctx, CameraHistory state, bool valid, bool stationary)
        {
            CommandBuffer cmd = ctx.cmd;
            int width = state.outputWidth, height = state.outputHeight;
            if (!stationary)
            {
                RenderTexture previous = state.refinement[state.refinementIndex];
                state.refinementIndex ^= 1;
                cmd.SetRenderTarget(state.refinement[state.refinementIndex]);
                cmd.SetViewport(new Rect(0, 0, width, height));
                if (valid)
                {
                    properties.SetTexture("_PreviousRefinement", previous);
                    CoreUtils.DrawFullScreen(cmd, material, properties, 9);
                }
                else
                    cmd.ClearRenderTarget(false, true, Color.clear);
                // Release the render-target binding before the compute kernels
                // write the same refinement texture through its UAV.
                CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer);
            }

            int stride = stationary ? EdgeStationaryStride : 2;
            int phase = stationary ? (state.sequence % 9) * 7 % 9 : state.sequence & 3;
            var edgePhase = new Vector4(phase % stride, phase / stride, stride, state.sequence);
            RenderTexture target = state.refinement[state.refinementIndex];
            var compute = refinementShader;
            float downward = Mathf.InverseLerp(.16f, .27f, -ctx.hdCamera.camera.transform.forward.y);
            state.edgeTraceBudget = Mathf.FloorToInt(width * height * Mathf.Lerp(.016f, .009f, downward));
            cmd.SetComputeIntParam(compute, "_EdgeTraceBudget", state.edgeTraceBudget);
            cmd.SetComputeVectorParam(compute, "_EdgePhase", edgePhase);
            foreach (string parameter in RefinementVectors)
                cmd.SetComputeVectorParam(compute, parameter, properties.GetVector(parameter));
            cmd.SetComputeFloatParam(compute, "_RaySpread", properties.GetFloat("_RaySpread"));

            cmd.SetBufferCounterValue(state.edgeList, 0);
            cmd.SetComputeTextureParam(compute, classifyEdges, "_CloudResolved", state.filtered);
            cmd.SetComputeTextureParam(compute, classifyEdges, "_CameraDepthTexture", ctx.cameraDepthBuffer.nameID);
            cmd.SetComputeTextureParam(compute, classifyEdges, "_RefinementOutput", target);
            cmd.SetComputeBufferParam(compute, classifyEdges, "_EdgeAppend", state.edgeList);
            int tile = stride * 8;
            cmd.DispatchCompute(compute, classifyEdges, (width + tile - 1) / tile, (height + tile - 1) / tile, 1);

            cmd.CopyCounterValue(state.edgeList, state.edgeCount, 0);
            cmd.SetComputeBufferParam(compute, prepareEdgeDispatch, "_EdgeCount", state.edgeCount);
            cmd.SetComputeBufferParam(compute, prepareEdgeDispatch, "_EdgeDispatch", state.edgeDispatch);
            cmd.DispatchCompute(compute, prepareEdgeDispatch, 1, 1, 1);

            field.BindRefinement(cmd, compute, traceEdges);
            cmd.SetComputeBufferParam(compute, traceEdges, "_EdgeList", state.edgeList);
            cmd.SetComputeBufferParam(compute, traceEdges, "_EdgeCount", state.edgeCount);
            cmd.SetComputeTextureParam(compute, traceEdges, "_RefinementOutput", target);
            cmd.DispatchCompute(compute, traceEdges, state.edgeDispatch, 0);
            properties.SetTexture("_CloudRefinement", target);
            properties.SetVector("_EdgePhase", edgePhase);
        }

        public float ReadTracedPixelFraction(Camera camera)
        {
            if (!histories.TryGetValue(camera, out var state) || state.edgeCount == null) return 0;
            var count = new uint[1];
            state.edgeCount.GetData(count);
            return Mathf.Min((int)count[0], state.edgeTraceBudget) / (float)(state.outputWidth * state.outputHeight);
        }

        private static readonly string[] RefinementVectors =
        {
            "_CloudOutputSize", "_CloudSize", "_CameraForward", "_FieldSettings", "_MarchSettings",
            "_SunDirection", "_SunRadiance", "_SkyMid", "_StyleNormals", "_StyleEdge", "_StyleHide",
            "_StyleLit", "_StyleShade", "_StyleBrush", "_StyleOutline", "_StyleDistance"
        };

        private void DrawCirrus(CustomPassContext ctx, CloudPaletteProfile a, CloudPaletteProfile b, float blend, Vector3 sun)
        {
            if (world.cirrus == null || !world.cirrus.isActiveAndEnabled) return;
            Material cirrus = world.cirrus.GetOrCreateMaterial();
            if (cirrus == null) return;
            cirrusProperties.Clear();
            cirrusProperties.SetFloat("_LayeredCirrus", 1);
            cirrusProperties.SetVector("_LayeredCirrusShade", Color.Lerp(a.Evaluate(.40f), b.Evaluate(.40f), blend));
            cirrusProperties.SetVector("_LayeredCirrusLight", Color.Lerp(a.Evaluate(.90f), b.Evaluate(.90f), blend));
            cirrusProperties.SetVector("_LayeredCirrusHorizon", Color.Lerp(a.skyHorizon, b.skyHorizon, blend));
            cirrusProperties.SetVector("_LayeredCirrusSun", sun);
            CoreUtils.DrawFullScreen(ctx.cmd, cirrus, cirrusProperties, 0);
        }

        private CameraHistory History(Camera camera, int width, int height, int outputWidth, int outputHeight, bool refine)
        {
            expired.Clear();
            foreach (var pair in histories)
                if (pair.Key == null || Time.frameCount - pair.Value.lastFrame > 240) expired.Add(pair.Key);
            foreach (Camera key in expired)
            {
                histories[key].Dispose();
                histories.Remove(key);
            }
            if (histories.TryGetValue(camera, out var history))
            {
                if (history.outputWidth == outputWidth && history.outputHeight == outputHeight &&
                    (history.refinement != null) == refine)
                    return history;
                history.Dispose();
            }
            history = new CameraHistory(width, height, outputWidth, outputHeight, refine);
            histories[camera] = history;
            return history;
        }

        private void ReleaseBakedField()
        {
            foreach (CameraHistory history in histories.Values) history.Dispose();
            histories.Clear();
            field?.Dispose();
            field = null;
            boundProfile = null;
        }

        protected override void Cleanup()
        {
            column?.Dispose();
            column = null;
            ReleaseBakedField();
            sampler?.Dispose();
            sampler = null;
            if (stageSamplers != null)
                foreach (ProfilingSampler stage in stageSamplers) stage?.Dispose();
            stageSamplers = null;
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
