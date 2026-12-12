using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ClouDream.LayeredClouds
{
    internal sealed class CloudField : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Instance
        {
            public Vector4 centerAndShape;
            public Vector4 inverseScaleAndDistance;
            public Vector4 rotation;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Cell
        {
            public int offset;
            public int count;
            public float bottom;
            public float top;
        }

        private const float CellSize = 9f;
        private const int CellsPerRegion = 8;
        // Matches the shader's local interval array. Saturated cells reject an
        // entire prospective patch before inserting it anywhere.
        private const int MaxCellInstances = 10;
        private const int SeaCoverageSize = 256;
        private const int SeaReliefSize = 512;
        private const float SeaReliefTileWidth = 1536f;
        private const float TowerBasePlane = .04f;
        // The first sea shapes are calm sheets, the rest are pads on top of them.
        private const int SeaSheetShapes = 2;
        private const float SheetLift = 1.15f;
        private const float PadLift = 1.25f;
        // Cliff courses reuse the pads at the top of the pads they were tuned with (2.75-3.35).
        private const float CliffPadTop = 3f;
        private readonly ComputeBuffer instances;
        private readonly ComputeBuffer cells;
        private readonly ComputeBuffer regions;
        private readonly ComputeBuffer indices;
        private readonly ComputeBuffer shapeBounds;
        private readonly Texture2D seaCoverage;
        private readonly Texture2D seaRelief;
        private readonly Texture2D surfaceMap, ceilingMap;
        // The hills alone (null in the original field) and their shading:
        // extra tilt of the near sheets, tilt of the far banks, slope step, on;
        // then 1 / crest height, crest on the open shade, on the lit tone, on the light threshold.
        private readonly Texture2D reliefMap;
        private readonly Vector4 hillSettings, hillTone, hillShade;
        private readonly CloudLayout layout;
        private readonly Vector4 skyGridOffsets, skySublayers;
        private readonly int[] accepted = new int[7], rejected = new int[7];
        private readonly List<LayoutMarker> markers = new();
        private readonly List<(Vector2 center, Vector2 forward, float scale, float height)> archLanes = new();
        private readonly List<List<Vector3>> flotillaStreams = new();
        // Centers and core radii of the mounds: the calm sheets under them would
        // only take the slots the sheets around a mound need.
        private readonly List<Vector3> moundCores = new();
        private CloudCapturePoses.Pose[] reviewPoses;
        private readonly List<Bounds> reviewObstacles = new();
        private readonly bool[] wellTowers;
        private enum Family { Tower, Sea, Cliff, Raft, Ridge, Arch, Ceiling }
        private readonly struct LayoutMarker
        {
            internal readonly Vector3 position;
            internal readonly Family family;
            internal LayoutMarker(Vector2 p, float z, Family family)
            {
                position = new Vector3(p.x, p.y, z);
                this.family = family;
            }
        }
        private readonly Vector4 grid;
        private readonly Vector4 layoutSettings;
        private readonly int regionWidth;
        private readonly Vector4 altitude;
        private readonly CloudSdfAtlas[] atlases;
        private readonly CloudFieldProfile profile;
        private readonly float edge, mapWidth;
        private readonly int dimension;
        private readonly List<Instance> placed = new();
        private readonly List<Bounds> worldBounds = new();
        private readonly List<int> footprint = new(32);
        private readonly List<int>[] bins;
        public float MeanOccupiedCellInstances { get; }
        public int MaxOccupiedCellInstances { get; }
        internal string CapacitySummary
        {
            get
            {
                var entries = new string[accepted.Length];
                for (int i = 0; i < entries.Length; i++)
                {
                    int total = accepted[i] + rejected[i];
                    float failure = total == 0 ? 0 : 100f * rejected[i] / total;
                    entries[i] = $"{(Family)i} {accepted[i]} placed, {rejected[i]} rejected ({failure:F2}%)";
                }
                return string.Join(" | ", entries);
            }
        }

        public CloudField(CloudFieldProfile profile)
        {
            this.profile = profile;
            atlases = profile.Atlases;
            dimension = Mathf.CeilToInt(profile.fieldWidth / CellSize);
            regionWidth = (dimension + CellsPerRegion - 1) / CellsPerRegion;
            edge = dimension * CellSize * .5f;
            mapWidth = profile.coverageMapWorldWidth / profile.worldUnitsPerShapeUnit;
            grid = new Vector4(edge, 1f / CellSize, dimension, CellSize);
            bins = new List<int>[2 * dimension * dimension];
            layout = new CloudLayout(edge, profile.seed, profile);
            layoutSettings = new Vector4(layout.SurfaceRange, 18.5f + layout.ReliefRange, profile.ceilingBase,
                layout.ReliefRange);
            wellTowers = new bool[layout.SeaWells.Count];
            ceilingMap = layout.UploadCeiling();

            byte[] coverageValues = BuildSeaCoverage();
            seaCoverage = CreateSeaCoverage(coverageValues, "Layered cloud sea coverage", true);
            PlaceTowerClusters(new Random(profile.seed));
            int towerCount = placed.Count;
            PlaceArches(new Random(profile.seed ^ 513121), towerCount);
            PlaceRidges(new Random(profile.seed ^ 9823));
            int nonSeaCount = placed.Count;
            // The large forms come first; the calm sheets fill in between them.
            PlaceSeaPads(new Random(profile.seed ^ 77129));
            byte[] rootValues = GroundTowerRoots(towerCount, coverageValues);
            PlaceSeaBanks(new Random(profile.seed ^ 19213));
            surfaceMap = layout.UploadSurface(coverageValues, rootValues, SeaCoverageSize);
            reliefMap = layout.UploadRelief();
            hillSettings = reliefMap == null ? Vector4.zero :
                new Vector4(profile.hillShading, 1 + profile.hillShading, 1.5f * layout.Texel, 1);
            float tone = profile.hillShading / 1.5f;
            hillTone = reliefMap == null ? Vector4.zero : new Vector4(1 / 8f, .30f * tone, .06f * tone, .28f * tone);
            hillShade = reliefMap == null ? Vector4.zero : new Vector4(1, .8f, .8f, .4f) * tone;
            CoreUtils.Destroy(seaCoverage);
            int groundCount = placed.Count;
            PlaceFlotillas(new Random(profile.seed ^ 2230), towerCount);
            int roofStart = placed.Count;
            PlaceCeilings(new Random(profile.seed ^ 48291));
            seaRelief = BuildSeaRelief();

            var cellList = new Cell[bins.Length];
            int layerSize = dimension * dimension;
            int layerRegions = regionWidth * regionWidth;
            var regionList = new Vector4[2 * layerRegions];
            for (int i = 0; i < regionList.Length; i++)
                regionList[i] = new Vector4(float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
            var indexList = new List<int>();
            int occupiedCells = 0, maxInstances = 0;
            float bottom = float.MaxValue, top = float.MinValue;
            float seaBottom = float.MaxValue, seaTop = float.MinValue;
            for (int i = nonSeaCount; i < groundCount; i++)
            {
                seaBottom = Mathf.Min(seaBottom, worldBounds[i].min.z);
                seaTop = Mathf.Max(seaTop, worldBounds[i].max.z);
            }
            for (int i = 0; i < bins.Length; i++)
            {
                List<int> bin = bins[i];
                if (bin == null) continue;
                occupiedCells++;
                maxInstances = Mathf.Max(maxInstances, bin.Count);
                var cell = new Cell { offset = indexList.Count, count = bin.Count, bottom = float.MaxValue, top = float.MinValue };
                int localCell = i % layerSize;
                int region = i / layerSize * layerRegions + (localCell / dimension / CellsPerRegion) * regionWidth +
                    localCell % dimension / CellsPerRegion;
                int nonSeaInCell = 0;
                foreach (int j in bin)
                {
                    Bounds bounds = worldBounds[j];
                    cell.bottom = Mathf.Min(cell.bottom, bounds.min.z);
                    cell.top = Mathf.Max(cell.top, bounds.max.z);
                    indexList.Add(j);
                    if (j < nonSeaCount || j >= groundCount)
                    {
                        nonSeaInCell++;
                        regionList[region].z = Mathf.Min(regionList[region].z, bounds.min.z);
                        regionList[region].w = Mathf.Max(regionList[region].w, bounds.max.z);
                    }
                }
                // The upper byte counts non-sea instances at the head of each bin.
                cell.count |= nonSeaInCell << 8;
                regionList[region].x = Mathf.Min(regionList[region].x, cell.bottom);
                regionList[region].y = Mathf.Max(regionList[region].y, cell.top);
                cellList[i] = cell;
                bottom = Mathf.Min(bottom, cell.bottom);
                top = Mathf.Max(top, cell.top);
            }
            MeanOccupiedCellInstances = occupiedCells > 0 ? (float)indexList.Count / occupiedCells : 0;
            MaxOccupiedCellInstances = maxInstances;
            skyGridOffsets = new Vector4(layerSize, layerRegions, 0, 0);
            Vector2 raftRange = BoundsRange(groundCount, roofStart);
            Vector2 roofRange = BoundsRange(roofStart, worldBounds.Count);
            skySublayers = new Vector4(raftRange.x, raftRange.y, roofRange.x, roofRange.y);
            altitude = placed.Count > 0 ? new Vector4(bottom, top, seaBottom, seaTop) : Vector4.zero;
            instances = Upload(placed.Count > 0 ? placed.ToArray() : new Instance[1]);
            cells = Upload(cellList);
            regions = Upload(regionList);
            indices = Upload(indexList.Count > 0 ? indexList.ToArray() : new int[1]);

            var boundsTable = new Vector4[38 * 2];
            WriteShapeBounds(boundsTable, atlases[0], 0);
            WriteShapeBounds(boundsTable, atlases[2], 16);
            WriteShapeBounds(boundsTable, atlases[4], 32);
            shapeBounds = Upload(boundsTable);
            Debug.Log("Layered cloud capacity (" + profile.seed + "): " + CapacitySummary);

            // These managed collections are used only while building the GPU field.
            placed.Clear();
            placed.TrimExcess();
            worldBounds.Clear();
            worldBounds.TrimExcess();
            bins = null;
        }

        private Vector2 BoundsRange(int first, int end)
        {
            var range = new Vector2(float.MaxValue, float.MinValue);
            for (int i = first; i < end; i++)
            {
                range.x = Mathf.Min(range.x, worldBounds[i].min.z);
                range.y = Mathf.Max(range.y, worldBounds[i].max.z);
            }
            return range;
        }

        private static void WriteShapeBounds(Vector4[] table, CloudSdfAtlas atlas, int firstShape)
        {
            for (int i = 0; i < atlas.shapeCount; i++)
            {
                table[(firstShape + i) * 2] = atlas.Minimum(i);
                table[(firstShape + i) * 2 + 1] = atlas.Maximum(i);
            }
        }

        private static ComputeBuffer Upload<T>(T[] data) where T : struct
        {
            var buffer = new ComputeBuffer(data.Length, Marshal.SizeOf<T>(), ComputeBufferType.Structured);
            buffer.SetData(data);
            return buffer;
        }

        private int ToCell(float coordinate) =>
            Mathf.Clamp(Mathf.FloorToInt((coordinate + edge) / CellSize), 0, dimension - 1);

        private Color Coverage(Vector2 p) =>
            profile.coverage.GetPixelBilinear(p.x / mapWidth + .5f, p.y / mapWidth + .5f);

        private float TowerCoverage(Vector2 center)
        {
            // Average the green channel across the size of a formation.
            var offset = new Vector2(57, 0);
            var other = new Vector2(0, 57);
            return Coverage(center).g * .4f + (Coverage(center + offset).g + Coverage(center - offset).g +
                Coverage(center + other).g + Coverage(center - other).g) * .15f;
        }

        private void PlaceTowerClusters(Random random)
        {
            var centers = new List<Vector2>();
            float spacing = profile.towerClusterSpacing;
            float spacingSquared = spacing * spacing;
            float limit = edge - 65f;
            int attempts = Mathf.CeilToInt(4f * edge * edge / spacingSquared * 6f);
            var relativePositions = new Vector2[3];
            var nearest = new (float distance, int shape)[3];
            for (int i = 0; i < attempts; i++)
            {
                var center = new Vector2(Range(random, -limit, limit), Range(random, -limit, limit));
                float density = TowerCoverage(center);
                float chance = Mathf.InverseLerp(profile.towerCoverageGate, .76f, density) * .66f;
                if (layout.LandAt(center) < .65f) continue;
                if (layout.SurfaceAt(center) > .5f) chance *= 1.6f;
                if (random.NextDouble() >= chance) continue;

                bool separated = true;
                foreach (Vector2 other in centers)
                {
                    if ((other - center).sqrMagnitude >= spacingSquared) continue;
                    separated = false;
                    break;
                }
                if (!separated) continue;

                centers.Add(center);
                int size = 1;
                if (random.NextDouble() < profile.towerCompanionChance) size++;
                if (size == 2 && random.NextDouble() < profile.towerCompanionChance * .42f) size++;
                relativePositions[0] = Vector2.zero;
                float angle = Range(random, 0, 2f * Mathf.PI);
                for (int j = 1; j < size; j++)
                {
                    angle += Range(random, 1.9f, 2.75f);
                    relativePositions[j] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Range(random, 44, 66);
                }
                for (int j = 0; j < size; j++)
                {
                    Vector2 position = center + relativePositions[j];
                    if (Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.y)) > edge - 36f) continue;
                    if (layout.LandAt(position) < .65f) continue;
                    int well = TowerWell(position);
                    if (well >= 0 && wellTowers[well]) continue;
                    int shape = TowerShape(position, random, nearest);
                    if (shape < 0) continue;

                    float scale = j == 0 ? Range(random, 2.45f, 5.85f) : Range(random, 1.18f, 3.4f);
                    var aniso = new Vector3(Range(random, .94f, 1.13f), Range(random, .94f, 1.13f), Range(random, .91f, 1.10f));
                    float burial = Range(random, .18f, .22f);
                    Vector3 stretch = aniso * scale;
                    float surface = layout.GroundAt(position);
                    float localHeight = atlases[0].Maximum(shape).z - TowerBasePlane;
                    if (layout.CeilingAt(position) > .65f && layout.LightWellDistance(position) > 10)
                    {
                        stretch.z = (layout.CeilingBaseAt(position) + .8f - surface) / ((1 - burial) * localHeight);
                        // A higher ceiling widens its pillars too, so their puffs keep their proportions.
                        float taller = Mathf.Sqrt(Mathf.Max(1, profile.ceilingBase / 33f));
                        stretch.x *= taller;
                        stretch.y *= taller;
                    }
                    float height = localHeight * stretch.z;
                    if (AddInstance(position, surface - burial * height - TowerBasePlane * stretch.z,
                        stretch, shape, Family.Tower, random, rootDatum: surface) && well >= 0) wellTowers[well] = true;
                }
            }
            for (int i = 0; i < wellTowers.Length; i++)
            {
                if (wellTowers[i]) continue;
                CloudLayout.Well well = layout.SeaWells[i];
                for (int j = 0; j < 12; j++)
                {
                    float angle = j * Mathf.PI / 6;
                    Vector2 p = well.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (well.radius + 14);
                    if (layout.LandAt(p) < .8f) continue;
                    int shape = TowerShape(p, random, nearest);
                    if (shape < 0) continue;
                    float surface = layout.GroundAt(p);
                    var stretch = Vector3.one * Range(random, 2.7f, 4.3f);
                    float height = (atlases[0].Maximum(shape).z - TowerBasePlane) * stretch.z;
                    if (!AddInstance(p, surface - .2f * height - TowerBasePlane * stretch.z,
                        stretch, shape, Family.Tower, random, rootDatum: surface)) continue;
                    wellTowers[i] = true;
                    break;
                }
            }
        }

        private int TowerWell(Vector2 p)
        {
            for (int i = 0; i < layout.SeaWells.Count; i++)
            {
                CloudLayout.Well well = layout.SeaWells[i];
                if ((p - well.position).sqrMagnitude < (well.radius + 20) * (well.radius + 20)) return i;
            }
            return -1;
        }

        private int TowerShape(Vector2 position, Random random, (float distance, int shape)[] nearest)
        {
            for (int i = 0; i < nearest.Length; i++) nearest[i] = (float.PositiveInfinity, -1);
            foreach (Instance other in placed)
            {
                var otherPosition = new Vector2(other.centerAndShape.x, other.centerAndShape.y);
                float distance = (position - otherPosition).sqrMagnitude;
                if (distance < 41f * 41f) return -1;
                for (int i = 0; i < nearest.Length; i++)
                {
                    if (distance >= nearest[i].distance) continue;
                    for (int j = nearest.Length - 1; j > i; j--) nearest[j] = nearest[j - 1];
                    nearest[i] = (distance, (int)other.centerAndShape.w);
                    break;
                }
            }

            int allowed = (1 << atlases[0].shapeCount) - 1;
            foreach (var neighbor in nearest)
                if (neighbor.shape >= 0) allowed &= ~(1 << neighbor.shape);
            // A custom atlas with too few variants can still populate the field.
            if (allowed == 0) return random.Next(atlases[0].shapeCount);
            int start = random.Next(atlases[0].shapeCount);
            for (int i = 0; i < atlases[0].shapeCount; i++)
            {
                int shape = (start + i) % atlases[0].shapeCount;
                if ((allowed & (1 << shape)) != 0) return shape;
            }
            return start;
        }

        private byte[] BuildSeaCoverage()
        {
            const int size = SeaCoverageSize;
            var values = new byte[size * size];
            int seed = profile.seed ^ 982318;
            var bankOffset = new Vector2(-350, -110);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(((x + .5f) / size * 2 - 1) * edge, ((y + .5f) / size * 2 - 1) * edge);
                Vector2 bankPosition = p + bankOffset;
                float main = SeaNoise(bankPosition * (1f / 385f), seed);
                float basin = SeaNoise(bankPosition * (1f / 156f), seed + 127);
                float breakup = SeaNoise(bankPosition * (1f / 49f), seed + 213);
                float bank = SmoothRange(.23f, .62f, main * .54f + basin * .31f + breakup * .15f);

                var channelPosition = new Vector2(bankPosition.x + bankPosition.y * .57f,
                    bankPosition.y - bankPosition.x * .31f) * (1f / 264f);
                float channel = 1 - SmoothRange(.035f, .155f, Mathf.Abs(SeaNoise(channelPosition, seed + 31) - .48f));
                float incision = channel * (1 - SmoothRange(.38f, .76f, basin));
                float cover = (.35f + .65f * bank) * (1 - .66f * incision);
                cover = Mathf.Clamp01(cover + (Coverage(p).r - .55f) * .18f);
                float boundary = edge - Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
                values[y * size + x] = (byte)(255 * cover * SmoothRange(15, 150, boundary) + .5f);
            }

            return values;
        }

        private static Texture2D CreateSeaCoverage(byte[] values, string name, bool keepReadable)
        {
            var texture = new Texture2D(SeaCoverageSize, SeaCoverageSize, TextureFormat.R8, false, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixelData(values, 0);
            texture.Apply(false, !keepReadable);
            return texture;
        }

        private byte[] GroundTowerRoots(int towerCount, byte[] coverageValues)
        {
            var random = new Random(profile.seed ^ 361681);
            var rootValues = new byte[coverageValues.Length];
            float texel = 2 * edge / SeaCoverageSize;
            for (int index = 0; index < towerCount; index++)
            {
                Instance tower = placed[index];
                var center = new Vector2(tower.centerAndShape.x, tower.centerAndShape.y);
                Bounds bounds = worldBounds[index];
                float radius = Mathf.Clamp(Mathf.Max(bounds.max.x - bounds.min.x, bounds.max.y - bounds.min.y) * .31f,
                    6f, 21f);
                var reach = new Vector2(Mathf.Max(center.x - bounds.min.x, bounds.max.x - center.x),
                    Mathf.Max(center.y - bounds.min.y, bounds.max.y - center.y));
                float footprint = reach.magnitude;
                // Pad the core by a texel diagonal so bilinear sampling keeps
                // the entire root footprint covered, even in a bank channel.
                float core = footprint + 1.1f * texel;
                float skirt = core + Mathf.Max(2 * texel, footprint * .3f);
                int extent = Mathf.CeilToInt(skirt / texel);
                int column = Mathf.FloorToInt((center.x + edge) / texel);
                int row = Mathf.FloorToInt((center.y + edge) / texel);
                for (int y = Mathf.Max(0, row - extent); y <= Mathf.Min(SeaCoverageSize - 1, row + extent); y++)
                for (int x = Mathf.Max(0, column - extent); x <= Mathf.Min(SeaCoverageSize - 1, column + extent); x++)
                {
                    var point = new Vector2((x + .5f) * texel - edge, (y + .5f) * texel - edge);
                    float distance = (point - center).magnitude;
                    if (layout.LandAt(point) < .5f) continue;
                    float influence = 1 - SmoothRange(radius * .7f, radius + 10, distance);
                    int i = y * SeaCoverageSize + x;
                    coverageValues[i] = (byte)Mathf.Max(coverageValues[i], Mathf.FloorToInt(243 * influence + .5f));
                    rootValues[i] = Math.Max(rootValues[i], ToByte(1 - SmoothRange(core, skirt, distance)));
                }

                int rings = Mathf.CeilToInt(radius / 6);
                TryPlaceRootPatch(center, random);
                for (int ring = 1; ring <= rings; ring++)
                {
                    float angle = Range(random, 0, 2 * Mathf.PI);
                    for (int i = 0; i < ring * 6; i++)
                    {
                        angle += Mathf.PI / (ring * 3);
                        var position = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) *
                            (ring * radius / rings + Range(random, -.6f, .6f));
                        TryPlaceRootPatch(position, random);
                    }
                }
            }
            return rootValues;
        }

        private void TryPlaceRootPatch(Vector2 position, Random random)
        {
            if (layout.LandAt(position) < .68f) return;
            List<int> bin = bins[ToCell(position.y) * dimension + ToCell(position.x)];
            if (bin != null)
            {
                foreach (int index in bin)
                {
                    Vector4 other = placed[index].centerAndShape;
                    if (other.w >= 16 + SeaSheetShapes && other.w < 32 &&
                        (position - new Vector2(other.x, other.y)).sqrMagnitude < 6.3f * 6.3f)
                        return;
                }
            }

            float scale = Range(random, .85f, 1.75f);
            var stretch = new Vector3(scale * Range(random, .95f, 1.06f), scale * Range(random, .95f, 1.06f),
                scale * Range(random, .85f, 1.05f));
            TryPlaceSea(position, stretch, PadShape(random), PadLift, random);
        }

        private int SheetShape(Random random) => random.Next(Mathf.Min(SeaSheetShapes, atlases[2].shapeCount));

        private int PadShape(Random random)
        {
            int count = atlases[2].shapeCount - SeaSheetShapes;
            return count > 0 ? SeaSheetShapes + random.Next(count) : random.Next(atlases[2].shapeCount);
        }

        private Texture2D BuildSeaRelief()
        {
            const int size = SeaReliefSize, mask = size - 1;
            const int cells = 64, cellMask = cells - 1;
            int seed = profile.seed ^ 2081987;
            var domes = new Vector4[cells * cells];
            for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++)
                domes[y * cells + x] = new Vector4(
                    .19f + .63f * SeaHash(x, y, seed), .19f + .63f * SeaHash(x, y, seed + 41),
                    Mathf.Lerp(.72f, 1.14f, SeaHash(x, y, seed + 89)),
                    Mathf.Lerp(.57f, 1, SeaHash(x, y, seed + 137)));

            var heights = new float[size * size];
            var banks = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var uv = new Vector2((x + .5f) / size, (y + .5f) / size);
                Vector2 p = uv * cells;
                int i = Mathf.FloorToInt(p.x), j = Mathf.FloorToInt(p.y);
                float height = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int u = i + dx, v = j + dy;
                    Vector4 dome = domes[(v & cellMask) * cells + (u & cellMask)];
                    float r2 = (p - new Vector2(u + dome.x, v + dome.y)).sqrMagnitude / (dome.z * dome.z);
                    float lobe = Mathf.Clamp01(1 - r2);
                    height = Mathf.Max(height, lobe * lobe * (3 - 2 * lobe) * dome.w);
                }

                float bank = SeaNoise(uv * 8, seed + 211, 7);
                float fine = SeaNoise(uv * 128, seed + 307, 127);
                heights[y * size + x] = .77f * height + .16f * bank + .07f * fine;
                banks[y * size + x] = bank;
            }

            var texels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                float dx = heights[y * size + ((x + 1) & mask)] - heights[y * size + ((x - 1) & mask)];
                float dy = heights[((y + 1) & mask) * size + x] - heights[((y - 1) & mask) * size + x];
                texels[i] = new Color32(ToByte(heights[i]), ToByte(.5f + 1.05f * dx),
                    ToByte(.5f + 1.05f * dy), ToByte(banks[i]));
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "Layered cloud distant sea relief",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixelData(texels, 0);
            texture.Apply(true, true);
            return texture;
        }

        private static byte ToByte(float value) => (byte)(Mathf.Clamp01(value) * 255 + .5f);

        internal static float SeaNoise(Vector2 p, int seed, int mask = -1)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            float u = SmoothRange(0, 1, p.x - x), v = SmoothRange(0, 1, p.y - y);
            int x1 = (x + 1) & mask, y1 = (y + 1) & mask;
            x &= mask;
            y &= mask;
            return Mathf.Lerp(Mathf.Lerp(SeaHash(x, y, seed), SeaHash(x1, y, seed), u),
                Mathf.Lerp(SeaHash(x, y1, seed), SeaHash(x1, y1, seed), u), v);
        }

        private static float SeaHash(int x, int y, int seed)
        {
            unchecked
            {
                uint bits = (uint)x * 0x9e3779b1u ^ (uint)y * 0x85ebca77u ^ (uint)seed * 0xc2b2ae3du;
                bits = (bits ^ bits >> 15) * 0x2c1b3c6du;
                bits = (bits ^ bits >> 12) * 0x297a2d39u;
                return ((bits ^ bits >> 15) & 0xffffff) * (1f / 16777216f);
            }
        }

        internal static float SmoothRange(float low, float high, float value)
        {
            float t = Mathf.InverseLerp(low, high, value);
            return t * t * (3 - 2 * t);
        }

        private float SeaElevation(Vector2 position)
        {
            int seed = profile.seed ^ 158301;
            float wave = SeaNoise(position * (1f / 34), seed + 209) - .5f;
            float ripple = SeaNoise(position * (1f / 15), seed + 307) - .5f;
            return wave * 2.15f + ripple * .92f;
        }

        private void PlaceSeaBanks(Random random)
        {
            // Calm sheets overlap into banks. The puffs gather on the pads that
            // stand on them, so there is open snow between the groups.
            const float spacing = 10.9f;
            const float rowHeight = spacing * .8660254f;
            int limit = Mathf.CeilToInt(1.34f * edge / rowHeight);
            const float cos = .8915683f, sin = .4528863f;
            int seed = profile.seed ^ 158301;
            var seaSites = new List<(Vector2 position, Vector3 scale, int shape)>();
            var cliffSites = new HashSet<(int x, int y)>();
            var wallRandom = new Random(profile.seed ^ 309231);
            for (int y = -limit; y <= limit; y++)
            for (int x = -limit; x <= limit; x++)
            {
                float u = (x + (y & 1) * .5f) * spacing + Range(random, -1.3f, 1.3f);
                float v = y * rowHeight + Range(random, -1.3f, 1.3f);
                var position = new Vector2(u * cos - v * sin, u * sin + v * cos);
                if (Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.y)) >= edge) continue;

                // Smooth displacement breaks up straight rows while retaining
                // overlap. Fine breakup still comes from the coverage texture.
                Vector2 warpPoint = position * (1f / 65);
                position += new Vector2(SeaNoise(warpPoint, seed) - .5f, SeaNoise(warpPoint, seed + 91) - .5f) * 8f;
                float cover = seaCoverage.GetPixelBilinear(position.x / (2 * edge) + .5f, position.y / (2 * edge) + .5f).r;
                float bank = SmoothRange(profile.seaCoverageGate + .02f, .73f, cover);
                // A bank is closed; only its shore and the channels break up.
                if (random.NextDouble() >= SmoothRange(.07f, .14f, bank)) continue;

                if (layout.LandAt(position) < .58f) continue;
                float scale = Mathf.Lerp(1.10f, 1.30f, bank) * Range(random, .95f, 1.08f);
                // Wide sheets on the rim would roof a canyon over.
                if (layout.SurfaceAt(layout.CanyonCenter(position)) < -1.5f)
                    scale *= Mathf.Lerp(.58f, 1, SmoothRange(14, 34, layout.CanyonDistance(position)));
                var stretch = new Vector3(scale * Range(random, .97f, 1.07f), scale * Range(random, .97f, 1.07f),
                    Range(random, 1.05f, 1.55f));
                int shape = SheetShape(random);
                var wallCell = (Mathf.FloorToInt(position.x / 19f), Mathf.FloorToInt(position.y / 19f));
                if (layout.Gradient(position, spacing * .5f).magnitude >= 1.6f &&
                    !cliffSites.Contains(wallCell) && AddCliff(position, wallRandom))
                {
                    cliffSites.Add(wallCell);
                    continue;
                }
                if (moundCores.Exists(core => (new Vector2(core.x, core.y) - position).sqrMagnitude < core.z * core.z))
                    continue;
                seaSites.Add((position, stretch, shape));
            }
            var placementRandom = new Random(profile.seed ^ 994121);
            foreach (var site in seaSites)
                TryPlaceSea(site.position, site.scale, site.shape, SheetLift, placementRandom);
        }

        // Families of pads: a leading mass, one about half as large and a few
        // small ones along a shared direction, with calm water between families.
        private void PlaceSeaPads(Random random)
        {
            // A mound scale over 1 spreads the families out and builds each
            // lead pad into a mound: a ring of pads around it and a crown on top.
            float mound = profile.moundScale;
            float spacing = 36f * mound;
            float rowHeight = spacing * .8660254f;
            const float cos = .9689124f, sin = .2474040f;
            int limit = Mathf.CeilToInt(1.34f * edge / rowHeight);
            int seed = profile.seed ^ 48817;
            for (int y = -limit; y <= limit; y++)
            for (int x = -limit; x <= limit; x++)
            {
                float u = (x + (y & 1) * .5f) * spacing + Range(random, -11f, 11f) * mound;
                float v = y * rowHeight + Range(random, -11f, 11f) * mound;
                var p = new Vector2(u * cos - v * sin, u * sin + v * cos);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > edge - 14 * mound || layout.LandAt(p) < .72f) continue;
                float cover = seaCoverage.GetPixelBilinear(p.x / (2 * edge) + .5f, p.y / (2 * edge) + .5f).r;
                if (cover < profile.seaCoverageGate + .10f) continue;
                float group = SeaNoise(p * (1f / (83 * mound)), seed) * .66f + SeaNoise(p * (1f / (29 * mound)), seed + 17) * .34f;
                // The mounds gather on the hills.
                if (profile.hillHeight > 0) group += .22f * layout.ReliefAt(p) / profile.hillHeight - .06f;
                if (random.NextDouble() > SmoothRange(.32f, .54f, group)) continue;
                if (archLanes.Exists(gate => (gate.center - p).sqrMagnitude < 24 * 24 * mound * mound)) continue;

                float size = Mathf.Lerp(1.5f, 3.1f, SmoothRange(.36f, .74f, group)) * Range(random, .80f, 1.18f);
                float axis = SeaNoise(p * (1f / 120), seed + 5) * 2 * Mathf.PI + Range(random, -.45f, .45f);
                float shelf = layout.SurfaceAt(p);
                if (mound > 1)
                {
                    size *= Mathf.Sqrt(mound);
                    if (!PlaceMound(p, size, axis, shelf, random)) continue;
                }
                else if (!AddPad(p, size, axis, shelf, random)) continue;
                int companions = 2 + random.Next(3);
                float bearing = axis + (random.NextDouble() < .5 ? 0 : Mathf.PI);
                for (int i = 0; i < companions; i++)
                {
                    float half = size * (i == 0 ? Range(random, .54f, .72f) : Range(random, .28f, .46f));
                    float turn = i == 0 ? Range(random, -.6f, .6f) : Range(random, -1.7f, 1.7f) + (i & 1) * Mathf.PI;
                    float reach = (3.6f * size + 2.7f * half) * Range(random, .80f, 1.06f);
                    var at = p + new Vector2(Mathf.Cos(bearing + turn), Mathf.Sin(bearing + turn)) * reach;
                    AddPad(at, half, axis + Range(random, -.7f, .7f), shelf, random);
                }
            }
        }

        // A mound: a ring of pads around a lead pad and a smaller crown on top of
        // it, all flattened, so the heap is three to four times as wide as it is tall. The puffs keep the size of a pad's; the mound is several pads wide.
        private bool PlaceMound(Vector2 p, float size, float axis, float shelf, Random random)
        {
            if (!AddPad(p, size, axis, shelf, random, flatten: .6f)) return false;
            moundCores.Add(new Vector3(p.x, p.y, 3.4f * size));
            int ring = 5 + random.Next(3);
            float turn = Range(random, 0, 2 * Mathf.PI);
            for (int i = 0; i < ring; i++)
            {
                turn += 2 * Mathf.PI / ring + Range(random, -.35f, .35f);
                float part = size * Range(random, .50f, .72f);
                float reach = 4.4f * size * Range(random, .60f, .95f);
                AddPad(p + new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * reach, part, axis + Range(random, -.9f, .9f),
                    shelf, random, flatten: .62f);
            }
            // The crown stands on the upper half of the lead pad, off its center.
            float lean = Range(random, 0, 2 * Mathf.PI);
            AddPad(p + new Vector2(Mathf.Cos(lean), Mathf.Sin(lean)) * size * Range(random, .6f, 1.4f),
                size * Range(random, .48f, .62f), axis + Range(random, -.6f, .6f), shelf, random,
                size * Range(random, .9f, 1.2f), .7f);
            return true;
        }

        private bool AddPad(Vector2 p, float size, float yaw, float shelf, Random random, float lift = 0,
            float flatten = 1)
        {
            if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) >= edge || layout.LandAt(p) < .66f ||
                Mathf.Abs(layout.SurfaceAt(p) - shelf) > 2.2f) return false;
            // The canyons stay open for flight.
            if (layout.CanyonDistance(p) < 13 + 4.4f * size && layout.SurfaceAt(layout.CanyonCenter(p)) < -1.5f) return false;
            var scale = new Vector3(size * Range(random, .94f, 1.08f), size * Range(random, .94f, 1.08f),
                size * Range(random, .84f, 1.08f) * flatten);
            float elevation = layout.GroundAt(p) + SeaElevation(p) + PadLift - .22f * scale.z + lift;
            if (AddInstance(p, elevation, scale, PadShape(random), Family.Sea, random, yaw, countRejection: false,
                slope: layout.ReliefSlope(p)))
                return true;
            rejected[(int)Family.Sea]++;
            return false;
        }

        private bool TryPlaceSea(Vector2 p, Vector3 scale, int shape, float lift, Random random)
        {
            float bearing = Range(random, 0, 2 * Mathf.PI);
            float noise = Range(random, -.13f, .13f);
            float shelf = layout.SurfaceAt(p);
            for (int attempt = 0; attempt < 39; attempt++)
            {
                float yaw = bearing + attempt * 2.39996f;
                float distance = attempt switch
                {
                    0 => 0, < 5 => 2.15f, < 9 => 3.05f, < 19 => 4.25f, < 31 => 6.65f, _ => 7.8f
                };
                Vector2 point = p + new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)) * distance;
                float surface = layout.SurfaceAt(point);
                float shelfTolerance = attempt < 9 ? .65f : attempt < 31 ? 1.75f : 2.3f;
                if (Mathf.Abs(surface - shelf) > shelfTolerance || layout.LandAt(point) < .58f ||
                    Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.y)) >= edge) continue;
                float shrink = attempt switch { < 5 => 1, < 9 => .86f, < 15 => .79f, < 19 => .68f, _ => .60f };
                var adjusted = new Vector3(scale.x * shrink, scale.y * shrink, scale.z);
                float height = surface + layout.ReliefAt(point) + SeaElevation(point) + lift + noise;
                if (AddInstance(point, height, adjusted, shape, Family.Sea, random, yaw, countRejection: false,
                    slope: layout.ReliefSlope(point)))
                    return true;
            }
            rejected[(int)Family.Sea]++;
            return false;
        }

        private bool AddCliff(Vector2 p, Random random)
        {
            float surface = layout.SurfaceAt(p);
            Vector2 downhill = -layout.Gradient(p, 3.7f).normalized;
            Vector2 foot = p + downhill * 7.35f;
            if (layout.LandAt(foot) < .7f) return false;
            float lower = layout.SurfaceAt(foot);
            if (surface - lower <= 1.6f) return false;
            Vector2 tangent = new Vector2(-downhill.y, downhill.x);
            bool builtWall = false;
            float h = surface;
            for (int course = 0; course < 2 && h > lower - .35f; course++, h -= Range(random, 1.08f, 2.52f))
            {
                float yaw = Range(random, 0, 2 * Mathf.PI);
                int shape = PadShape(random);
                float size = Range(random, .85f, 1.3f);
                Vector3 low = atlases[2].Minimum(shape), high = atlases[2].Maximum(shape);
                float reach = Mathf.Max(Mathf.Max(-low.x, high.x), Mathf.Max(-low.y, high.y));
                // The pads stand ~.45 of their width tall; a course keeps the height it was tuned for.
                float squash = Mathf.Min(1, CliffPadTop / Mathf.Max(high.z, .01f));
                Vector2 pWall = p + downhill * Range(random, .5f, 2.5f) + tangent * Range(random, -2, 2);
                bool placedCourse = false;
                bool eligible = false;
                for (int attempt = 0; attempt < 11; attempt++)
                {
                    float distance = attempt switch { 0 => 0, < 3 => 2.7f, < 7 => 4.1f, < 9 => 5.2f, _ => 6.35f };
                    float slide = (attempt % 2 == 1 ? 1 : -1) * distance;
                    float shrink = attempt switch { < 3 => 1, < 5 => .79f, < 7 => .65f, < 9 => .55f, _ => .50f };
                    Vector2 site = pWall + tangent * slide;
                    var scale = new Vector3(1.13f * shrink, .95f * shrink, 1.2f * squash) * size;
                    if (layout.LandAt(site) < .7f) continue;
                    // A course over the floor line of a canyon stays under the flight line
                    // (the canyon review pose needs a floor under -.8 and flies at floor + 4.6).
                    Vector2 center = layout.CanyonCenter(site);
                    float floor = layout.SurfaceAt(center);
                    float bottom = h + layout.ReliefAt(site) + SeaElevation(site);
                    if (floor < -.8f && (site - center).magnitude < reach * Mathf.Max(scale.x, scale.y) &&
                        bottom + high.z * scale.z > layout.GroundAt(center) + 3.6f) continue;
                    eligible = true;
                    if (!AddInstance(site, bottom, scale, shape, Family.Cliff, random, yaw,
                        countRejection: false)) continue;
                    placedCourse = true;
                    builtWall = true;
                    break;
                }
                if (!placedCourse)
                {
                    // Cap this wall at its last course instead of proposing
                    // detached patches farther down the same crowded column.
                    if (eligible) rejected[(int)Family.Cliff]++;
                    break;
                }
            }
            return builtWall;
        }

        private void PlaceRidges(Random random)
        {
            var locations = new List<Vector2>();
            int alternation = 0;
            for (float y = -edge + 24; y < edge - 24; y += 12)
            for (float x = -edge + 24; x < edge - 24; x += 12)
            {
                var p = new Vector2(x + Range(random, -5, 5), y + Range(random, -5, 5));
                float shelf = layout.SurfaceAt(p);
                Vector2 gradient = layout.Gradient(p, 5);
                if (shelf < 1.5f || gradient.magnitude < 1.6f || layout.LandAt(p) < .8f) continue;
                if (archLanes.Exists(lane => (lane.center - p).sqrMagnitude < 29f * 29f)) continue;
                Vector2 tangent = new Vector2(-gradient.y, gradient.x).normalized;
                float gap = Range(random, 35, 45);
                if (locations.Exists(other => (other - p).sqrMagnitude < gap * gap)) continue;
                Vector2 up = gradient.normalized;
                float upper = Mathf.Max(shelf, layout.SurfaceAt(p + up * 13));
                float lower = layout.SurfaceAt(p - up * 11);
                if (upper - lower < 2) continue;
                int shape = 3 + (alternation & 1);
                float crest = upper + Range(random, .5f, 1.5f);
                float scale = Range(random, 2.25f, 3.25f);
                float yaw = Mathf.Atan2(tangent.y, tangent.x);
                if ((alternation & 1) != 0) yaw += Mathf.PI;
                float crestZ = atlases[4].Maximum(shape).z - atlases[4].band;
                var stretch = new Vector3(scale, scale * .84f, Mathf.Max(1.02f, (crest - lower + 1.15f) /
                    (crestZ + .23f)));
                if (!AddInstance(p - up * 1.25f, crest + layout.ReliefAt(p) - crestZ * stretch.z, stretch,
                    shape, Family.Ridge, random, yaw)) continue;
                locations.Add(p);
                alternation++;
            }
        }

        private void PlaceArches(Random random, int towerCount)
        {
            for (float y = -edge + 90; y < edge - 40; y += 180)
            for (float x = -edge + 90; x < edge - 40; x += 180)
            {
                var origin = new Vector2(x + Range(random, -19, 19), y + Range(random, -19, 19));
                if (!TryArchSite(origin, towerCount, out Vector2 p)) continue;
                Vector2 along = layout.CanyonDirection(p);
                Vector2 across = new Vector2(along.y, -along.x);
                if (layout.LandAt(p + across * 12) < .85f || layout.LandAt(p - across * 12) < .85f)
                    continue;
                float scale = Range(random, 2.4f, 3.6f);
                float height = (atlases[4].Maximum(5).z + .23f) * scale;
                float baseZ = layout.GroundAt(p) - .10f * height + .23f * scale;
                if (AddInstance(p, baseZ, Vector3.one * scale, 5, Family.Arch,
                    random, Mathf.Atan2(-along.x, along.y)))
                    archLanes.Add((p, along, scale, baseZ + 2.25f * scale));
            }
        }

        private bool TryArchSite(Vector2 origin, int towerCount, out Vector2 position)
        {
            position = default;
            float best = float.PositiveInfinity;
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
            {
                var probe = origin + new Vector2(x * 17, y * 17);
                if (layout.CanyonDistance(probe) > 11) continue;
                Vector2 p = layout.CanyonCenter(probe);
                Vector2 along = layout.CanyonDirection(p);
                Vector2 across = new Vector2(along.y, -along.x);
                float score = (p - origin).sqrMagnitude;
                if (score >= best || along.sqrMagnitude < .8f || Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > edge - 22 ||
                    layout.CanyonDistance(p) > 3 || layout.SurfaceAt(p) > -1.9f || layout.LandAt(p) < .88f ||
                    layout.CanyonDistance(p + along * 8) > 9 || layout.CanyonDistance(p - along * 8) > 9 ||
                    Mathf.Max(layout.SurfaceAt(p + across * 31), layout.SurfaceAt(p - across * 31)) < .8f ||
                    NearTower(p, towerCount, 16) || archLanes.Exists(gate => (gate.center - p).sqrMagnitude < 62 * 62))
                    continue;
                best = score;
                position = p;
            }
            return best < float.PositiveInfinity;
        }

        private void PlaceFlotillas(Random random, int towerCount)
        {
            // Larger rafts keep the share of the sky they cover: the streams
            // and the gaps between them grow with the rafts.
            float k = profile.raftScale;
            var sites = new List<Vector2>();
            for (float y = -edge + 90; y < edge - 60; y += 148 * k)
            for (float x = -edge + 90; x < edge - 60; x += 148 * k)
            {
                var p = new Vector2(x + Range(random, -64, 64) * k, y + Range(random, -64, 64) * k);
                if (layout.FlotillaAt(p) <= 0 || !ClearRaftSite(p, sites, towerCount)) continue;
                int count = random.Next(3, 8);
                // Above most tower tops: a raft that touches one reads as a mushroom.
                float deckHeight = Range(random, profile.raftDeckHeight.x, profile.raftDeckHeight.y);
                var stream = new List<(Vector2 position, int shape, float scale, float yaw)>(count);
                Vector2 initialDirection = layout.CurrentAt(p);
                stream.Add((p, random.Next(3), Range(random, 1.3f, 3.1f) * k,
                    Mathf.Atan2(initialDirection.y, initialDirection.x)));
                for (int i = 1; i < count; i++)
                {
                    var previous = stream[i - 1];
                    Vector2 current = layout.CurrentAt(previous.position);
                    float heading = Mathf.Atan2(current.y, current.x);
                    int shape = random.Next(3);
                    float scale = Range(random, 1.3f, 3.1f) * k;
                    bool continued = false;
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        float yaw = heading + Range(random, -.24f, .24f);
                        float spacing = Range(random, 25, 45) * k +
                            previous.scale * atlases[4].Maximum(previous.shape).x -
                            scale * atlases[4].Minimum(shape).x;
                        p = previous.position + new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)) * spacing;
                        if (layout.FlotillaAt(p) < -.02f || !ClearRaftSite(p, sites, towerCount) ||
                            stream.Exists(other => (p - other.position).sqrMagnitude < 42 * 42 * k * k)) continue;
                        stream.Add((p, shape, scale, yaw));
                        continued = true;
                        break;
                    }
                    if (!continued) break;
                }
                if (stream.Count < 3) continue;
                var centers = new List<Vector3>(stream.Count);
                foreach (var raft in stream)
                {
                    // Over a hill the deck rises with it, so the mounds keep clear of the rafts.
                    float height = deckHeight + Range(random, -.9f, .9f) * k;
                    float rise = .6f * layout.ReliefAt(raft.position);
                    if (rise > 0 && layout.CeilingAt(raft.position) > .02f)
                    {
                        // Under the overcast the rise stops 4 units below its base. Where a
                        // hill leaves no room between the two, the stream skips the raft.
                        float top = atlases[4].Maximum(raft.shape).z * raft.scale * .74f;
                        float bottom = atlases[4].Minimum(raft.shape).z * raft.scale * .74f;
                        rise = Mathf.Min(rise, Mathf.Max(0, layout.CeilingBaseAt(raft.position) - 4 - top - height));
                        if (height + rise + bottom < layout.GroundAt(raft.position) + 12) continue;
                    }
                    height += rise;
                    if (AddInstance(raft.position, height - .04f * raft.scale,
                        new Vector3(raft.scale * 1.22f, raft.scale, raft.scale * .74f),
                        raft.shape, Family.Raft, random, raft.yaw))
                    {
                        sites.Add(raft.position);
                        centers.Add(new Vector3(raft.position.x, raft.position.y, height + 1.5f * raft.scale));
                    }
                }
                if (centers.Count >= 3) flotillaStreams.Add(centers);
            }
        }

        private bool ClearRaftSite(Vector2 p, List<Vector2> sites, int towerCount)
        {
            float gap = 48 * profile.raftScale;
            if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > edge - 22 ||
                sites.Exists(other => (other - p).sqrMagnitude < gap * gap)) return false;
            return !NearTower(p, towerCount, 46);
        }

        private bool NearTower(Vector2 p, int towerCount, float limit)
        {
            for (int i = 0; i < towerCount; i++)
            {
                Bounds b = worldBounds[i];
                float dx = Mathf.Max(0, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
                float dy = Mathf.Max(0, Mathf.Max(b.min.y - p.y, p.y - b.max.y));
                if (dx * dx + dy * dy < limit * limit) return true;
            }
            return false;
        }

        private void PlaceCeilings(Random random)
        {
            const float spacing = 8.7f;
            for (int y = 0; y * spacing < 2 * edge - 12; y++)
            for (int x = 0; x * spacing < 2 * edge - 12; x++)
            {
                var p = new Vector2(6 - edge + (x + (y & 1) * .5f) * spacing + Range(random, -.6f, .6f),
                    6 - edge + y * spacing + Range(random, -.6f, .6f));
                float cover = layout.CeilingAt(p);
                if (cover < .40f || random.NextDouble() > SmoothRange(.30f, .56f, cover)) continue;
                // Shrink the edge tiles at wells so their swept footprint
                // cannot fill the light opening.
                float clear = layout.LightWellDistance(p);
                if (clear < 6.5f) continue;
                float scale = Mathf.Min(Range(random, 1.55f, 1.85f), clear / 5.9f);
                float vertical = Range(random, .91f, 1.35f);
                float height = layout.CeilingBaseAt(p) - .04f * vertical;
                AddInstance(p, height, new Vector3(scale, scale * 1.18f, vertical), random.Next(3), Family.Ceiling, random);
            }
        }

        private bool AddInstance(Vector2 position, float elevation, Vector3 scale, int shape, Family family,
            Random random, float? heading = null, float rootDatum = 0, bool countRejection = true,
            Vector2 slope = default)
        {
            bool sea = family == Family.Sea || family == Family.Cliff;
            bool sky = family == Family.Raft || family == Family.Ceiling;
            int atlasIndex = sea ? 2 : family == Family.Tower ? 0 : 4;
            int layerOffset = sky ? dimension * dimension : 0;
            CloudSdfAtlas atlas = atlases[atlasIndex];
            Vector3 localMin = atlas.Minimum(shape), localMax = atlas.Maximum(shape);
            float yaw = heading ?? Range(random, 0, Mathf.PI * 2f);
            float mirror = !heading.HasValue && random.NextDouble() < .5 ? -1f : 1f;
            float sin = Mathf.Sin(yaw), cos = Mathf.Cos(yaw);
            if (sea)
            {
                float width = Mathf.Max(Mathf.Abs(localMin.x), localMax.x) * scale.x;
                float length = Mathf.Max(Mathf.Abs(localMin.y), localMax.y) * scale.y;
                float extentZ = localMax.z * scale.z;
                var axis = new Vector2(cos, sin);
                var side = new Vector2(-sin, cos);
                foreach (var gate in archLanes)
                {
                    Vector2 d = position - gate.center;
                    if (d.sqrMagnitude > 23 * 23 || elevation + extentZ <= gate.height - .7f) continue;
                    float along = Mathf.Abs(Vector2.Dot(gate.forward, axis));
                    float across = Mathf.Abs(Vector2.Dot(gate.forward, side));
                    float u = gate.scale * (3.35f * along + .42f * across);
                    float v = gate.scale * (3.35f * across + .42f * along);
                    if (Mathf.Abs(Vector2.Dot(d, axis)) < width + u &&
                        Mathf.Abs(Vector2.Dot(d, side)) < length + v)
                        elevation = Mathf.Min(elevation, gate.height - .7f - extentZ);
                }
            }
            var min = new Vector3(float.MaxValue, float.MaxValue, elevation + localMin.z * scale.z);
            var max = new Vector3(float.MinValue, float.MinValue, elevation + localMax.z * scale.z);
            // A sea patch on a hill is sheared along the slope (LayeredCloudField.hlsl, SeaSlope).
            if (!sea) slope = Vector2.zero;
            float lean = float.MaxValue, rise = float.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                float u = ((corner & 1) == 0 ? localMin.x : localMax.x) * scale.x * mirror;
                float v = ((corner & 2) == 0 ? localMin.y : localMax.y) * scale.y;
                float px = position.x + cos * u - sin * v, py = position.y + sin * u + cos * v;
                min.x = Mathf.Min(min.x, px); min.y = Mathf.Min(min.y, py);
                max.x = Mathf.Max(max.x, px); max.y = Mathf.Max(max.y, py);
                float dz = slope.x * (px - position.x) + slope.y * (py - position.y);
                lean = Mathf.Min(lean, dz);
                rise = Mathf.Max(rise, dz);
            }
            min.z += lean;
            max.z += rise;

            int x0 = ToCell(min.x), x1 = ToCell(max.x);
            int y0 = ToCell(min.y), y1 = ToCell(max.y);
            float loU = (mirror < 0 ? -localMax.x : localMin.x) * scale.x;
            float hiU = (mirror < 0 ? -localMin.x : localMax.x) * scale.x;
            float loV = localMin.y * scale.y, hiV = localMax.y * scale.y;
            // The world axes were checked by the enclosing AABB. Test the
            // two patch axes too, so empty corners cannot fill a cell's slots.
            float support = CellSize * .5f * (Mathf.Abs(cos) + Mathf.Abs(sin)) + .001f;
            footprint.Clear();
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + .5f) * CellSize - edge - position.x;
                float dy = (y + .5f) * CellSize - edge - position.y;
                float u = dx * cos + dy * sin, v = -dx * sin + dy * cos;
                if (u < loU - support || u > hiU + support || v < loV - support || v > hiV + support)
                    continue;
                int cell = layerOffset + y * dimension + x;
                if (bins[cell]?.Count >= MaxCellInstances)
                {
                    if (countRejection) rejected[(int)family]++;
                    return false;
                }
                footprint.Add(cell);
            }

            accepted[(int)family]++;
            markers.Add(new LayoutMarker(position, elevation, family));
            int index = placed.Count;
            foreach (int cell in footprint)
                (bins[cell] ??= new List<int>(4)).Add(index);

            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            worldBounds.Add(bounds);
            if (family is Family.Tower or Family.Ridge) reviewObstacles.Add(bounds);
            placed.Add(new Instance
            {
                centerAndShape = new Vector4(position.x, position.y, elevation, atlasIndex * 8 + shape),
                // The shear stretches local distances by up to its largest singular value.
                inverseScaleAndDistance = new Vector4(mirror / scale.x, 1f / scale.y, 1f / scale.z,
                    Mathf.Min(scale.x, scale.y, scale.z) / ShearStretch(slope.magnitude)),
                rotation = sea ? new Vector4(cos, sin, slope.x, slope.y) :
                    new Vector4(cos, sin, rootDatum, family == Family.Ceiling ? 1 : 0)
            });
            return true;
        }

        private static float Range(Random random, float lo, float hi) => lo + (hi - lo) * (float)random.NextDouble();

        private static float ShearStretch(float s) => s <= 0 ? 1 : Mathf.Sqrt(1 + s * s * .5f + s * Mathf.Sqrt(1 + s * s * .25f));

        internal CloudCapturePoses.Pose[] FindReviewPoses()
        {
            if (reviewPoses != null) return reviewPoses;
            var canyon = default(CloudCapturePoses.Pose);
            var deck = default(CloudCapturePoses.Pose);
            var under = default(CloudCapturePoses.Pose);
            float canyonScore = float.MaxValue, deckScore = float.MaxValue, underScore = float.MaxValue;
            foreach (var gate in archLanes)
            {
                float score = gate.center.sqrMagnitude;
                if (score >= canyonScore) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 origin = gate.center + gate.forward * (34 * side);
                    for (int step = 0; step < 4; step++) origin = layout.CanyonCenter(origin);
                    if (layout.LandAt(origin) < .85f || layout.SurfaceAt(origin) > -.8f) continue;
                    canyon = ReviewPose("canyon", origin, Mathf.Max(layout.GroundAt(origin) + 4.6f, gate.height - .45f),
                        gate.center, gate.height);
                    canyonScore = score;
                    break;
                }
            }
            foreach (var stream in flotillaStreams)
            for (int i = 0; i <= stream.Count - 3; i++)
            for (int direction = -1; direction <= 1; direction += 2)
            {
                int first = direction > 0 ? i : i + 2;
                Vector3 a = stream[first], b = stream[first + direction], c = stream[first + 2 * direction];
                var start = new Vector2(a.x, a.y);
                var next = new Vector2(b.x, b.y);
                Vector2 along = (next - start).normalized;
                Vector2 across = new Vector2(-along.y, along.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    float k = profile.raftScale;
                    Vector2 origin = start - 25 * k * along + side * 33 * k * across;
                    float ground = layout.SurfaceAt(origin);
                    // The camera also sees the mid shelf through the central
                    // opening, so reject starts over the low shelf or abyss.
                    if (ground < .8f || ground > 5.8f || layout.LandAt(origin) < .90f ||
                        layout.CeilingAt(origin) > .24f || layout.SurfaceAt((origin + next) * .5f) < .5f) continue;
                    // Seven units under the lowest deck, and clear of the hills.
                    float height = Mathf.Max(11.2f + (profile.raftDeckHeight.x - 18.5f),
                        ground + layout.ReliefAt(origin) + 6);
                    Vector2 target = (start + next) * .5f;
                    var pose = ReviewPose("deck", origin, height, target, (a.z + b.z) * .5f - 1);
                    pose.verticalFov = 56;
                    if (!DeckFrame(origin, height, target, a, b, c, 20 * k) ||
                        Occluded(origin, height, a) || Occluded(origin, height, b) || Occluded(origin, height, c)) continue;
                    float score = origin.magnitude;
                    if (score >= deckScore) continue;
                    deck = pose;
                    deckScore = score;
                }
            }

            foreach (CloudLayout.Well well in layout.LightWells)
            {
                Vector2 target = well.position;
                Vector2 towardEdge = -target.normalized;
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Vector2 origin = target - direction * (well.radius + 13);
                    Vector2 beyond = target + direction * 130;
                    if (layout.CeilingAt(origin) < .75f || layout.LandAt(origin) < .7f) continue;
                    float score = target.magnitude + 440 * layout.CeilingAt(beyond) -
                        30 * Vector2.Dot(direction, towardEdge);
                    if (score >= underScore) continue;
                    under = ReviewPose("under", origin, profile.ceilingBase - 9, target, profile.ceilingBase - 2.5f);
                    underScore = score;
                }
            }
            return reviewPoses = new[] { canyon, deck, under };
        }

        private bool Occluded(Vector2 origin, float height, Vector3 target)
        {
            var from = new Vector3(origin.x, origin.y, height);
            Vector3 ray = target - from;
            float length = ray.magnitude;
            var line = new Ray(from, ray / length);
            foreach (Bounds obstacle in reviewObstacles)
                if (obstacle.IntersectRay(line, out float distance) && distance < length - 2) return true;
            return false;
        }

        private static bool DeckFrame(Vector2 origin, float height, Vector2 target, Vector3 a, Vector3 b, Vector3 c,
            float nearest)
        {
            Vector2 forward = (target - origin).normalized;
            var right = new Vector2(forward.y, -forward.x);
            return InFrame(a) && InFrame(b) && InFrame(c) && Horizontal(a) * Horizontal(b) < 0;

            float Horizontal(Vector3 raft) => Vector2.Dot(new Vector2(raft.x, raft.y) - origin, right);

            bool InFrame(Vector3 raft)
            {
                float depth = Vector2.Dot(new Vector2(raft.x, raft.y) - origin, forward);
                return depth > nearest && Mathf.Abs(Horizontal(raft)) < .76f * depth &&
                    Mathf.Abs(raft.z - height) < .45f * depth;
            }
        }

        private static CloudCapturePoses.Pose ReviewPose(string name, Vector2 origin, float height,
            Vector2 target, float targetHeight)
        {
            Vector2 d = target - origin;
            return new CloudCapturePoses.Pose
            {
                name = name, fieldPosition = new Vector3(origin.x, height, origin.y),
                yawPitch = new Vector2(Mathf.Atan2(d.x, d.y), Mathf.Atan2(targetHeight - height, d.magnitude)) * Mathf.Rad2Deg,
                verticalFov = 48
            };
        }

        internal byte[] LayoutMapPng(CloudCapturePoses.Pose[] poses)
        {
            const int size = 1024;
            var pixels = new Color32[size * size];
            float step = 2 * edge / size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) * step - edge, (y + .5f) * step - edge);
                float surface = layout.SurfaceAt(p);
                int gray = layout.LandAt(p) < .5f ? 0 : surface < 0 ? 59 : surface < 4.75f ? 106 : 158;
                gray = Mathf.Min(255, gray + Mathf.RoundToInt(5 * layout.ReliefAt(p)));
                float cover = layout.CeilingAt(p);
                pixels[y * size + x] = new Color32((byte)(gray * (1 - .42f * cover)),
                    (byte)(gray * (1 - .20f * cover) + 19 * cover), (byte)(gray + (210 - gray) * .68f * cover), 255);
            }
            foreach (LayoutMarker marker in markers)
            {
                if (marker.family is not (Family.Sea or Family.Cliff)) continue;
                int x = (int)((marker.position.x + edge) / step), y = (int)((marker.position.y + edge) / step);
                if (x < 0 || x >= size || y < 0 || y >= size) continue;
                Color32 old = pixels[y * size + x];
                pixels[y * size + x] = new Color32((byte)Math.Min(255, old.r + 15), (byte)Math.Min(255, old.g + 15),
                    (byte)Math.Min(255, old.b + 15), 255);
            }
            foreach (LayoutMarker marker in markers)
            {
                if (marker.family is Family.Ceiling or Family.Sea or Family.Cliff) continue;
                int x = (int)((marker.position.x + edge) / step), y = (int)((marker.position.y + edge) / step);
                Color32 tint = marker.family switch
                {
                    Family.Tower => new Color32(245, 64, 54, 255),
                    Family.Raft => new Color32(70, 231, 235, 255),
                    Family.Ridge => new Color32(244, 137, 48, 255),
                    _ => new Color32(255, 220, 61, 255)
                };
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (dx * dx + dy * dy <= 5) Plot(x + dx, y + dy, tint);
            }
            var white = new Color32(255, 255, 255, 255);
            foreach (CloudCapturePoses.Pose pose in poses)
            {
                Vector3 p = pose.fieldPosition;
                var start = new Vector2((p.x + edge) / step, (p.z + edge) / step);
                float yaw = pose.yawPitch.x * Mathf.Deg2Rad;
                var forward = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
                var right = new Vector2(forward.y, -forward.x);
                for (int i = 0; i < 14; i++) PlotPoint(start + forward * i);
                for (int i = 0; i < 5; i++)
                {
                    PlotPoint(start + forward * (13 - i) + right * i);
                    PlotPoint(start + forward * (13 - i) - right * i);
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            try
            {
                texture.SetPixelData(pixels, 0);
                texture.Apply(false);
                return ImageConversion.EncodeToPNG(texture);
            }
            finally { CoreUtils.Destroy(texture); }

            void PlotPoint(Vector2 p) => Plot(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), white);

            void Plot(int x, int y, Color32 color)
            {
                if (x >= 0 && x < size && y >= 0 && y < size) pixels[y * size + x] = color;
            }
        }

        public void Bind(MaterialPropertyBlock properties)
        {
            properties.SetBuffer("_Instances", instances);
            properties.SetBuffer("_CloudCells", cells);
            properties.SetBuffer("_CloudRegions", regions);
            properties.SetBuffer("_CloudIndices", indices);
            properties.SetBuffer("_ShapeBounds", shapeBounds);
            properties.SetVector("_CloudGrid", grid);
            properties.SetVector("_LayoutSettings", layoutSettings);
            properties.SetInt("_CloudRegionWidth", regionWidth);
            properties.SetVector("_FieldAltitude", altitude);
            properties.SetVector("_SkyGridOffsets", skyGridOffsets);
            properties.SetVector("_SkySublayers", skySublayers);
            properties.SetTexture("_CloudSurface", surfaceMap);
            properties.SetTexture("_CeilingCoverage", ceilingMap);
            properties.SetTexture("_CloudRelief", reliefMap != null ? reliefMap : Texture2D.blackTexture);
            properties.SetVector("_HillSettings", hillSettings);
            properties.SetVector("_HillTone", hillTone);
            properties.SetVector("_HillShade", hillShade);
            properties.SetTexture("_FarSeaRelief", seaRelief);
            properties.SetVector("_FarSeaReliefScale", new Vector4(1f / SeaReliefTileWidth,
                SeaReliefSize / SeaReliefTileWidth, 0, 0));
            SetAtlas(properties, "_Tower", atlases[0], atlases[1]);
            SetAtlas(properties, "_Sea", atlases[2], atlases[3]);
            SetAtlas(properties, "_Isle", atlases[4], atlases[5]);
        }

        private static void SetAtlas(MaterialPropertyBlock properties, string id, CloudSdfAtlas near, CloudSdfAtlas far)
        {
            properties.SetTexture(id + "Near", near.texture);
            properties.SetTexture(id + "Far", far.texture);
            properties.SetVector(id + "Minimum", new Vector4(near.minimum.x, near.minimum.y, near.minimum.z, near.band));
            Vector3 size = near.maximum - near.minimum;
            properties.SetVector(id + "InverseSize", new Vector4(1 / size.x, 1 / size.y, 1 / size.z, 0));
            properties.SetVector(id + "NearDims", Dimensions(near));
            properties.SetVector(id + "FarDims", Dimensions(far));
        }

        private static Vector4 Dimensions(CloudSdfAtlas atlas) =>
            new Vector4(atlas.texture.width, atlas.texture.height, atlas.texture.depth / atlas.shapeCount, atlas.texture.depth);

        public void BindRefinement(CommandBuffer cmd, ComputeShader shader, int kernel)
        {
            cmd.SetComputeBufferParam(shader, kernel, "_Instances", instances);
            cmd.SetComputeBufferParam(shader, kernel, "_CloudCells", cells);
            cmd.SetComputeBufferParam(shader, kernel, "_CloudRegions", regions);
            cmd.SetComputeBufferParam(shader, kernel, "_CloudIndices", indices);
            cmd.SetComputeBufferParam(shader, kernel, "_ShapeBounds", shapeBounds);
            cmd.SetComputeVectorParam(shader, "_CloudGrid", grid);
            cmd.SetComputeVectorParam(shader, "_LayoutSettings", layoutSettings);
            cmd.SetComputeIntParam(shader, "_CloudRegionWidth", regionWidth);
            cmd.SetComputeVectorParam(shader, "_FieldAltitude", altitude);
            cmd.SetComputeVectorParam(shader, "_SkyGridOffsets", skyGridOffsets);
            cmd.SetComputeVectorParam(shader, "_SkySublayers", skySublayers);
            cmd.SetComputeTextureParam(shader, kernel, "_CloudSurface", surfaceMap);
            cmd.SetComputeTextureParam(shader, kernel, "_CeilingCoverage", ceilingMap);
            cmd.SetComputeTextureParam(shader, kernel, "_CloudRelief", reliefMap != null ? reliefMap : Texture2D.blackTexture);
            cmd.SetComputeVectorParam(shader, "_HillSettings", hillSettings);
            cmd.SetComputeVectorParam(shader, "_HillTone", hillTone);
            cmd.SetComputeVectorParam(shader, "_HillShade", hillShade);
            cmd.SetComputeTextureParam(shader, kernel, "_FarSeaRelief", seaRelief);
            cmd.SetComputeVectorParam(shader, "_FarSeaReliefScale",
                new Vector4(1f / SeaReliefTileWidth, SeaReliefSize / SeaReliefTileWidth, 0, 0));
            BindAtlas("_Tower", atlases[0], atlases[1]);
            BindAtlas("_Sea", atlases[2], atlases[3]);
            BindAtlas("_Isle", atlases[4], atlases[5]);

            void BindAtlas(string id, CloudSdfAtlas near, CloudSdfAtlas far)
            {
                cmd.SetComputeTextureParam(shader, kernel, id + "Near", near.texture);
                cmd.SetComputeTextureParam(shader, kernel, id + "Far", far.texture);
                cmd.SetComputeVectorParam(shader, id + "Minimum",
                    new Vector4(near.minimum.x, near.minimum.y, near.minimum.z, near.band));
                Vector3 size = near.maximum - near.minimum;
                cmd.SetComputeVectorParam(shader, id + "InverseSize", new Vector4(1 / size.x, 1 / size.y, 1 / size.z, 0));
                cmd.SetComputeVectorParam(shader, id + "NearDims", Dimensions(near));
                cmd.SetComputeVectorParam(shader, id + "FarDims", Dimensions(far));
            }
        }

        public void Dispose()
        {
            instances?.Dispose();
            cells?.Dispose();
            regions?.Dispose();
            indices?.Dispose();
            shapeBounds?.Dispose();
            UnityEngine.Rendering.CoreUtils.Destroy(seaRelief);
            UnityEngine.Rendering.CoreUtils.Destroy(surfaceMap);
            UnityEngine.Rendering.CoreUtils.Destroy(reliefMap);
            UnityEngine.Rendering.CoreUtils.Destroy(ceilingMap);
        }
    }
}
