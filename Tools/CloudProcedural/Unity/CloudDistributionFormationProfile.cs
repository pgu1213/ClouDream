using System.Collections.Generic;
using UnityEngine;

namespace CloudTransferStudy.Procedural
{
    [CreateAssetMenu(menuName = "Cloud Study/Distribution Formation")]
    public class CloudDistributionFormationProfile : CloudFormationProfile
    {
        public int Seed = 1184;
        public float WorldSize = 2400;
        public float CellSpacing = 170;
        [Range(0, 1)] public float Coverage = .72f;
        [Range(0, 1)] public float Development = .68f;
        [Range(.2f, 2)] public float SizeMultiplier = 1;
        public Vector2 BaseWidth = new Vector2(440, 720);
        public Vector2 UpperWidth = new Vector2(180, 520);
        public float SeaAltitude = -90;
        public float AltitudeVariation = 65;
        [Range(0, 1)] public float ShapeVariation = .85f;

        // Linear distribution contract: R regional coverage, G vertical development, B local size, A reserved.
        public bool UseExternalDistribution;
        public Texture2D DistributionMap;

        /// <summary>Hash cell/seed coordinates without camera state or order-dependent random consumption.</summary>
        private static float RandomValue(int x, int z, int seed, int channel)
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

        /// <summary>Combine smooth regional frequencies instead of placing a predetermined wall or corridor.</summary>
        private float RegionalNoise(float u, float v, int channel)
        {
            float offsetX = RandomValue(17, 29, Seed, channel) * 500;
            float offsetY = RandomValue(31, 11, Seed, channel + 1) * 500;
            float broad = Mathf.PerlinNoise(u * 3.1f + offsetX, v * 3.1f + offsetY);
            float mid = Mathf.PerlinNoise(u * 7.7f + offsetX + 12, v * 7.7f + offsetY + 31);
            float detail = Mathf.PerlinNoise(u * 16.3f + offsetX + 53, v * 16.3f + offsetY + 7);
            return Mathf.Clamp01((broad * .63f + mid * .27f + detail * .10f - .5f) * 1.75f + .5f);
        }

