using System.Collections.Generic;
using UnityEngine;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    [CreateAssetMenu(menuName = "Cloud Study/Streaming Sky Environment")]
    public sealed class CloudSkyFormationProfile : CloudDistributionFormationProfile
    {
        public float RegionalScale = 14000;
        public float MaximumViewDistance = 28000;
        public float WindowHeight = 15000;
        public Vector2 TowerWidth = new Vector2(2200, 5200);

        /// <summary>Align streamed cache movement to eight exact density-cache texels, keeping overlap samples on the same world lattice.</summary>
        public override float StreamingQuantum
        {
            get { return WorldSize / 16; }
        }

        /// <summary>Keep the trace range inside the active region's guard band instead of exposing its outer edge.</summary>
        public override float TraceDistance
        {
            get { return MaximumViewDistance; }
        }

        /// <summary>Hash absolute world cells; the camera selects residency but never changes a cell's cloud recipe.</summary>
        private static float CellRandom(int x, int z, int seed, int channel)
        {
            unchecked
            {
                uint value = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(seed * 83492791) ^ (uint)(channel * 265443577);
                value ^= value >> 16;
                value *= 2246822519u;
                value ^= value >> 13;
                value *= 3266489917u;
                value ^= value >> 16;
                return (value & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Evaluate smooth coverage, vertical development and mass size in unbounded world coordinates.</summary>
        public Color DistributionAt(Vector3 point)
        {
            float u = point.x / RegionalScale;
            float v = point.z / RegionalScale;
            float seedX = CellRandom(0, 0, Seed, 50) * 600;
            float seedZ = CellRandom(0, 0, Seed, 51) * 600;
            float broad = Mathf.PerlinNoise(u + seedX, v + seedZ);
            float medium = Mathf.PerlinNoise(u * 2.7f + seedX + 21, v * 2.7f + seedZ + 31);
            float coverage = Mathf.Clamp01((broad * .7f + medium * .3f - .5f) * 2 + .57f);
            float growth = Mathf.PerlinNoise(u * 1.6f + seedX + 93, v * 1.6f + seedZ + 17);
            float size = Mathf.PerlinNoise(u * 3.1f + seedX + 41, v * 3.1f + seedZ + 79);
            return new Color(coverage, growth, size, 1);
        }

        /// <summary>Describe the current work-set input as a linear RGB image, without baking any camera composition.</summary>
        public Texture2D RegionMap(Vector3 center)
        {
            const int resolution = 128;
            Texture2D map = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true);
            map.name = "World distribution seed " + Seed;
            map.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    Vector3 position = center + new Vector3((x / (resolution - 1f) - .5f) * WorldSize, 0,
                        (y / (resolution - 1f) - .5f) * WorldSize);
                    pixels[x + y * resolution] = DistributionAt(position);
                }
            }
            map.SetPixels(pixels);
            map.Apply(false, false);
            return map;
        }

        /// <summary>Add an immutable shared source using exactly the same conservative warp/stretch contract as the integrator.</summary>
        private void Add(List<CloudWorldNode> nodes, List<Bounds> boxes, CloudTransferAsset[] assets,
            int type, Vector3 center, float width, float seed, float density, int layer)
        {
            CloudTransferAsset asset = assets[type];
            float scale = width * SizeMultiplier / (asset.Maximum.x - asset.Minimum.x);
            Vector3 stretch = Stretch(seed, layer);
            Vector3 localCenter = (asset.Minimum + asset.Maximum) * .5f;
            Vector3 sourceSize = asset.Maximum - asset.Minimum;
            float amplitude = ShapeVariation * .8f;
            sourceSize += new Vector3(amplitude, amplitude * .65f, amplitude * .9f) * 2;
            Vector3 size = Vector3.Scale(sourceSize.xzy(), stretch) * scale;
            size += Vector3.one * 44;
            Vector3 origin = center - Vector3.Scale(localCenter.xzy(), stretch) * scale;
            nodes.Add(new CloudWorldNode
            {
                OriginScale = new Vector4(origin.x, origin.y, origin.z, scale),
                KindSeedDensityLayer = new Vector4(type, seed, density, layer)
            });
            boxes.Add(new Bounds(center, size));
        }

        /// <summary>Generate the initial region through the same reusable formation contract.</summary>
        public override CloudFormationData Generate(CloudTransferAsset[] assets, CloudEnvironmentSource environment)
        {
            return GenerateRegion(assets, environment, Vector3.zero);
        }

        /// <summary>Build only resident cells and guard-band contributors, preserving every overlapping recipe when the window shifts.</summary>
        public override CloudFormationData GenerateRegion(CloudTransferAsset[] assets, CloudEnvironmentSource environment, Vector3 center)
        {
            List<CloudWorldNode> nodes = new List<CloudWorldNode>();
            List<Bounds> boxes = new List<Bounds>();
            int minX = Mathf.FloorToInt((center.x - WorldSize * .5f) / CellSpacing) - 3;
            int minZ = Mathf.FloorToInt((center.z - WorldSize * .5f) / CellSpacing) - 3;
            int maxX = Mathf.CeilToInt((center.x + WorldSize * .5f) / CellSpacing) + 3;
            int maxZ = Mathf.CeilToInt((center.z + WorldSize * .5f) / CellSpacing) + 3;
            int upper = 0;
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector3 point = new Vector3((x + .5f + (CellRandom(x, z, Seed, 1) - .5f) * 1.25f) * CellSpacing,
                        SeaAltitude, (z + .5f + (CellRandom(x, z, Seed, 2) - .5f) * 1.25f) * CellSpacing);
                    Color distribution = DistributionAt(point);
                    CloudEnvironmentState state = environment.Evaluate(point);
                    float coverage = Mathf.Clamp01((distribution.r + Coverage - .65f) * state.CoverageMultiplier);
                    if (coverage < .14f || CellRandom(x, z, Seed, 4) > Mathf.Clamp01(coverage * 1.3f + .12f))
                    {
                        continue;
                    }
                    point.y += (CellRandom(x, z, Seed, 5) - .5f) * AltitudeVariation;
                    float width = Mathf.Lerp(BaseWidth.x, BaseWidth.y, distribution.b);
                    width *= Mathf.Lerp(.85f, 1.1f, coverage);
                    width *= Mathf.Lerp(.60f, 1.65f, Mathf.Pow(CellRandom(x, z, Seed, 17), 1.7f));
                    int type = 2;
                    if (CellRandom(x, z, Seed, 6) < .12f) { type = 0; }
                    Add(nodes, boxes, assets, type, point, width, CellRandom(x, z, Seed, 7), state.DensityMultiplier, 0);
                    float development = Mathf.Clamp01(distribution.g + Development - .6f);
                    if (development > .58f && CellRandom(x, z, Seed, 8) < development * .55f)
                    {
                        float upperWidth = Mathf.Lerp(TowerWidth.x, TowerWidth.y, Mathf.SmoothStep(0, 1, development));
                        upperWidth *= Mathf.Lerp(.75f, 1.30f, CellRandom(x, z, Seed, 18));
                        float height = (assets[1].Maximum.z - assets[1].Minimum.z) * upperWidth / (assets[1].Maximum.x - assets[1].Minimum.x);
                        Vector3 tower = point + new Vector3((CellRandom(x, z, Seed, 9) - .5f) * width * .25f, height * .38f, 0);
                        Add(nodes, boxes, assets, 1, tower, upperWidth, CellRandom(x, z, Seed, 10), state.DensityMultiplier, 1);
                        upper++;
                        Vector3 shoulder = tower + new Vector3((CellRandom(x, z, Seed, 11) - .5f) * upperWidth * .5f,
                            height * .10f, (CellRandom(x, z, Seed, 12) - .5f) * upperWidth * .4f);
                        Add(nodes, boxes, assets, 2, shoulder, upperWidth * 1.15f, CellRandom(x, z, Seed, 13), state.DensityMultiplier, 1);
                        upper++;
                    }
                    // Sparse elevated cumulus groups avoid a stretched sheet acting as a solid ceiling.
                    if (x % 7 == 0 && z % 7 == 0 && distribution.g > .60f)
                    {
                        Add(nodes, boxes, assets, 1, new Vector3(point.x, SeaAltitude + 9000, point.z), width * .60f,
                            CellRandom(x, z, Seed, 14), state.DensityMultiplier * .25f, 2);
                        upper++;
                    }
                }
            }
            float minimum = float.PositiveInfinity;
            float maximum = 0;
            foreach (Bounds box in boxes)
            {
                minimum = Mathf.Min(minimum, box.size.x);
                maximum = Mathf.Max(maximum, box.size.x);
            }
            if (boxes.Count == 0) { minimum = 0; }
            return new CloudFormationData
            {
                Nodes = nodes.ToArray(), NodeBounds = boxes.ToArray(),
                Bounds = new Bounds(new Vector3(center.x, SeaAltitude + 4000, center.z), new Vector3(WorldSize, WindowHeight, WorldSize)),
                Map = RegionMap(center), OwnsMap = true, UpperCount = upper, Seed = Seed,
                MinimumWidth = minimum, MaximumWidth = maximum
            };
        }
    }

    public static class CloudCoordinateExtensions
    {
        /// <summary>Convert a Blender source vector to Unity world axes without introducing asset rotations.</summary>
        public static Vector3 xzy(this Vector3 value)
        {
            return new Vector3(value.x, value.z, value.y);
        }
    }
}
