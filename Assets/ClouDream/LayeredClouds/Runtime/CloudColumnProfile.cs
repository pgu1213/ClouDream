using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LayeredClouds
{
    public enum CloudTechnique { Surface, Volume, Sculpted }
    public enum CloudQuality { Game, High, Reference, Economy }

    [CreateAssetMenu(menuName = "ClouDream/Vertical cloud world")]
    public sealed class CloudColumnProfile : ScriptableObject
    {
        [Serializable]
        public struct Biome
        {
            public string name;
            public float altitudeKm;
            [Range(0, 1)] public float coverage, towers, shelves;
            public Biome(string name, float km, float coverage, float towers, float shelves)
            {
                this.name = name;
                altitudeKm = km;
                this.coverage = coverage;
                this.towers = towers;
                this.shelves = shelves;
            }
            internal Vector4 Pack() => new(altitudeKm, coverage, towers, shelves);
        }

        [Serializable]
        public struct Region
        {
            public string name;
            [Tooltip("Centre in weather space. Regions move with the wind.")]
            public Vector3 centreKm;
            [Tooltip("Horizontal and vertical radii. A zero radius disables the region.")]
            public Vector3 radiiKm;
            [Range(0, 1)] public float coverage, towers, shelves;
            [Tooltip("Expand or erode the banks at the core of this region, in kilometres.")]
            [Range(-3, 3)] public float expansionKm;
        }

        public const int MaxBiomes = 16, MaxRegions = 8;
        public int seed = 723;
        [Tooltip("World altitude limits in kilometres. One Unity unit is one metre.")]
        public Vector2 limitsKm = new(-4, 124);
        [Tooltip("Fraction of weather cells with deep, connected cloud fronts. Zero leaves local banks and updrafts.")]
        [Range(0, 1)] public float connectedFronts = .82f;
        [Tooltip("Add up to 16 altitude keys. The field blends them across warped weather fronts.")]
        public Biome[] biomes =
        {
            new("Island sea", 0, .47f, .65f, .12f),
            new("Open channels", 9, .26f, .54f, .06f),
            new("Thunderheads", 29, .65f, .95f, .1f),
            new("Wind shelves", 45, .41f, .18f, .91f),
            new("Blue gulf", 57, .21f, .42f, .05f),
            new("Citadels", 77, .63f, 1f, .28f),
            new("Streamers", 99, .44f, .28f, .82f),
            new("Crown", 119, .48f, .68f, .22f)
        };
        [Tooltip("Local weather overrides. Up to eight ellipsoids, blended in list order.")]
        public Region[] regions = Array.Empty<Region>();
        [Tooltip("Optional world-fixed geography. Empty keeps the open weather column unchanged.")]
        public CloudGeographyProfile geography;
        [Range(0, 2)] public float relief = 1;
        [Range(0, 2)] public float detail = 1;
        public Vector2 windMetresPerSecond = new(4, 1.5f);
        public CloudTechnique technique = CloudTechnique.Sculpted;
        [Tooltip("Game uses half resolution up to 1280×720 pixels. High uses 75% up to 1920×1080. Reference shades every sample at native resolution. Economy uses one third up to 854×480. Wide views share the same pixel budget.")]
        public CloudQuality quality = CloudQuality.Game;

        internal float TraceScale(int width, int height)
        {
            if (quality == CloudQuality.Reference) return 1;
            (float scale, float rows) = quality switch
            {
                CloudQuality.High => (.75f, 1080f),
                CloudQuality.Economy => (1f / 3, 480f),
                _ => (.5f, 720f)
            };
            float pixelBudget = (16f / 9f) * rows * rows;
            return Mathf.Min(scale, Mathf.Min(rows / height, Mathf.Sqrt(pixelBudget / (width * (float)height))));
        }

        [NonSerialized] internal int version;
        private void OnValidate()
        {
            limitsKm.y = Mathf.Max(limitsKm.x + 1, limitsKm.y);
            version++;
        }

        public void Refresh() => version++;

        // The coverage probe uses the exact same parameter packing as the game.
        // CommandBuffer copies the arrays. Reuse them when recording the next slab.
        [NonSerialized] private readonly Vector4[] keys = new Vector4[MaxBiomes];
        [NonSerialized] private readonly Vector4[] centres = new Vector4[MaxRegions];
        [NonSerialized] private readonly Vector4[] inverseRadii = new Vector4[MaxRegions];
        [NonSerialized] private readonly Vector4[] localWeather = new Vector4[MaxRegions];

        public void BindWeather(CommandBuffer cmd, ComputeShader compute)
        {
            int count = Math.Min(MaxBiomes, biomes?.Length ?? 0);
            for (int i = 0; i < count; i++)
            {
                Vector4 item = biomes[i].Pack();
                int j = i;
                while (j > 0 && item.x < keys[j - 1].x)
                {
                    keys[j] = keys[j - 1];
                    j--;
                }
                keys[j] = item;
            }
            if (count == 0) keys[0] = new Vector4(0, .5f, .5f, .3f);
            cmd.SetComputeVectorArrayParam(compute, "_Biomes", keys);
            cmd.SetComputeIntParam(compute, "_BiomeCount", Math.Max(1, count));
            cmd.SetComputeIntParam(compute, "_Seed", seed);
            cmd.SetComputeFloatParam(compute, "_FrontCoverage", Mathf.Clamp01(connectedFronts));
            cmd.SetComputeVectorParam(compute, "_BoundsKm", new Vector4(limitsKm.x, limitsKm.y, relief, detail));

            int used = 0;
            for (int i = 0; i < (regions?.Length ?? 0) && used < MaxRegions; i++)
            {
                var region = regions[i];
                var r = region.radiiKm;
                if (Mathf.Min(r.x, Mathf.Min(r.y, r.z)) <= 0) continue;
                centres[used] = region.centreKm;
                inverseRadii[used] = new Vector4(1/r.x, 1/r.y, 1/r.z, 0);
                localWeather[used++] = new Vector4(region.coverage, region.towers, region.shelves, region.expansionKm);
            }
            cmd.SetComputeIntParam(compute, "_RegionCount", used);
            if (used == 0) return;
            cmd.SetComputeVectorArrayParam(compute, "_Centres", centres);
            cmd.SetComputeVectorArrayParam(compute, "_InverseRadii", inverseRadii);
            cmd.SetComputeVectorArrayParam(compute, "_LocalWeather", localWeather);
        }

        public static void ApplyView(Camera camera, int index)
        {
            (Vector3 position, float pitch, float yaw) = index switch
            {
                1 => (new Vector3(37, 144, 0), 4, 0),
                2 => (new Vector3(37, 4400, 0), 6, 7),
                3 => (new Vector3(1300, 16300, -2450), 27, 329),
                4 => (new Vector3(1300, 34500, -2450), -12, 63),
                5 => (new Vector3(1300, 55200, -2450), -12, 157),
                6 => (new Vector3(1300, 77000, -2450), 15, 251),
                7 => (new Vector3(1300, 110000, -2450), 27, 32),
                8 => (new Vector3(1300, 126000, -2450), 53, 126),
                _ => (new Vector3(-500, 4300, 2400), 7, 82)
            };
            camera.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0));
            camera.fieldOfView = index == 1 ? 38.45f : 58;
        }
    }
}
