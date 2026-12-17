using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LayeredClouds
{
    // Art-directed sky geography fixed in world kilometres. It is baked once into a
    // small volume and combined with the advected weather in the cloud trace, so
    // the wind cache, the seed and the default column stay untouched.
    [CreateAssetMenu(menuName = "ClouDream/Cloud geography")]
    public sealed class CloudGeographyProfile : ScriptableObject
    {
        [Serializable]
        public struct Route
        {
            [Tooltip("Control points (x, z) in world km. The valley follows a smooth curve through them.")]
            public Vector2[] pointsKm;
            [Tooltip("Half width at the first and last point, km.")]
            public Vector2 halfWidthKm;
            [Tooltip("Open air between these altitudes, km.")]
            public Vector2 floorCeilingKm;
            [Tooltip("Flanking banks: spacing, outward offset, lowest and highest crown, km.")]
            public Vector4 flanksKm;
            [Range(0, 1), Tooltip("Share of flanking banks broken down to low stumps.")]
            public float broken;
        }

        public int seed = 723;
        public Vector3 minKm = new(86, 2, -10), maxKm = new(140, 18, 58);
        [Range(.15f, .6f)] public float voxelKm = .3f;
        public Route valley = new()
        {
            pointsKm = new Vector2[] { new(113, -9), new(112.4f, 2), new(111.2f, 8), new(111.9f, 13), new(110.6f, 19.5f), new(111.6f, 28), new(115.5f, 38), new(114, 54) },
            halfWidthKm = new(3.8f, 6.5f), floorCeilingKm = new(5.8f, 16), flanksKm = new(2.6f, 1.6f, 10.5f, 15.5f), broken = .3f
        };
        public Route sideRoute = new()
        {
            pointsKm = new Vector2[] { new(111.3f, 8.3f), new(107.5f, 10.5f), new(104.5f, 8), new(101, 11.5f), new(95, 10) },
            halfWidthKm = new(1.6f, 2.2f), floorCeilingKm = new(5.8f, 13), flanksKm = new(2.2f, 1.1f, 9, 13), broken = .4f
        };
        [Tooltip("Low sea: base altitude, undulation, terrace rise and terrace width, km.")]
        public Vector4 seaKm = new(6.35f, .42f, .34f, 2.6f);
        [Tooltip("Fixed clear spheres (x, y, z, radius) in world km. Up to four.")]
        public Vector4[] holesKm = { new(110.5f, 8.35f, 19.5f, 1.9f), new(112.1f, 9.3f, 4.2f, .7f) };
        [Header("Landmarks (world km)")]
        public Vector3 villageKm = new(110.5f, 8.9f, 19.5f);
        [Tooltip("Slightly above the village top, so its roofs read from the launch.")]
        public Vector3 overlookKm = new(112.1f, 9.35f, 4.2f);

        [NonSerialized] internal int version;
        private void OnValidate() => version++;
        public void Refresh() => version++;

        internal float Spacing => Mathf.Max(.15f, voxelKm);
        internal Vector3Int Resolution => Vector3Int.Max(Vector3Int.one * 4, Vector3Int.CeilToInt((maxKm - minKm) / Spacing));
        // The texture covers whole voxels from minKm.
        internal Vector3 InverseExtent
        {
            get
            {
                Vector3 extent = (Vector3)Resolution * Spacing;
                return new Vector3(1 / extent.x, 1 / extent.y, 1 / extent.z);
            }
        }

        private const int Samples = 24;
        private readonly Vector4[] path = new Vector4[Samples * 2];
        private readonly Vector4[] routes = new Vector4[2], flanks = new Vector4[2], holes = new Vector4[4];

        private void Pack(Route route, int index)
        {
            var p = route.pointsKm;
            int n = p?.Length ?? 0;
            routes[index] = new Vector4(route.floorCeilingKm.x, route.floorCeilingKm.y, route.broken, n >= 2 ? 1 : 0);
            flanks[index] = route.flanksKm;
            flanks[index].x = Mathf.Max(.5f, flanks[index].x);
            if (n < 2) return;
            float s = 0;
            Vector2 previous = p[0];
            for (int i = 0; i < Samples; i++)
            {
                // Catmull-Rom through the control points, sampled evenly per span.
                float u = i / (Samples - 1f) * (n - 1);
                int k = Mathf.Min((int)u, n - 2);
                float f = u - k;
                Vector2 a = p[Mathf.Max(k - 1, 0)], b = p[k], c = p[k + 1], d = p[Mathf.Min(k + 2, n - 1)];
                Vector2 q = .5f * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * (f * f) + (3 * b - a - 3 * c + d) * (f * f * f));
                s += Vector2.Distance(previous, q);
                previous = q;
                path[index * Samples + i] = new Vector4(q.x, q.y, s, 0);
            }
            for (int i = 0; i < Samples; i++)
                path[index * Samples + i].w = Mathf.Lerp(route.halfWidthKm.x, route.halfWidthKm.y, path[index * Samples + i].z / Mathf.Max(s, .001f));
            routes[index].w = Mathf.Max(1, s); // active, and the length that carries banks
        }

        internal void Bake(CommandBuffer cmd, ComputeShader compute, RenderTexture target)
        {
            int kernel = compute.FindKernel("MakeGeography");
            Pack(valley, 0);
            Pack(sideRoute, 1);
            int count = 0;
            foreach (var hole in holesKm ?? Array.Empty<Vector4>())
                if (count < holes.Length && hole.w > 0) holes[count++] = hole;
            var size = Resolution;
            cmd.SetComputeVectorArrayParam(compute, "_GeoPath", path);
            cmd.SetComputeVectorArrayParam(compute, "_GeoRoute", routes);
            cmd.SetComputeVectorArrayParam(compute, "_GeoFlank", flanks);
            cmd.SetComputeVectorArrayParam(compute, "_GeoHoles", holes);
            cmd.SetComputeIntParam(compute, "_GeoHoleCount", count);
            cmd.SetComputeIntParam(compute, "_GeoSeed", seed);
            cmd.SetComputeVectorParam(compute, "_GeoSea", seaKm);
            cmd.SetComputeVectorParam(compute, "_GeoMin", new Vector4(minKm.x, minKm.y, minKm.z, Spacing));
            cmd.SetComputeVectorParam(compute, "_GeoMax", maxKm);
            cmd.SetComputeVectorParam(compute, "_GeoDims", new Vector4(size.x, size.y, size.z, 0));
            cmd.SetComputeTextureParam(compute, kernel, "_GeoOut", target);
            cmd.DispatchCompute(compute, kernel, (size.x + 3) / 4, (size.y + 3) / 4, (size.z + 3) / 4);
        }
    }
}