        /// <summary>Create an inspectable seed-driven distribution input with no camera-facing composition rules.</summary>
        public Texture2D CreateDistributionMap()
        {
            const int size = 256;
            Texture2D map = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            map.name = "Cloud distribution seed " + Seed;
            map.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (size - 1f);
                    float v = y / (size - 1f);
                    float coverage = RegionalNoise(u, v, 3);
                    float growth = RegionalNoise(u, v, 13);
                    float scale = RegionalNoise(u, v, 23);
                    pixels[x + y * size] = new Color(coverage, growth, scale, 1);
                }
            }
            map.SetPixels(pixels);
            map.Apply(false, false);
            return map;
        }

        /// <summary>Derive moderate nonuniform shape proportions from the same seed contract as the shader.</summary>
        public Vector3 Stretch(float seed, int layer)
        {
            Vector3 value = new Vector3(1, Mathf.Lerp(1, .70f + Mathf.Repeat(seed * 13.71f, 1) * .85f, ShapeVariation),
                Mathf.Lerp(1, .75f + Mathf.Repeat(seed * 23.17f, 1) * .65f, ShapeVariation));
            if (layer == 0) { value.z *= 1.65f; }
            return value;
        }

        /// <summary>Add a shared source field and conservative warp bounds at a generated center.</summary>
        private void AddNode(List<CloudWorldNode> nodes, List<Bounds> bounds, CloudTransferAsset[] assets,
            int type, Vector3 center, float nominalWidth, float seed, float density, int layer)
        {
            CloudTransferAsset asset = assets[type];
            float width = nominalWidth * SizeMultiplier;
            float scale = width / (asset.Maximum.x - asset.Minimum.x);
            Vector3 localCenter = (asset.Minimum + asset.Maximum) * .5f;
            localCenter = new Vector3(localCenter.x, localCenter.z, localCenter.y);
            Vector3 stretch = Stretch(seed, layer);
            Vector3 size = asset.Maximum - asset.Minimum;
            float amplitude = ShapeVariation * .8f;
            size += new Vector3(amplitude, amplitude * .65f, amplitude * .9f) * 2;
            size = Vector3.Scale(new Vector3(size.x, size.z, size.y), stretch) * scale;
            Vector3 origin = center - Vector3.Scale(localCenter, stretch) * scale;
            nodes.Add(new CloudWorldNode
            {
                OriginScale = new Vector4(origin.x, origin.y, origin.z, scale),
                KindSeedDensityLayer = new Vector4(type, seed, density, layer)
            });
            bounds.Add(new Bounds(center, size));
        }

        /// <summary>Generate overlapping continuous-medium lobes solely from seed, map, scale and environment inputs.</summary>
        public override CloudFormationData Generate(CloudTransferAsset[] assets, CloudEnvironmentSource environment)
        {
            Texture2D map = DistributionMap;
            bool owns = false;
            if (!UseExternalDistribution)
            {
                map = CreateDistributionMap();
                owns = true;
            }
            if (map == null || !map.isReadable)
            {
                throw new System.InvalidOperationException("Distribution input must be a readable linear texture.");
            }
            List<CloudWorldNode> nodes = new List<CloudWorldNode>();
            List<Bounds> boxes = new List<Bounds>();
            int upper = 0;
            int cells = Mathf.Max(1, Mathf.RoundToInt(WorldSize / Mathf.Max(30, CellSpacing)));
            float spacing = WorldSize / cells;
            for (int z = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++)
                {
                    float px = (x + .5f) * spacing - WorldSize * .5f;
                    float pz = (z + .5f) * spacing - WorldSize * .5f;
                    px += (RandomValue(x, z, Seed, 1) - .5f) * spacing * 1.25f;
                    pz += (RandomValue(x, z, Seed, 2) - .5f) * spacing * 1.25f;
                    Color channels = map.GetPixelBilinear(px / WorldSize + .5f, pz / WorldSize + .5f);
                    CloudEnvironmentState state = environment.Evaluate(new Vector3(px, SeaAltitude, pz));
                    float coverage = Mathf.Clamp01((channels.r + Coverage - .65f) * state.CoverageMultiplier);
                    // A noisy radial envelope tapers this finite study domain without a hard rectangular cut or authored opening.
                    float radial = new Vector2(px, pz).magnitude / (WorldSize * .5f);
                    radial += (channels.b - .5f) * .18f;
                    float boundary = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.83f, 1.22f, radial));
                    coverage *= boundary;
                    if (coverage < .12f || RandomValue(x, z, Seed, 4) > Mathf.Clamp01(coverage * 1.45f + .15f))
                    {
                        continue;
                    }
                    float width = Mathf.Lerp(BaseWidth.x, BaseWidth.y, channels.b) * Mathf.Lerp(.8f, 1.12f, coverage);
                    width *= Mathf.Lerp(.45f, 1, boundary);
                    float altitude = SeaAltitude + (RandomValue(x, z, Seed, 5) - .5f) * AltitudeVariation;
                    int baseType = 2;
                    if (RandomValue(x, z, Seed, 6) < .18f)
                    {
                        baseType = 0;
                    }
                    AddNode(nodes, boxes, assets, baseType, new Vector3(px, altitude, pz), width,
                        RandomValue(x, z, Seed, 7), state.DensityMultiplier, 0);

                    float growth = Mathf.Clamp01(channels.g + Development - .6f);
                    if (growth > .47f && coverage > .38f && RandomValue(x, z, Seed, 8) < .60f)
                    {
                        float upperWidth = Mathf.Lerp(UpperWidth.x, UpperWidth.y, Mathf.SmoothStep(0, 1, growth));
                        float nominalHeight = (assets[1].Maximum.z - assets[1].Minimum.z) * upperWidth
                            / (assets[1].Maximum.x - assets[1].Minimum.x);
                        Vector3 center = new Vector3(px + (RandomValue(x, z, Seed, 9) - .5f) * spacing * .4f,
                            altitude + nominalHeight * .40f, pz);
                        AddNode(nodes, boxes, assets, 1, center, upperWidth,
                            RandomValue(x, z, Seed, 10), state.DensityMultiplier, 1);
                        upper++;
                        // Stochastic shoulder growth belongs to the same regional development field, never to a selected hero position.
                        if (RandomValue(x, z, Seed, 11) < growth)
                        {
                            Vector3 shoulder = center + new Vector3((RandomValue(x, z, Seed, 12) - .5f) * upperWidth * .50f,
                                -nominalHeight * .22f, (RandomValue(x, z, Seed, 14) - .5f) * upperWidth * .35f);
                            AddNode(nodes, boxes, assets, 2, shoulder,
                                upperWidth * Mathf.Lerp(.80f, 1.12f, RandomValue(x, z, Seed, 15)),
                                RandomValue(x, z, Seed, 16), state.DensityMultiplier, 1);
                            upper++;
                        }
                    }
                }
            }
            if (nodes.Count == 0)
            {
                return new CloudFormationData
                {
                    Nodes = nodes.ToArray(), NodeBounds = boxes.ToArray(),
                    Bounds = new Bounds(new Vector3(0, SeaAltitude, 0), new Vector3(WorldSize, 600, WorldSize)),
                    Map = map, OwnsMap = owns, UpperCount = 0, Seed = Seed, MinimumWidth = 0, MaximumWidth = 0
                };
            }
            Bounds world = boxes[0];
            float minWidth = float.PositiveInfinity;
            float maxWidth = 0;
            foreach (Bounds box in boxes)
            {
                world.Encapsulate(box);
                minWidth = Mathf.Min(minWidth, box.size.x);
                maxWidth = Mathf.Max(maxWidth, box.size.x);
            }
            world.Expand(20);
            return new CloudFormationData
            {
                Nodes = nodes.ToArray(), NodeBounds = boxes.ToArray(), Bounds = world, Map = map, OwnsMap = owns,
                UpperCount = upper, Seed = Seed, MinimumWidth = minWidth, MaximumWidth = maxWidth
            };
        }
    }
}
