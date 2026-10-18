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

            /// <summary>동일한 미터 격자를 밀도 조회와 등가면 생성에서 공유합니다.</summary>
            public Entry(Vector3Int cell, Bounds region, int resolution, bool proxy = false, bool packedMesh = false, bool subdivide = false)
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
                properties.SetVector("_HybridObject", new Vector4(key.z, key.x, key.y, grid));
                properties.SetVector("_HybridGridMin", bounds.min);
                properties.SetVector("_HybridGridSize", bounds.size);
                properties.SetFloat("_HybridAnalytic", 0f);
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

        public int PendingCount { get { return pending.Count; } }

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
        }

        /// <summary>원식이 바뀔 때만 무효화하고 가까운 후보부터 제한된 생성을 예약합니다.</summary>
        public void Prepare(CommandBuffer commands, ComputeShader shader, CloudHybridFrame frame,
            CloudHybridQualityProfile quality, Camera camera, Texture noise, long targetBytes, bool allowBuild = true)
        {
            if (shapeHash != frame.shapeHash || packedMesh != quality.packedMesh || rootSteps != quality.rootRefinementSteps)
            {
                Clear();
                shapeHash = frame.shapeHash;
                packedMesh = quality.packedMesh;
                rootSteps = quality.rootRefinementSteps;
            }

            CompleteJobs();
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
                            && (!existing.adaptive || Mathf.Approximately(existing.errorPixels, quality.geometryErrorPixels)) && !refresh)
                            || (existing.countsReceived && existing.triangleCount == 0)))
                        {
                            continue;
                        }
                        if ((phase == 0 && exists) || (phase == 1 && !exists)
                            || IsPending(candidate.key) || failedCells.Contains(candidate.key))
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
                        Entry entry = new Entry(candidate.key, candidate.bounds, grid, false, packedMesh, subdivide);
                        entry.errorPixels = quality.geometryErrorPixels;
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

        /// <summary>완료된 새 메시만 교체하고 오버플로 시 이전 메시를 그대로 보존합니다.</summary>
        private void CompleteJobs()
        {
            foreach (Entry existing in entries.Values)
            {
                if (existing.countsReceived && existing.triangleCount == 0 && existing.Bytes > 0)
                {
                    Bytes -= existing.Bytes;
                    existing.ReleaseEmptyData();
                }
            }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Entry entry = pending[i];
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

                if (entries.TryGetValue(entry.key, out Entry previous))
                {
                    Bytes -= previous.Bytes;
                    previous.Dispose();
                }

                if (entry.countsReceived && entry.triangleCount == 0)
                {
                    long previousBytes = entry.Bytes;
                    entry.ReleaseEmptyData();
                    Bytes -= previousBytes;
                }

                entries[entry.key] = entry;
                Builds++;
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
                if (quality.lodHysteresis && distanceLods.TryGetValue(candidate.key, out previous))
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
                Entry entry = entries[key];
                Bytes -= entry.Bytes;
                entry.Dispose();
                entries.Remove(key);
                planningBounds.Remove(key);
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

                Bytes -= selected.Bytes;
                entries.Remove(selected.key);
                planningBounds.Remove(selected.key);
                selected.Dispose();
            }

            for (int i = pending.Count - 1; i >= 0 && Bytes > budget; i--)
            {
                Entry entry = pending[i];
                pending.RemoveAt(i);
                Bytes -= entry.Bytes;
                entry.Dispose();
            }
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
            return side * side * side * 8 + mesh + 120;
        }

        /// <summary>형태 변경과 패스 종료가 같은 소유 자원 해제 경로를 사용합니다.</summary>
        private void Clear()
        {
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
            screenLods.Clear();
            planningBounds.Clear();
            currentCells.Clear();
            candidateDistances.Clear();
            Bytes = 0;
        }

        /// <summary>공유 노이즈는 소유하지 않으며 생성한 필드와 버퍼만 해제합니다.</summary>
        public void Dispose()
        {
            Clear();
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
