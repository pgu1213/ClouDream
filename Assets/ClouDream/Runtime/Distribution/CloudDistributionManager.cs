using System;
using System.Collections.Generic;
using System.IO;
using ClouDream.Core;
using UnityEngine;

namespace ClouDream.Runtime.Distribution
{
    /// <summary>
    /// Automatic Cloud-Layer Distribution System (Priority #2).
    /// Streams deterministic stratified Poisson-disk cumulus towers across a 6km+ endless sky,
    /// carves navigable flight corridors via FlightCorridorField, anchors hero vista clusters,
    /// and exports spatial distribution telemetry (Clark-Evans R, corridor clearance, strata bounds).
    /// </summary>
    [ExecuteAlways]
    public class CloudDistributionManager : MonoBehaviour, ICloudTowerProvider
    {
        [Header("Configuration")]
        [SerializeField] private CloudSystemConfig systemConfig;
        [SerializeField] private int worldSeed = 4207;

        [Header("Streaming & Poisson-Disk Parameters")]
        [Tooltip("Square chunk size in meters for endless camera-centered streaming.")]
        [Min(600f)]
        [SerializeField] private float chunkSize = 1200f;

        [Tooltip("Minimum Poisson-disk spacing (m) between primary cloud towers.")]
        [Range(220f, 900f)]
        [SerializeField] private float minTowerSpacing = 415f;

        [Tooltip("Target candidate samples per chunk before corridor & macro pruning.")]
        [Range(6, 36)]
        [SerializeField] private int candidatesPerChunk = 20;

        [Tooltip("Maximum active towers streamed around the camera.")]
        [Range(64, 512)]
        [SerializeField] private int maxActiveTowers = 360;

        [Tooltip("Generate unique perturbed multi-lobe clusters for hero foreground towers.")]
        [SerializeField] private bool enableCustomHeroLobes = true;

        [Header("Flight Corridor Field")]
        [SerializeField] private FlightCorridorField corridorField = new FlightCorridorField(4207);

        [Header("Runtime Diagnostics (Read-Only)")]
        [SerializeField] private int activeTowerCount;
        [SerializeField] private int activeChunkCount;
        [SerializeField] private float measuredClarkEvansR;
        [SerializeField] private float measuredCorridorClearanceRatio;

        private readonly List<CloudTowerDescriptor> _activeTowers = new List<CloudTowerDescriptor>(384);
        private readonly List<CloudLobeDescriptor> _customLobes = new List<CloudLobeDescriptor>(512);
        private readonly Dictionary<Vector2Int, List<CloudTowerDescriptor>> _chunkCache = new Dictionary<Vector2Int, List<CloudTowerDescriptor>>(128);
        private readonly List<Vector2Int> _activeChunkCoords = new List<Vector2Int>(128);
        private readonly List<Vector2Int> _staleChunkKeys = new List<Vector2Int>(64);
        private readonly int[] _archetypeCounts = new int[CloudArchetypeLibrary.ArchetypeCount];

        private Vector2Int _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);
        private int _dataVersion = 1;
        private int _nextTowerId = 1;
        private bool _telemetryDirty = true;
        private CloudDistributionTelemetry _cachedTelemetry;

        public IReadOnlyList<CloudTowerDescriptor> ActiveTowers => _activeTowers;
        public IReadOnlyList<CloudLobeDescriptor> CustomLobes => _customLobes;
        public int DataVersion => _dataVersion;
        public FlightCorridorField CorridorField => corridorField;

        private void OnEnable()
        {
            if (systemConfig == null)
            {
                systemConfig = CloudSystemRegistry.ActiveConfig;
            }
            else
            {
                CloudSystemRegistry.RegisterConfig(systemConfig);
            }

            CloudSystemRegistry.RegisterTowerProvider(this);
            RebuildAroundPosition(GetInitialCameraPosition());
        }

        private void OnDisable()
        {
            CloudSystemRegistry.UnregisterTowerProvider(this);
        }

        private void OnValidate()
        {
            corridorField ??= new FlightCorridorField(worldSeed);
            InvalidateAllChunks();
        }

