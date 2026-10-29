using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>절대 셀의 불변 필드와 간접 메시를 보관합니다. 출력 카메라와 원점 이동은 키에 넣지 않습니다.</summary>
    internal sealed class CloudHybridMeshCache : IDisposable
    {
        /// <summary>동일 셀의 LOD 교체가 끝날 때까지 이전 버퍼를 보존합니다.</summary>
        internal sealed class Entry : IDisposable
        {
            public Vector3Int key;

            public Bounds bounds;

            public int grid;

            public int capacity;

            public bool packed;

            public int requestedGrid;

            public int plannedGrid;

            public int rootSteps;

            public bool adaptive;

            public int adaptiveLevels = 1;

            public bool correctDisplacement;

            public int workStart;

            public float errorPixels;

            public float projectedPixels;

            public float estimatedError;

            public float priority;

            public Vector3 buildCamera;

            public Vector3 buildForward;

            public Vector3 buildWind;

            public float buildFocal;

            public double buildTime;

            public Bounds occupiedBounds;

            public bool hasOccupiedBounds;

            public uint refinedTriangleCount;

            public bool refinementOverflow;

            public float maximumEdgeError;

            public ComputeBuffer adaptiveTriangles;

            public RenderTexture field;

            // RGBAFloat: 원본 높이, codec 복원 높이, oct16 법선 두 정수입니다. 현재 바람으로 부모를 복원합니다.
            public RenderTexture oceanHeights;

            // 비교 경로의 비활성 UAV도 유효하게 바인딩합니다. 소유권은 캐시에 있습니다.
            public RenderTexture oceanHeightFallback;

            public bool oceanHeightsBuilt;

            public Entry oceanParent;

            public float oceanFineWeight = 1f;

            public int transitionTargetGrid;

            public int adoptedTargetGrid;

            public int presentationVersion;

            public double publishedAt;

            public RenderTexture materialField;

            public double materialUpdated = -1000;

            public int materialLastUsed;

            public ComputeBuffer triangles;

            public ComputeBuffer counts;

            public ComputeBuffer arguments;

            public int stage;

            public int slice;

            public int lastUsed;

            public bool ready;

            public bool isProxy;

            public bool countsReceived;

            public bool failed;

            public bool disposed;

            public uint triangleCount;

            public long Bytes { get; private set; }

            /// <summary>팔레트를 굽지 않는 24³ 조명 자료를 필요할 때만 소유합니다. 호출자가 공통 예산을 먼저 검사합니다.</summary>
            public void AllocateMaterial()
            {
                materialField = new RenderTexture(24, 24, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                materialField.dimension = TextureDimension.Tex3D;
                materialField.volumeDepth = 24;
                materialField.enableRandomWrite = true;
                materialField.wrapMode = TextureWrapMode.Clamp;
                materialField.filterMode = FilterMode.Bilinear;
                materialField.name = "Hybrid world material " + key;
                materialField.Create();
                Bytes += 24L * 24 * 24 * 8;
            }

            /// <summary>표시 영역에서 빠진 조명 자료만 반환해 긴 비행 중 별도 캐시가 누적되지 않게 합니다.</summary>
            public long ReleaseMaterial()
            {
                if (materialField == null)
                {
                    return 0;
                }
                const long released = 24L * 24 * 24 * 8;
                CloudRenderTargets.Release(materialField);
                materialField = null;
                materialUpdated = -1000;
                Bytes -= released;
                return released;
            }

            /// <summary>동일한 미터 격자를 밀도 조회와 등가면 생성에서 공유합니다.</summary>
            public Entry(Vector3Int cell, Bounds region, int resolution, bool proxy = false, bool packedMesh = false, bool subdivide = false, bool oceanMorph = false)
            {
                key = cell;
                bounds = region;
                grid = resolution;
                packed = packedMesh;
                adaptive = subdivide;
                requestedGrid = resolution;
                plannedGrid = resolution;
                isProxy = proxy;
                triangleCount = 1;
                if (proxy)
                {
                    ready = true;
                    return;
                }
                capacity = grid * grid * 24;
                if (key.z == 0)
                {
                    capacity = grid * grid * 4;
                }
                int side = grid + 1;
                field = new RenderTexture(side, side, 0, RenderTextureFormat.ARGBHalf);
                field.dimension = TextureDimension.Tex3D;
                field.volumeDepth = side;
                field.enableRandomWrite = true;
                field.wrapMode = TextureWrapMode.Clamp;
                field.filterMode = FilterMode.Bilinear;
                field.name = "Hybrid field " + key;
                field.Create();
                int stride = 72;
                if (packed)
                {
                    stride = 36;
                }
                triangles = new ComputeBuffer(capacity * stride / 4, 4, ComputeBufferType.Raw);
                if (adaptive)
                {
                    adaptiveTriangles = new ComputeBuffer(capacity * stride / 4, 4, ComputeBufferType.Raw);
                }
                counts = new ComputeBuffer(12, sizeof(uint));
                arguments = new ComputeBuffer(18, sizeof(uint), ComputeBufferType.IndirectArguments);
                uint[] initialCounts = new uint[12];
                initialCounts[2] = uint.MaxValue;
                initialCounts[3] = uint.MaxValue;
                initialCounts[4] = uint.MaxValue;
                counts.SetData(initialCounts);
                arguments.SetData(new uint[18]);
                Bytes = (long)side * side * side * 8 + (long)capacity * stride + 120;
                if (key.z == 0 && oceanMorph)
                {
                    oceanHeights = new RenderTexture(side, side, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                    oceanHeights.enableRandomWrite = true;
                    oceanHeights.filterMode = FilterMode.Point;
                    oceanHeights.wrapMode = TextureWrapMode.Clamp;
                    oceanHeights.name = "Hybrid ocean grid " + key;
                    oceanHeights.Create();
                    Bytes += (long)side * side * 16;
                }
                if (adaptive)
                {
                    Bytes += (long)capacity * stride;
                }
            }

            /// <summary>버퍼 완성과 오버플로를 비동기 확인하며 파괴 이후 콜백은 무시합니다.</summary>
            public void OnCountsReady(AsyncGPUReadbackRequest request)
            {
                if (disposed)
                {
                    return;
                }

                if (request.hasError)
                {
                    failed = true;
                    return;
                }

                countsReceived = true;
                var data = request.GetData<uint>();
                triangleCount = data[0];
                failed = data[1] != 0 || triangleCount > capacity;
                refinedTriangleCount = data[8];
                refinementOverflow = data[9] != 0;
                maximumEdgeError = BitConverter.ToSingle(BitConverter.GetBytes(data[10]), 0);
                if (!failed && triangleCount > 0)
                {
                    Vector3 minimum = new Vector3(DecodeOrdered(data[2]), DecodeOrdered(data[3]), DecodeOrdered(data[4]));
                    Vector3 maximum = new Vector3(DecodeOrdered(data[5]), DecodeOrdered(data[6]), DecodeOrdered(data[7]));
                    occupiedBounds = new Bounds((minimum + maximum) * 0.5f, maximum - minimum);
                    hasOccupiedBounds = true;
                }
                // Readback is telemetry; GPU argument completion already made the cell drawable.
            }

            /// <summary>GPU의 ordered float 메타데이터를 절대 미터로 복원합니다.</summary>
            private static float DecodeOrdered(uint value)
            {
                uint bits = value ^ 0x80000000u;
                if ((value & 0x80000000u) == 0)
                {
                    bits = ~value;
                }
                return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
            }

            /// <summary>생성 및 그리기에서 동일한 개별 셀 좌표를 바인딩합니다.</summary>
            public void Bind(CommandBuffer commands, ComputeShader shader, int kernel)
            {
                commands.SetComputeVectorParam(shader, "_HybridOceanTransition", Vector4.zero);
                commands.SetComputeTextureParam(shader, kernel, "_HybridOceanParentField", field);
                int oceanHeightEnabled = 0;
                if (oceanHeights != null)
                {
                    oceanHeightEnabled = 1;
                    commands.SetComputeTextureParam(shader, kernel, "_HybridOceanHeightsWrite", oceanHeights);
                }
                else if (oceanHeightFallback != null)
                {
                    commands.SetComputeTextureParam(shader, kernel, "_HybridOceanHeightsWrite", oceanHeightFallback);
                }
                commands.SetComputeIntParam(shader, "_HybridOceanHeightEnabled", oceanHeightEnabled);
                commands.SetComputeFloatParam(shader, "_HybridOceanGridCoordinates", oceanHeightEnabled);
                commands.SetComputeVectorParam(shader, "_HybridObject", new Vector4(key.z, key.x, key.y, grid));
                commands.SetComputeVectorParam(shader, "_HybridGridMin", bounds.min);
                commands.SetComputeVectorParam(shader, "_HybridGridSize", bounds.size);
                commands.SetComputeIntParam(shader, "_HybridTriangleCapacity", capacity);
                int encoding = 0;
                if (packed)
                {
                    encoding = 1;
                }
                commands.SetComputeIntParam(shader, "_HybridMeshEncoding", encoding);
                commands.SetComputeIntParam(shader, "_HybridRootSteps", rootSteps);
                int enabled = 0;
                if (adaptive)
                {
                    enabled = 1;
                    commands.SetComputeBufferParam(shader, kernel, "_HybridAdaptiveTriangles", adaptiveTriangles);
                }
                commands.SetComputeIntParam(shader, "_HybridAdaptiveEnabled", enabled);
                commands.SetComputeIntParam(shader, "_HybridAdaptiveLevels", adaptiveLevels);
                Vector4 deformation = Vector4.zero;
                if (correctDisplacement)
                {
                    deformation.x = 1f;
                }
                commands.SetComputeVectorParam(shader, "_HybridDeformation", deformation);
                commands.SetComputeVectorParam(shader, "_AdaptiveCamera", buildCamera);
                commands.SetComputeVectorParam(shader, "_AdaptiveForward", new Vector4(buildForward.x, buildForward.y, buildForward.z, buildFocal));
                commands.SetComputeVectorParam(shader, "_HybridWind", buildWind);
                commands.SetComputeVectorParam(shader, "_HybridEnvironment", new Vector4(1f, 1f, 0f, 1f));
                commands.SetComputeTextureParam(shader, kernel, "_HybridFieldWrite", field);
                commands.SetComputeTextureParam(shader, kernel, "_HybridField", field);
                commands.SetComputeBufferParam(shader, kernel, "_HybridTriangles", triangles);
                commands.SetComputeBufferParam(shader, kernel, "_HybridCounts", counts);
                commands.SetComputeBufferParam(shader, kernel, "_HybridArgs", arguments);
            }

            /// <summary>프레임 공유 입력 위에 개별 형태의 자료만 덮어씁니다.</summary>
            public void Bind(MaterialPropertyBlock properties)
            {
                Vector4 transition = Vector4.zero;
                properties.SetFloat("_HybridOceanParentMaterialReady", 0f);
                if (oceanParent != null)
                {
                    transition = new Vector4(1f, oceanParent.grid, oceanFineWeight, 0f);
                    properties.SetTexture("_HybridOceanParentField", oceanParent.field);
                    properties.SetTexture("_HybridOceanParentHeights", oceanParent.oceanHeights);
                    if (oceanParent.materialField != null && oceanParent.materialUpdated >= 0)
                    {
                        properties.SetTexture("_HybridOceanParentMaterial", oceanParent.materialField);
                        properties.SetFloat("_HybridOceanParentMaterialReady", 1f);
                    }
                }
                properties.SetVector("_HybridOceanTransition", transition);
                float gridCoordinates = 0f;
                if (oceanHeights != null)
                {
                    gridCoordinates = 1f;
                }
                properties.SetFloat("_HybridOceanGridCoordinates", gridCoordinates);
                properties.SetVector("_HybridObject", new Vector4(key.z, key.x, key.y, grid));
                properties.SetVector("_HybridGridMin", bounds.min);
                properties.SetVector("_HybridGridSize", bounds.size);
                properties.SetFloat("_HybridAnalytic", 0f);
                properties.SetFloat("_HybridMaterialReady", 0f);
                if (materialField != null && materialUpdated >= 0)
                {
                    properties.SetFloat("_HybridMaterialReady", 1f);
                    properties.SetTexture("_HybridMaterialCache", materialField);
                }
                else if (oceanParent != null && oceanParent.materialField != null && oceanParent.materialUpdated >= 0)
                {
                    // 새 조명 캐시가 준비되는 동안 부모 조명을 유지합니다.
                    properties.SetFloat("_HybridMaterialReady", 1f);
                    properties.SetTexture("_HybridMaterialCache", oceanParent.materialField);
                }
                int encoding = 0;
                if (packed)
                {
                    encoding = 1;
                }
                properties.SetInt("_HybridMeshEncoding", encoding);
                if (isProxy)
                {
                    properties.SetFloat("_HybridAnalytic", 1f);
                    return;
                }
                properties.SetTexture("_HybridField", field);
                properties.SetBuffer("_HybridTriangles", triangles);
            }

            /// <summary>이 항목이 소유한 GPU 자원만 한 번 해제합니다.</summary>
            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                CloudRenderTargets.Release(field);
                CloudRenderTargets.Release(oceanHeights);
                oceanHeights = null;
                CloudRenderTargets.Release(materialField);
                materialField = null;
                triangles?.Dispose();
                adaptiveTriangles?.Dispose();
                counts?.Dispose();
                arguments?.Dispose();
                field = null;
                triangles = null;
                adaptiveTriangles = null;
                counts = null;
                arguments = null;
            }

            /// <summary>빈 셀은 논리적인 점유 결과만 보관하고 생성용 GPU 버퍼를 반환합니다.</summary>
            public void ReleaseEmptyData()
            {
                if (!countsReceived || triangleCount != 0 || Bytes == 0)
                {
                    return;
                }

                CloudRenderTargets.Release(field);
                CloudRenderTargets.Release(oceanHeights);
                oceanHeights = null;
                CloudRenderTargets.Release(materialField);
                materialField = null;
                triangles.Dispose();
                adaptiveTriangles?.Dispose();
                counts.Dispose();
                arguments.Dispose();
                field = null;
                triangles = null;
                adaptiveTriangles = null;
                counts = null;
                arguments = null;
                Bytes = 0;
            }
        }

        internal struct Candidate
        {
            public Vector3Int key;

            public Bounds bounds;

            public float distance;

            public int grid;

            public int requestedGrid;

            public bool visible;

            public bool adaptive;

            public float projectedPixels;

            public float estimatedError;

            public float priority;

            public float screenFraction;
        }

        private readonly Dictionary<Vector3Int, Entry> entries = new Dictionary<Vector3Int, Entry>();

        private readonly CloudCellView cellView = new CloudCellView();

        private readonly Dictionary<Vector3Int, Entry> proxies = new Dictionary<Vector3Int, Entry>();

        private readonly HashSet<Vector3Int> failedCells = new HashSet<Vector3Int>();

        private readonly List<Entry> pending = new List<Entry>();

        // 전환 중에는 두 필드/격자를 모두 예산에 포함하고 세밀한 삼각형 하나만 그립니다.
        private sealed class OceanTransition
        {
            public Entry fine;
            public Entry coarse;
            public Entry destination;
            public double started;
            public float duration;
            public float startWeight;
            public float targetWeight;
        }

        // 요청 오차의 hysteresis와 별도로 실제 바이트 배정 결과를 유지합니다.
        private sealed class StablePlan
        {
            public int grid = 16;
            public int observed = 16;
            public double observedSince;
            public double changedAt = -1000;
            public double lastSeen;
        }

        private readonly Dictionary<Vector3Int, StablePlan> stablePlans = new Dictionary<Vector3Int, StablePlan>();

        private readonly Dictionary<Vector3Int, Candidate> currentPlans = new Dictionary<Vector3Int, Candidate>();

        private readonly Dictionary<Vector3Int, OceanTransition> transitions = new Dictionary<Vector3Int, OceanTransition>();

        private readonly List<Vector3Int> completedTransitions = new List<Vector3Int>();

        private bool stableStreaming;

        private bool morphSupport;

        private int presentationVersion;

        public int DiscardedJobs { get; private set; }

        public int EmergencyTransitionReleases { get; private set; }

        private int materialFrame = -1;

        private readonly HashSet<int> materialCameras = new HashSet<int>();

        private bool materialRequested;

        private readonly List<Entry> materialVisible = new List<Entry>();

        /// <summary>초기 자료만 워밍업 대상으로 표시합니다. 정상 비행 갱신은 GPU 비용에 계속 포함합니다.</summary>
        public int MaterialPending
        {
            get
            {
                if (!materialRequested)
                {
                    return 0;
                }
                int count = 0;
                foreach (Entry entry in materialVisible)
                {
                    if (!entry.isProxy && entry.triangleCount > 0 && entry.materialUpdated < 0)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        /// <summary>현재 보이는 셀 중 가장 오래된 자료 하나만 갱신합니다. readback 없이 공통 128MiB 예산에 포함합니다.</summary>
        public void UpdateMaterial(CommandBuffer commands, ComputeShader shader, CloudHybridFrame frame,
            CloudHybridQualityProfile quality, Texture noise, long targetBytes, int cameraId)
        {
            materialRequested = quality.volumeInspiredSurface;
            materialVisible.Clear();
            if (materialRequested)
            {
                for (int index = Visible.Count - 1; index >= 0 && materialVisible.Count < 8; index--)
                {
                    Entry entry = Visible[index];
                    if (!entry.isProxy && entry.field != null && entry.triangleCount > 0
                        && Vector3.Distance(frame.cameraPosition, entry.bounds.ClosestPoint(frame.cameraPosition)) < 8000f)
                    {
                        materialVisible.Add(entry);
                        entry.materialLastUsed = Time.frameCount;
                        if (entry.oceanParent != null && materialVisible.Count < 8)
                        {
                            materialVisible.Add(entry.oceanParent);
                            entry.oceanParent.materialLastUsed = Time.frameCount;
                        }
                    }
                }
            }
            foreach (Entry entry in entries.Values)
            {
                if (entry.materialField != null && Time.frameCount - entry.materialLastUsed > 2)
                {
                    Bytes -= entry.ReleaseMaterial();
                }
            }
            if (materialFrame != Time.frameCount)
            {
                materialFrame = Time.frameCount;
                materialCameras.Clear();
            }
            if (!materialRequested || materialCameras.Contains(cameraId) || materialCameras.Count >= 2)
            {
                return;
            }
            materialCameras.Add(cameraId);
            Entry selected = null;
            double oldest = double.MaxValue;
            for (int index = 0; index < materialVisible.Count; index++)
            {
                Entry entry = materialVisible[index];
                if (entry.isProxy || entry.field == null || entry.triangleCount == 0)
                {
                    continue;
                }
                if (entry.materialUpdated < oldest)
                {
                    oldest = entry.materialUpdated;
                    selected = entry;
                }
            }
            if (selected == null || Time.realtimeSinceStartupAsDouble - oldest < 0.25)
            {
                return;
            }
            if (selected.materialField == null)
            {
                const long required = 24L * 24 * 24 * 8;
                if (Bytes + targetBytes + required > (long)quality.memoryMiB * 1048576)
                {
                    return;
                }
                selected.AllocateMaterial();
                Bytes += required;
            }
            int kernel = shader.FindKernel("BuildSurfaceMaterial");
            frame.BindGeneration(commands, shader, kernel, noise);
            selected.Bind(commands, shader, kernel);
            frame.BindMaterial(commands, shader, quality);
            commands.SetComputeTextureParam(shader, kernel, "_HybridMaterialWrite", selected.materialField);
            commands.DispatchCompute(shader, kernel, 6, 6, 6);
            selected.materialUpdated = Time.realtimeSinceStartupAsDouble;
        }

        private List<Candidate> candidates { get { return cellView.candidates; } }

        private readonly List<Vector3Int> removal = new List<Vector3Int>();

        private readonly Dictionary<Vector3Int, int> distanceLods = new Dictionary<Vector3Int, int>();

        private readonly Dictionary<Vector3Int, int> screenLods = new Dictionary<Vector3Int, int>();

        // 계획 경계는 첫 점유 결과에서 고정합니다. LOD마다 다른 AABB로 우선순위가 왕복하는 것을 막습니다.
        private readonly Dictionary<Vector3Int, Bounds> planningBounds = new Dictionary<Vector3Int, Bounds>();

        private readonly HashSet<Vector3Int> currentCells = new HashSet<Vector3Int>();

        private readonly Dictionary<Vector3Int, float> candidateDistances = new Dictionary<Vector3Int, float>();

        private readonly BackToFront visibleOrder = new BackToFront(Vector3.zero);

        private readonly ImportanceOrder importanceOrder = new ImportanceOrder();

        private bool packedMesh;

        private int rootSteps;

        public readonly List<Entry> Visible = new List<Entry>();

        public long Bytes { get; private set; }

        public int Builds { get; private set; }

        public int Failures { get; private set; }

        public int Missing { get; private set; }

        public int ResidencyMissing { get; private set; }

        public int PendingCount { get { return pending.Count + transitions.Count; } }

        /// <summary>종류별 논리 셀과 실제 비어 있지 않은 메시 수를 진단에 제공합니다.</summary>
        public int[] PopulationCounts()
        {
            int[] counts = new int[6];
            foreach (Entry entry in entries.Values)
            {
                int offset = entry.key.z * 2;
                counts[offset]++;
                if (entry.triangleCount > 0)
                {
                    counts[offset + 1]++;
                }
            }

            return counts;
        }

        private int shapeHash;

        private int fieldKernel;

        private int meshKernel;

        private int refineKernel;

        private int workKernel;

        private int adaptiveKernel;

        private int occupiedKernel;

        private int finishKernel;

        private int oceanKernel;

        private int oceanVerticesKernel;

        private readonly RenderTexture oceanHeightFallback;

        private int lastBuildFrame = -1;

        /// <summary>실제 사용할 필드·표면·보정·간접 인수 커널을 한 번 확인합니다.</summary>
        public CloudHybridMeshCache(ComputeShader shader)
        {
            fieldKernel = shader.FindKernel("BuildField");
            meshKernel = shader.FindKernel("EmitSurface");
            refineKernel = shader.FindKernel("RefineSurface");
            workKernel = shader.FindKernel("BuildWorkArgs");
            adaptiveKernel = shader.FindKernel("AdaptiveSurface");
            occupiedKernel = shader.FindKernel("BuildOccupiedBounds");
            finishKernel = shader.FindKernel("FinishMesh");
            oceanKernel = shader.FindKernel("EmitOceanSurface");
            oceanVerticesKernel = shader.FindKernel("BuildOceanVertices");
            oceanHeightFallback = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            oceanHeightFallback.enableRandomWrite = true;
            oceanHeightFallback.name = "Hybrid disabled ocean UAV";
            oceanHeightFallback.Create();
            Bytes = 16;
        }

        /// <summary>원식이 바뀔 때만 무효화하고 가까운 후보부터 제한된 생성을 예약합니다.</summary>
        public void Prepare(CommandBuffer commands, ComputeShader shader, CloudHybridFrame frame,
            CloudHybridQualityProfile quality, Camera camera, Texture noise, long targetBytes, bool allowBuild = true)
        {
            bool requestedMorph = quality.stableMeshStreaming && quality.oceanLodMorph;
            if (shapeHash != frame.shapeHash || packedMesh != quality.packedMesh || rootSteps != quality.rootRefinementSteps
                || stableStreaming != quality.stableMeshStreaming || morphSupport != requestedMorph)
            {
                Clear();
                shapeHash = frame.shapeHash;
                packedMesh = quality.packedMesh;
                rootSteps = quality.rootRefinementSteps;
                stableStreaming = quality.stableMeshStreaming;
                morphSupport = requestedMorph;
            }

            ReleaseEmptyEntries();
            if (!stableStreaming)
            {
                CompleteJobs(quality);
            }
            CollectCandidates(frame, quality, camera);
            long budget = (long)quality.memoryMiB * 1048576 - targetBytes;
            if (quality.screenSpaceLod)
            {
                PlanScreenGrids(Math.Max(0, budget * 3 / 4), quality);
            }
            else
            {
                PlanGrids(Math.Max(0, budget * 3 / 4));
            }
            if (stableStreaming)
            {
                if (quality.screenSpaceLod)
                {
                    StabilizePlans(Math.Max(0, budget * 3 / 4), quality);
                }
                currentPlans.Clear();
                foreach (Candidate candidate in candidates)
                {
                    currentPlans[candidate.key] = candidate;
                }
                AdvanceTransitions(quality);
                CompleteJobs(quality);
            }
            Trim(budget, quality.maximumCells);
            if (allowBuild)
            {
                // 먼저 16격자로 상주시킨 다음 32/64 격자로 단계적으로 품질을 높입니다.
                for (int phase = 0; phase < 2 && pending.Count < quality.buildsInFlight; phase++)
                {
                    foreach (Candidate candidate in candidates)
                    {
                        if (pending.Count >= quality.buildsInFlight)
                        {
                            break;
                        }
                        bool exists = entries.TryGetValue(candidate.key, out Entry existing);
                        bool refresh = false;
                        if (exists && existing.adaptive && Time.realtimeSinceStartupAsDouble - existing.buildTime > 2f)
                        {
                            float movement = Mathf.Max(800f, candidate.distance * 0.35f);
                            refresh = Vector3.Distance(frame.cameraPosition, existing.buildCamera) > movement;
                        }
                        if (exists && ((existing.grid == candidate.grid && existing.adaptive == candidate.adaptive
                            && (!existing.adaptive || (Mathf.Approximately(existing.errorPixels, quality.geometryErrorPixels)
                                && existing.adaptiveLevels == quality.adaptiveLevels
                                && existing.correctDisplacement == quality.correctDisplacedVertices)) && !refresh)
                            || (existing.countsReceived && existing.triangleCount == 0)))
                        {
                            continue;
                        }
                        if ((phase == 0 && exists) || (phase == 1 && !exists)
                            || IsPending(candidate.key) || transitions.ContainsKey(candidate.key) || failedCells.Contains(candidate.key))
                        {
                            continue;
                        }
                        if (!exists && entries.Count + pending.Count >= quality.maximumCells)
                        {
                            continue;
                        }
                        int grid = 16;
                        if (exists)
                        {
                            grid = Mathf.Min(candidate.grid, existing.grid * 2);
                        }
                        bool subdivide = candidate.adaptive && grid >= 32;
                        long expected = ExpectedBytes(grid, candidate.key.z, subdivide);
                        if (Bytes + expected > budget)
                        {
                            continue;
                        }
                        Entry entry = new Entry(candidate.key, candidate.bounds, grid, false, packedMesh, subdivide, morphSupport);
                        entry.oceanHeightFallback = oceanHeightFallback;
                        entry.errorPixels = quality.geometryErrorPixels;
                        entry.adaptiveLevels = quality.adaptiveLevels;
                        entry.correctDisplacement = quality.correctDisplacedVertices;
                        entry.buildCamera = frame.cameraPosition;
                        entry.buildForward = camera.transform.forward;
                        entry.buildWind = frame.wind;
                        entry.buildFocal = camera.pixelHeight / (2f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f));
                        entry.buildTime = Time.realtimeSinceStartupAsDouble;
                        entry.rootSteps = rootSteps;
                        if (candidate.key.z == 0)
                        {
                            entry.rootSteps = 0;
                        }
                        entry.lastUsed = Time.frameCount;
                        pending.Add(entry);
                        Bytes += entry.Bytes;
                    }
                }
                if (lastBuildFrame != Time.frameCount)
                {
                    AdvanceJobs(commands, shader, frame, quality, noise);
                    lastBuildFrame = Time.frameCount;
                }
            }
            Visible.Clear();
            Missing = 0;
            ResidencyMissing = 0;
            foreach (Candidate candidate in candidates)
            {
                if (entries.TryGetValue(candidate.key, out Entry entry) && entry.ready)
                {
                    entry.requestedGrid = candidate.requestedGrid;
                    entry.plannedGrid = candidate.grid;
                    entry.projectedPixels = candidate.projectedPixels;
                    entry.estimatedError = candidate.estimatedError;
                    entry.priority = candidate.priority;
                    entry.lastUsed = Time.frameCount;
                    if (candidate.visible)
                    {
                        Visible.Add(entry);
                    }
                }
                else
                {
                    ResidencyMissing++;
                    if (candidate.visible)
                    {
                        Missing++;
                        if (!proxies.TryGetValue(candidate.key, out Entry proxy))
                        {
                            proxy = new Entry(candidate.key, candidate.bounds, 16, true);
                            proxies.Add(candidate.key, proxy);
                        }
                        proxy.requestedGrid = candidate.requestedGrid;
                        proxy.plannedGrid = candidate.grid;
                        Visible.Add(proxy);
                    }
                }
            }

            visibleOrder.SetCamera(frame.cameraPosition);
            Visible.Sort(visibleOrder);
        }

        /// <summary>빈 셀의 메타데이터를 먼저 회수하여 현재 예산 계획에 실제 소유 바이트를 사용합니다.</summary>
        private void ReleaseEmptyEntries()
        {
            foreach (Entry existing in entries.Values)
            {
                if (existing.countsReceived && existing.triangleCount == 0 && existing.Bytes > 0)
                {
                    Bytes -= existing.Bytes;
                    existing.ReleaseEmptyData();
                }
            }
        }

        /// <summary>완료·진행 중 작업을 현재 프레임의 배정과 대조합니다. 폐기된 목표는 표시 버퍼를 덮어쓰지 않습니다.</summary>
        private void CompleteJobs(CloudHybridQualityProfile quality)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Entry entry = pending[i];
                Candidate plan = default(Candidate);
                if (stableStreaming)
                {
                    if (!currentPlans.TryGetValue(entry.key, out plan))
                    {
                        if (stablePlans.TryGetValue(entry.key, out StablePlan recent)
                            && quality.StreamingTime - recent.lastSeen < 0.1)
                        {
                            continue;
                        }
                        DiscardJob(i);
                        continue;
                    }
                    entries.TryGetValue(entry.key, out Entry displayed);
                    if (!JobMatchesPlan(entry, displayed, plan, quality))
                    {
                        DiscardJob(i);
                        continue;
                    }
                }
                if (!entry.ready && !entry.failed)
                {
                    continue;
                }

                pending.RemoveAt(i);
                if (entry.failed)
                {
                    Bytes -= entry.Bytes;
                    entry.Dispose();
                    Failures++;
                    failedCells.Add(entry.key);
                    continue;
                }

                if (entry.countsReceived && entry.triangleCount == 0)
                {
                    long previousBytes = entry.Bytes;
                    entry.ReleaseEmptyData();
                    Bytes -= previousBytes;
                }

                entry.adoptedTargetGrid = plan.grid;
                if (!stableStreaming)
                {
                    entry.adoptedTargetGrid = entry.grid;
                }
                PublishEntry(entry, quality);
                Builds++;
            }
        }

        /// <summary>최소 상주는 유지하고, 세밀화 중간 단계는 현재 목표 쪽으로 진행할 때만 채택합니다.</summary>
        private bool JobMatchesPlan(Entry job, Entry displayed, Candidate plan, CloudHybridQualityProfile quality)
        {
            if (job.adaptive && (!Mathf.Approximately(job.errorPixels, quality.geometryErrorPixels)
                || job.adaptiveLevels != quality.adaptiveLevels || job.correctDisplacement != quality.correctDisplacedVertices))
            {
                return false;
            }
            if (displayed == null)
            {
                return job.grid <= plan.grid;
            }
            if (job.grid > displayed.grid)
            {
                return job.grid <= plan.grid && plan.grid > displayed.grid;
            }
            if (job.grid < displayed.grid)
            {
                return job.grid >= plan.grid && plan.grid < displayed.grid;
            }
            return job.grid == plan.grid && job.adaptive == plan.adaptive;
        }

        /// <summary>이미 제출된 GPU 자원도 Unity의 지연 해제에 맡기며 콜백은 disposed 상태를 확인합니다.</summary>
        private void DiscardJob(int index)
        {
            Entry entry = pending[index];
            pending.RemoveAt(index);
            Bytes -= entry.Bytes;
            entry.Dispose();
            DiscardedJobs++;
        }

        /// <summary>새 운해는 가장 세밀한 삼각형 하나로 연결하고 다른 종류는 검증된 목표만 즉시 교체합니다.</summary>
        private void PublishEntry(Entry entry, CloudHybridQualityProfile quality)
        {
            double now = quality.StreamingTime;
            entries.TryGetValue(entry.key, out Entry previous);
            entry.publishedAt = now;
            entry.presentationVersion = ++presentationVersion;
            if (previous != null && entry.key.z == 0 && morphSupport && previous.grid != entry.grid
                && previous.oceanHeights != null && entry.oceanHeights != null && previous.triangleCount > 0 && entry.triangleCount > 0)
            {
                OceanTransition transition = new OceanTransition();
                transition.fine = entry;
                transition.coarse = previous;
                transition.startWeight = 0f;
                transition.targetWeight = 1f;
                if (entry.grid < previous.grid)
                {
                    transition.fine = previous;
                    transition.coarse = entry;
                    transition.startWeight = 1f;
                    transition.targetWeight = 0f;
                }
                transition.destination = entry;
                transition.started = now;
                transition.duration = quality.oceanMorphSeconds;
                transition.fine.oceanParent = transition.coarse;
                transition.fine.oceanFineWeight = transition.startWeight;
                transition.fine.transitionTargetGrid = entry.grid;
                entries[entry.key] = transition.fine;
                transitions[entry.key] = transition;
                return;
            }
            if (previous != null)
            {
                Bytes -= previous.Bytes;
                previous.Dispose();
            }
            entries[entry.key] = entry;
        }

        /// <summary>계획 반전도 현재 높이에서 시작합니다. 완료 전 두 번째 메시 작업으로 모양을 다시 덮어쓰지 않습니다.</summary>
        private void AdvanceTransitions(CloudHybridQualityProfile quality)
        {
            double now = quality.StreamingTime;
            completedTransitions.Clear();
            foreach (KeyValuePair<Vector3Int, OceanTransition> pair in transitions)
            {
                OceanTransition transition = pair.Value;
                if (currentPlans.TryGetValue(pair.Key, out Candidate plan))
                {
                    float target = 0f;
                    if (plan.grid > transition.coarse.grid)
                    {
                        target = 1f;
                    }
                    if (target != transition.targetWeight)
                    {
                        transition.startWeight = transition.fine.oceanFineWeight;
                        transition.targetWeight = target;
                        transition.started = now;
                        transition.duration = Mathf.Max(0.05f, quality.oceanMorphSeconds * Mathf.Abs(target - transition.startWeight));
                        transition.destination = transition.coarse;
                        if (target > 0.5f)
                        {
                            transition.destination = transition.fine;
                        }
                        transition.fine.transitionTargetGrid = transition.destination.grid;
                    }
                }
                float progress = Mathf.Clamp01((float)((now - transition.started) / transition.duration));
                transition.fine.oceanFineWeight = Mathf.Lerp(transition.startWeight, transition.targetWeight,
                    Mathf.SmoothStep(0f, 1f, progress));
                if (progress >= 1f)
                {
                    Entry retained = transition.fine;
                    if (transition.destination == transition.fine)
                    {
                        retained = transition.coarse;
                    }
                    transition.fine.oceanParent = null;
                    transition.destination.oceanFineWeight = 1f;
                    transition.destination.transitionTargetGrid = 0;
                    entries[pair.Key] = transition.destination;
                    Bytes -= retained.Bytes;
                    retained.Dispose();
                    completedTransitions.Add(pair.Key);
                }
            }
            foreach (Vector3Int key in completedTransitions)
            {
                transitions.Remove(key);
            }
        }

        /// <summary>한 프레임의 생성량을 Z 슬랩 수로 제한하며 동기 읽기를 하지 않습니다.</summary>
        private void AdvanceJobs(CommandBuffer commands, ComputeShader shader, CloudHybridFrame frame,
            CloudHybridQualityProfile quality, Texture noise)
        {
            int remaining = quality.buildSlicesPerFrame;
            int jobsLeft = pending.Count;
            bool adaptiveWorked = false;
            foreach (Entry entry in pending)
            {
                int allowance = Mathf.Max(1, remaining / Mathf.Max(1, jobsLeft));
                jobsLeft--;
                if (remaining > 0 && entry.stage == 1 && entry.oceanHeights != null && !entry.oceanHeightsBuilt)
                {
                    frame.BindGeneration(commands, shader, oceanVerticesKernel, noise);
                    entry.Bind(commands, shader, oceanVerticesKernel);
                    int groups = (entry.grid + 4) / 4;
                    commands.DispatchCompute(shader, oceanVerticesKernel, groups, 1, groups);
                    entry.oceanHeightsBuilt = true;
                    remaining--;
                    continue;
                }
                if (remaining > 0 && entry.stage == 3 && entry.adaptive && !adaptiveWorked)
                {
                    frame.BindGeneration(commands, shader, workKernel, noise);
                    entry.Bind(commands, shader, workKernel);
                    commands.SetComputeVectorParam(shader, "_AdaptiveSettings", new Vector4(entry.errorPixels, entry.workStart, quality.adaptiveTrianglesPerFrame, 0f));
                    commands.DispatchCompute(shader, workKernel, 1, 1, 1);
                    frame.BindGeneration(commands, shader, adaptiveKernel, noise);
                    entry.Bind(commands, shader, adaptiveKernel);
                    commands.DispatchCompute(shader, adaptiveKernel, entry.arguments, 44u);
                    entry.workStart += quality.adaptiveTrianglesPerFrame;
                    adaptiveWorked = true;
                    remaining--;
                    if (entry.workStart >= entry.capacity)
                    {
                        entry.stage = 4;
                        FinishEntry(commands, shader, entry);
                    }
                    continue;
                }
                if (remaining > 0 && entry.stage == 2 && entry.rootSteps > 0 && entry.key.z > 0)
                {
                    if (quality.indirectRefinement || entry.adaptive)
                    {
                        entry.Bind(commands, shader, workKernel);
                        commands.DispatchCompute(shader, workKernel, 1, 1, 1);
                    }
                    frame.BindGeneration(commands, shader, refineKernel, noise);
                    entry.Bind(commands, shader, refineKernel);
                    if (quality.indirectRefinement || entry.adaptive)
                    {
                        commands.DispatchCompute(shader, refineKernel, entry.arguments, 32u);
                    }
                    else
                    {
                        commands.DispatchCompute(shader, refineKernel, (entry.capacity * 3 + 63) / 64, 1, 1);
                    }
                    entry.stage = 3;
                    if (!entry.adaptive)
                    {
                        FinishEntry(commands, shader, entry);
                    }
                    remaining--;
                    continue;
                }
                if (remaining <= 0 || entry.stage >= 2)
                {
                    continue;
                }

                int kernel = fieldKernel;
                int totalSlices = entry.grid + 1;
                if (entry.stage == 1)
                {
                    kernel = meshKernel;
                    if (entry.key.z == 0)
                    {
                        kernel = oceanKernel;
                    }
                    totalSlices = entry.grid;
                }

                int slices = Mathf.Min(allowance, totalSlices - entry.slice);
                frame.BindGeneration(commands, shader, kernel, noise);
                entry.Bind(commands, shader, kernel);
                commands.SetComputeIntParam(shader, "_HybridSliceStart", entry.slice);
                commands.SetComputeIntParam(shader, "_HybridSliceCount", slices);
                int groupsY = (entry.grid + 4) / 4;
                if (kernel == oceanKernel)
                {
                    groupsY = 1;
                }

                commands.DispatchCompute(shader, kernel, (entry.grid + 4) / 4,
                    groupsY, (slices + 3) / 4);
                entry.slice += slices;
                remaining -= slices;
                if (entry.slice >= totalSlices)
                {
                    entry.slice = 0;
                    entry.stage++;
                    if (entry.stage == 2 && entry.rootSteps == 0)
                    {
                        if (entry.adaptive)
                        {
                            entry.stage = 3;
                        }
                        else
                        {
                            FinishEntry(commands, shader, entry);
                        }
                    }
                }
            }
        }

        /// <summary>모든 정점 쓰기 이후에만 간접 인수를 발행합니다. readback은 여전히 계측용이며 ready의 조건이 아닙니다.</summary>
        private void FinishEntry(CommandBuffer commands, ComputeShader shader, Entry entry)
        {
            entry.Bind(commands, shader, occupiedKernel);
            commands.DispatchCompute(shader, occupiedKernel, 1, 1, 1);
            entry.Bind(commands, shader, finishKernel);
            commands.DispatchCompute(shader, finishKernel, 1, 1, 1);
            entry.ready = true;
            commands.RequestAsyncReadback(entry.counts, entry.OnCountsReady);
        }

        /// <summary>CPU는 난수를 복제하지 않고 보수적 셀 경계만 계산합니다. 실제 점유/형태는 GPU가 결정합니다.</summary>
        private void CollectCandidates(CloudHybridFrame frame, CloudHybridQualityProfile quality, Camera camera)
        {
            cellView.Update(frame, quality, camera);
            currentCells.Clear();
            candidateDistances.Clear();
            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate candidate = candidates[i];
                Entry known;
                entries.TryGetValue(candidate.key, out known);
                Bounds priorityBounds = candidate.bounds;
                Bounds measured;
                bool measuredBounds = planningBounds.TryGetValue(candidate.key, out measured);
                if (!measuredBounds && known != null && known.hasOccupiedBounds)
                {
                    measured = known.occupiedBounds;
                    planningBounds[candidate.key] = measured;
                    measuredBounds = true;
                }
                if (measuredBounds)
                {
                    float padding = frame.style.shape.z + frame.style.detail.y + 200f;
                    priorityBounds = new Bounds(measured.center, measured.size + Vector3.one * padding * 2f);
                    candidate.projectedPixels = cellView.ProjectedPixels(priorityBounds, frame.origin);
                }
                float surfaceDistance = Vector3.Distance(frame.cameraPosition, priorityBounds.ClosestPoint(frame.cameraPosition));
                float focal = camera.pixelHeight / (2f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f));
                // 구역 대각선/grid²은 곡률을 가정한 계획용 근사입니다. 실제 메시의 픽셀 오차 측정이 아닙니다.
                candidate.estimatedError = candidate.bounds.size.magnitude * focal / Mathf.Max(250f, surfaceDistance);
                candidate.priority = candidate.projectedPixels / (1f + surfaceDistance / 6000f);
                candidate.screenFraction = candidate.projectedPixels / Mathf.Max(1, camera.pixelWidth * camera.pixelHeight);
                if (known != null && known.grid >= 64)
                {
                    candidate.priority *= 1.1f;
                }
                if (!candidate.visible)
                {
                    candidate.priority = 0f;
                }
                int previous;
                if (!quality.UsesStudyGrid && quality.lodHysteresis && distanceLods.TryGetValue(candidate.key, out previous))
                {
                    float ratio = quality.lodHysteresisRatio;
                    if (previous >= quality.nearGrid && candidate.distance < quality.middleDistance * (1f + ratio))
                    {
                        candidate.grid = quality.nearGrid;
                    }
                    else if (previous <= quality.farGrid && candidate.distance > quality.farDistance * (1f - ratio))
                    {
                        candidate.grid = quality.farGrid;
                    }
                    else if (previous == quality.middleGrid && candidate.distance > quality.middleDistance * (1f - ratio)
                        && candidate.distance < quality.farDistance * (1f + ratio))
                    {
                        candidate.grid = quality.middleGrid;
                    }
                }
                candidate.requestedGrid = candidate.grid;
                distanceLods[candidate.key] = candidate.grid;
                currentCells.Add(candidate.key);
                candidateDistances[candidate.key] = candidate.distance;
                candidates[i] = candidate;
            }
            removal.Clear();
            foreach (Vector3Int key in distanceLods.Keys)
            {
                if (!currentCells.Contains(key))
                {
                    removal.Add(key);
                }
            }
            foreach (Vector3Int key in removal)
            {
                distanceLods.Remove(key);
                screenLods.Remove(key);
            }
            if (quality.screenSpaceLod)
            {
                candidates.Sort(importanceOrder);
            }
        }

        /// <summary>확정 빈 셀은 0바이트, 나머지는 실제 할당 상한으로 계획합니다. 미지 셀을 빈 셀로 추측하지 않습니다.</summary>
        private long PlannedBytes(Candidate candidate, int grid, bool adaptive)
        {
            Entry known;
            if (entries.TryGetValue(candidate.key, out known) && known.countsReceived && known.triangleCount == 0)
            {
                return 0;
            }
            return ExpectedBytes(grid, candidate.key.z, adaptive);
        }

        /// <summary>모든 셀의 최소 상주를 먼저 확보하고 보이는 큰 구름에 제한된 높은 LOD/세분화 예산을 배분합니다.</summary>
        private void PlanScreenGrids(long budget, CloudHybridQualityProfile quality)
        {
            long used = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                Candidate candidate = candidates[index];
                candidate.grid = 16;
                candidate.adaptive = false;
                int desired = 16;
                if (candidate.visible && candidate.projectedPixels > 64f)
                {
                    while (desired < quality.nearGrid && candidate.estimatedError / (desired * desired) > quality.geometryErrorPixels)
                    {
                        desired *= 2;
                    }
                }
                candidate.requestedGrid = desired;
                int previous;
                if (candidate.visible && screenLods.TryGetValue(candidate.key, out previous))
                {
                    if (previous == 64 && candidate.estimatedError / 1024f > quality.geometryErrorPixels * 0.8f)
                    {
                        desired = 64;
                    }
                    else if (previous == 16 && candidate.estimatedError / 256f < quality.geometryErrorPixels * 1.2f)
                    {
                        desired = 16;
                    }
                    else if (previous == 32 && candidate.estimatedError / 256f > quality.geometryErrorPixels * 0.8f
                        && candidate.estimatedError / 1024f < quality.geometryErrorPixels * 1.2f)
                    {
                        desired = 32;
                    }
                }
                candidate.requestedGrid = desired;
                screenLods[candidate.key] = desired;
                used += PlannedBytes(candidate, 16, false);
                candidates[index] = candidate;
            }
            int high = 0;
            int subdivided = 0;
            int detailed = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                Candidate candidate = candidates[index];
                long current = PlannedBytes(candidate, 16, false);
                if (current == 0)
                {
                    continue;
                }
                for (int grid = 32; grid <= candidate.requestedGrid; grid *= 2)
                {
                    // 연속 운해의 높이장 타일이 상층 구름의 정밀도 슬롯을 전부 차지하지 않게 합니다.
                    // 운해도 동일 바이트 상한을 따르지만 3D 구름 슬롯과는 독립적으로 계획합니다.
                    if (candidate.key.z != 0 && grid == 32 && detailed >= quality.screenDetailedCells)
                    {
                        break;
                    }
                    if (candidate.key.z != 0 && grid == 64 && high >= quality.screenHighDetailCells)
                    {
                        break;
                    }
                    long next = PlannedBytes(candidate, grid, false);
                    if (used - current + next > budget)
                    {
                        break;
                    }
                    used += next - current;
                    current = next;
                    candidate.grid = grid;
                    if (candidate.key.z != 0 && grid == 32)
                    {
                        detailed++;
                    }
                    if (candidate.key.z != 0 && grid == 64)
                    {
                        high++;
                    }
                }
                if (quality.adaptiveSubdivision && candidate.key.z == 1 && candidate.grid >= 32
                    && candidate.screenFraction > 0.03f && subdivided < quality.adaptiveCells)
                {
                    long refined = PlannedBytes(candidate, candidate.grid, true);
                    if (used - current + refined <= budget)
                    {
                        used += refined - current;
                        candidate.adaptive = true;
                        subdivided++;
                    }
                }
                candidates[index] = candidate;
            }
        }

        /// <summary>교체용 여유 메모리를 남기고 먼 셀부터 LOD를 낮춰 필수 셀 전체가 예산 안에 들어오게 합니다.</summary>
        private void PlanGrids(long budget)
        {
            long expected = 0;
            foreach (Candidate candidate in candidates)
            {
                expected += ExpectedBytes(candidate.grid, candidate.key.z);
            }

            for (int pass = 0; pass < 2 && expected > budget; pass++)
            {
                for (int i = candidates.Count - 1; i >= 0 && expected > budget; i--)
                {
                    Candidate candidate = candidates[i];
                    if (candidate.grid > 16)
                    {
                        expected -= ExpectedBytes(candidate.grid, candidate.key.z);
                        candidate.grid /= 2;
                        expected += ExpectedBytes(candidate.grid, candidate.key.z);
                        candidates[i] = candidate;
                    }
                }
            }
        }

        /// <summary>실제 배정에 체류 시간과 승격 여유를 적용합니다. 매 프레임 탐욕 배정의 작은 순위 변화가 메시 왕복으로 이어지지 않습니다.</summary>
        private void StabilizePlans(long budget, CloudHybridQualityProfile quality)
        {
            double now = quality.StreamingTime;
            long used = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                Candidate candidate = candidates[index];
                if (!stablePlans.TryGetValue(candidate.key, out StablePlan state))
                {
                    state = new StablePlan();
                    if (entries.TryGetValue(candidate.key, out Entry displayed))
                    {
                        state.grid = displayed.grid;
                    }
                    state.observed = candidate.grid;
                    state.observedSince = now;
                    stablePlans.Add(candidate.key, state);
                }
                state.lastSeen = now;
                if (state.observed != candidate.grid)
                {
                    state.observed = candidate.grid;
                    state.observedSince = now;
                }
                bool settled = now - state.observedSince >= quality.lodPlanSettleSeconds;
                bool resident = now - state.changedAt >= quality.lodMinimumResidenceSeconds;
                if (settled && resident && candidate.grid < state.grid && !transitions.ContainsKey(candidate.key))
                {
                    state.grid = candidate.grid;
                    state.changedAt = now;
                }
                candidate.grid = state.grid;
                candidate.adaptive = candidate.adaptive && candidate.grid >= 32;
                used += PlannedBytes(candidate, candidate.grid, candidate.adaptive);
                candidates[index] = candidate;
            }

            bool pressure = used > budget;
            // 실제 최소 상주량이 증가한 경우만 낮은 우선순위부터 즉시 양보합니다.
            for (int pass = 0; pass < 2 && used > budget; pass++)
            {
                for (int index = candidates.Count - 1; index >= 0 && used > budget; index--)
                {
                    Candidate candidate = candidates[index];
                    if (candidate.grid <= 16 && !candidate.adaptive)
                    {
                        continue;
                    }
                    used -= PlannedBytes(candidate, candidate.grid, candidate.adaptive);
                    if (candidate.adaptive)
                    {
                        candidate.adaptive = false;
                    }
                    else
                    {
                        candidate.grid /= 2;
                    }
                    StablePlan state = stablePlans[candidate.key];
                    state.grid = candidate.grid;
                    state.changedAt = now;
                    used += PlannedBytes(candidate, candidate.grid, candidate.adaptive);
                    candidates[index] = candidate;
                }
            }

            int detailed = 0;
            int high = 0;
            foreach (Candidate candidate in candidates)
            {
                if (candidate.key.z != 0 && candidate.grid >= 32)
                {
                    detailed++;
                    if (candidate.grid >= 64)
                    {
                        high++;
                    }
                }
            }
            for (int index = 0; index < candidates.Count && !pressure; index++)
            {
                Candidate candidate = candidates[index];
                StablePlan state = stablePlans[candidate.key];
                if (state.observed <= state.grid || transitions.ContainsKey(candidate.key)
                    || now - state.observedSince < quality.lodPlanSettleSeconds
                    || now - state.changedAt < quality.lodMinimumResidenceSeconds)
                {
                    continue;
                }
                int grid = state.grid * 2;
                if (candidate.key.z != 0 && ((grid == 32 && detailed >= quality.screenDetailedCells)
                    || (grid == 64 && high >= quality.screenHighDetailCells)))
                {
                    continue;
                }
                long next = PlannedBytes(candidate, grid, candidate.adaptive);
                long previous = PlannedBytes(candidate, candidate.grid, candidate.adaptive);
                if (used - previous + next > budget * 9 / 10)
                {
                    continue;
                }
                used += next - previous;
                candidate.grid = grid;
                state.grid = grid;
                state.changedAt = now;
                candidates[index] = candidate;
                if (candidate.key.z != 0)
                {
                    if (grid == 32)
                    {
                        detailed++;
                    }
                    else
                    {
                        high++;
                    }
                }
            }
            removal.Clear();
            foreach (KeyValuePair<Vector3Int, StablePlan> pair in stablePlans)
            {
                if (now - pair.Value.lastSeen > 2.0 && !entries.ContainsKey(pair.Key) && !IsPending(pair.Key))
                {
                    removal.Add(pair.Key);
                }
            }
            foreach (Vector3Int key in removal)
            {
                stablePlans.Remove(key);
            }
        }

        /// <summary>같은 셀의 중복 생성과 일시적인 두 LOD 작업을 막습니다.</summary>
        private bool IsPending(Vector3Int key)
        {
            foreach (Entry entry in pending)
            {
                if (entry.key == key)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>새로운 카메라 창 밖의 자원을 우선 해제합니다. 현재 프레임에 필요한 셀은 유지합니다.</summary>
        private void Trim(long budget, int maximum)
        {
            removal.Clear();
            foreach (KeyValuePair<Vector3Int, Entry> pair in entries)
            {
                bool visible = currentCells.Contains(pair.Key);

                if (!visible && (Bytes > budget * 0.7f || entries.Count >= maximum
                    || Time.frameCount - pair.Value.lastUsed > 300))
                {
                    removal.Add(pair.Key);
                }
            }

            foreach (Vector3Int key in removal)
            {
                RemoveEntry(key);
            }

            // 해상도나 두 번째 카메라가 예산을 줄이면 먼 자료를 해제하고 준비 중 기존 경로로 복귀합니다.
            while (Bytes > budget && entries.Count > 0)
            {
                Entry selected = null;
                float selectedDistance = -1f;
                foreach (Entry entry in entries.Values)
                {
                    float distance = float.MaxValue;
                    float knownDistance;
                    if (candidateDistances.TryGetValue(entry.key, out knownDistance))
                    {
                        distance = knownDistance;
                    }

                    if (entry.Bytes > 0 && distance > selectedDistance)
                    {
                        selected = entry;
                        selectedDistance = distance;
                    }
                }

                if (selected == null)
                {
                    break;
                }

                RemoveEntry(selected.key);
            }

            for (int i = pending.Count - 1; i >= 0 && Bytes > budget; i--)
            {
                Entry entry = pending[i];
                pending.RemoveAt(i);
                Bytes -= entry.Bytes;
                entry.Dispose();
            }
        }

        /// <summary>강제 퇴출도 전환의 두 소유자를 함께 반환합니다. 부모 자료를 별도 사전에 남기지 않습니다.</summary>
        private void RemoveEntry(Vector3Int key)
        {
            if (transitions.TryGetValue(key, out OceanTransition transition))
            {
                transition.fine.oceanParent = null;
                Bytes -= transition.coarse.Bytes;
                transition.coarse.Dispose();
                transitions.Remove(key);
                EmergencyTransitionReleases++;
            }
            Entry entry = entries[key];
            Bytes -= entry.Bytes;
            entry.Dispose();
            entries.Remove(key);
            planningBounds.Remove(key);
        }

        /// <summary>할당 전에 교체 중인 이전 자료를 포함한 상한을 검사합니다.</summary>
        private long ExpectedBytes(int grid, int kind, bool adaptive = false)
        {
            long side = grid + 1;
            int trianglesPerColumn = 24;
            if (kind == 0)
            {
                trianglesPerColumn = 4;
            }

            int stride = 72;
            if (packedMesh)
            {
                stride = 36;
            }
            long mesh = (long)grid * grid * trianglesPerColumn * stride;
            if (adaptive)
            {
                mesh *= 2;
            }
            long heights = 0;
            if (kind == 0 && morphSupport)
            {
                heights = side * side * 16;
            }
            return side * side * side * 8 + mesh + heights + 120;
        }

        /// <summary>형태 변경과 패스 종료가 같은 소유 자원 해제 경로를 사용합니다.</summary>
        private void Clear()
        {
            foreach (OceanTransition transition in transitions.Values)
            {
                transition.fine.oceanParent = null;
                transition.coarse.Dispose();
            }
            transitions.Clear();
            stablePlans.Clear();
            currentPlans.Clear();
            completedTransitions.Clear();
            foreach (Entry entry in entries.Values)
            {
                entry.Dispose();
            }

            foreach (Entry entry in pending)
            {
                entry.Dispose();
            }

            entries.Clear();
            proxies.Clear();
            failedCells.Clear();
            pending.Clear();
            Visible.Clear();
            distanceLods.Clear();
            materialVisible.Clear();
            materialRequested = false;
            materialFrame = -1;
            materialCameras.Clear();
            screenLods.Clear();
            planningBounds.Clear();
            currentCells.Clear();
            candidateDistances.Clear();
            Bytes = 16;
        }

        /// <summary>공유 노이즈는 소유하지 않으며 생성한 필드와 버퍼만 해제합니다.</summary>
        public void Dispose()
        {
            Clear();
            CloudRenderTargets.Release(oceanHeightFallback);
            Bytes = 0;
        }

        /// <summary>프리멀티플라이 합성을 위해 먼 몸체부터 적용합니다.</summary>
        private sealed class BackToFront : IComparer<Entry>
        {
            private Vector3 camera;

            /// <summary>현재 절대 카메라 위치를 고정합니다.</summary>
            public BackToFront(Vector3 position)
            {
                camera = position;
            }

            /// <summary>카메라가 바뀌어도 매 프레임 comparer를 할당하지 않습니다.</summary>
            public void SetCamera(Vector3 position)
            {
                camera = position;
            }

            /// <summary>셀 중앙의 거리로 서로 분리된 몸체의 합성 순서를 정합니다.</summary>
            public int Compare(Entry first, Entry second)
            {
                return (second.bounds.center - camera).sqrMagnitude.CompareTo((first.bounds.center - camera).sqrMagnitude);
            }
        }

        /// <summary>투영된 경계 중요도를 우선하고 동점은 절대 셀 ID로 고정합니다.</summary>
        private sealed class ImportanceOrder : IComparer<Candidate>
        {
            /// <summary>화면 밖 예측 셀은 저해상도로 유지하며 표시 셀을 먼저 준비합니다.</summary>
            public int Compare(Candidate first, Candidate second)
            {
                int result = second.priority.CompareTo(first.priority);
                if (result == 0)
                {
                    result = first.distance.CompareTo(second.distance);
                }
                if (result == 0)
                {
                    result = first.key.z.CompareTo(second.key.z);
                }
                if (result == 0)
                {
                    result = first.key.x.CompareTo(second.key.x);
                }
                if (result == 0)
                {
                    result = first.key.y.CompareTo(second.key.y);
                }
                return result;
            }
        }
    }
}
