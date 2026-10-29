using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LostSkies
{
    /// <summary>메시 생성·독립 표현 보간·최종 합성을 수행하는 별도 렌더 경로입니다.</summary>
    internal sealed class CloudHybridRenderer : CloudComparisonRenderer
    {
        /// <summary>한 카메라의 임시 표면 결과와 누적 L/T를 소유합니다.</summary>
        private sealed class Targets : IDisposable
        {
            public RenderTexture surface;

            public RenderTexture linearDepth;

            public RenderTexture accumulation;

            public RenderTexture sceneDepth;

            public RenderTexture volume;

            public RenderTexture volumeDepth;

            public int volumeWidth;

            public int volumeHeight;

            public CloudCameraDiagnostics diagnostics;

            public int width;

            public int height;

            public int lastUsed;

            public long Bytes
            {
                get
                {
                    long bytes = (long)width * height * 32 + CloudCameraDiagnostics.CountBytes(diagnostics);
                    if (volume != null)
                    {
                        bytes += (long)volumeWidth * volumeHeight * 16;
                    }
                    return bytes;
                }
            }

            /// <summary>렌더·UAV 없이 필요한 2D 타깃만 만들고 기존 해상도는 재사용합니다.</summary>
            public Targets(int outputWidth, int outputHeight, int lowWidth, int lowHeight, bool separated)
            {
                width = outputWidth;
                height = outputHeight;
                surface = Create("Hybrid surface", RenderTextureFormat.ARGBHalf, 24);
                linearDepth = Create("Hybrid surface distance", RenderTextureFormat.RGFloat, 0);
                accumulation = Create("Hybrid accumulated L T", RenderTextureFormat.ARGBHalf, 0);
                sceneDepth = Create("Hybrid reconstruction scene depth", RenderTextureFormat.RFloat, 0);
                volumeWidth = lowWidth;
                volumeHeight = lowHeight;
                if (separated)
                {
                    volume = new RenderTexture(lowWidth, lowHeight, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    volume.name = "A independent volume L T";
                    volume.filterMode = FilterMode.Point;
                    volume.Create();
                    volumeDepth = new RenderTexture(lowWidth, lowHeight, 0, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear);
                    volumeDepth.name = "A volume first hit and scene depth";
                    volumeDepth.filterMode = FilterMode.Point;
                    volumeDepth.Create();
                }
            }

            /// <summary>그리기와 합성 사이에 sRGB 변환 없이 선형 값을 저장합니다.</summary>
            private RenderTexture Create(string name, RenderTextureFormat format, int depth)
            {
                RenderTexture texture = new RenderTexture(width, height, depth, format, RenderTextureReadWrite.Linear);
                texture.name = name;
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.Create();
                return texture;
            }

            /// <summary>메모리 회수는 출력 카메라 퇴출·resize·패스 종료에서 동일합니다.</summary>
            public void Dispose()
            {
                CloudRenderTargets.Release(surface);
                CloudRenderTargets.Release(linearDepth);
                CloudRenderTargets.Release(accumulation);
                CloudRenderTargets.Release(sceneDepth);
                CloudRenderTargets.Release(volume);
                CloudRenderTargets.Release(volumeDepth);
                if (diagnostics != null)
                {
                    diagnostics.Dispose();
                }
            }
        }

        private readonly Dictionary<int, Targets> cameraTargets = new Dictionary<int, Targets>();

        private readonly CloudHybridFrame frame = new CloudHybridFrame();

        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        private readonly RenderTargetIdentifier[] surfaceBuffers = new RenderTargetIdentifier[2];

        private readonly RenderTargetIdentifier[] volumeBuffers = new RenderTargetIdentifier[2];

        private readonly ComputeShader generator;

        private readonly Material surface;

        private readonly Material composite;

        private readonly Material proxy;

        private readonly Texture3D noise;

        private readonly CloudHybridMeshCache cache;

        public override bool Ready { get; protected set; }

        private int diagnosticCameraId;

        private Camera diagnosticCamera;

        /// <summary>선택된 실제 표시 셀만 분석하며 normal flight의 생성/렌더 경로에 readback을 추가하지 않습니다.</summary>
        public override CloudGeometryProbe ProbeGeometry(Vector3Int cell)
        {
            foreach (CloudHybridMeshCache.Entry entry in cache.Visible)
            {
                if (entry.key == cell)
                {
                    return CloudGeometryProbe.Run(entry, frame, diagnosticCamera, generator, noise);
                }
            }
            throw new InvalidOperationException("The requested cloud cell is outside the current visible set.");
        }

        /// <summary>현재 운해 도메인에서 16→32와 32→64를 임시 생성해 실제 부모 삼각형과 대조합니다.</summary>
        public override CloudOceanMorphProbe ProbeOceanMorph(Vector3Int cell)
        {
            foreach (CloudHybridMeshCache.Entry entry in cache.Visible)
            {
                if (entry.key == cell && cell.z == 0 && !entry.isProxy)
                {
                    return CloudOceanMorphProbe.Run(entry, frame, generator, noise);
                }
            }
            throw new InvalidOperationException("A resident visible ocean tile is required.");
        }

        /// <summary>요청 시에만 DTO를 만들며 정상 비행 프레임에는 CPU 배열·readback을 추가하지 않습니다.</summary>
        public override CloudMeshDiagnostic[] ReadMeshDiagnostics()
        {
            List<CloudMeshDiagnostic> result = new List<CloudMeshDiagnostic>();
            foreach (CloudHybridMeshCache.Entry entry in cache.Visible)
            {
                CloudMeshDiagnostic sample = new CloudMeshDiagnostic();
                sample.cell = entry.key;
                sample.cameraId = diagnosticCameraId;
                sample.rootRefinementSteps = entry.rootSteps;
                sample.materialCacheReady = entry.materialField != null && entry.materialUpdated >= 0;
                sample.adaptive = entry.adaptive;
                sample.baseTriangles = entry.triangleCount;
                sample.refinedTriangles = entry.refinedTriangleCount;
                sample.refinementOverflow = entry.refinementOverflow;
                sample.projectedBoundsPixels = entry.projectedPixels;
                sample.estimatedChordErrorPixels = entry.estimatedError / (entry.grid * entry.grid);
                sample.maximumSampledEdgeErrorPixels = entry.maximumEdgeError;
                sample.requestedGrid = entry.requestedGrid;
                sample.plannedGrid = entry.plannedGrid;
                sample.displayedGrid = entry.grid;
                sample.adoptedTargetGrid = entry.adoptedTargetGrid;
                sample.presentationVersion = entry.presentationVersion;
                sample.oceanTransition = entry.oceanParent != null;
                sample.transitionTargetGrid = entry.transitionTargetGrid;
                sample.oceanFineWeight = entry.oceanFineWeight;
                sample.discardedJobs = cache.DiscardedJobs;
                sample.emergencyTransitionReleases = cache.EmergencyTransitionReleases;
                sample.memoryDowngraded = entry.plannedGrid < entry.requestedGrid;
                sample.proxy = entry.isProxy;
                sample.countsAvailable = entry.countsReceived;
                sample.triangleCount = entry.triangleCount;
                if (entry.adaptive && !entry.refinementOverflow)
                {
                    sample.triangleCount = entry.refinedTriangleCount;
                }
                sample.triangleCapacity = entry.capacity;
                sample.triangleStride = 72;
                if (entry.packed)
                {
                    sample.triangleStride = 36;
                }
                sample.bytes = entry.Bytes;
                sample.surfaceBoundsDistance = Vector3.Distance(frame.cameraPosition, entry.bounds.ClosestPoint(frame.cameraPosition));
                result.Add(sample);
            }
            return result.ToArray();
        }

        public override string Status { get; protected set; } = "Warming up";

        public override int DrawnObjects { get; protected set; }

        public override int VolumeObjects { get; protected set; }

        public override int Allocations { get; protected set; }

        public override long Bytes
        {
            get { return cache.Bytes + TargetBytes(); }
        }

        public override int Builds { get { return cache.Builds; } }

        public override int Failures { get { return cache.Failures; } }

        public override int Missing { get { return cache.Missing; } }

        public override int ResidencyMissing { get { return cache.ResidencyMissing; } }

        public override int Pending { get { return cache.PendingCount + cache.MaterialPending; } }

        /// <summary>비동기 메타데이터가 도착한 상주 셀의 세분화 용량 초과를 숨기지 않습니다.</summary>
        public override int AdaptiveOverflows
        {
            get
            {
                int count = 0;
                foreach (CloudHybridMeshCache.Entry entry in cache.Visible)
                {
                    if (entry.adaptive && entry.refinementOverflow)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        /// <summary>GPU가 실제 생성한 세 종류 메시의 수를 전달합니다.</summary>
        public override int[] PopulationCounts()
        {
            return cache.PopulationCounts();
        }

        public override RenderTexture LastOutput { get; protected set; }

        /// <summary>원본 입력 노이즈는 공유 에셋으로 읽고 별도 셰이더 인스턴스만 소유합니다.</summary>
        public CloudHybridRenderer(ComputeShader shader, Shader surfaceShader, Shader compositeShader, Shader proxyShader) : base("Hybrid")
        {
            generator = UnityEngine.Object.Instantiate(shader);
            surface = CoreUtils.CreateEngineMaterial(surfaceShader);
            composite = CoreUtils.CreateEngineMaterial(compositeShader);
            proxy = CoreUtils.CreateEngineMaterial(proxyShader);
            noise = CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f);
            cache = new CloudHybridMeshCache(generator);
        }

        /// <summary>프레임 상태와 생성 예산을 준비하며 자료가 없는 동안 기존 경로가 화면을 담당합니다.</summary>
        public override bool Prepare(CustomPassContext context, LostSkiesCloudPass source, CloudHybridQualityProfile quality)
        {
            Camera camera = context.hdCamera.camera;
            diagnosticCameraId = camera.GetEntityId().GetHashCode();
            diagnosticCamera = camera;
            Ready = false;
            if (!frame.Update(source, camera, quality))
            {
                Status = "Unsupported formation / reference active";
                return false;
            }

            quality.Sanitize();
            int width = Mathf.Max(64, Mathf.RoundToInt(context.hdCamera.actualWidth * quality.SurfaceScale));
            int height = Mathf.Max(64, Mathf.RoundToInt(context.hdCamera.actualHeight * quality.SurfaceScale));
            int lowWidth = Mathf.Max(64, Mathf.RoundToInt(context.hdCamera.actualWidth * quality.resolutionScale));
            int lowHeight = Mathf.Max(64, Mathf.RoundToInt(context.hdCamera.actualHeight * quality.resolutionScale));
            Targets targets = GetTargets(camera, width, height, lowWidth, lowHeight, quality.UsesSeparateTargets);
            CloudCameraDiagnostics.Configure(ref targets.diagnostics, CaptureDiagnostics, width, height, true);
            SurfaceWorld = null;
            if (targets.diagnostics != null)
            {
                SurfaceWorld = targets.diagnostics.world;
            }
            using (new ProfilingScope(context.cmd, buildSampler))
            {
                if (View != CloudComparisonView.Off)
                {
                    cache.Prepare(context.cmd, generator, frame, quality, camera, noise, TargetBytes(), View == CloudComparisonView.Full);
                    cache.UpdateMaterial(context.cmd, generator, frame, quality, noise, TargetBytes(), diagnosticCameraId);
                }
            }

            Ready = true;
            Status = "A / meshes + cell proxies: " + cache.Missing + " / jobs " + cache.PendingCount;
            if (quality.UsesSeparateTargets)
            {
                Status += " / Surface " + width + "x" + height + " Volume " + lowWidth + "x" + lowHeight;
            }
            if (cache.Failures > 0)
            {
                Status += " / generation warnings " + cache.Failures;
            }

            LastOutput = targets.accumulation;
            return Ready;
        }

        /// <summary>한 구름의 메시와 볼륨을 보간한 후 다른 구름과 누적하고 HDRP 색 버퍼에 합성합니다.</summary>
        public override void Render(CustomPassContext context, CloudHybridQualityProfile quality)
        {
            if (!Ready)
            {
                return;
            }

            Camera camera = context.hdCamera.camera;
            Targets targets = cameraTargets[camera.GetEntityId().GetHashCode()];
            frame.BindRendering(properties, camera, quality, noise, targets.width, targets.height);
            BindDiagnostics(properties);
            properties.SetFloat("_SurfaceSegments", 6f);
            properties.SetFloat("_SurfaceRepresentation", 0f);
            context.cmd.SetRenderTarget(targets.sceneDepth);
            context.cmd.SetViewport(new Rect(0f, 0f, targets.width, targets.height));
            CoreUtils.DrawFullScreen(context.cmd, composite, properties, 2);
            if (targets.diagnostics != null)
            {
                context.cmd.SetRenderTarget(targets.diagnostics.depth);
                context.cmd.ClearRenderTarget(false, true, new Color(1000000, 0, 0, 0));
            }
            context.cmd.SetRenderTarget(targets.accumulation);
            context.cmd.SetViewport(new Rect(0f, 0f, targets.width, targets.height));
            context.cmd.ClearRenderTarget(false, true, new Color(0f, 0f, 0f, 1f));
            DrawnObjects = 0;
            VolumeObjects = 0;
            Vector4 selection = Shader.GetGlobalVector("_CloudReviewSelection");
            foreach (CloudHybridMeshCache.Entry entry in cache.Visible)
            {
                if (View == CloudComparisonView.Off)
                {
                    break;
                }
                if (entry.triangleCount == 0 && !entry.isProxy)
                {
                    continue;
                }

                entry.Bind(properties);
                if (selection.x > 0.5f)
                {
                    if (selection.x < 1.5f && (entry.key.z != 1 || entry.key.x != (int)selection.y || entry.key.y != (int)selection.z))
                    {
                        continue;
                    }
                    if (selection.x >= 1.5f && entry.key.z != 0)
                    {
                        continue;
                    }
                }
                float debug = 0f;
                if (quality.meshLodDebug)
                {
                    debug = 1f;
                }
                float downgraded = 0f;
                if (entry.plannedGrid < entry.requestedGrid)
                {
                    downgraded = 1f;
                }
                properties.SetVector("_HybridMeshDisplay", new Vector4(debug, downgraded, 0f, 0f));
                Rect rectangle = ScreenBounds(camera, entry.bounds, frame.origin, targets.width, targets.height);
                if (rectangle.width <= 0f || rectangle.height <= 0f)
                {
                    continue;
                }

                float boundDistance = Vector3.Distance(frame.cameraPosition, entry.bounds.ClosestPoint(frame.cameraPosition));
                float allowVolume = 0f;
                if (boundDistance < quality.volumeFar && View != CloudComparisonView.SurfaceOnly && !entry.isProxy)
                {
                    allowVolume = 1f;
                }

                properties.SetFloat("_HybridVolumeAllowed", allowVolume);
                surfaceBuffers[0] = entryTarget(targets.surface);
                surfaceBuffers[1] = entryTarget(targets.linearDepth);
                context.cmd.DisableScissorRect();
                context.cmd.SetRenderTarget(surfaceBuffers, targets.surface);
                context.cmd.SetViewport(new Rect(0f, 0f, targets.width, targets.height));
                context.cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 1f));
                context.cmd.EnableScissorRect(rectangle);
                using (new ProfilingScope(context.cmd, surfaceSampler))
                {
                    int cottonPass = surface.FindPass("CottonVolume");
                    bool cotton = quality.painterlyStyle != null && quality.painterlyStyle.UsesCottonBoundary
                        && frame.sky.sculptVolume != null && entry.key.z == 1 && !entry.isProxy && cottonPass >= 0;
                    if (cotton)
                    {
                        // This optical profile owns the complete bounded density interval; the generated mesh stays unchanged.
                        CoreUtils.DrawFullScreen(context.cmd, surface, properties, cottonPass);
                    }
                    else if (entry.isProxy)
                    {
                        DrawProxy(context.cmd, entry);
                    }
                    else
                    {
                        context.cmd.DrawProceduralIndirect(Matrix4x4.identity, surface, 0,
                            MeshTopology.Triangles, entry.arguments, 0, properties);
                        if (entry.adaptive)
                        {
                            properties.SetBuffer("_HybridTriangles", entry.adaptiveTriangles);
                            context.cmd.DrawProceduralIndirect(Matrix4x4.identity, surface, 0,
                                MeshTopology.Triangles, entry.arguments, 56, properties);
                            properties.SetBuffer("_HybridTriangles", entry.triangles);
                        }
                        context.cmd.DrawProceduralIndirect(Matrix4x4.identity, proxy, 0,
                            MeshTopology.Triangles, entry.arguments, 16, properties);
                    }
                }

                properties.SetTexture("_HybridSurfaceLight", targets.surface);
                properties.SetTexture("_HybridSurfaceDepth", targets.linearDepth);
                if (targets.diagnostics != null)
                {
                    context.cmd.SetRenderTarget(targets.diagnostics.depth);
                    CoreUtils.DrawFullScreen(context.cmd, composite, properties, 3);
                }
                using (new ProfilingScope(context.cmd, volumeSampler))
                {
                    if (targets.volume != null)
                    {
                        RenderSeparated(context.cmd, targets, rectangle, allowVolume);
                    }
                    else
                    {
                        context.cmd.SetRenderTarget(targets.accumulation);
                        context.cmd.EnableScissorRect(rectangle);
                        properties.SetFloat("_HybridRawVolume", 0f);
                        CoreUtils.DrawFullScreen(context.cmd, composite, properties, 0);
                    }
                }

                context.cmd.DisableScissorRect();

                DrawnObjects++;
                if (allowVolume > 0f)
                {
                    VolumeObjects++;
                }
            }

            context.cmd.DisableScissorRect();

            if (targets.diagnostics != null)
            {
                targets.diagnostics.Capture(context.cmd, composite, 4, properties, targets.diagnostics.depth);
            }
            CoreUtils.SetRenderTarget(context.cmd, context.cameraColorBuffer);
            context.cmd.SetViewport(new Rect(0f, 0f, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            properties.SetTexture("_HybridAccumulation", targets.accumulation);
            properties.SetTexture("_HybridLowSceneDepth", targets.sceneDepth);
            using (new ProfilingScope(context.cmd, compositeSampler))
            {
                CoreUtils.DrawFullScreen(context.cmd, composite, properties, 1);
            }
        }

        /// <summary>표면 draw는 높은 해상도를 유지하고 저해상도 적분을 깊이 검사 후 한 번 연결합니다.</summary>
        private void RenderSeparated(CommandBuffer commands, Targets targets, Rect rectangle, float allowVolume)
        {
            properties.SetFloat("_HybridRawVolume", 1f);
            if (allowVolume > 0f)
            {
                volumeBuffers[0] = targets.volume;
                volumeBuffers[1] = targets.volumeDepth;
                commands.DisableScissorRect();
                commands.SetRenderTarget(volumeBuffers, BuiltinRenderTextureType.None);
                commands.SetViewport(new Rect(0f, 0f, targets.volumeWidth, targets.volumeHeight));
                commands.ClearRenderTarget(false, true, new Color(0f, 0f, 0f, 1f));
                Rect low = new Rect(rectangle.x * targets.volumeWidth / targets.width,
                    rectangle.y * targets.volumeHeight / targets.height,
                    rectangle.width * targets.volumeWidth / targets.width,
                    rectangle.height * targets.volumeHeight / targets.height);
                commands.EnableScissorRect(low);
                properties.SetVector("_HybridOutputSize", new Vector4(targets.volumeWidth, targets.volumeHeight,
                    1f / targets.volumeWidth, 1f / targets.volumeHeight));
                CoreUtils.DrawFullScreen(commands, composite, properties, 5);
            }
            commands.DisableScissorRect();
            commands.SetRenderTarget(targets.accumulation);
            commands.SetViewport(new Rect(0f, 0f, targets.width, targets.height));
            commands.EnableScissorRect(rectangle);
            properties.SetVector("_HybridOutputSize", new Vector4(targets.width, targets.height,
                1f / targets.width, 1f / targets.height));
            properties.SetVector("_HybridVolumeSize", new Vector4(targets.volumeWidth, targets.volumeHeight,
                1f / targets.volumeWidth, 1f / targets.volumeHeight));
            properties.SetTexture("_HybridVolumeLight", targets.volume);
            properties.SetTexture("_HybridVolumeDepth", targets.volumeDepth);
            CoreUtils.DrawFullScreen(commands, composite, properties, 6);
        }

        /// <summary>필드가 아직 없어도 같은 절대 셀에 저가 표면을 바로 표시합니다.</summary>
        private void DrawProxy(CommandBuffer commands, CloudHybridMeshCache.Entry entry)
        {
            int vertices = 216;
            int instances = 14;
            if (entry.key.z == 0)
            {
                vertices = 3072;
                instances = 1;
            }
            else if (entry.key.z == 2)
            {
                instances = 2;
            }
            commands.DrawProcedural(Matrix4x4.identity, proxy, 0, MeshTopology.Triangles, vertices, instances, properties);
        }

        /// <summary>교체 중인 타깃의 깊이 소유권을 유지하는 식별자입니다.</summary>
        private static RenderTargetIdentifier entryTarget(RenderTexture target)
        {
            return new RenderTargetIdentifier(target);
        }

        /// <summary>절대 셀 경계를 화면으로 투영합니다. 근평면 교차는 전체 화면으로 보수적으로 처리합니다.</summary>
        private static Rect ScreenBounds(Camera camera, Bounds absoluteBounds, Vector3 origin, int width, int height)
        {
            Vector3 minimum = absoluteBounds.min - origin;
            Vector3 maximum = absoluteBounds.max - origin;
            float left = 1f;
            float right = 0f;
            float bottom = 1f;
            float top = 0f;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 position = minimum;
                if ((corner & 1) != 0)
                {
                    position.x = maximum.x;
                }
                if ((corner & 2) != 0)
                {
                    position.y = maximum.y;
                }
                if ((corner & 4) != 0)
                {
                    position.z = maximum.z;
                }

                Vector3 viewport = camera.WorldToViewportPoint(position);
                if (viewport.z <= camera.nearClipPlane)
                {
                    return new Rect(0f, 0f, width, height);
                }

                left = Mathf.Min(left, viewport.x);
                right = Mathf.Max(right, viewport.x);
                // Game와 RenderTexture의 Y 반전에 무관하게 두 영역을 모두 포함합니다.
                bottom = Mathf.Min(bottom, Mathf.Min(viewport.y, 1f - viewport.y));
                top = Mathf.Max(top, Mathf.Max(viewport.y, 1f - viewport.y));
            }

            float x0 = Mathf.Max(0f, Mathf.Floor(left * width) - 2f);
            float x1 = Mathf.Min(width, Mathf.Ceil(right * width) + 2f);
            float y0 = Mathf.Max(0f, Mathf.Floor(bottom * height) - 2f);
            float y1 = Mathf.Min(height, Mathf.Ceil(top * height) + 2f);
            return new Rect(x0, y0, Mathf.Max(0f, x1 - x0), Mathf.Max(0f, y1 - y0));
        }

        /// <summary>카메라 두 개까지 분리 보존하고 새 크기에서만 재할당합니다.</summary>
        private Targets GetTargets(Camera camera, int width, int height, int lowWidth, int lowHeight, bool separated)
        {
            int id = camera.GetEntityId().GetHashCode();
            if (cameraTargets.TryGetValue(id, out Targets targets))
            {
                if (targets.width == width && targets.height == height && targets.volumeWidth == lowWidth
                    && targets.volumeHeight == lowHeight && (targets.volume != null) == separated)
                {
                    targets.lastUsed = Time.frameCount;
                    return targets;
                }

                targets.Dispose();
                cameraTargets.Remove(id);
            }

            if (cameraTargets.Count >= 2)
            {
                int oldestId = 0;
                int oldestFrame = int.MaxValue;
                foreach (KeyValuePair<int, Targets> pair in cameraTargets)
                {
                    if (pair.Value.lastUsed < oldestFrame)
                    {
                        oldestId = pair.Key;
                        oldestFrame = pair.Value.lastUsed;
                    }
                }

                cameraTargets[oldestId].Dispose();
                cameraTargets.Remove(oldestId);
            }

            targets = new Targets(width, height, lowWidth, lowHeight, separated);
            targets.lastUsed = Time.frameCount;
            cameraTargets.Add(id, targets);
            Allocations++;
            return targets;
        }

        /// <summary>메시 예산 계산에 모든 카메라의 타깃을 포함합니다.</summary>
        private long TargetBytes()
        {
            long bytes = 0;
            foreach (Targets targets in cameraTargets.Values)
            {
                bytes += targets.Bytes;
            }

            return bytes;
        }

        /// <summary>모든 소유 카메라·캐시·머티리얼·컴퓨트 인스턴스를 해제합니다.</summary>
        public override void Dispose()
        {
            cache.Dispose();
            foreach (Targets targets in cameraTargets.Values)
            {
                targets.Dispose();
            }

            cameraTargets.Clear();
            CoreUtils.Destroy(surface);
            CoreUtils.Destroy(composite);
            CoreUtils.Destroy(proxy);
            CoreUtils.Destroy(generator);
            LastOutput = null;
            SurfaceWorld = null;
            Ready = false;
        }
    }
}