        private void Update()
        {
            if (systemConfig == null && CloudSystemRegistry.ActiveConfig != null)
            {
                systemConfig = CloudSystemRegistry.ActiveConfig;
            }

            if (_activeTowers.Count == 0)
            {
                RebuildAroundPosition(GetInitialCameraPosition());
            }
        }

        public void SetConfig(CloudSystemConfig config)
        {
            systemConfig = config;
            InvalidateAllChunks();
            RebuildAroundPosition(GetInitialCameraPosition());
        }

        public void InvalidateAllChunks()
        {
            _chunkCache.Clear();
            _customLobes.Clear();
            _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);
            _nextTowerId = 1;
            _telemetryDirty = true;
        }

        public void UpdateStreamingCenter(Vector3 cameraWorldPosition)
        {
            Vector2Int centerChunk = WorldToChunk(cameraWorldPosition);
            if (centerChunk == _lastCenterChunk && _activeTowers.Count > 0)
            {
                return;
            }

            RebuildAroundPosition(cameraWorldPosition);
        }

        public void RebuildAroundPosition(Vector3 centerWorldPos)
        {
            corridorField ??= new FlightCorridorField(worldSeed);

            float coverageRadius = systemConfig != null ? Mathf.Max(2000f, systemConfig.worldCoverageRadius) : 6000f;
            int chunkRadius = Mathf.CeilToInt(coverageRadius / chunkSize);
            Vector2Int centerChunk = WorldToChunk(centerWorldPos);
            _lastCenterChunk = centerChunk;

            _activeChunkCoords.Clear();
            _activeTowers.Clear();

            float maxCenterDistSq = (coverageRadius + chunkSize * 0.72f) * (coverageRadius + chunkSize * 0.72f);
            Vector2 camXZ = new Vector2(centerWorldPos.x, centerWorldPos.z);

            // Generate missing chunks ordered roughly by proximity to center so nearby chunks get priority under maxActiveTowers
            for (int dz = -chunkRadius; dz <= chunkRadius; dz++)
            {
                for (int dx = -chunkRadius; dx <= chunkRadius; dx++)
                {
                    Vector2Int coord = new Vector2Int(centerChunk.x + dx, centerChunk.y + dz);
                    Vector2 chunkCenterXZ = new Vector2((coord.x + 0.5f) * chunkSize, (coord.y + 0.5f) * chunkSize);
                    if ((chunkCenterXZ - camXZ).sqrMagnitude > maxCenterDistSq)
                    {
                        continue;
                    }

                    _activeChunkCoords.Add(coord);
                    if (!_chunkCache.ContainsKey(coord))
                    {
                        _chunkCache[coord] = GenerateChunk(coord);
                    }
                }
            }

            // Sort chunks by distance to camera so truncation (if ever hit) drops only farthest horizon edge
            _activeChunkCoords.Sort((a, b) =>
            {
                Vector2 ca = new Vector2((a.x + 0.5f) * chunkSize, (a.y + 0.5f) * chunkSize) - camXZ;
                Vector2 cb = new Vector2((b.x + 0.5f) * chunkSize, (b.y + 0.5f) * chunkSize) - camXZ;
                return ca.sqrMagnitude.CompareTo(cb.sqrMagnitude);
            });

            for (int i = 0; i < _activeChunkCoords.Count; i++)
            {
                List<CloudTowerDescriptor> chunkTowers = _chunkCache[_activeChunkCoords[i]];
                for (int j = 0; j < chunkTowers.Count; j++)
                {
                    CloudTowerDescriptor tower = chunkTowers[j];
                    Vector2 d = new Vector2(tower.worldPosition.x, tower.worldPosition.z) - camXZ;
                    if (d.sqrMagnitude <= coverageRadius * coverageRadius)
                    {
                        _activeTowers.Add(tower);
                        if (_activeTowers.Count >= maxActiveTowers)
                        {
                            break;
                        }
                    }
                }

                if (_activeTowers.Count >= maxActiveTowers)
                {
                    break;
                }
            }

            PruneFarChunks(centerChunk, chunkRadius + 2);

            _dataVersion++;
            _telemetryDirty = true;
            activeTowerCount = _activeTowers.Count;
            activeChunkCount = _activeChunkCoords.Count;

            // Refresh cached telemetry immediately so inspector & benchmark tools stay current
            GetDistributionTelemetry();
        }

        private List<CloudTowerDescriptor> GenerateChunk(Vector2Int coord)
        {
            var result = new List<CloudTowerDescriptor>(16);
            uint chunkHash = ProceduralTowerGenerator.MixHash((uint)(coord.x * 73856093) ^ (uint)worldSeed, (uint)(coord.y * 19349663) ^ 0xA511E9B3u);

            // Seed hero vista anchors seamlessly inside central chunks before Poisson-disk sampling
            bool isHeroChunk = Mathf.Abs(coord.x) <= 1 && Mathf.Abs(coord.y) <= 1;
            if (isHeroChunk)
            {
                SeedHeroVistaAnchorsInChunk(coord, result);
            }

            float minSpacingSq = minTowerSpacing * minTowerSpacing;
            float baseX = coord.x * chunkSize;
            float baseZ = coord.y * chunkSize;

            // Stratified sub-grid jittered Poisson-disk dart throwing
            int gridN = Mathf.Max(3, Mathf.CeilToInt(Mathf.Sqrt(candidatesPerChunk)));
            float cellW = chunkSize / gridN;
            int candIndex = 0;

            for (int gz = 0; gz < gridN; gz++)
            {
                for (int gx = 0; gx < gridN; gx++)
                {
                    uint h = ProceduralTowerGenerator.MixHash(chunkHash, (uint)(candIndex * 1664525 + 1013904223));
                    candIndex++;

                    float rx = ProceduralTowerGenerator.HashToFloat01(h ^ 0x1A2B3C4Du);
                    float rz = ProceduralTowerGenerator.HashToFloat01(h ^ 0x5E6F7A8Bu);
                    float px = baseX + (gx + 0.12f + 0.76f * rx) * cellW;
                    float pz = baseZ + (gz + 0.12f + 0.76f * rz) * cellW;
                    Vector2 candidateXZ = new Vector2(px, pz);

                    FlightCorridorField.Sample sample = corridorField.Evaluate(candidateXZ);

                    // Carve out navigable flight corridors (with slight allowance only for occasional tiny fringe puffs far from origin)
                    if (sample.isInsideCorridor)
                    {
                        continue;
                    }

                    // Keep immediate hero arena clean for curated vista anchors & Reference Presets 1-5
                    if (candidateXZ.sqrMagnitude < 940f * 940f)
                    {
                        continue;
                    }

                    // Macro-cluster density pruning (always preserve corridor rim walls so skyways stay dramatically framed!)
                    float keepProb = Mathf.Lerp(0.36f, 0.94f, sample.macroDensity);
                    keepProb = Mathf.Max(keepProb, sample.rimWallBoost * 0.92f);
                    if (ProceduralTowerGenerator.HashToFloat01(h ^ 0x99887766u) > keepProb)
                    {
                        continue;
                    }

                    // Poisson-disk minimum distance check against same chunk AND already-generated neighbor chunks
                    if (!RespectsPoissonSpacing(candidateXZ, minSpacingSq, coord, result))
                    {
                        continue;
                    }

                    CloudTowerArchetypeId archetype = ProceduralTowerGenerator.ChooseArchetype(sample, h);
                    float distFromOrigin = candidateXZ.magnitude;
                    float scaleMult = Mathf.Lerp(0.82f, 1.26f, ProceduralTowerGenerator.HashToFloat01(h ^ 0x33445566u));
                    if (sample.rimWallBoost > 0.55f)
                    {
                        scaleMult *= 1.06f;
                    }

                    bool useCustomLobes = enableCustomHeroLobes && distFromOrigin < 2200f && _customLobes.Count < 768;

                    CloudTowerDescriptor tower = ProceduralTowerGenerator.CreateTower(
                        _nextTowerId++,
                        candidateXZ,
                        archetype,
                        scaleMult,
                        sample,
                        systemConfig,
                        h,
                        _customLobes,
                        useCustomLobes);

                    result.Add(tower);

                    // Organic satellite companion puffs beside ~42% of distant primary towers (natural multi-scale clustering & R ~ 1.45)
                    if (distFromOrigin > 1050f && ProceduralTowerGenerator.HashToFloat01(h ^ 0x77113355u) < 0.42f)
                    {
                        float satAngle = ProceduralTowerGenerator.HashToFloat01(h ^ 0x55AA55AAu) * Mathf.PI * 2f;
                        float satDist = Mathf.Lerp(215f, 290f, ProceduralTowerGenerator.HashToFloat01(h ^ 0x22446688u));
                        Vector2 satXZ = candidateXZ + new Vector2(Mathf.Cos(satAngle), Mathf.Sin(satAngle)) * satDist;
                        FlightCorridorField.Sample satSample = corridorField.Evaluate(satXZ);
                        if (!satSample.isInsideCorridor && satXZ.sqrMagnitude > 940f * 940f &&
                            RespectsPoissonSpacing(satXZ, 195f * 195f, coord, result))
                        {
                            CloudTowerArchetypeId satArch = ProceduralTowerGenerator.HashToFloat01(h ^ 0xCAFEBABEu) < 0.68f
                                ? CloudTowerArchetypeId.CompanionPuff
                                : CloudTowerArchetypeId.WideBank;
                            CloudTowerDescriptor satTower = ProceduralTowerGenerator.CreateTower(
                                _nextTowerId++,
                                satXZ,
                                satArch,
                                Mathf.Lerp(0.85f, 1.15f, ProceduralTowerGenerator.HashToFloat01(h ^ 0x13579BDFu)),
                                satSample,
                                systemConfig,
                                h ^ 0x9E3779B9u,
                                _customLobes,
                                false);
                            result.Add(satTower);
                        }
                    }
                }
            }

            return result;
        }

        private void SeedHeroVistaAnchorsInChunk(Vector2Int coord, List<CloudTowerDescriptor> chunkList)
        {
            // Curated hero anchors framing an open, dramatic diagonal skyway matching Reference Images 1 & 2
            // with strong left puff-bank framing, wide center corridor over the lower cloud floor,
            // and a soaring right-side backlit tower beneath the ~45 deg upper-right sun.
            TryAddAnchor(coord, chunkList, new Vector2(-365f, -155f), CloudTowerArchetypeId.GrandPillar, 1.04f, 1.45f, 101u, 75f);
            TryAddAnchor(coord, chunkList, new Vector2(-290f, 520f), CloudTowerArchetypeId.CathedralSpire, 1.14f, 0.35f, 102u, 105f);
            TryAddAnchor(coord, chunkList, new Vector2(495f, 440f), CloudTowerArchetypeId.GrandPillar, 1.08f, 4.10f, 103u, 95f);
            TryAddAnchor(coord, chunkList, new Vector2(60f, 1180f), CloudTowerArchetypeId.BillowingIsland, 1.10f, 0.85f, 104u, 130f);
            TryAddAnchor(coord, chunkList, new Vector2(-610f, 260f), CloudTowerArchetypeId.TwinCrown, 1.04f, 2.20f, 105u, 95f);
            TryAddAnchor(coord, chunkList, new Vector2(680f, -40f), CloudTowerArchetypeId.WideBank, 1.06f, 5.10f, 106u, -5f);
            TryAddAnchor(coord, chunkList, new Vector2(780f, 1060f), CloudTowerArchetypeId.AnvilTower, 1.08f, 3.60f, 107u, 110f);
            TryAddAnchor(coord, chunkList, new Vector2(-510f, 1040f), CloudTowerArchetypeId.LeaningColumn, 1.05f, 1.10f, 108u, 100f);
            TryAddAnchor(coord, chunkList, new Vector2(-460f, 710f), CloudTowerArchetypeId.CompanionPuff, 1.02f, 1.85f, 109u, 135f);
            TryAddAnchor(coord, chunkList, new Vector2(650f, 660f), CloudTowerArchetypeId.CompanionPuff, 1.00f, 3.20f, 110u, 145f);
        }

        private void TryAddAnchor(
            Vector2Int coord,
            List<CloudTowerDescriptor> chunkList,
            Vector2 xz,
            CloudTowerArchetypeId archetype,
            float scaleMult,
            float yawRad,
            uint anchorSalt,
            float overrideCenterY)
        {
            if (WorldToChunk(new Vector3(xz.x, 0f, xz.y)) != coord)
            {
                return;
            }

            uint h = ProceduralTowerGenerator.MixHash((uint)worldSeed, anchorSalt);
            FlightCorridorField.Sample sample = corridorField.Evaluate(xz);
            CloudTowerDescriptor tower = ProceduralTowerGenerator.CreateTower(
                _nextTowerId++,
                xz,
                archetype,
                scaleMult,
                sample,
                systemConfig,
                h,
                _customLobes,
                enableCustomHeroLobes && _customLobes.Count < 768);

            tower.yawRadians = yawRad;
            tower.worldPosition.y = overrideCenterY;
            chunkList.Add(tower);
        }

        private bool RespectsPoissonSpacing(
            Vector2 candidateXZ,
            float minSpacingSq,
            Vector2Int chunkCoord,
            List<CloudTowerDescriptor> currentChunkList)
        {
            for (int i = 0; i < currentChunkList.Count; i++)
            {
                Vector3 p = currentChunkList[i].worldPosition;
                float dx = p.x - candidateXZ.x;
                float dz = p.z - candidateXZ.y;
                if (dx * dx + dz * dz < minSpacingSq)
                {
                    return false;
                }
            }

            // Check 8 immediate neighbor chunks already in cache to eliminate boundary clustering
            for (int nz = -1; nz <= 1; nz++)
            {
                for (int nx = -1; nx <= 1; nx++)
                {
                    if (nx == 0 && nz == 0) continue;
                    Vector2Int neighborCoord = new Vector2Int(chunkCoord.x + nx, chunkCoord.y + nz);
                    if (_chunkCache.TryGetValue(neighborCoord, out List<CloudTowerDescriptor> neighborList))
                    {
                        for (int i = 0; i < neighborList.Count; i++)
                        {
                            Vector3 p = neighborList[i].worldPosition;
                            float dx = p.x - candidateXZ.x;
                            float dz = p.z - candidateXZ.y;
                            if (dx * dx + dz * dz < minSpacingSq)
                            {
                                return false;
                            }
                        }
                    }
                }
            }

            return true;
        }

        private void PruneFarChunks(Vector2Int centerChunk, int keepChunkRadius)
        {
            if (_chunkCache.Count < 220)
            {
                return;
            }

            _staleChunkKeys.Clear();
            foreach (KeyValuePair<Vector2Int, List<CloudTowerDescriptor>> kvp in _chunkCache)
            {
                if (Mathf.Abs(kvp.Key.x - centerChunk.x) > keepChunkRadius ||
                    Mathf.Abs(kvp.Key.y - centerChunk.y) > keepChunkRadius)
                {
                    _staleChunkKeys.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _staleChunkKeys.Count; i++)
            {
                _chunkCache.Remove(_staleChunkKeys[i]);
            }
        }

        private Vector2Int WorldToChunk(Vector3 pos)
        {
            return new Vector2Int(
                Mathf.FloorToInt(pos.x / chunkSize),
                Mathf.FloorToInt(pos.z / chunkSize));
        }

        private static Vector3 GetInitialCameraPosition()
        {
            Camera cam = Camera.main;
            return cam != null ? cam.transform.position : Vector3.zero;
        }

        public CloudDistributionTelemetry GetDistributionTelemetry()
        {
            if (!_telemetryDirty)
            {
                return _cachedTelemetry;
            }

            _telemetryDirty = false;
            Array.Clear(_archetypeCounts, 0, _archetypeCounts.Length);

            int count = _activeTowers.Count;
            float coverageRadius = systemConfig != null ? systemConfig.worldCoverageRadius : 6000f;
            float minAlt = float.MaxValue;
            float maxAlt = float.MinValue;

            for (int i = 0; i < count; i++)
            {
                CloudTowerDescriptor t = _activeTowers[i];
                int archIdx = Mathf.Clamp((int)t.archetype, 0, _archetypeCounts.Length - 1);
                _archetypeCounts[archIdx]++;

                float towerBottom = t.worldPosition.y - t.scale.y * 0.72f;
                float towerTop = t.worldPosition.y + t.scale.y * 0.88f;
                if (towerBottom < minAlt) minAlt = towerBottom;
                if (towerTop > maxAlt) maxAlt = towerTop;
            }

            if (count == 0)
            {
                minAlt = systemConfig != null ? systemConfig.cumulusBaseAltitude : -10f;
                maxAlt = systemConfig != null ? systemConfig.cumulusMaxAltitude : 460f;
            }

            // Sample corridor clearance ratio across active world disk using deterministic Fibonacci spiral
            const int sampleN = 512;
            int corridorHits = 0;
            float minWidth = float.MaxValue;
            Vector2 centerXZ = new Vector2(
                (_lastCenterChunk.x + 0.5f) * chunkSize,
                (_lastCenterChunk.y + 0.5f) * chunkSize);
            const float goldenAngle = 2.39996323f;

            for (int i = 0; i < sampleN; i++)
            {
                float r = coverageRadius * Mathf.Sqrt((i + 0.5f) / sampleN);
                float theta = i * goldenAngle;
                Vector2 p = centerXZ + new Vector2(Mathf.Cos(theta), Mathf.Sin(theta)) * r;
                FlightCorridorField.Sample s = corridorField.Evaluate(p);
                if (s.isInsideCorridor)
                {
                    corridorHits++;
                }
                if (s.localCorridorWidth < minWidth)
                {
                    minWidth = s.localCorridorWidth;
                }
            }

            float corridorRatio = corridorHits / (float)sampleN;

            // Compute Clark-Evans Nearest-Neighbor Index R over valid cloud-zone area:
            // R = meanNN / (0.5 / sqrt(density)), where R > 1.0 proves stratified Poisson dispersion (not clumped)
            float sumNN = 0f;
            if (count >= 2)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 pi = _activeTowers[i].worldPosition;
                    float bestSq = float.MaxValue;
                    for (int j = 0; j < count; j++)
                    {
                        if (i == j) continue;
                        Vector3 pj = _activeTowers[j].worldPosition;
                        float dx = pi.x - pj.x;
                        float dz = pi.z - pj.z;
                        float sq = dx * dx + dz * dz;
                        if (sq < bestSq) bestSq = sq;
                    }
                    sumNN += Mathf.Sqrt(bestSq);
                }
            }

            float meanNN = count >= 2 ? sumNN / count : 0f;
            float totalArea = Mathf.PI * coverageRadius * coverageRadius;
            float validCloudArea = Mathf.Max(1f, totalArea * (1f - corridorRatio));
            float density = count / validCloudArea;
            float expectedRandomNN = density > 0f ? 0.5f / Mathf.Sqrt(density) : 1f;
            float clarkEvansR = expectedRandomNN > 0f ? meanNN / expectedRandomNN : 0f;

            int[] countsCopy = new int[_archetypeCounts.Length];
            Array.Copy(_archetypeCounts, countsCopy, _archetypeCounts.Length);

            _cachedTelemetry = new CloudDistributionTelemetry
            {
                totalTowerCount = count,
                activeChunkCount = _activeChunkCoords.Count,
                worldCoverageRadius = coverageRadius,
                clarkEvansR = clarkEvansR,
                meanNearestNeighborDistance = meanNN,
                corridorClearanceRatio = corridorRatio,
                minCorridorWidthMeters = minWidth < float.MaxValue ? minWidth : corridorField.secondaryHalfWidth * 2f,
                lowerDeckAltitude = systemConfig != null ? systemConfig.lowerDeckAltitude : -150f,
                cumulusMinAltitude = minAlt,
                cumulusMaxAltitude = maxAlt,
                cirrusAltitude = systemConfig != null ? systemConfig.cirrusAltitude : 1350f,
                archetypeCounts = countsCopy
            };

            measuredClarkEvansR = clarkEvansR;
            measuredCorridorClearanceRatio = corridorRatio;
            return _cachedTelemetry;
        }

        public string ExportTelemetryJson(string absoluteFilePath = null)
        {
            CloudDistributionTelemetry t = GetDistributionTelemetry();
            string json = JsonUtility.ToJson(t, true);
            if (!string.IsNullOrEmpty(absoluteFilePath))
            {
                string dir = Path.GetDirectoryName(absoluteFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(absoluteFilePath, json);
            }
            return json;
        }
    }
}
