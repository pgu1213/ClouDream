using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LayeredClouds
{
    // Art-directed sky geography fixed in world kilometres. Routes and zones are baked
    // once into a small volume and combined with the advected weather in the cloud
    // trace, so the wind cache, the seed and the default column stay untouched.
    // Landmarks become islands at runtime, places are framed sightlines between them.
    [CreateAssetMenu(menuName = "ClouDream/Cloud geography")]
    public sealed class CloudGeographyProfile : ScriptableObject
    {
        public enum RouteStyle { Valley, Canyon }
        public enum ZoneKind { Open, Archipelago, Mountains, Basin, Canopy }

        [Serializable]
        public struct Route
        {
            public string name;
            [Tooltip("Valley: broad cumulus banks that float well above the floor with air beneath. Canyon: narrower banks rooted just above the floor.")]
            public RouteStyle style;
            [Tooltip("Control points (x, z) in world km. The air follows a smooth curve through them.")]
            public Vector2[] pointsKm;
            [Tooltip("Half width of the open air at the first and last point, km.")]
            public Vector2 halfWidthKm;
            [Tooltip("Open air between these altitudes, km. The ceiling undulates.")]
            public Vector2 floorCeilingKm;
            [Tooltip("Bank spacing along the route, extra outward offset from the open air, lowest and highest crown. km.")]
            public Vector4 flanksKm;
            [Range(0, 1), Tooltip("Share of banks broken down to low stumps.")]
            public float broken;
            [Tooltip("Organic sway of the open edge, km.")]
            public float wobbleKm;
            [Tooltip("The banks sink to low stumps over this length at each end, km. Zero keeps them full height.")]
            public float endFadeKm;
        }

        [Serializable]
        public struct Zone
        {
            public string name;
            [Tooltip("Open: clear sky. Archipelago: clear sky with scattered rounded masses. Mountains: a range of medium cumuli that climbs from foothills " +
                     "to an off-centre summit and keeps the seed weather out, or leaves it untouched without a size. " +
                     "Basin: ring of high banks around open air. Canopy: high overcast deck with sparse peaks and protected sky above.")]
            public ZoneKind kind;
            [Tooltip("Centre in world km.")]
            public Vector3 centreKm;
            [Tooltip("Ellipsoid radii in km: across, up, along the yaw. Basin: the ring follows the horizontal radii. Mountains: the range runs across.")]
            public Vector3 radiiKm;
            [Range(-180, 180), Tooltip("Turns the zone. Basin: the gap faces this direction.")]
            public float yawDegrees;
            [Tooltip("Width of the organic border, km. Applies to the floor and ceiling too.")]
            public float featherKm;
            [Tooltip("Open air (or the ring base) between these altitudes, km. Mountains: foothill base and summit.")]
            public Vector2 floorCeilingKm;
            [Tooltip("Archipelago: mass spacing, km. Basin: bank spacing on the ring, km. Canopy: peak spacing, km. Mountains: member count, 2 to 10.")]
            public float cellKm;
            [Tooltip("Archipelago: smallest and largest mass radius. Basin: bank radius range. Canopy: deck thickness and peak radius. " +
                     "Mountains: member half width range. km.")]
            public Vector2 sizeKm;
            [Tooltip("Archipelago: band that holds the masses, else floor to ceiling. Basin: lowest and highest crown. Canopy: deck top and highest peak. " +
                     "Mountains: foothill tops (x). km.")]
            public Vector2 crownKm;
            [Range(0, 1), Tooltip("Archipelago: occupied share of cells. Basin: broken banks. Canopy: share of cells with a peak. " +
                                  "Mountains: summit position along the range.")]
            public float density;
            [Range(0, 180), Tooltip("Basin: half angle of the open gap.")]
            public float gapDegrees;
            [Range(0, 180), Tooltip("Basin: half angle of the low saddle opposite the gap, so a town reads against the sky.")]
            public float saddleDegrees;
            [Range(0, 1), Tooltip("Open, basin and mountains: also remove authored banks and sea above the floor.")]
            public float clearMasses;
        }

        [Serializable]
        public struct Landmark
        {
            public string name;
            public CloudVoyageIsland.Kind kind;
            public int seed;
            [Tooltip("Island origin (top of the grass) in world km.")]
            public Vector3 positionKm;
            [Tooltip("Face this landmark. Negative uses the yaw below.")]
            public int face;
            [Range(-180, 180)] public float facingDegrees;
            [Min(50)] public float radiusMetres, depthMetres;
            [Range(0, 60)] public int houses;
            [Range(0, 200)] public int trees;
            [Range(.5f, 12)] public float treeScale;
            [Range(0, .2f), Tooltip("Lower values keep a darker silhouette at a distance.")]
            public float hazePerKm;
            [Tooltip("Clear air around the island: drop below the origin and radius, km. Zero radius keeps the clouds.")]
            public Vector2 clearKm;
        }

        [Serializable]
        public struct Place
        {
            public string name;
            [Tooltip("Eye at the lookout of this landmark. Negative uses eyeKm.")]
            public int from;
            [Tooltip("Frame this landmark. Negative uses targetKm.")]
            public int to;
            public Vector3 eyeKm, targetKm;
            [Tooltip("Eye height above the lookout grass, metres.")]
            public float lookoutMetres;
            [Range(0, 1), Tooltip("Move the eye along the sightline toward the target.")]
            public float along;
            [Tooltip("Offset from the sightline: right, up and back from the target, metres.")]
            public Vector3 offsetMetres;
            [Tooltip("Swing the back offset around the target, degrees.")]
            public float orbitDegrees;
            public float targetLiftMetres;
            [Range(10, 90)] public float fieldOfView;
            [Tooltip("Pitch and yaw after aiming, degrees.")]
            public Vector2 biasDegrees;
        }

        [Serializable]
        public struct TourStop
        {
            [Tooltip("Place shown at this stop. Negative: a waypoint that only shapes the flight. N and B skip waypoints.")]
            public int place;
            [Tooltip("Waypoint position, world km.")]
            public Vector3 eyeKm;
            [Tooltip("Waypoint: the camera turns toward this point while passing, world km.")]
            public Vector3 lookKm;
            [Range(0, 90), Tooltip("Waypoint field of view. Zero keeps the previous one.")]
            public float fieldOfView;
            [Min(0), Tooltip("Place: seconds held before moving on. Zero uses the default.")]
            public float dwellSeconds;
            [Min(0), Tooltip("Flight speed near this stop, km/s. Zero uses the default.")]
            public float kmPerSecond;
        }

        public const int MaxRoutes = 3, MaxZones = 12, MaxLandmarks = 12, RouteSamples = 24;

        [Header("Volume")]
        public int seed = 723;
        [Tooltip("Baked box in world km. Toward its sides, top and bottom the geography hands back to the open weather.")]
        public Vector3 minKm = new(66, 4, -20), maxKm = new(176, 32, 78);
        [Range(.2f, .6f), Tooltip("Horizontal voxel size, km.")]
        public float voxelKm = .45f;
        [Range(.2f, 1), Tooltip("Vertical voxel size, km.")]
        public float verticalVoxelKm = .65f;
        [Range(31, 62), Tooltip("Coarse clouds and geography are traced to this range inside the district.")]
        public float farReachKm = 60;
        [Tooltip("World altitude where the far tier fades out, km. Higher weather keeps the near range only, so the upper sky stays clean.")]
        public float farCeilingKm = 23;
        [Tooltip("Inside the volume the seed weather stays below this undulating altitude, so no roof of towers closes the views. " +
                 "Authored masses keep their shape. km, zero keeps the weather.")]
        public float skyClearKm = 26;

        [Header("Air and banks")]
        public Route[] routes =
        {
            new()
            {
                name = "Bell valley", style = RouteStyle.Valley,
                pointsKm = new Vector2[] { new(113, -9), new(112.4f, 2), new(111.2f, 8), new(111.9f, 13), new(110.6f, 19.5f), new(111.6f, 28), new(115.5f, 38), new(114, 54) },
                halfWidthKm = new(3.8f, 6.5f), floorCeilingKm = new(5.8f, 21.5f), flanksKm = new(7, 1.2f, 12.5f, 18), broken = .3f, wobbleKm = .6f
            },
            new()
            {
                // One bend near the mouth, then a long straight reach that ends at the hermitage.
                name = "Hermit canyon", style = RouteStyle.Canyon,
                pointsKm = new Vector2[] { new(111.3f, 8.3f), new(107.6f, 10.6f), new(104.2f, 9.5f), new(100.4f, 10.4f), new(95.8f, 11.7f), new(91.6f, 13.1f) },
                halfWidthKm = new(1.2f, 1.8f), floorCeilingKm = new(5.8f, 26), flanksKm = new(4.6f, .6f, 11.5f, 15), wobbleKm = .3f, endFadeKm = 2.5f
            }
        };
        [Tooltip("Low sea: base altitude, undulation, terrace rise and terrace width, km. Terraces climb away from the first route.")]
        public Vector4 seaKm = new(6.35f, .42f, .34f, 2.6f);
        [Range(0, 8)] public int seaTerraces = 4;
        public Zone[] zones =
        {
            // From the north lookout to past the town: open sea below, open sky above.
            new() { name = "Open expanse", kind = ZoneKind.Open, centreKm = new(134.8f, 24, 40.3f), radiiKm = new(22, 60, 30), yawDegrees = 58.6f,
                    featherKm = 4, floorCeilingKm = new(8.3f, 16.5f), clearMasses = 1 },
            // Separate masses afloat in clear air, high above the sea and clear of the valley banks.
            new() { name = "Archipelago", kind = ZoneKind.Archipelago, centreKm = new(138, 14, 4), radiiKm = new(16, 60, 15), yawDegrees = 15,
                    featherKm = 3, floorCeilingKm = new(8, 40), cellKm = 6.5f, sizeKm = new(1.3f, 2.4f), crownKm = new(10.5f, 15.5f), density = .5f },
            // Hollow around the hermitage that rises as a wide chimney to the canopy.
            new() { name = "Hermit hollow", kind = ZoneKind.Open, centreKm = new(89, 22, 18), radiiKm = new(7.5f, 60, 8.5f), featherKm = 2,
                    floorCeilingKm = new(7.4f, 40), clearMasses = 1 },
            // Ranges of seven and six medium cumuli that climb from foothills to an off-centre summit.
            new() { name = "Southern mountains", kind = ZoneKind.Mountains, centreKm = new(96, 16, -4.5f), radiiKm = new(9, 16, 7), yawDegrees = 80,
                    featherKm = 3, floorCeilingKm = new(8.6f, 21.8f), cellKm = 7, sizeKm = new(3, 5), crownKm = new(12.4f, 0), density = .35f },
            new() { name = "Eastern mountains", kind = ZoneKind.Mountains, centreKm = new(161, 16, 2), radiiKm = new(9, 16, 7), yawDegrees = -25,
                    featherKm = 3, floorCeilingKm = new(8.8f, 20.2f), cellKm = 6, sizeKm = new(3, 5), crownKm = new(12, 0), density = .7f },
            new() { name = "Crown basin", kind = ZoneKind.Basin, centreKm = new(144, 10, 46), radiiKm = new(6.5f, 5, 6.5f), yawDegrees = -121.5f,
                    featherKm = 2, floorCeilingKm = new(6.6f, 15), cellKm = 6.5f, sizeKm = new(3.4f, 5), crownKm = new(10.8f, 13.2f), density = .12f,
                    gapDegrees = 42, saddleDegrees = 72, clearMasses = 1 },
            new() { name = "High canopy", kind = ZoneKind.Canopy, centreKm = new(88, 30, 45), radiiKm = new(17, 60, 20), featherKm = 3,
                    cellKm = 8, sizeKm = new(1.6f, 2), crownKm = new(19.5f, 23), density = .33f },
            new() { name = "East passage", kind = ZoneKind.Open, centreKm = new(146, 20, 18), radiiKm = new(8, 60, 14), featherKm = 3,
                    floorCeilingKm = new(8.4f, 18) },
            // Above the valley banks, from the isles across to the southern massif.
            new() { name = "West passage", kind = ZoneKind.Open, centreKm = new(111, 20, -1), radiiKm = new(15, 60, 6.5f), featherKm = 2.5f,
                    floorCeilingKm = new(14.5f, 22) }
        };

        [Header("Landmarks and places")]
        public Landmark[] landmarks =
        {
            Mark("Launch overlook", CloudVoyageIsland.Kind.Overlook, 723, new(112.1f, 9.35f, 4.2f), 1, 240, 330, 0, 8, 2.2f, .045f, new(.05f, .7f)),
            Mark("Bell village", CloudVoyageIsland.Kind.Village, 723, new(110.5f, 8.9f, 19.5f), 0, 1150, 1550, 30, 90, 6, .045f, new(.55f, 1.9f)),
            Mark("North lookout", CloudVoyageIsland.Kind.Overlook, 1291, new(112.6f, 9.95f, 26.8f), 3, 260, 420, 0, 6, 2.4f, .045f, new(.05f, .75f)),
            Mark("Crown town", CloudVoyageIsland.Kind.Village, 911, new(144, 10.4f, 46), 2, 1350, 2600, 40, 70, 6.5f, .012f, new(.9f, 2.5f)),
            Mark("Canyon hermitage", CloudVoyageIsland.Kind.Village, 4127, new(88.7f, 9.6f, 14.1f), -1, 480, 820, 6, 26, 3.6f, .045f, new(.35f, 1.1f), 108),
            Mark("Isle rock", CloudVoyageIsland.Kind.Overlook, 377, new(136.5f, 12.2f, 9.5f), 0, 260, 520, 0, 6, 2.2f, .045f, new(.2f, 1.4f)),
            Mark("Canopy perch", CloudVoyageIsland.Kind.Overlook, 5303, new(93, 21.2f, 34), -1, 230, 520, 0, 7, 2.4f, .045f, new(.1f, .9f), -16),
            Mark("Expanse waymark", CloudVoyageIsland.Kind.Overlook, 2203, new(121.5f, 10.7f, 35.5f), 3, 170, 340, 0, 4, 2, .045f, new(.08f, .5f)),
            Mark("Canyon gate", CloudVoyageIsland.Kind.Overlook, 61, new(107.2f, 11.2f, 10.3f), 4, 130, 300, 0, 3, 1.8f, .045f, new(.08f, .6f))
        };
        public Place[] places =
        {
            new() { name = "Launch", from = 0, to = 1, lookoutMetres = 16, targetLiftMetres = 120, fieldOfView = 42, biasDegrees = new(-3, 5) },
            new() { name = "Bell valley", from = 0, to = 1, lookoutMetres = 16, along = .5f, offsetMetres = new(-900, 350, 0), targetLiftMetres = 120, fieldOfView = 50 },
            new() { name = "Bell village", from = 0, to = 1, lookoutMetres = 16, along = 1, offsetMetres = new(0, 260, 2700), orbitDegrees = 28, targetLiftMetres = 40, fieldOfView = 52 },
            new() { name = "North vista", from = 2, to = 3, lookoutMetres = 16, along = .003f, targetLiftMetres = 250, fieldOfView = 34 },
            new() { name = "Open expanse", from = -1, to = 3, eyeKm = new(122, 13.6f, 31.5f), targetLiftMetres = 300, fieldOfView = 64 },
            new() { name = "Crown town", from = 2, to = 3, lookoutMetres = 16, along = 1, offsetMetres = new(0, 600, 3800), orbitDegrees = -15, targetLiftMetres = 120, fieldOfView = 44 },
            new() { name = "Archipelago", from = -1, to = -1, eyeKm = new(147, 15.5f, -3), targetKm = new(131, 13.5f, 10), fieldOfView = 60 },
            new() { name = "Hermit canyon", from = -1, to = 4, eyeKm = new(99.6f, 9.95f, 10.6f), targetLiftMetres = 150, fieldOfView = 58 },
            new() { name = "Canyon hermitage", from = -1, to = 4, eyeKm = new(90.65f, 10.3f, 13.1f), targetLiftMetres = 40, fieldOfView = 50 },
            new() { name = "High canopy", from = 6, to = -1, lookoutMetres = 10, offsetMetres = new(0, 60, -120), targetKm = new(85, 20.2f, 62), fieldOfView = 62 },
            new() { name = "Cloud mountains", from = -1, to = -1, eyeKm = new(114.5f, 17, -3.5f), targetKm = new(96, 17, -3), fieldOfView = 52 }
        };
        [Tooltip("Place used at the start of Play and by the return key.")]
        public int launchPlace;
        [Tooltip("Guided flight: places to show in order, with waypoints that keep the path in open air.")]
        public TourStop[] tourStops =
        {
            Stop(0, 3.5f), Stop(1), Stop(2),
            Via(new(110.8f, 9.45f, 20.2f), new(112.6f, 10.2f, 26.8f), 50),        // over the bell tower
            Via(new(111.95f, 10.25f, 26.35f), new(144, 10.65f, 46), 40),          // above and behind the lookout
            Stop(3, 4), Stop(4), Stop(5, 0, 1.3f),
            Via(new(144.4f, 11.1f, 46.6f), new(153, 11.8f, 45), 50, 1.3f),        // over the town
            Via(new(150.6f, 11.9f, 44.2f), new(150, 12.5f, 30), 54, 1.7f),        // the low eastern saddle
            Via(new(151, 13.5f, 30), new(148, 15, 6), 56),                        // outside the ring, turning south
            Via(new(151, 15, 13), new(146, 15, -3), 58),                          // down the east side of the isles
            Via(new(150.5f, 15.5f, -.5f), new(131, 14, 6), 58),
            Stop(6),
            Via(new(130, 19, 2), new(100, 17, -3), 56),                           // high over the isles
            Stop(10),
            Via(new(111.6f, 13.6f, 2.5f), new(100, 10.5f, 10.5f), 56),            // down the valley
            Via(new(109, 10.6f, 9.6f), new(96, 10, 11.4f), 58, 1.3f),             // canyon mouth, under the gate
            Via(new(104.2f, 10.25f, 9.6f), new(96, 10, 11.4f), 58, 1.3f),         // on the bend
            Stop(7, 0, 1.3f), Stop(8, 0, 1.3f),
            Via(new(86.5f, 13.8f, 17), new(89, 18, 30), 58, 1.4f),                // the hollow rises
            Via(new(86.5f, 17.8f, 22.5f), new(91, 20.5f, 40), 60, 1.4f),          // above the deck before its rim
            Via(new(89.5f, 20.4f, 28), new(87, 20.5f, 55), 60),                   // over the canopy
            Stop(9, 5)
        };

        [Header("Play")]
        [Tooltip("Spawn the landmarks when Play starts with this geography assigned to the column profile.")]
        public bool spawnInPlay = true;
        public bool startAtLaunch = true;
        [Range(31, 80), Tooltip("Camera far clip while the voyage runs, km. Distant islands need it.")]
        public float farClipKm = 65;
        [Min(.1f)] public float tourKmPerSecond = 2;
        [Min(0)] public float tourDwellSeconds = 3;

        private static Landmark Mark(string name, CloudVoyageIsland.Kind kind, int seed, Vector3 km, int face, float radius, float depth,
            int houses, int trees, float treeScale, float haze, Vector2 clear, float yaw = 0) => new()
        {
            name = name, kind = kind, seed = seed, positionKm = km, face = face, facingDegrees = yaw, radiusMetres = radius,
            depthMetres = depth, houses = houses, trees = trees, treeScale = treeScale, hazePerKm = haze, clearKm = clear
        };

        private static TourStop Stop(int place, float dwell = 0, float speed = 0) => new() { place = place, dwellSeconds = dwell, kmPerSecond = speed };

        private static TourStop Via(Vector3 eye, Vector3 look, float fov, float speed = 0) =>
            new() { place = -1, eyeKm = eye, lookKm = look, fieldOfView = fov, kmPerSecond = speed };

        [NonSerialized] internal int version;
        private void OnValidate() => version++;
        public void Refresh() => version++;

        // Voxel size per axis, km.
        internal Vector3 Step => new(Mathf.Max(.2f, voxelKm), Mathf.Max(.2f, verticalVoxelKm), Mathf.Max(.2f, voxelKm));
        internal Vector3Int Resolution
        {
            get
            {
                Vector3 size = maxKm - minKm, step = Step;
                return Vector3Int.Max(Vector3Int.one * 4, Vector3Int.CeilToInt(new Vector3(size.x / step.x, size.y / step.y, size.z / step.z)));
            }
        }
        // The texture covers whole voxels from minKm.
        internal Vector3 InverseExtent
        {
            get
            {
                Vector3 extent = Vector3.Scale(Resolution, Step);
                return new Vector3(1 / extent.x, 1 / extent.y, 1 / extent.z);
            }
        }

        /// <summary>Distance in km from a world point (km) to the baked volume. Zero inside.</summary>
        public float DistanceKm(Vector3 km) => Vector3.Distance(km, Vector3.Max(minKm, Vector3.Min(maxKm, km)));

        private readonly Vector4[] path = new Vector4[MaxRoutes * RouteSamples];
        private readonly Vector4[] routeInfo = new Vector4[MaxRoutes], flanks = new Vector4[MaxRoutes], styles = new Vector4[MaxRoutes];
        private readonly Vector4[] zoneData = new Vector4[MaxZones * 5], holes = new Vector4[MaxLandmarks];

        private void Pack(Route route, int index)
        {
            var p = route.pointsKm;
            int n = p?.Length ?? 0;
            routeInfo[index] = new Vector4(route.floorCeilingKm.x, route.floorCeilingKm.y, route.broken, 0);
            flanks[index] = route.flanksKm;
            flanks[index].x = Mathf.Max(.5f, flanks[index].x);
            styles[index] = new Vector4((int)route.style, Mathf.Max(0, route.endFadeKm), route.wobbleKm, 0);
            if (n < 2) return;
            float s = 0;
            Vector2 previous = p[0];
            int o = index * RouteSamples;
            for (int i = 0; i < RouteSamples; i++)
            {
                // Catmull-Rom through the control points, sampled evenly per span.
                float u = i / (RouteSamples - 1f) * (n - 1);
                int k = Mathf.Min((int)u, n - 2);
                float f = u - k;
                Vector2 a = p[Mathf.Max(k - 1, 0)], b = p[k], c = p[k + 1], d = p[Mathf.Min(k + 2, n - 1)];
                Vector2 q = .5f * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * (f * f) + (3 * b - a - 3 * c + d) * (f * f * f));
                s += Vector2.Distance(previous, q);
                previous = q;
                path[o + i] = new Vector4(q.x, q.y, s, 0);
            }
            for (int i = 0; i < RouteSamples; i++)
                path[o + i].w = Mathf.Lerp(route.halfWidthKm.x, route.halfWidthKm.y, path[o + i].z / Mathf.Max(s, .001f));
            routeInfo[index].w = Mathf.Max(1, s); // active, and the length that carries banks
        }

        private int PackZones()
        {
            int count = 0;
            foreach (var z in zones ?? Array.Empty<Zone>())
            {
                if (count == MaxZones || Mathf.Min(z.radiiKm.x, Mathf.Min(z.radiiKm.y, z.radiiKm.z)) <= 0) continue;
                int i = count++ * 5;
                zoneData[i] = new Vector4(z.centreKm.x, z.centreKm.y, z.centreKm.z, (int)z.kind);
                zoneData[i + 1] = new Vector4(z.radiiKm.x, z.radiiKm.y, z.radiiKm.z, z.yawDegrees * Mathf.Deg2Rad);
                zoneData[i + 2] = new Vector4(Mathf.Max(.1f, z.featherKm), z.floorCeilingKm.x,
                    z.floorCeilingKm.y > z.floorCeilingKm.x ? z.floorCeilingKm.y : 99, Mathf.Max(.5f, z.cellKm));
                zoneData[i + 3] = new Vector4(z.sizeKm.x, Mathf.Max(z.sizeKm.x, z.sizeKm.y), z.crownKm.x, Mathf.Max(z.crownKm.x, z.crownKm.y));
                zoneData[i + 4] = new Vector4(z.density, z.gapDegrees * Mathf.Deg2Rad, z.clearMasses, z.saddleDegrees * Mathf.Deg2Rad);
            }
            return count;
        }

        internal void Bake(CommandBuffer cmd, ComputeShader compute, RenderTexture target)
        {
            int kernel = compute.FindKernel("MakeGeography");
            Array.Clear(routeInfo, 0, routeInfo.Length);
            for (int r = 0; r < Mathf.Min(MaxRoutes, routes?.Length ?? 0); r++) Pack(routes[r], r);
            int zoneCount = PackZones();
            int holeCount = 0;
            foreach (var mark in landmarks ?? Array.Empty<Landmark>())
                if (holeCount < holes.Length && mark.clearKm.y > 0)
                    holes[holeCount++] = new Vector4(mark.positionKm.x, mark.positionKm.y - mark.clearKm.x, mark.positionKm.z, mark.clearKm.y);
            var size = Resolution;
            cmd.SetComputeVectorArrayParam(compute, "_GeoPath", path);
            cmd.SetComputeVectorArrayParam(compute, "_GeoRoute", routeInfo);
            cmd.SetComputeVectorArrayParam(compute, "_GeoFlank", flanks);
            cmd.SetComputeVectorArrayParam(compute, "_GeoStyle", styles);
            cmd.SetComputeVectorArrayParam(compute, "_GeoZone", zoneData);
            cmd.SetComputeVectorArrayParam(compute, "_GeoHoles", holes);
            cmd.SetComputeIntParam(compute, "_GeoZoneCount", zoneCount);
            cmd.SetComputeIntParam(compute, "_GeoHoleCount", holeCount);
            cmd.SetComputeIntParam(compute, "_GeoSeed", seed);
            cmd.SetComputeIntParam(compute, "_GeoTerraces", seaTerraces);
            cmd.SetComputeVectorParam(compute, "_GeoSea", seaKm);
            cmd.SetComputeVectorParam(compute, "_GeoMin", minKm);
            cmd.SetComputeVectorParam(compute, "_GeoStep", Step);
            cmd.SetComputeVectorParam(compute, "_GeoMax", new Vector4(maxKm.x, maxKm.y, maxKm.z, skyClearKm));
            cmd.SetComputeVectorParam(compute, "_GeoDims", new Vector4(size.x, size.y, size.z, 0));
            cmd.SetComputeTextureParam(compute, kernel, "_GeoOut", target);
            cmd.DispatchCompute(compute, kernel, (size.x + 3) / 4, (size.y + 3) / 4, (size.z + 3) / 4);
        }
    }
}
