using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LayeredClouds
{
    public enum CloudTechnique { Surface, Volume, Sculpted }
    public enum CloudSampling { Classic, Balanced, Fast }
    public enum CloudQuality { Game, High, Reference, Economy }

    [CreateAssetMenu(menuName = "ClouDream/Vertical cloud world")]
    public sealed class CloudColumnProfile : ScriptableObject
    {
        [Serializable]
        public struct Biome
        {
            public string name;
            public float altitudeKm;
            [Range(0, 1), Tooltip("Coverage sets how many weather groups form a cloud, towers how tall the cumuli grow and shelves how broad they spread.")]
            public float coverage, towers, shelves;
            [Range(-1, 1), Tooltip("Relative width of the translucent fringe. Zero retains the base profile.")]
            public float fringe;
            [Range(-1, 1), Tooltip("Diffuse light within the fringe, relative to the base profile.")]
            public float scatter;
            [Range(-1, 1), Tooltip("Contrast of detached wisps and channels in the fringe.")]
            public float wisps;
            public Biome(string name, float km, float coverage, float towers, float shelves,
                float fringe = 0, float scatter = 0, float wisps = 0)
            {
                this.name = name;
                altitudeKm = km;
                this.coverage = coverage;
                this.towers = towers;
                this.shelves = shelves;
                this.fringe = fringe;
                this.scatter = scatter;
                this.wisps = wisps;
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
            [Range(0, 1), Tooltip("Blended over the altitude keys toward the core. Evaluated once at the centre of each weather group, so a group keeps one shape.")]
            public float coverage, towers, shelves;
            [Tooltip("Expand or erode every cloud surface inside this region, in kilometres. Blended per voxel.")]
            [Range(-3, 3)] public float expansionKm;
        }

        public const int MaxBiomes = 16, MaxRegions = 8;
        public int seed = 723;
        [Tooltip("World altitude limits in kilometres. One Unity unit is one metre. The ground deck floats about 2 km above the lower limit " +
                 "and the cumuli roll away over the last 7 km below the upper limit.")]
        public Vector2 limitsKm = new(-4, 30);
        [Tooltip("How often a weather group links two or three cumuli into a short range. Zero leaves single clouds.")]
        [Range(0, 1)] public float connectedFronts = .82f;
        [Tooltip("Add up to 16 altitude keys. Each weather group reads them once near its base, so the low, middle and high cumuli keep their own character.")]
        public Biome[] biomes =
        {
            new("Low sea", 0, .3f, .3f, .6f, 0.35f, 0.15f, -0.45f),
            new("Fair cumulus", 8, .42f, .45f, .35f, -0.1f, 0.08f, -0.05f),
            new("Cumulus field", 13, .56f, .7f, .15f, 0f, 0f, 0f),
            new("Towering cumulus", 18, .48f, .92f, .08f, 0.18f, -0.15f, 0.3f),
            new("Thin crowns", 24, .2f, .5f, .3f, 0.38f, 0.25f, 0.55f),
            new("Clear sky", 30, .05f, .3f, .2f, 0.5f, 0.25f, 0.45f)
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

        [Tooltip("Reuse cloud samples across frames in Sculpted Game with temporal AA. Disable for a full trace on every frame.")]
        public bool temporalReconstruction = true;

        [Tooltip("Sculpted Game under TAA. Classic traces 1/4 of the grid, Balanced 1/25 and Fast 1/36. Camera cuts refresh the whole grid.")]
        public CloudSampling sampling = CloudSampling.Fast;

        [Range(0, 1), Tooltip("Sculpted cloud scattering and wisps within three kilometres. Zero restores the original shell.")]
        public float nearVapour = 1;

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

        [NonSerialized] private readonly Vector4[] airKeys = new Vector4[MaxBiomes];

        // These keys are sorted by BindWeather when the field is first populated or refreshed.
        internal void BindVapour(MaterialPropertyBlock properties, Vector3 wind)
        {
            properties.SetFloat("_VapourAmount", Mathf.Clamp01(nearVapour));
            properties.SetVector("_VapourDrift", wind * .001f);
            var windDir = windMetresPerSecond.normalized;
            properties.SetVector("_VapourDirection", new Vector4(windDir.x, 0, windDir.y, 0));
            properties.SetFloat("_AirCount", Math.Min(MaxBiomes, biomes?.Length ?? 0));
            properties.SetVectorArray("_AirKeys", airKeys);
        }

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
                    airKeys[j] = airKeys[j - 1];
                    j--;
                }
                keys[j] = item;
                var b = biomes[i];
                airKeys[j] = new Vector4(item.x, 1 + .45f * b.fringe, 1 + .3f * b.scatter, 1 + .6f * b.wisps);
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
                2 => (new Vector3(5000, 4400, 3400), 6, 240),
                3 => (new Vector3(1300, 8300, -2450), -15, 290),
                4 => (new Vector3(6200, 12000, -2450), 5, 274),
                5 => (new Vector3(1300, 16000, -2450), 8, 40),
                6 => (new Vector3(1300, 20000, -2450), 14, 60),
                7 => (new Vector3(1300, 24000, -2450), 12, 302),
                8 => (new Vector3(1300, 31500, -2450), 48, 45),
                _ => (new Vector3(-250, 4300, 2400), 7, 82)
            };
            camera.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0));
            camera.fieldOfView = index == 1 ? 38.45f : 58;
        }
    }
}
