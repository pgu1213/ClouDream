using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace ClouDream.LayeredClouds
{
    // An original floating island rebuilt from its seed: a stratified cliff that hangs into separate
    // rock teeth beside free-standing stacks, a terraced hill town on lanes around a spired church
    // and a windmill, and O4 trees.
    // Memory and draw cost: the island and town are one batched mesh in a 24-byte vertex format,
    // plus a near-detail mesh that fades out with distance and a small motion mesh (sails, pennants)
    // animated in the vertex shader. Trees share the O4 asset meshes: real O4_LOD1 cards near,
    // O4_LOD2 in the middle distance and batched cluster cards per grove far, switched by LOD groups
    // with dithered cross-fades. Nothing is rebuilt per frame; shading follows the cloud palette.
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class CloudVoyageIsland : MonoBehaviour
    {
        public enum Kind { Village, Overlook }
        public Kind kind = Kind.Village;
        public int seed = 723;
        [Min(50)] public float radiusMetres = 1150;
        [Min(50)] public float depthMetres = 1550;
        [Tooltip("Horizontal direction toward the main approach. The village steps down toward it; an overlook looks along it.")]
        public Vector3 facing = Vector3.back;
        [Range(0, 60)] public int houses = 30;
        [Range(0, 200)] public int trees = 90;
        [Range(.5f, 12)] public float treeScale = 6;
        [Range(0, .2f)] public float hazePerKm = .045f;

        // Surfaces of the island shader (tag.x).
        private const int Nature = 0, Plaster = 1, Tile = 2, Glass = 3, Wood = 4, Stone = 5, Blade = 6, Bloom = 7, Cloth = 8, Lamp = 9;
        private static readonly int HazeId = Shader.PropertyToID("_HazePerKm");

        private GameObject view;
        private readonly List<Object> owned = new();
        private readonly List<Material> materials = new();
        private static int users;
        private static LayeredCloudWorld world;

        private void OnEnable()
        {
            if (users++ == 0) RenderPipelineManager.beginContextRendering += Palette;
            Rebuild();
        }

        private void OnDisable()
        {
            if (--users == 0) RenderPipelineManager.beginContextRendering -= Palette;
            Release();
        }

        // Haze stays live; shape changes need Rebuild().
        private void OnValidate()
        {
            foreach (var m in materials)
                if (m) m.SetFloat(HazeId, hazePerKm);
        }

        /// <summary>Ground point in world space at a local horizontal offset (metres).</summary>
        public Vector3 Ground(Vector2 local)
        {
            Setup();
            return transform.TransformPoint(new Vector3(local.x, Height(local), local.y));
        }

        /// <summary>The framed eye point of an overlook, at a height above its grass.</summary>
        public Vector3 Lookout(float heightMetres)
        {
            Setup();
            return Ground(toward * R * .45f) + Vector3.up * heightMetres;
        }

        public void Rebuild()
        {
            Release();
            setupKey = 0;
            Setup();
            if (!Shared())
            {
                Debug.LogWarning("ClouDream: the voyage island shaders are missing from Resources.");
                return;
            }
            var rng = new Random(seed);
            var map = new GroundMap(R * 1.42f + 30 * u, kind == Kind.Village ? 512 : 256);
            var body = new Builder();
            var detail = new Builder();
            var motion = new Builder(true);
            var shrubs = new Cards();
            var keep = new List<Vector3>();
            var spots = new List<TreeSpot>();
            if (kind == Kind.Village) Town(body, detail, motion, shrubs, rng, map, keep);
            PlanTrees(rng, keep, spots, map);
            map.Finish();
            int S = Mathf.Clamp(Mathf.RoundToInt(2 * Mathf.PI * R / Mathf.Max(6, R * .028f) / 32) * 32, 96, 256);
            var rim = Terrain(body, map, S);
            var ledges = new List<Vector3>();
            Cliffs(body, rim, S, ledges);
            Outcrops(body, shrubs, rng);
            Dress(detail, shrubs, rng, map, spots, ledges);
            Assemble(body, detail, motion, shrubs, map, spots);
        }

        private void Release()
        {
            if (view) CoreUtils.Destroy(view);
            view = null;
            foreach (var o in owned)
                if (o) CoreUtils.Destroy(o);
            owned.Clear();
            materials.Clear();
        }

        private T Keep<T>(T o) where T : Object
        {
            if (o) owned.Add(o);
            return o;
        }

        // ---- assets ---------------------------------------------------------------------
        private static Shader islandShader, treeShader;
        private static Texture2D leafPicture, leafDetail;
        private static Mesh o4Near, o4Mid;
        private static int[] nearParts, midParts;

        private static bool Shared()
        {
            if (!islandShader) islandShader = Resources.Load<Shader>("CloudVoyageIsland");
            if (!treeShader) treeShader = Resources.Load<Shader>("CloudVoyageTree");
            if (!leafPicture) leafPicture = Resources.Load<Texture2D>("VoyageTrees/T_Leaf_OakLobed_M");
            if (!leafDetail) leafDetail = Resources.Load<Texture2D>("VoyageTrees/T_Leaf_OakLobed_D");
            if (!o4Near) o4Near = O4("O4_LOD1", out nearParts);
            if (!o4Mid) o4Mid = O4("O4_LOD2", out midParts);
            return islandShader && treeShader;
        }

        // The user's O4 asset, shared by every tree: parts are 0 leaf, 1 ivy, 2 wood per sub-mesh.
        private static Mesh O4(string asset, out int[] parts)
        {
            parts = null;
            var prefab = Resources.Load<GameObject>("VoyageTrees/" + asset);
            var filter = prefab ? prefab.GetComponentInChildren<MeshFilter>() : null;
            if (!filter || !filter.sharedMesh)
            {
                Debug.LogWarning($"ClouDream: VoyageTrees/{asset} is missing; trees use far cards only.");
                return null;
            }
            var mats = filter.GetComponent<MeshRenderer>().sharedMaterials;
            var mesh = filter.sharedMesh;
            parts = new int[mesh.subMeshCount];
            for (int i = 0; i < parts.Length; i++)
            {
                string m = i < mats.Length && mats[i] ? mats[i].name : "";
                parts[i] = m.Contains("Ivy") ? 1 : m.Contains("Wood") ? 2 : 0;
            }
            return mesh;
        }

        private Material Mat(Shader shader, string label)
        {
            var m = new Material(shader) { name = label, hideFlags = HideFlags.HideAndDontSave };
            m.SetFloat(HazeId, hazePerKm);
            owned.Add(m);
            materials.Add(m);
            return m;
        }

        private Material TreeMat(string label, float part, bool wood, bool synthetic)
        {
            var m = Mat(treeShader, label);
            if (leafPicture) m.SetTexture("_Leaf", leafPicture);
            if (leafDetail) m.SetTexture("_LeafDetail", leafDetail);
            m.SetFloat("_Part", part);
            m.SetFloat("_Synthetic", synthetic ? 1 : 0);
            m.SetFloat("_Cull", (float)(wood ? CullMode.Back : CullMode.Off));
            // Grand towns keep golden groves.
            m.SetFloat("_Gold", kind == Kind.Village && IsGrand ? .8f : 0);
            if (wood) m.EnableKeyword("_WOOD");
            return m;
        }

        private static MeshRenderer Part(Transform parent, string label, Mesh mesh, params Material[] mats) =>
            Part(parent, label, mesh, mats, Vector3.zero, Quaternion.identity, 1);

        private static MeshRenderer Part(Transform parent, string label, Mesh mesh, Material[] mats, Vector3 position, Quaternion rotation, float scale)
        {
            if (!mesh) return null;
            var go = new GameObject(label) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        private void Assemble(Builder body, Builder detail, Builder motion, Cards shrubs, GroundMap map, List<TreeSpot> spots)
        {
            view = new GameObject("Island") { hideFlags = HideFlags.HideAndDontSave };
            view.transform.SetParent(transform, false);
            var tex = Keep(map.Bake(out float heightScale));
            var ground = Mat(islandShader, "Voyage island");
            ground.SetTexture("_MapTex", tex);
            ground.SetVector("_Map", new Vector4(1 / (2 * map.extent), Mathf.Max(12.4f * treeScale, 1), heightScale, map.extent * 1.3f));
            ground.SetFloat("_Unit", u);
            ground.SetFloat("_TornMetres", Mathf.Max(.5f, treeScale * 1.1f));
            ground.SetVector("_Stripe", new Vector4(side.x, side.y, 1.7f * u, 0));
            var moving = Mat(islandShader, "Voyage island motion");
            moving.CopyPropertiesFromMaterial(ground);
            moving.EnableKeyword("_MOTION");
            Part(view.transform, "Surface", Keep(body.Bake(name + " surface", 0)), ground);
            Part(view.transform, "Motion", Keep(motion.Bake(name + " motion", 16 * u)), moving);

            var leaf = TreeMat("O4 leaf", 0, false, false);
            var ivy = TreeMat("O4 ivy", 1, false, false);
            var bark = TreeMat("O4 wood", 0, true, false);
            var cardLeaf = TreeMat("Cluster cards", 0, false, true);
            var cardBark = TreeMat("Cluster wood", 0, true, true);

            // Walk-up detail fades out as a group once the island is small on screen.
            var near = new GameObject("Near detail") { hideFlags = HideFlags.HideAndDontSave };
            near.transform.SetParent(view.transform, false);
            var parts = new List<Renderer>();
            var d = Part(near.transform, "Detail", Keep(detail.Bake(name + " detail", 0)), ground);
            var s = Part(near.transform, "Shrubs", Keep(shrubs.Bake(name + " shrubs")), cardLeaf, cardBark);
            if (d) parts.Add(d);
            if (s) parts.Add(s);
            if (parts.Count > 0)
            {
                var group = near.AddComponent<LODGroup>();
                group.fadeMode = LODFadeMode.CrossFade;
                group.animateCrossFading = false;
                group.SetLODs(new[] { new LOD(.15f, parts.ToArray()) { fadeTransitionWidth = .25f } });
                group.RecalculateBounds();
            }
            Plant(spots, new[] { leaf, ivy, bark }, cardLeaf, cardBark);
        }

        // ---- shape ---------------------------------------------------------------------
        private float R, D, o, u, H, bandH, bottom, plazaY, stretchA, stretch, bayA, capeA, spur, spurA;
        private Vector2 toward, side, ridge, plaza, mill, dip, lean;
        private int setupKey;

        // Settlement tier from size alone, so any landmark of that scale gets the same treatment:
        // Hamlet: a chapel with a bell-cote and a simple keel. Village: the spire, mill and square.
        // Grand: twin campaniles on a raised citadel over a sheer spur, copper roofs, golden groves.
        private const int Hamlet = 0, Settlement = 1, Grand = 2;
        private const int HamletBelowHouses = 12, GrandFromHouses = 36;
        private const float GrandFromRadius = 1300;
        private int tier;
        private bool IsGrand => tier == Grand;

        private struct Lane
        {
            public Vector2[] p;
            public float half;
            public bool paved;
        }

        private readonly List<Lane> lanes = new();

        private void Setup()
        {
            int key = HashCode.Combine(kind, seed, radiusMetres, depthMetres, facing, houses, treeScale) | 1;
            if (key == setupKey) return;
            setupKey = key;
            R = radiusMetres;
            D = depthMetres;
            o = 3.1f + (seed & 0x7fffffff) % 97 * 1.37f;
            H = 12.34f * treeScale;
            // A real metre of the town, scaled with the trees so houses and oaks keep their proportion.
            u = treeScale * .87f;
            toward = new Vector2(facing.x, facing.z);
            toward = toward.sqrMagnitude > 1e-6f ? toward.normalized : Vector2.down;
            side = Perp(toward);
            var rng = new Random(seed ^ 0x5bd1e995);
            stretchA = Rand(rng, 0, Mathf.PI);
            stretch = Rand(rng, .05f, .15f);
            bayA = Rand(rng, 0, 6.283f);
            capeA = bayA + Rand(rng, 2f, 4.3f);
            dip = new Vector2(Rand(rng, -1, 1), Rand(rng, -1, 1)).normalized * Rand(rng, .03f, .07f);
            lean = new Vector2(Rand(rng, -1, 1), Rand(rng, -1, 1)) * R * .1f;
            bandH = Mathf.Max(D * .05f, 4);
            bottom = -D * Rand(rng, .56f, .64f);
            lanes.Clear();
            ridge = plaza = mill = Vector2.zero;
            tier = kind != Kind.Village ? Hamlet
                : houses >= GrandFromHouses || R >= GrandFromRadius ? Grand
                : houses >= HamletBelowHouses ? Settlement : Hamlet;
            spur = 0;
            if (kind != Kind.Village) return;
            ridge = -toward * R * .3f + side * R * Rand(rng, -.1f, .1f);
            if (IsGrand)
            {
                // A prow thrown out to one side of the approach, carrying the citadel; the body leans
                // under it so the island reads as a wedge, not a cone.
                float hand = rng.NextDouble() < .5 ? 1 : -1;
                var prow = (side * hand + toward * .3f).normalized;
                spurA = Mathf.Atan2(prow.y, prow.x);
                spur = .3f;
                lean = prow * R * .3f;
                ridge = prow * R * .52f - toward * R * .08f;
            }
            plaza = ridge + toward * 30 * u;
            float s = rng.NextDouble() < .5 ? 1 : -1;
            mill = ClampIn(ridge + side * s * R * .44f + toward * R * .1f, .72f);
            plazaY = Raw(plaza);
            Lanes(rng, s);
        }

        private static Vector2 Perp(Vector2 v) => new(-v.y, v.x);
        private static Vector2 Turn(Vector2 v, float a) => new(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a));
        private static float Ring(float a, float f, float o) => Mathf.PerlinNoise(o + f * Mathf.Cos(a), o * 1.37f + f * Mathf.Sin(a)) * 2 - 1;
        private static float Field(Vector2 p, float f, float o) => Mathf.PerlinNoise(o + p.x * f, o * .71f + p.y * f) * 2 - 1;
        private static float Rand(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
        private static float Sq(float x) => x * x;
        private static float Hash01(int i)
        {
            uint h = (uint)i * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xffffff) / 16777216f;
        }
        private static Vector3 X3(Vector2 v, float y = 0) => new(v.x, y, v.y);
        private static Vector3 Rnd3(Random r) => new(Rand(r, -1, 1), Rand(r, -1, 1), Rand(r, -1, 1));
        private static float Bump(float a, float c, float w)
        {
            float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, c * Mathf.Rad2Deg) * Mathf.Deg2Rad / w;
            return Mathf.Exp(-d * d);
        }
        private static Color Shade(Color c, float k) => new(c.r * k, c.g * k, c.b * k, c.a);
        private static Color Jitter(Random r, Color c, float k)
        {
            float v = 1 + Rand(r, -k, k) * 2;
            return new Color(c.r * v + Rand(r, -k, k), c.g * v + Rand(r, -k, k) * .6f, c.b * v + Rand(r, -k, k), c.a);
        }

        // Irregular, asymmetric outline: stretched, with a bay and a cape.
        private float Rim(float a)
        {
            float r = 1 + .15f * Ring(a, 1.1f, o) + .075f * Ring(a, 2.6f, o + 4) + .03f * Ring(a, 6.5f, o + 9) + .012f * Ring(a, 15, o + 13)
                      + stretch * Mathf.Cos(2 * (a - stretchA)) - .15f * Bump(a, bayA, .28f) + .11f * Bump(a, capeA, .2f);
            if (spur > 0) r += spur * Bump(a, spurA, .34f) - .06f * Bump(a, spurA + 1.1f, .2f);
            return R * r;
        }

        private Vector2 ClampIn(Vector2 p, float f)
        {
            float lim = Rim(Mathf.Atan2(p.y, p.x)) * f, m = p.magnitude;
            return m > lim ? p * (lim / m) : p;
        }

        private bool Inside(Vector2 p, float f) => p.magnitude < Rim(Mathf.Atan2(p.y, p.x)) * f;

        private float Raw(Vector2 p)
        {
            float rho = Mathf.Clamp01(p.magnitude / Rim(Mathf.Atan2(p.y, p.x)));
            bool village = kind == Kind.Village;
            float h = R * (village ? .042f : .055f) * (1 - rho * rho) - R * .022f * Mathf.Pow(rho, 9);
            h += R * .016f * Field(p, 1 / (.27f * R), o) + R * .0065f * Field(p, 1 / (.095f * R), o + 3) + R * .0018f * Field(p, 1 / (.03f * R), o + 5);
            h -= (village ? .085f : .03f) * Vector2.Dot(p, toward);
            if (village)
            {
                h += R * .1f * Mathf.Exp(-(p - ridge).sqrMagnitude / (2 * Sq(.28f * R)));
                h += R * .028f * Mathf.Exp(-(p - mill).sqrMagnitude / (2 * Sq(.07f * R)));
                // The grand town's citadel: a raised, rock-sided step on the prow.
                if (IsGrand) h += R * .055f * Smooth(.3f * R, .2f * R, (p - ridge).magnitude + R * .04f * Field(p, 1 / (.1f * R), o + 7));
            }
            return h;
        }

        // Terraced in the town, flattened on the square.
        private float Height(Vector2 p)
        {
            float h = Raw(p);
            if (kind != Kind.Village) return h;
            float t = Town(p);
            if (t > 0)
            {
                float step = 2.6f * u, q = h / step, f = q - Mathf.Floor(q);
                float terrace = (Mathf.Floor(q) + Smooth(.62f, 1, f)) * step;
                // The streets ramp at the natural slope between the terraces instead of climbing them.
                float street = 1 - Smooth(.6f * u, 3.5f * u, LaneGap(p));
                h = Mathf.Lerp(h, terrace, t * .85f * (1 - street));
            }
            return Mathf.Lerp(h, plazaY, Mathf.Exp(-(p - plaza).sqrMagnitude / (2 * Sq(24 * u))));
        }

        private float Town(Vector2 p)
        {
            if (lanes.Count == 0) return 0;
            float d = Mathf.Min(PolyDist(lanes[0].p, p), (p - plaza).magnitude);
            float rho = p.magnitude / Rim(Mathf.Atan2(p.y, p.x));
            return (1 - Smooth(.13f * R, .27f * R, d)) * (1 - Smooth(.8f, .92f, rho));
        }

        private Vector3 Surface(Vector2 p) => new(p.x, Height(p), p.y);

        // ---- lanes -------------------------------------------------------------------------
        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (a + ab * t - p).magnitude;
        }

        private static float PolyDist(Vector2[] l, Vector2 p)
        {
            float d = float.MaxValue;
            for (int i = 0; i + 1 < l.Length; i++) d = Mathf.Min(d, SegDist(p, l[i], l[i + 1]));
            return d;
        }

        private float LaneGap(Vector2 p, int except = -1)
        {
            float g = float.MaxValue;
            for (int i = 0; i < lanes.Count; i++)
                if (i != except) g = Mathf.Min(g, PolyDist(lanes[i].p, p) - lanes[i].half);
            return g;
        }

        private static float Length(Vector2[] l)
        {
            float s = 0;
            for (int i = 0; i + 1 < l.Length; i++) s += (l[i + 1] - l[i]).magnitude;
            return s;
        }

        private static void Along(Vector2[] l, float s, out Vector2 at, out Vector2 dir)
        {
            for (int i = 0; i + 1 < l.Length; i++)
            {
                float len = (l[i + 1] - l[i]).magnitude;
                if (s <= len || i + 2 == l.Length)
                {
                    dir = len > 1e-4f ? (l[i + 1] - l[i]) / len : Vector2.right;
                    at = l[i] + dir * Mathf.Min(s, len);
                    return;
                }
                s -= len;
            }
            at = l[0];
            dir = Vector2.right;
        }

        private Vector2[] Path(Vector2 a, Vector2 b, float wobble, float phase)
        {
            var pts = new Vector2[9];
            var n = Perp((b - a).normalized);
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / 8f;
                pts[i] = ClampIn(Vector2.Lerp(a, b, t) + n * wobble * Mathf.Sin(t * Mathf.PI) * Mathf.Sin(t * 5 + phase), .95f);
            }
            return pts;
        }

        // A high street from the square down toward the approach, contour lanes off it, footpaths beyond.
        private void Lanes(Random rng, float millSide)
        {
            float len = R * Mathf.Lerp(.3f, .6f, Mathf.Clamp01(houses / 45f)) + 20 * u;
            const int n = 14;
            var main = new Vector2[n + 1];
            float ph = Rand(rng, 0, 6.283f), amp = R * Rand(rng, .03f, .06f);
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                main[i] = ClampIn(plaza + toward * (12 * u + len * t) + side * amp * Mathf.Sin(t * 4.4f + ph) * Smooth(0, .35f, t), .86f);
            }
            lanes.Add(new Lane { p = main, half = 3.1f * u, paved = true });
            int branches = Mathf.Clamp(houses / 6 + 1, 1, 9);
            for (int k = 0; k < branches; k++)
            {
                float t = (k + .7f) / (branches + .4f);
                int at = Mathf.Clamp(Mathf.RoundToInt(t * n), 1, n - 1);
                var dir = (main[at + 1] - main[at - 1]).normalized;
                float s = (k % 2 == 0 ? 1 : -1) * (rng.NextDouble() < .25 ? -1 : 1);
                var nrm = Perp(dir) * s;
                float L = R * Rand(rng, .12f, .22f) * Mathf.Lerp(.8f, 1.2f, t), bend = Rand(rng, -.5f, .5f);
                var pts = new Vector2[8];
                for (int i = 0; i < pts.Length; i++)
                {
                    float q = i / 7f;
                    pts[i] = ClampIn(main[at] + Turn(nrm, bend * q) * L * q - toward * .08f * L * q * q, .84f);
                }
                lanes.Add(new Lane { p = pts, half = 2.3f * u, paved = true });
            }
            if (tier != Hamlet) lanes.Add(new Lane { p = Path(plaza - toward * 6 * u, mill, R * .05f, ph), half = 1.2f * u, paved = false });
            var lookout = ClampIn(ridge - toward * R * .7f - side * millSide * R * .2f, .95f);
            lanes.Add(new Lane { p = Path(ridge - toward * 20 * u, lookout, R * .06f, ph + 2), half = 1.1f * u, paved = false });
            lanes.Add(new Lane { p = Path(main[n], ClampIn(main[n] + side * millSide * R * .4f, .93f), R * .04f, ph + 4), half = 1f * u, paved = false });
        }

        // ---- ground map -----------------------------------------------------------------------
        // Top-down occluder heights, lanes and fields: long shadows, contact shade and paths in the shader.
        private sealed class GroundMap
        {
            public readonly int n;
            public readonly float extent;
            private readonly float[] top, low, path, field, shade;
            private float maxTop;

            public GroundMap(float extent, int n)
            {
                this.extent = extent;
                this.n = n;
                top = new float[n * n];
                low = new float[n * n];
                path = new float[n * n];
                field = new float[n * n];
                shade = new float[n * n];
            }

            private float Cell => 2 * extent / n;
            private Vector2 At(int x, int y) => new((x + .5f) * Cell - extent, (y + .5f) * Cell - extent);

            private void Span(Vector2 c, float r, out int x0, out int x1, out int y0, out int y1)
            {
                float f = 1 / Cell;
                x0 = Mathf.Max(0, Mathf.FloorToInt((c.x - r + extent) * f));
                x1 = Mathf.Min(n - 1, Mathf.CeilToInt((c.x + r + extent) * f));
                y0 = Mathf.Max(0, Mathf.FloorToInt((c.y - r + extent) * f));
                y1 = Mathf.Min(n - 1, Mathf.CeilToInt((c.y + r + extent) * f));
            }

            public void Tree(Vector2 c, float r, float crownTop, float crownLow)
            {
                Span(c, r * 1.5f, out int x0, out int x1, out int y0, out int y1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * n + x;
                    float d = (At(x, y) - c).magnitude / r;
                    if (d < 1)
                    {
                        low[i] = top[i] <= 0 ? crownLow : Mathf.Min(low[i], crownLow);
                        top[i] = Mathf.Max(top[i], crownTop);
                    }
                    if (d < 1.5f) shade[i] = Mathf.Max(shade[i], Smooth(1.5f, .2f, d));
                }
                maxTop = Mathf.Max(maxTop, crownTop);
            }

            public void Box(Vector2 c, Vector2 ax, float hw, float hd, float height, float ring)
            {
                var az = Perp(ax);
                Span(c, Mathf.Sqrt(hw * hw + hd * hd) + ring + Cell, out int x0, out int x1, out int y0, out int y1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * n + x;
                    var q = At(x, y) - c;
                    float ex = Mathf.Abs(Vector2.Dot(q, ax)) - hw, ez = Mathf.Abs(Vector2.Dot(q, az)) - hd, e = Mathf.Max(ex, ez);
                    if (e < 0)
                    {
                        top[i] = Mathf.Max(top[i], height);
                        low[i] = 0;
                    }
                    else if (e < ring) shade[i] = Mathf.Max(shade[i], .6f * Smooth(ring, 0, e));
                }
                maxTop = Mathf.Max(maxTop, height);
            }

            public void Line(Vector2 a, Vector2 b, float half, float v)
            {
                var c = (a + b) / 2;
                Span(c, (b - a).magnitude / 2 + half + Cell, out int x0, out int x1, out int y0, out int y1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * n + x;
                    float d = SegDist(At(x, y), a, b);
                    path[i] = Mathf.Max(path[i], v * Smooth(half + Cell * .7f, half - Cell * .3f, d));
                }
            }

            public void Disc(Vector2 c, float r, float v)
            {
                Span(c, r + Cell, out int x0, out int x1, out int y0, out int y1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * n + x;
                    path[i] = Mathf.Max(path[i], v * Smooth(r + Cell, r - Cell, (At(x, y) - c).magnitude));
                }
            }

            public void Plot(Vector2 c, Vector2 ax, float hw, float hd, float v)
            {
                var az = Perp(ax);
                Span(c, Mathf.Sqrt(hw * hw + hd * hd) + Cell, out int x0, out int x1, out int y0, out int y1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * n + x;
                    var q = At(x, y) - c;
                    float e = Mathf.Max(Mathf.Abs(Vector2.Dot(q, ax)) - hw, Mathf.Abs(Vector2.Dot(q, az)) - hd);
                    field[i] = Mathf.Max(field[i], v * Smooth(Cell * .5f, -Cell * .5f, e));
                }
            }

            public void Finish()
            {
                Blur(top);
                Blur(low);
                Blur(path);
                Blur(field);
            }

            private void Blur(float[] a)
            {
                var b = (float[])a.Clone();
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = 0, w = 0;
                    for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int xx = x + i, yy = y + j;
                        if (xx < 0 || yy < 0 || xx >= n || yy >= n) continue;
                        float k = i == 0 && j == 0 ? 4 : i == 0 || j == 0 ? 2 : 1;
                        s += b[yy * n + xx] * k;
                        w += k;
                    }
                    a[y * n + x] = s / w;
                }
            }

            private float Sample(float[] a, Vector2 p)
            {
                float fx = (p.x + extent) / Cell - .5f, fy = (p.y + extent) / Cell - .5f;
                int x = Mathf.Clamp(Mathf.FloorToInt(fx), 0, n - 2), y = Mathf.Clamp(Mathf.FloorToInt(fy), 0, n - 2);
                float tx = Mathf.Clamp01(fx - x), ty = Mathf.Clamp01(fy - y);
                return Mathf.Lerp(Mathf.Lerp(a[y * n + x], a[y * n + x + 1], tx), Mathf.Lerp(a[(y + 1) * n + x], a[(y + 1) * n + x + 1], tx), ty);
            }

            public float ShadeAt(Vector2 p) => Sample(shade, p);
            public float PathAt(Vector2 p) => Sample(path, p);
            public float FieldAt(Vector2 p) => Sample(field, p);
            public bool Built(Vector2 p) => Sample(top, p) > .5f && Sample(low, p) < .5f;

            public Texture2D Bake(out float heightScale)
            {
                float hs = heightScale = Mathf.Max(1, maxTop * 1.02f);
                var px = new Color32[n * n];
                static byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255);
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(B(top[i] / hs), B(low[i] / hs), B(path[i]), B(field[i]));
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
                {
                    name = "Voyage ground map", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                tex.SetPixels32(px);
                tex.Apply(true, true);
                return tex;
            }
        }

        // ---- terrain and cliffs --------------------------------------------------------------
        private Color Turf(Vector2 p, float slope, GroundMap map, out float rock)
        {
            float n1 = .5f + .5f * Field(p, 1 / (.16f * R), o + 7), n2 = .5f + .5f * Field(p, 1 / (.05f * R), o + 9);
            var c = Color.Lerp(new Color(.34f, .49f, .19f), new Color(.64f, .62f, .29f), Smooth(.25f, .85f, n1) * .85f);
            c = Color.Lerp(c, new Color(.25f, .40f, .17f), Smooth(.55f, .85f, n2) * .55f);
            float bank = Smooth(.24f, .55f, slope);
            bool town = kind == Kind.Village && Town(p) > .25f;
            c = Color.Lerp(c, town ? new Color(.72f, .66f, .56f) : new Color(.56f, .45f, .33f), bank * .9f);
            rock = bank * (town ? .85f : .5f);
            c.a = map != null ? 1 - .45f * map.ShadeAt(p) : .9f;
            return c;
        }

        private int TurfVertex(Builder b, Vector2 p, GroundMap map)
        {
            float h = Height(p), e = Mathf.Max(.5f, R * .004f);
            float slope = new Vector2(Height(p + Vector2.right * e) - h, Height(p + Vector2.up * e) - h).magnitude / e;
            var c = Turf(p, slope, map, out float rock);
            return b.V(new Vector3(p.x, h, p.y), c, Nature, rock);
        }

        // Polar rings, halving the count inward so cells stay near square; the rim ring is shared with the cliff.
        private int[] Terrain(Builder b, GroundMap map, int S)
        {
            float cell = Mathf.Min(14, 2.3f * treeScale);
            int J = Mathf.Clamp(Mathf.RoundToInt(R / cell), 16, 110);
            var count = new int[J + 1];
            count[J] = S;
            for (int j = J - 1; j >= 1; j--)
            {
                int c = count[j + 1];
                if (c % 2 == 0 && c >= 16 && 2 * Mathf.PI * j / (c / 2f) <= 1.5f) c /= 2;
                count[j] = c;
            }
            var rings = new int[J + 1][];
            int centre = TurfVertex(b, Vector2.zero, map);
            for (int j = 1; j <= J; j++)
            {
                rings[j] = new int[count[j]];
                for (int i = 0; i < count[j]; i++)
                {
                    float a = i * 2 * Mathf.PI / count[j];
                    rings[j][i] = TurfVertex(b, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (Rim(a) * j / J), map);
                }
            }
            for (int i = 0; i < count[1]; i++) b.T(centre, rings[1][i], rings[1][(i + 1) % count[1]], Vector3.up);
            for (int j = 1; j < J; j++)
            {
                int n0 = count[j], n1 = count[j + 1];
                var r0 = rings[j];
                var r1 = rings[j + 1];
                for (int i = 0; i < n0; i++)
                {
                    int a = r0[i], c = r0[(i + 1) % n0];
                    if (n1 == n0)
                    {
                        b.T(a, c, r1[(i + 1) % n1], Vector3.up);
                        b.T(a, r1[(i + 1) % n1], r1[i], Vector3.up);
                    }
                    else
                    {
                        int f0 = r1[2 * i], f1 = r1[2 * i + 1], f2 = r1[(2 * i + 2) % n1];
                        b.T(a, f1, f0, Vector3.up);
                        b.T(a, c, f1, Vector3.up);
                        b.T(c, f2, f1, Vector3.up);
                    }
                }
            }
            return rings[J];
        }

        // Tilted strata: band index and depth into the band (0 = the jutting ledge at its top).
        private float Band(Vector3 p, out int band)
        {
            // Warped and uneven: thick and thin beds that undulate around the island.
            float y = p.y / bandH;
            float f = (p.y + p.x * dip.x + p.z * dip.y) / bandH + .3f * Mathf.Sin(y * .73f + o) + .1f * Mathf.Sin(y * 2.3f + o * 1.7f)
                      + .55f * Field(new Vector2(p.x, p.z), 1 / (R * .4f), o + 21);
            band = Mathf.FloorToInt(f);
            return 1 - (f - band);
        }

        private static float Ledge(float t) => Smooth(0, .16f, t) * (1 - t);

        private static readonly Color[] Strata =
        {
            new(.80f, .66f, .48f), new(.72f, .55f, .38f), new(.77f, .63f, .52f), new(.64f, .52f, .45f), new(.58f, .50f, .51f), new(.69f, .58f, .46f)
        };

        private Color Rock(int band, float t, float depth)
        {
            var c = Strata[(int)(Hash01(band * 13 + seed) * Strata.Length) % Strata.Length];
            c = Color.Lerp(c, new Color(.47f, .42f, .47f), Smooth(.1f, .9f, depth) * .6f);
            float k = 1 - .2f * t * t;
            return new Color(c.r * k, c.g * k, c.b * k, Mathf.Lerp(1, .62f, t * t) * Mathf.Lerp(1, .8f, depth));
        }

        // The body below the rim: a wall that bulges, then curves in to the keel.
        private float Envelope(float a, float sy)
        {
            // A short bulging wall, then a lobed keel between a dome and a cone that differs around the island.
            float wall = .15f + .07f * Ring(a, 1.6f, o + 5), blunt = .7f + .6f * (.5f + .5f * Ring(a, 2.3f, o + 8));
            // With a spur the body is a wedge: a sheer prow wall runs deep, the far side shelves
            // away early, and the keel ends under the prow.
            float end = 1;
            if (spur > 0)
            {
                float far = .5f - .5f * Mathf.Cos(a - spurA);
                wall = Mathf.Lerp(.55f, .08f, Smooth(0, .55f, far));
                end = Mathf.Lerp(1, .42f, Smooth(.08f, .85f, far));
            }
            if (sy < wall) return 1 + .05f * Mathf.Sin(sy / wall * Mathf.PI) - .06f * sy / wall;
            float x = Mathf.Clamp01((sy - wall) / (end - wall));
            float dome = Mathf.Pow(Mathf.Max(0, Mathf.Cos(x * Mathf.PI / 2)), blunt), cone = 1 - x;
            float lobe = 1 + .16f * Ring(a, 2.1f, o + 11) * Smooth(0, .5f, x) + .06f * Ring(a, 5.3f, o + 17) * Smooth(0, .3f, x);
            return .94f * Mathf.Lerp(dome, cone, .25f + .35f * (.5f + .5f * Ring(a, 1.3f, o + 19))) * lobe;
        }

        private Vector3 Shell(float a, float sy)
        {
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float rim = Rim(a), y = Mathf.Lerp(Height(dir * rim) - R * .016f, bottom, sy), r = (rim + R * .0075f) * Envelope(a, sy);
            var axis = lean * sy * sy;
            return new Vector3(axis.x + dir.x * r, y, axis.y + dir.y * r);
        }

        private void Cliffs(Builder b, int[] rim, int S, List<Vector3> ledges)
        {
            var rimY = new float[S];
            var rimR = new float[S];
            for (int i = 0; i < S; i++)
            {
                rimY[i] = b.p[rim[i]].y;
                rimR[i] = Rim(i * 2 * Mathf.PI / S);
            }
            var prev = rim;
            // A grass lip rolling over the edge, then the soil line.
            for (int l = 0; l < 2; l++)
            {
                var next = new int[S];
                for (int i = 0; i < S; i++)
                {
                    float a = i * 2 * Mathf.PI / S;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float wob = 1 + .3f * Ring(a, 9, o + 30 + l);
                    var p = dir * (rimR[i] + R * (l == 0 ? .006f : .0075f) * wob);
                    float y = rimY[i] - R * (l == 0 ? .0045f : .014f) * wob;
                    var turf = Turf(dir * rimR[i], 0, null, out _);
                    var c = l == 0 ? Shade(turf, .92f) : new Color(.45f, .35f, .25f, .72f);
                    next[i] = b.V(new Vector3(p.x, y, p.y), c, Nature, l == 0 ? 0 : .55f);
                }
                Stitch(b, prev, next, S, 0);
                prev = next;
            }
            int K = Mathf.Clamp(Mathf.RoundToInt(-bottom / Mathf.Max(2.5f, bandH / 7)), 28, 100);
            int flutes = Mathf.RoundToInt(S / 7f);
            for (int k = 1; k < K; k++)
            {
                float sy = k / (float)K;
                var next = new int[S];
                var axis = lean * sy * sy;
                for (int i = 0; i < S; i++)
                {
                    float a = i * 2 * Mathf.PI / S, env = Envelope(a, sy);
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float y = Mathf.Lerp(rimY[i] - R * .016f, bottom, sy), baseR = (rimR[i] + R * .0075f) * env;
                    var p0 = new Vector3(axis.x + dir.x * baseR, y, axis.y + dir.y * baseR);
                    float t = Band(p0, out int band);
                    float r = baseR
                              + R * .022f * Smooth(.4f, .85f, Hash01(band * 7 + seed)) * Ledge(t) * Smooth(.008f, .05f, sy) * env
                              + R * .02f * Ring(a, 8 + 6 * sy, o + band * .37f) * Smooth(.02f, .25f, sy) * env
                              + R * .0045f * Mathf.Sin(a * flutes + 2.5f * Ring(a, 3, o + 2)) * Smooth(.03f, .2f, sy) * env;
                    var pos = new Vector3(axis.x + dir.x * r, y, axis.y + dir.y * r);
                    next[i] = b.V(pos, Rock(band, t, sy), Nature, 1, t);
                    if (t < .1f && sy > .03f && sy < .55f && Hash01(i * 7919 + k * 31 + seed) < .1f) ledges.Add(pos + X3(dir) * R * .004f);
                }
                Stitch(b, prev, next, S, sy);
                prev = next;
            }
            int pole = b.V(new Vector3(lean.x, bottom - R * .01f, lean.y), Rock(0, .5f, 1), Nature, 1, .5f);
            for (int i = 0; i < S; i++) b.T(prev[i], prev[(i + 1) % S], pole, Vector3.down);
        }

        private void Stitch(Builder b, int[] top, int[] low, int S, float sy)
        {
            for (int i = 0; i < S; i++)
            {
                int n = (i + 1) % S;
                var c = (b.p[top[i]] + b.p[low[n]]) / 2;
                var hint = new Vector3(c.x - lean.x * sy * sy, 0, c.z - lean.y * sy * sy).normalized + Vector3.down * (sy * sy * 1.5f);
                b.T(top[i], top[n], low[n], hint);
                b.T(top[i], low[n], low[i], hint);
            }
        }

        // Hanging teeth under the body, stacks standing beside the cliff, a few loose floating rocks.
        private void Outcrops(Builder b, Cards shrubs, Random rng)
        {
            bool village = kind == Kind.Village;
            // A hamlet keeps a simple keel; a grand town hangs few, heavy teeth under its prow.
            int teeth = !village ? 4 : tier == Hamlet ? 3 : IsGrand ? 4 : 7;
            for (int i = 0; i < teeth; i++)
            {
                float a = Rand(rng, 0, 6.283f), s, radius, length;
                if (IsGrand) a = spurA + (i == 0 ? 0 : Rand(rng, -1.3f, 1.3f));
                if (i == 0)
                {
                    s = .93f;
                    radius = R * Rand(rng, .14f, .18f);
                    length = (D + bottom) * Rand(rng, .85f, 1);
                }
                else if (i < 3)
                {
                    s = Rand(rng, .72f, .86f);
                    radius = R * Rand(rng, .08f, .12f);
                    length = D * Rand(rng, .2f, .34f);
                }
                else
                {
                    s = Rand(rng, .5f, .68f);
                    radius = R * Rand(rng, .04f, .07f);
                    length = D * Rand(rng, .08f, .17f);
                }
                var root = Shell(a, s);
                var inward = new Vector3(lean.x * s * s - root.x, 0, lean.y * s * s - root.z).normalized;
                root += inward * radius * .6f + Vector3.up * radius * .5f;
                Pillar(b, null, rng, root, radius, length + radius * .5f, false, Rand(rng, .8f, 1.35f));
            }
            int stacks = !village ? 2 : tier == Hamlet ? 1 : 3;
            for (int i = 0, tries = 0; i < stacks && tries < 40; tries++)
            {
                float a = Rand(rng, 0, 6.283f);
                // The grand town's stacks buttress the flanks of its prow.
                if (IsGrand) a = spurA + (i % 2 == 0 ? 1 : -1) * Rand(rng, .38f, .62f) + (i == 2 ? Mathf.PI : 0);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                if (Vector2.Dot(dir, toward) > .8f) continue;
                // Stacks lean on the cliff and outlast it below the body.
                float radius = R * Rand(rng, .05f, .085f), rim = Rim(a);
                var at = dir * (rim + radius * Rand(rng, .15f, .5f));
                var top = new Vector3(at.x, Height(dir * rim) - D * Rand(rng, .015f, .09f), at.y);
                float reach = D * Rand(rng, .4f, .62f);
                // Grand stacks are squat buttresses, not long fangs.
                if (IsGrand)
                {
                    radius *= 1.35f;
                    reach *= .45f;
                }
                Pillar(b, shrubs, rng, top, radius, reach, true, Rand(rng, .9f, 1.4f));
                i++;
            }
            int floaters = village ? 5 : 3;
            for (int i = 0; i < floaters; i++)
            {
                float a = Rand(rng, 0, 6.283f), radius = R * Rand(rng, .012f, .03f);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var at = dir * Rim(a) * Rand(rng, 1.12f, 1.4f);
                var top = new Vector3(at.x, D * Rand(rng, -.42f, -.04f), at.y);
                Pillar(b, shrubs, rng, top, radius, radius * Rand(rng, 2.5f, 4.5f), true, Rand(rng, .9f, 1.4f));
            }
        }

        // A rock column with strata, tapering to a tip; a capped one carries turf and shrubs.
        private void Pillar(Builder b, Cards shrubs, Random rng, Vector3 top, float radius, float length, bool cap, float sharp)
        {
            int sides = Mathf.Clamp(Mathf.RoundToInt(radius * 6.283f / Mathf.Max(1, bandH * .35f)), 9, 22);
            int rings = Mathf.Clamp(Mathf.RoundToInt(length / Mathf.Max(1, bandH / 7)), 8, 56);
            float sd = Rand(rng, 0, 100), ex = Rand(rng, .78f, 1.25f), phi = Rand(rng, 0, Mathf.PI);
            var drift = new Vector3(Rand(rng, -.18f, .18f), 0, Rand(rng, -.18f, .18f)) * length;
            int[] prev = null;
            int centre = -1;
            if (cap) centre = b.V(top + Vector3.up * radius * .07f, Turf(XZ(top), 0, null, out _), Nature, 0);
            for (int k = 0; k < rings; k++)
            {
                float t = k / (float)rings;
                var axis = top + drift * t * t - Vector3.up * length * t;
                float prof = cap
                    ? (t < .04f ? 1 + 1.2f * t : 1.05f * Mathf.Pow(Mathf.Max(0, Mathf.Cos(Smooth(.04f, 1, t) * Mathf.PI / 2)), sharp) * (1 - .25f * t))
                    : Mathf.Pow(1 - t, sharp) * (1 + .28f * Smooth(.14f, 0, t));
                var cur = new int[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2 * Mathf.PI / sides;
                    var dir = new Vector3(Mathf.Cos(a) * ex, 0, Mathf.Sin(a) / ex);
                    dir = new Vector3(dir.x * Mathf.Cos(phi) - dir.z * Mathf.Sin(phi), 0, dir.x * Mathf.Sin(phi) + dir.z * Mathf.Cos(phi));
                    float rr = radius * prof * (1 + .14f * Ring(a, 1.7f, sd + t * 2) + .07f * Ring(a, 4.2f, sd + 5));
                    float bt = Band(axis + dir * rr, out int band);
                    rr += radius * .16f * Ledge(bt) * prof * Smooth(0, .06f, t);
                    var pos = axis + dir * rr;
                    bool turf = cap && k == 0;
                    var col = turf ? Turf(XZ(pos), 0, null, out _) : Rock(band, bt, Mathf.Clamp01((top.y - pos.y) / D + .3f));
                    cur[i] = b.V(pos, col, Nature, turf ? 0 : 1, bt);
                }
                if (prev != null)
                {
                    for (int i = 0; i < sides; i++)
                    {
                        int n = (i + 1) % sides;
                        var c = (b.p[prev[i]] + b.p[cur[n]]) / 2;
                        var hint = new Vector3(c.x - axis.x, 0, c.z - axis.z).normalized + Vector3.down * t * t * 1.5f;
                        b.T(prev[i], prev[n], cur[n], hint);
                        b.T(prev[i], cur[n], cur[i], hint);
                    }
                }
                else if (cap)
                    for (int i = 0; i < sides; i++) b.T(centre, cur[i], cur[(i + 1) % sides], Vector3.up);
                prev = cur;
            }
            int tip = b.V(top + drift - Vector3.up * length, Rock(0, .4f, 1), Nature, 1, .4f);
            for (int i = 0; i < sides; i++) b.T(prev[i], prev[(i + 1) % sides], tip, Vector3.down);
            if (cap && shrubs != null)
                for (int i = 0, n = rng.Next(2, 5); i < n; i++)
                    Shrub(shrubs, rng, top + new Vector3(Rand(rng, -.6f, .6f), 0, Rand(rng, -.6f, .6f)) * radius, Mathf.Min(radius * .35f, u * Rand(rng, 1.2f, 2.2f)));
        }

        private static Vector2 XZ(Vector3 v) => new(v.x, v.z);

        // ---- town ---------------------------------------------------------------------------
        private struct Look
        {
            public Color wall, roof, trim, shutter;
            public bool timber, shutters, masonry;
            public float flowers;
        }

        private static readonly Color[] Walls =
            { new(.92f, .86f, .72f), new(.88f, .74f, .52f), new(.90f, .78f, .70f), new(.94f, .92f, .86f), new(.80f, .82f, .70f), new(.86f, .80f, .66f) };
        private static readonly Color[] Roofs =
            { new(.70f, .27f, .14f), new(.80f, .40f, .16f), new(.58f, .18f, .12f), new(.74f, .34f, .18f), new(.62f, .30f, .20f), new(.40f, .42f, .48f) };
        private static readonly Color[] Trims = { new(.30f, .20f, .14f), new(.90f, .88f, .82f), new(.24f, .38f, .30f), new(.26f, .36f, .48f) };
        private static readonly Color[] Shutters = { new(.30f, .48f, .34f), new(.30f, .44f, .60f), new(.62f, .24f, .18f), new(.78f, .60f, .28f) };
        private static readonly Color[] Pennants = { new(.82f, .22f, .16f), new(.95f, .78f, .30f), new(.92f, .90f, .82f), new(.22f, .50f, .56f), new(.86f, .46f, .58f) };

        // Grand towns: warm ochre and cream walls under slate-blue and verdigris copper roofs.
        private static readonly Color[] WarmWalls = { new(.95f, .80f, .58f), new(.92f, .72f, .50f), new(.96f, .87f, .70f), new(.90f, .68f, .52f), new(.94f, .84f, .64f) };
        private static readonly Color[] CopperRoofs = { new(.33f, .41f, .50f), new(.30f, .52f, .50f), new(.28f, .35f, .43f), new(.38f, .55f, .55f), new(.42f, .46f, .52f) };

        private Look NewLook(Random rng)
        {
            if (IsGrand)
                return new Look
                {
                    wall = Jitter(rng, WarmWalls[rng.Next(WarmWalls.Length)], .03f),
                    roof = Jitter(rng, CopperRoofs[rng.Next(CopperRoofs.Length)], .03f),
                    trim = Trims[rng.Next(Trims.Length)],
                    shutter = Shutters[rng.Next(Shutters.Length)],
                    timber = rng.NextDouble() < .1,
                    shutters = rng.NextDouble() < .6,
                    flowers = Rand(rng, .2f, .7f)
                };
            bool timber = rng.NextDouble() < .3;
            return new Look
            {
                wall = Jitter(rng, timber ? Walls[0] : Walls[rng.Next(Walls.Length)], .03f),
                roof = Jitter(rng, Roofs[rng.NextDouble() < .9 ? rng.Next(Roofs.Length - 1) : Roofs.Length - 1], .04f),
                trim = Trims[rng.Next(Trims.Length)],
                shutter = Shutters[rng.Next(Shutters.Length)],
                timber = timber,
                shutters = rng.NextDouble() < .55,
                flowers = Rand(rng, .1f, .6f)
            };
        }

        private static bool Free(Vector2 p, float r, List<Vector3> keep)
        {
            foreach (var k in keep)
                if ((p - new Vector2(k.x, k.y)).magnitude < r + k.z) return false;
            return true;
        }

        private void Town(Builder b, Builder d, Builder m, Cards shrubs, Random rng, GroundMap map, List<Vector3> keep)
        {
            foreach (var lane in lanes)
                for (int i = 0; i + 1 < lane.p.Length; i++) map.Line(lane.p[i], lane.p[i + 1], lane.half, lane.paved ? 1 : .5f);
            map.Disc(plaza, (tier == Hamlet ? 11 : 20) * u, 1);
            if (IsGrand) Campaniles(b, d, m, rng, map, keep);
            else if (tier == Hamlet) Chapel(b, d, m, rng, map, keep);
            else Church(b, d, m, rng, map, keep);
            if (tier != Hamlet)
            {
                Windmill(b, d, m, rng, map, keep);
                Square(b, d, rng, keep);
            }
            Houses(b, d, m, shrubs, rng, map, keep);
            StreetLamps(b, d, rng, keep);
            Fields(d, rng, map, keep);
        }

        private void Church(Builder b, Builder d, Builder m, Random rng, GroundMap map, List<Vector3> keep)
        {
            float yaw = Mathf.Atan2(toward.y, toward.x);
            Tower(b, d, m, ridge, yaw, map);
            keep.Add(new Vector3(ridge.x, ridge.y, 7 * u));
            float len = 22 * u, wid = 10.5f * u;
            var c = ridge - toward * (4.5f * u + len / 2 - .6f * u);
            var look = new Look { wall = new Color(.87f, .81f, .69f), roof = new Color(.36f, .42f, .44f), trim = new Color(.30f, .22f, .17f), masonry = true };
            House(b, d, m, null, rng, map, c, yaw, len, wid, 1, 1.15f, look, 0, false, 8.4f * u, true);
            var apse = c - toward * (len / 2);
            float g = Height(apse);
            var stone = new Color(.84f, .78f, .66f);
            Prism(b, new Vector3(apse.x, g - 2 * u, apse.y), yaw, 8, wid * .5f, wid * .48f, 10.6f * u, stone, Stone, false);
            Prism(b, new Vector3(apse.x, g + 8.6f * u, apse.y), yaw, 8, wid * .56f, 0, 5 * u, look.roof, Tile, false);
            keep.Add(new Vector3(c.x, c.y, len * .58f));
            keep.Add(new Vector3(apse.x, apse.y, wid * .6f));
        }

        // Grand skyline: two uneven, wide campaniles on the citadel joined by a domed hall. Warm
        // stone, verdigris copper caps, amber high windows and lit lanterns that carry at dusk.
        private static readonly Color Copper = new(.30f, .52f, .50f), Slate = new(.33f, .41f, .50f), Ochre = new(.93f, .79f, .58f);

        private void Campaniles(Builder b, Builder d, Builder m, Random rng, GroundMap map, List<Vector3> keep)
        {
            var axis = Perp(toward);
            float yaw = Mathf.Atan2(toward.y, toward.x), k = u, gap = 34 * k;
            var a = ClampIn(ridge + axis * gap * .5f, .8f);
            var c = ClampIn(ridge - axis * gap * .5f, .8f);
            Campanile(b, d, m, map, a, yaw, 6.8f * k, 67 * k, 0);
            Campanile(b, d, m, map, c, yaw + .08f, 5.8f * k, 50 * k, 1);
            keep.Add(new Vector3(a.x, a.y, 9.5f * k));
            keep.Add(new Vector3(c.x, c.y, 8.5f * k));
            // The hall between them, under a copper dome on a drum of lit windows.
            var mid = (a + c) / 2;
            float len = (a - c).magnitude - 13 * k, wid = 15 * k;
            var look = new Look { wall = Ochre, roof = Slate, trim = new Color(.32f, .24f, .18f), masonry = true };
            float hallYaw = Mathf.Atan2(axis.y, axis.x);
            House(b, d, m, null, rng, map, mid, hallYaw, len, wid, 1, .55f, look, 0, false, 11 * k, true);
            float g = Footprint(mid, hallYaw, len, wid, out _) + .35f * k + 11 * k + wid * .5f * .55f;
            var foot = new Vector3(mid.x, g - 1.5f * k, mid.y);
            Prism(b, foot, yaw, 12, 6.2f * k, 6.2f * k, 4.5f * k, Ochre, Stone, false);
            for (int i = 0; i < 12; i++)
            {
                float q = yaw + (i + .5f) * Mathf.PI / 6;
                var n = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q));
                Arch(b, foot + Vector3.up * 1.4f * k + n * 6.05f * k, Vector3.Cross(Vector3.up, n), .7f * k, 1.6f * k, new Color(.12f, .1f, .1f), Glass, .02f);
            }
            Dome(b, foot + Vector3.up * 4.5f * k, yaw, 6.6f * k, 6.2f * k, Copper);
            Prism(b, foot + Vector3.up * 10.4f * k, yaw, 8, 1.3f * k, 1.1f * k, 2.2f * k, new Color(.2f, .16f, .12f), Glass, true);
            Prism(b, foot + Vector3.up * 12.6f * k, yaw, 8, 1.5f * k, 0, 2.6f * k, Copper, Tile, false);
            map.Box(mid, toward, wid * .5f, len * .5f, 26 * k, 2 * u);
        }

        // Highest and lowest ground under a rectangle, sampled like House.
        private float Footprint(Vector2 c, float yaw, float w, float dd, out float low)
        {
            var ax = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
            var az = Perp(ax);
            float high = float.MinValue;
            low = float.MaxValue;
            for (int i = 0; i < 9; i++)
            {
                float g = Height(c + ax * (w * .5f * (i % 3 - 1)) + az * (dd * .5f * (i / 3 - 1)));
                low = Mathf.Min(low, g);
                high = Mathf.Max(high, g);
            }
            return high;
        }

        // A smooth copper dome from stacked rings.
        private static void Dome(Builder b, Vector3 foot, float yaw, float r, float h, Color col)
        {
            const int rings = 5;
            for (int i = 0; i < rings; i++)
            {
                float t0 = i / (float)rings, t1 = (i + 1) / (float)rings;
                float r0 = r * Mathf.Cos(t0 * Mathf.PI / 2), r1 = i + 1 == rings ? 0 : r * Mathf.Cos(t1 * Mathf.PI / 2);
                float y0 = h * Mathf.Sin(t0 * Mathf.PI / 2), y1 = h * Mathf.Sin(t1 * Mathf.PI / 2);
                Prism(b, foot + Vector3.up * y0, yaw, 16, r0, r1, y1 - y0, col, Tile, false);
            }
        }

        private void Campanile(Builder b, Builder d, Builder m, GroundMap map, Vector2 at, float yaw, float h, float shaft, int which)
        {
            float k = u, g = Height(at), root2 = 1.41421f;
            var foot = new Vector3(at.x, g - 3 * k, at.y);
            var band = Shade(Ochre, .86f);
            var X = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            var Z = new Vector3(-X.z, 0, X.x);
            // Shaft with a battered base, corner pilasters and string courses.
            Prism(b, foot, yaw, 4, (h + .6f * k) * root2, h * root2, 6 * k, band, Stone, false);
            Prism(b, foot + Vector3.up * 6 * k, yaw, 4, h * root2, h * root2, shaft - 6 * k, Ochre, Stone, false);
            for (float y = 14 * k; y < shaft - 12 * k; y += 11 * k)
                Prism(b, foot + Vector3.up * y, yaw, 4, (h + .35f * k) * root2, (h + .35f * k) * root2, .7f * k, band, Stone, true);
            for (int f = 0; f < 4; f++)
            {
                var nrm = f switch { 0 => X, 1 => Z, 2 => -X, _ => -Z };
                var t = Vector3.Cross(Vector3.up, nrm);
                Box(b, foot + Vector3.up * (shaft * .5f + 3 * k) + nrm * h + t * (h - .45f * k), t * .5f * k, Vector3.up * (shaft * .5f - 3 * k), nrm * .25f * k, band, Stone);
                // Amber high windows climbing the shaft, a tall pair under the belfry.
                for (float y = 18 * k; y < shaft - 12 * k; y += 11 * k)
                    Arch(b, foot + Vector3.up * y + nrm * (h + .05f * k), t, .55f * k, 2.2f * k, new Color(.12f, .1f, .1f), Glass, .03f + .25f * Hash01(f * 31 + Mathf.RoundToInt(y / k) + which * 7));
                for (int s = -1; s <= 1; s += 2)
                    Arch(b, foot + Vector3.up * (shaft - 7.5f * k) + nrm * (h + .05f * k) + t * s * 1.6f * k, t, .6f * k, 2.6f * k, new Color(.12f, .1f, .1f), Glass, .02f);
            }
            // Open belfry: three lit arches a face, under a cornice.
            var belfry = foot + Vector3.up * shaft;
            Prism(b, belfry, yaw, 4, (h + .5f * k) * root2, (h + .5f * k) * root2, 1.1f * k, band, Stone, true);
            // Tall enough that the lit arches still cover a few pixels at 35-40 km.
            Prism(b, belfry + Vector3.up * 1.1f * k, yaw, 4, (h - .2f * k) * root2, (h - .2f * k) * root2, 10.5f * k, Ochre, Stone, false);
            for (int f = 0; f < 4; f++)
            {
                var nrm = f switch { 0 => X, 1 => Z, 2 => -X, _ => -Z };
                var t = Vector3.Cross(Vector3.up, nrm);
                for (int s = -1; s <= 1; s++)
                    Arch(b, belfry + Vector3.up * 5.6f * k + nrm * (h - .15f * k) + t * s * h * .6f, t, h * .25f, 3.7f * k, new Color(.1f, .08f, .08f), Glass, .01f);
            }
            var cap = belfry + Vector3.up * 11.6f * k;
            Prism(b, cap, yaw, 4, (h + .9f * k) * root2, (h + .9f * k) * root2, 1.3f * k, band, Stone, true);
            // Copper roof: a low flared pyramid, an open lantern with its beacon, and a cupola.
            cap += Vector3.up * 1.3f * k;
            Prism(b, cap, yaw, 4, (h + 1.1f * k) * root2, h * .55f * root2, 4.5f * k, which == 0 ? Copper : Slate, Tile, false);
            var lantern = cap + Vector3.up * 4.5f * k;
            // The lantern is the beacon: dark glass by day, a warm lamp from dusk that carries for tens
            // of km. The taller campanile carries a full lighthouse-sized lantern.
            float lr = which == 0 ? .5f : .4f, lh = which == 0 ? 7.5f * k : 4.2f * k;
            Prism(b, lantern, yaw + Mathf.PI / 8, 8, h * (lr + .1f), h * (lr + .1f), .8f * k, band, Stone, true);
            Prism(b, lantern + Vector3.up * .8f * k, yaw + Mathf.PI / 8, 8, h * lr, h * lr, lh, new Color(.24f, .19f, .14f), Lamp, false);
            for (int i = 0; i < 8; i++)
            {
                float q = yaw + i * Mathf.PI / 4;
                var n = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q));
                Prism(b, lantern + Vector3.up * .8f * k + n * h * (lr + .04f), q, 4, .45f * k, .45f * k, lh, band, Stone, true);
            }
            var dome = lantern + Vector3.up * (lh + .8f * k);
            Prism(b, dome, yaw + Mathf.PI / 8, 8, h * (lr + .1f), h * (lr + .1f), .6f * k, band, Stone, true);
            Dome(b, dome + Vector3.up * .6f * k, yaw, h * (lr + .1f), h * .55f, which == 0 ? Copper : Slate);
            var tip = dome + Vector3.up * (.6f * k + h * .55f);
            Prism(b, tip, yaw, 4, .14f * k, .08f * k, 4 * k, new Color(.25f, .22f, .2f), Wood, true);
            Prism(b, tip + Vector3.up * 2.4f * k, yaw, 6, .55f * k, .55f * k, .8f * k, new Color(.86f, .7f, .36f), Stone, true);
            if (which == 0) Flag(m, tip + Vector3.up * 4 * k, X3(Turn(side, .4f)), 9 * k, 1.9f * k, Pennants[3], .6f);
            map.Box(at, new Vector2(X.x, X.z), h + .9f * k, h + .9f * k, shaft + 30 * k, 2 * u);
        }

        // Hamlet: a small chapel with an open bell-cote on its west gable and one lit window.
        private void Chapel(Builder b, Builder d, Builder m, Random rng, GroundMap map, List<Vector3> keep)
        {
            float yaw = Mathf.Atan2(toward.y, toward.x), k = u, len = 13 * k, wid = 7.5f * k;
            var c = ridge;
            var look = new Look { wall = new Color(.9f, .86f, .76f), roof = new Color(.42f, .36f, .32f), trim = new Color(.3f, .22f, .17f), masonry = true };
            House(b, d, m, null, rng, map, c, yaw, len, wid, 1, .95f, look, 0, false, 5.2f * k, true);
            keep.Add(new Vector3(c.x, c.y, len * .62f));
            float high = Footprint(c, yaw, len, wid, out float low);
            var X = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            var Z = new Vector3(-X.z, 0, X.x);
            float eave = high + .35f * k + 5.2f * k, apex = eave + wid * .5f * .95f;
            var gable = new Vector3(c.x, 0, c.y) + X * len * .5f;
            var stone = new Color(.86f, .8f, .68f);
            // Two piers, a lintel and a little pitched roof, with the bell hanging between.
            for (int s = -1; s <= 1; s += 2)
                Box(b, gable + Vector3.up * (apex + 1.4f * k) + Z * s * 1.05f * k - X * .2f * k, Z * .28f * k, Vector3.up * 1.6f * k, X * .38f * k, stone, Stone);
            Box(b, gable + Vector3.up * (apex + 3.2f * k) - X * .2f * k, Z * 1.5f * k, Vector3.up * .25f * k, X * .45f * k, stone, Stone);
            Prism(b, gable + Vector3.up * (apex + 3.45f * k) - X * .2f * k, yaw, 4, 1.6f * k * 1.41421f, 0, 1.4f * k, look.roof, Tile, false);
            Prism(b, gable + Vector3.up * (apex + .9f * k) - X * .2f * k, yaw, 8, .5f * k, .25f * k, .9f * k, new Color(.55f, .42f, .22f), Stone, true);
            Quad(b, gable + Vector3.up * (eave + 1.2f * k) + X * .06f * k, Z * .7f * k, Vector3.up * 1.4f * k, new Color(.12f, .1f, .1f), Glass, .02f);
            map.Box(c, new Vector2(X.x, X.z), len * .5f, wid * .5f, apex - low + 5 * k, 1.5f * u);
        }

        private void Tower(Builder b, Builder d, Builder m, Vector2 at, float yaw, GroundMap map)
        {
            float k = u, g = Height(at), h = 4.5f * k, root2 = 1.41421f;
            var foot = new Vector3(at.x, g - 3 * k, at.y);
            var stone = new Color(.88f, .81f, .66f);
            var band = new Color(.76f, .70f, .60f);
            var spire = new Color(.74f, .30f, .15f);
            Prism(b, foot, yaw, 4, h * root2, (h - .25f * k) * root2, 37 * k, stone, Stone, false);
            for (int i = 0; i < 3; i++)
                Prism(b, foot + Vector3.up * (13 + 10 * i) * k, yaw, 4, (h + .3f * k) * root2, (h + .3f * k) * root2, .8f * k, band, Stone, true);
            var X = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            var Z = new Vector3(-X.z, 0, X.x);
            for (int f = 0; f < 4; f++)
            {
                var nrm = f switch { 0 => X, 1 => Z, 2 => -X, _ => -Z };
                var t = Vector3.Cross(Vector3.up, nrm);
                float face = h - .25f * k;
                // Belfry arches glow at night; a clock face and louvres below.
                for (int s = -1; s <= 1; s += 2)
                    Arch(b, foot + Vector3.up * 32 * k + nrm * (face + .06f * k) + t * s * 1.3f * k, t, .7f * k, 2.4f * k, new Color(.12f, .1f, .12f), Glass, .01f);
                var clock = foot + Vector3.up * 26.5f * k + nrm * (face + .1f * k);
                Disc(d, clock, nrm, 1.8f * k, new Color(.93f, .90f, .80f), Stone);
                Disc(d, clock + nrm * .12f * k, nrm, 1.95f * k, new Color(.30f, .24f, .18f), Wood, 1.6f * k);
                Quad(d, clock + nrm * .16f * k + Vector3.up * .55f * k, t * .09f * k, Vector3.up * .6f * k, new Color(.15f, .12f, .1f), Wood);
                Quad(d, clock + nrm * .16f * k + t * .45f * k, t * .5f * k, Vector3.up * .08f * k, new Color(.15f, .12f, .1f), Wood);
                Arch(d, foot + Vector3.up * 18 * k + nrm * (face + .08f * k), t, .5f * k, 1.4f * k, new Color(.2f, .24f, .3f), Glass, .4f);
            }
            var top = foot + Vector3.up * 37 * k;
            Prism(b, top, yaw, 4, (h + .55f * k) * root2, (h + .55f * k) * root2, 1.2f * k, band, Stone, true);
            top += Vector3.up * 1.2f * k;
            // Spire: a flared skirt, a tall octagonal needle and four corner pinnacles.
            Prism(b, top, yaw + Mathf.PI / 8, 8, h * 1.04f, h * .8f, 4 * k, spire, Tile, false);
            Prism(b, top + Vector3.up * 4 * k, yaw + Mathf.PI / 8, 8, h * .8f, 0, 38 * k, spire, Tile, false);
            for (int i = 0; i < 4; i++)
            {
                float a = yaw + (i + .5f) * Mathf.PI / 2;
                var corner = top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * h * root2 * .9f;
                Prism(b, corner, a, 4, .75f * k, .65f * k, 1.6f * k, band, Stone, true);
                Prism(b, corner + Vector3.up * 1.6f * k, a, 4, .75f * k, 0, 7 * k, spire, Tile, false);
            }
            for (int f = 0; f < 4; f++)
            {
                var nrm = f switch { 0 => X, 1 => Z, 2 => -X, _ => -Z };
                var t = Vector3.Cross(Vector3.up, nrm);
                var c = top + Vector3.up * 9 * k + nrm * h * .62f;
                Box(d, c, t * .9f * k, Vector3.up * 1.3f * k, nrm * 1.1f * k, band, Stone);
                d.F(spire, Tile, 0, c + Vector3.up * 1.3f * k - t * 1.1f * k + nrm * 1.2f * k, c + Vector3.up * 1.3f * k + t * 1.1f * k + nrm * 1.2f * k, c + Vector3.up * 2.6f * k + nrm * .4f * k);
                Quad(b, c + nrm * 1.14f * k, t * .5f * k, Vector3.up * .8f * k, new Color(.2f, .24f, .3f), Glass, .2f);
            }
            var tip = top + Vector3.up * 42 * k;
            var metal = new Color(.25f, .22f, .2f);
            Prism(b, tip - Vector3.up * k, yaw, 4, .14f * k, .1f * k, 6 * k, metal, Wood, true);
            Prism(b, tip + Vector3.up * .3f * k, yaw, 6, .6f * k, .6f * k, .9f * k, new Color(.86f, .7f, .36f), Stone, true);
            Flag(m, tip + Vector3.up * 4.9f * k, X3(Turn(side, .4f)), 8 * k, 1.7f * k, Pennants[0], 0);
            map.Box(at, new Vector2(X.x, X.z), h + .5f * k, h + .5f * k, 78 * k, 2 * u);
        }

        private static void Arch(Builder b, Vector3 c, Vector3 t, float w, float h, Color col, int cls, float tag)
        {
            Quad(b, c, t * w, Vector3.up * h, col, cls, tag);
            b.F(col, cls, tag, c + Vector3.up * h - t * w, c + Vector3.up * h + t * w, c + Vector3.up * (h + w * 1.15f));
        }

        private static void Disc(Builder b, Vector3 c, Vector3 n, float r, Color col, int cls, float hole = 0, float tag = 0)
        {
            var t = Vector3.Cross(Vector3.up, n).normalized;
            var up = Vector3.Cross(n, t);
            const int sides = 16;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides, e = (i + 1) * Mathf.PI * 2 / sides;
                Vector3 da = t * Mathf.Cos(a) + up * Mathf.Sin(a), de = t * Mathf.Cos(e) + up * Mathf.Sin(e);
                if (hole > 0) b.F(col, cls, tag, c + da * hole, c + de * hole, c + de * r, c + da * r);
                else b.F(col, cls, tag, c, c + da * r, c + de * r);
            }
        }

        private void Windmill(Builder b, Builder d, Builder m, Random rng, GroundMap map, List<Vector3> keep)
        {
            float k = u, g = Height(mill);
            var foot = new Vector3(mill.x, g - 2 * k, mill.y);
            var face = Turn(toward, Rand(rng, -.5f, .5f));
            var F = X3(face);
            var S = Vector3.Cross(Vector3.up, F);
            float yaw = Mathf.Atan2(face.y, face.x);
            var wall = new Color(.93f, .90f, .82f);
            var wood = new Color(.36f, .26f, .19f);
            Prism(b, foot, yaw, 8, 4.7f * k, 4.6f * k, 4.4f * k, new Color(.70f, .64f, .55f), Stone, false);
            Prism(b, foot + Vector3.up * 4.4f * k, yaw, 8, 4.4f * k, 3.3f * k, 14 * k, wall, Plaster, false);
            var top = foot + Vector3.up * 18.4f * k;
            Prism(b, top, yaw, 8, 3.55f * k, 3.55f * k, .6f * k, wood, Wood, false);
            Prism(b, top + Vector3.up * .6f * k, yaw, 8, 3.8f * k, .25f * k, 4.2f * k, new Color(.46f, .32f, .22f), Tile, true);
            // Door, a gallery of small windows and an axle box.
            Quad(d, foot + Vector3.up * 5.6f * k + F * 4.25f * k, S * .7f * k, Vector3.up * 1.2f * k, wood, Wood);
            for (int i = 0; i < 3; i++)
            {
                var dir = X3(Turn(face, (i - 1) * 1.9f));
                Quad(b, foot + Vector3.up * (9.5f + 3.4f * i) * k + dir * (4.05f - .26f * i) * k, Vector3.Cross(Vector3.up, dir) * .45f * k, Vector3.up * .65f * k, new Color(.2f, .24f, .3f), Glass, Rand(rng, 0, 1));
            }
            var hubBase = top + Vector3.up * 1.7f * k;
            Box(b, hubBase + F * 2.4f * k, S * .45f * k, Vector3.up * .45f * k, F * 2.4f * k, wood, Wood);
            var hub = hubBase + F * 4.6f * k;
            // Four lattice sails turning slowly about the axle.
            m.Pivot = new Vector4(hub.x, hub.y, hub.z, 1);
            m.Axis = new Vector4(F.x, F.y, F.z, .5f);
            Box(m, hub, S * .6f * k, Vector3.up * .6f * k, F * .4f * k, wood, Wood);
            for (int s = 0; s < 4; s++)
            {
                float a = s * Mathf.PI / 2 + .35f;
                var dir = S * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                var across = Vector3.Cross(F, dir);
                Box(m, hub + dir * 6.6f * k, dir * 6.6f * k, across * .16f * k, F * .16f * k, wood, Wood);
                var sail = hub + dir * 7.6f * k + across * 1.35f * k + F * .25f * k;
                Quad(m, sail, dir * 5.4f * k, across * 1.15f * k, new Color(.95f, .92f, .84f), Cloth);
                for (int j = 0; j < 5; j++)
                    Box(m, hub + dir * (2.6f + 2.6f * j) * k + across * 1.35f * k + F * .34f * k, dir * .07f * k, across * 1.3f * k, F * .07f * k, wood, Wood);
                Box(m, hub + dir * 7.6f * k + across * 2.55f * k + F * .34f * k, dir * 5.4f * k, across * .07f * k, F * .07f * k, wood, Wood);
            }
            m.Pivot = m.Axis = Vector4.zero;
            Flag(m, top + Vector3.up * 6.8f * k - F * .3f * k, -F, 3.2f * k, .9f * k, Pennants[3], 1.3f);
            Prism(b, top + Vector3.up * 4.6f * k - F * .3f * k, 0, 4, .08f * k, .06f * k, 2.4f * k, wood, Wood, true);
            map.Box(mill, face, 4.6f * k, 4.6f * k, 24 * k, 1.5f * u);
            keep.Add(new Vector3(mill.x, mill.y, 9 * k));
        }

        private void Flag(Builder m, Vector3 pole, Vector3 dir, float len, float width, Color col, float phase)
        {
            dir.y = 0;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.right;
            var normal = Vector3.Cross(dir, Vector3.up);
            m.Pivot = new Vector4(pole.x, pole.y, pole.z, 3);
            m.Axis = new Vector4(normal.x, normal.y, normal.z, phase);
            const int seg = 6;
            for (int i = 0; i < seg; i++)
            {
                float t0 = i / (float)seg, t1 = (i + 1) / (float)seg;
                float w0 = width * (1 - t0 * .85f) * .5f, w1 = width * (1 - t1 * .85f) * .5f;
                Vector3 c0 = pole + dir * len * t0 - Vector3.up * (width * .5f + len * .05f * t0), c1 = pole + dir * len * t1 - Vector3.up * (width * .5f + len * .05f * t1);
                m.F(col, Cloth, 0, c0 - Vector3.up * w0, c1 - Vector3.up * w1, c1 + Vector3.up * w1, c0 + Vector3.up * w0);
            }
            m.Pivot = m.Axis = Vector4.zero;
        }

        // The square: a fountain, market stalls under striped awnings, benches.
        private void Square(Builder b, Builder d, Random rng, List<Vector3> keep)
        {
            float k = u, g = Height(plaza);
            var stone = new Color(.78f, .72f, .62f);
            var c = new Vector3(plaza.x, g, plaza.y);
            Prism(b, c - Vector3.up * .5f * k, 0, 8, 3.6f * k, 3.6f * k, 1.5f * k, stone, Stone, false);
            Prism(b, c - Vector3.up * .5f * k, 0, 8, 3.1f * k, 3.1f * k, 1.5f * k, stone, Stone, false);
            Disc(b, c + Vector3.up * .8f * k, Vector3.up, 3.15f * k, new Color(.22f, .3f, .36f), Glass, 0, 1);
            Prism(b, c, 0, 6, .5f * k, .4f * k, 3.2f * k, stone, Stone, true);
            Prism(b, c + Vector3.up * 3.2f * k, 0, 8, 1.4f * k, .3f * k, .5f * k, stone, Stone, true);
            keep.Add(new Vector3(plaza.x, plaza.y, 5 * k));
            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.Atan2(toward.y, toward.x) + Mathf.PI * (.45f + .5f * i) + Rand(rng, -.2f, .2f);
                var at = plaza + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 13 * k;
                if (!Free(at, 2.5f * k, keep)) continue;
                Stall(d, rng, Surface(at), a + Mathf.PI / 2);
                keep.Add(new Vector3(at.x, at.y, 3 * k));
            }
            for (int i = 0; i < 2; i++)
            {
                float a = Mathf.Atan2(toward.y, toward.x) + (i == 0 ? 1 : -1) * 1.1f;
                var at = plaza + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 7.5f * k;
                var dir = X3(Perp(new Vector2(Mathf.Cos(a), Mathf.Sin(a))));
                var s = Surface(at);
                var wood = new Color(.42f, .30f, .2f);
                Box(d, s + Vector3.up * .5f * k, dir * 1.3f * k, Vector3.up * .06f * k, Vector3.Cross(dir, Vector3.up) * .3f * k, wood, Wood);
                Box(d, s + Vector3.up * .25f * k, dir * 1.1f * k, Vector3.up * .25f * k, Vector3.Cross(dir, Vector3.up) * .08f * k, wood, Wood);
            }
        }

        private void Stall(Builder d, Random rng, Vector3 at, float yaw)
        {
            float k = u;
            var X = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            var Z = new Vector3(-X.z, 0, X.x);
            var wood = new Color(.45f, .32f, .22f);
            Box(d, at + Vector3.up * .5f * k, X * 1.3f * k, Vector3.up * .5f * k, Z * .5f * k, wood, Wood);
            for (int i = 0; i < 4; i++)
                Box(d, at + X * ((i & 1) == 0 ? -1.2f : 1.2f) * k + Z * ((i & 2) == 0 ? -.6f : .6f) * k + Vector3.up * 1.15f * k,
                    X * .06f * k, Vector3.up * 1.15f * k, Z * .06f * k, wood, Wood);
            Color c1 = Pennants[rng.Next(Pennants.Length)], c2 = new(.95f, .93f, .86f);
            for (int s = 0; s < 6; s++)
            {
                float x0 = -1.45f + .4833f * s, x1 = x0 + .4833f;
                d.F(s % 2 == 0 ? c1 : c2, Cloth, 0, at + (X * x0 + Z * -1f + Vector3.up * 2.05f) * k, at + (X * x1 + Z * -1f + Vector3.up * 2.05f) * k,
                    at + (X * x1 + Z * .75f + Vector3.up * 2.55f) * k, at + (X * x0 + Z * .75f + Vector3.up * 2.55f) * k);
            }
            for (int i = 0; i < 5; i++)
                Box(d, at + (X * Rand(rng, -1f, 1f) + Vector3.up * 1.08f + Z * Rand(rng, -.2f, .2f)) * k, X * .18f * k, Vector3.up * .08f * k, Z * .18f * k,
                    Pennants[rng.Next(Pennants.Length)], Bloom);
        }

        // Rows of houses on both sides of the lanes, fronts to the lane; bunting across the high street.
        private void Houses(Builder b, Builder d, Builder m, Cards shrubs, Random rng, GroundMap map, List<Vector3> keep)
        {
            int placed = 0;
            var fronts = new List<(float s, int side, Vector3 eave)>();
            for (int li = 0; li < lanes.Count && placed < houses; li++)
            {
                var lane = lanes[li];
                if (!lane.paved) continue;
                float total = Length(lane.p);
                for (int sideSign = -1; sideSign <= 1 && placed < houses; sideSign += 2)
                {
                    float s = li == 0 ? 10 * u : 5 * u;
                    while (s < total - 3 * u && placed < houses)
                    {
                        Along(lane.p, s, out var at, out var tan);
                        var nrm = Perp(tan) * sideSign;
                        float w = Rand(rng, 7.5f, 12.5f) * u, dd = Rand(rng, 6.5f, 9f) * u;
                        bool gableFront = rng.NextDouble() < .28;
                        float along = gableFront ? dd : w, deep = gableFront ? w : dd;
                        var c = at + nrm * (lane.half + deep / 2 + Rand(rng, .3f, 1.4f) * u);
                        float radius = .5f * Mathf.Sqrt(along * along + deep * deep);
                        if (Free(c, radius * .88f, keep) && LaneGap(c, li) > deep * .5f + .5f * u && Inside(c, .82f) && Inside(c + nrm * deep * .5f, .86f))
                        {
                            float yaw = Mathf.Atan2(tan.y, tan.x) + (gableFront ? Mathf.PI / 2 : 0);
                            var ax = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
                            var az = Perp(ax);
                            var toLane = -nrm;
                            float[] facing4 = { Vector2.Dot(-az, toLane), Vector2.Dot(az, toLane), Vector2.Dot(-ax, toLane), Vector2.Dot(ax, toLane) };
                            int door = 0;
                            for (int f = 1; f < 4; f++)
                                if (facing4[f] > facing4[door]) door = f;
                            int storeys = rng.NextDouble() < .2 ? 1 : rng.NextDouble() < .78 ? 2 : 3;
                            if (li == 0 && s < 60 * u && storeys < 3 && rng.NextDouble() < .5) storeys++;
                            var eave = House(b, d, m, shrubs, rng, map, c, yaw, w, dd, storeys, Rand(rng, .75f, 1.1f), NewLook(rng), door, true);
                            keep.Add(new Vector3(c.x, c.y, radius * .92f));
                            placed++;
                            if (li == 0) fronts.Add((s, sideSign, eave));
                            s += along + Rand(rng, .3f, 3f) * u;
                        }
                        else s += 2.5f * u;
                    }
                }
            }
            // Bunting between facing eaves on the high street.
            int strings = 0;
            foreach (var f in fronts)
            {
                if (strings >= 5) break;
                foreach (var g in fronts)
                    if (g.side > f.side && Mathf.Abs(g.s - f.s) < 9 * u && rng.NextDouble() < .6)
                    {
                        Bunting(m, rng, f.eave, g.eave);
                        strings++;
                        break;
                    }
            }
        }

        private void Bunting(Builder m, Random rng, Vector3 a, Vector3 b)
        {
            float k = u, len = (b - a).magnitude;
            if (len < 4 * k || len > 40 * k) return;
            int n = Mathf.Max(4, Mathf.RoundToInt(len / (1.7f * k)));
            var dir = (b - a) / len;
            float sag = len * .08f;
            Vector3 At(float t) => Vector3.Lerp(a, b, t) - Vector3.up * sag * 4 * t * (1 - t);
            var line = new Color(.3f, .27f, .24f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 p0 = At(i / 8f), p1 = At((i + 1) / 8f);
                m.F(line, Wood, 0, p0, p1, p1 - Vector3.up * .05f * k, p0 - Vector3.up * .05f * k);
            }
            int c0 = rng.Next(Pennants.Length);
            for (int i = 0; i < n; i++)
            {
                float t0 = (i + .12f) / n, t1 = (i + .88f) / n, tm = (i + .5f) / n;
                var mid = At(tm);
                m.Pivot = new Vector4(mid.x, mid.y, mid.z, 2);
                m.Axis = new Vector4(dir.x, dir.y, dir.z, i * .9f + Rand(rng, 0, 2));
                m.F(Pennants[(c0 + i) % Pennants.Length], Cloth, 0, At(t0), At(t1), mid - Vector3.up * 1.1f * k);
            }
            m.Pivot = m.Axis = Vector4.zero;
        }

        // A house standing on a stone plinth that follows the slope; returns the middle of its front eave.
        private Vector3 House(Builder b, Builder d, Builder m, Cards shrubs, Random rng, GroundMap map, Vector2 c, float yaw, float w, float dd, int storeys,
            float pitch, Look look, int doorSide, bool wing, float storeyH = 0, bool church = false)
        {
            var ax = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
            var az = Perp(ax);
            var X = X3(ax);
            var Z = X3(az);
            float hw = w / 2, hd = dd / 2, low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < 9; i++)
            {
                float g = Height(c + ax * (hw * (i % 3 - 1)) + az * (hd * (i / 3 - 1)));
                low = Mathf.Min(low, g);
                high = Mathf.Max(high, g);
            }
            float sh = storeyH > 0 ? storeyH : 3.1f * u;
            float floor = high + .35f * u, foot = low - 1.6f * u, eave = floor + storeys * sh, rise = hd * pitch;
            Vector3 P(float x, float z, float y) => new(c.x + ax.x * x + az.x * z, y, c.y + ax.y * x + az.y * z);
            var stone = Jitter(rng, new Color(.68f, .62f, .54f), .03f);
            Box(b, P(0, 0, (foot + floor) / 2), X * (hw + .3f * u), Vector3.up * ((floor - foot) / 2), Z * (hd + .3f * u), stone, Stone);
            int wallCls = look.masonry ? Stone : Plaster;
            var wallLow = look.wall;
            wallLow.a = .64f;
            var wallHigh = look.wall;
            wallHigh.a = 1;
            Vector3[] corner = { P(-hw, -hd, 0), P(hw, -hd, 0), P(hw, hd, 0), P(-hw, hd, 0) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a0 = corner[i], a1 = corner[(i + 1) % 4];
                b.F4(a0 + Vector3.up * floor, a1 + Vector3.up * floor, a1 + Vector3.up * eave, a0 + Vector3.up * eave, wallLow, wallLow, wallHigh, wallHigh, wallCls);
            }
            b.F(wallHigh, wallCls, 0, P(-hw, -hd, eave), P(-hw, hd, eave), P(-hw, 0, eave + rise));
            b.F(wallHigh, wallCls, 0, P(hw, hd, eave), P(hw, -hd, eave), P(hw, 0, eave + rise));
            Roof(b, P, X, hw, hd, eave, rise, look.roof);
            if (!church && rng.NextDouble() < .7)
            {
                float x = Rand(rng, -.65f, .65f) * hw, z = (rng.NextDouble() < .5 ? -1 : 1) * Rand(rng, .2f, .55f) * hd;
                float roofY = eave + rise * (1 - Mathf.Abs(z) / hd), top = eave + rise + Rand(rng, 1.2f, 2.4f) * u;
                var brick = rng.NextDouble() < .5 ? stone : Jitter(rng, new Color(.62f, .38f, .30f), .03f);
                Box(b, P(x, z, (roofY - u + top) / 2), X * .45f * u, Vector3.up * ((top - roofY + u) / 2), Z * .45f * u, brick, Stone);
                Box(b, P(x, z, top + .12f * u), X * .62f * u, Vector3.up * .12f * u, Z * .62f * u, Shade(stone, .78f), Stone);
            }
            map.Box(c, ax, hw + .35f * u, hd + .35f * u, eave + rise * .6f - low, 1.6f * u);
            Facade(b, d, rng, P(0, -hd, 0), X, -Z, w, floor, storeys, sh, look, doorSide == 0, church, 0, 0);
            Facade(b, d, rng, P(0, hd, 0), -X, Z, w, floor, storeys, sh, look, doorSide == 1, church, 0, 0);
            Facade(b, d, rng, P(-hw, 0, 0), -Z, -X, dd, floor, storeys, sh, look, doorSide == 2, church, rise, eave);
            Facade(b, d, rng, P(hw, 0, 0), Z, X, dd, floor, storeys, sh, look, doorSide == 3, church, rise, eave);
            Vector3 front = doorSide switch
            {
                0 => P(0, -hd - u, eave),
                1 => P(0, hd + u, eave),
                2 => P(-hw - .7f * u, 0, eave + rise * .25f),
                _ => P(hw + .7f * u, 0, eave + rise * .25f)
            };
            if (shrubs != null && rng.NextDouble() < .6)
            {
                var f = front;
                var corner2 = new Vector2(f.x, f.z) + ax * Rand(rng, -hw, hw) * .8f;
                Shrub(shrubs, rng, Surface(corner2), u * Rand(rng, .9f, 1.5f));
            }
            if (wing && rng.NextDouble() < .35 && storeys > 1)
            {
                float back = doorSide == 1 ? -1 : 1;
                float wl = dd * Rand(rng, .7f, 1f), wd = w * Rand(rng, .38f, .5f);
                var wc = c + az * back * (hd + wl / 2 - .4f * u) + ax * (rng.NextDouble() < .5 ? -1 : 1) * (hw - wd / 2);
                if (doorSide < 2 && Inside(wc, .82f) && LaneGap(wc) > wl * .5f)
                    House(b, d, m, null, rng, map, wc, yaw + Mathf.PI / 2, wl, wd, storeys - 1, pitch, look, -1, false);
            }
            return front;
        }

        private void Roof(Builder b, Func<float, float, float, Vector3> P, Vector3 X, float hw, float hd, float eave, float rise, Color roof)
        {
            float ov = 1.05f * u, ovx = .75f * u, th = .32f * u, slope = rise / hd;
            float ex = hw + ovx, ez = hd + ov, yl = eave - ov * slope, yr = eave + rise + th * .5f;
            Vector3 a0 = P(-ex, -ez, yl), a1 = P(ex, -ez, yl), r0 = P(-ex, 0, yr), r1 = P(ex, 0, yr), b0 = P(-ex, ez, yl), b1 = P(ex, ez, yl);
            var dn = Vector3.down * th;
            var under = new Color(.36f, .27f, .2f);
            var edge = Shade(roof, .78f);
            b.F(roof, Tile, 0, a0, a1, r1, r0);
            b.F(Shade(roof, .96f), Tile, 0, b1, b0, r0, r1);
            b.F(under, Wood, 0, a0 + dn, r0 + dn, r1 + dn, a1 + dn);
            b.F(under, Wood, 0, b0 + dn, b1 + dn, r1 + dn, r0 + dn);
            b.F(under, Wood, 0, a0, a1, a1 + dn, a0 + dn);
            b.F(under, Wood, 0, b0, b1, b1 + dn, b0 + dn);
            b.F(edge, Tile, 0, a0, r0, r0 + dn, a0 + dn);
            b.F(edge, Tile, 0, a1, r1, r1 + dn, a1 + dn);
            b.F(edge, Tile, 0, b0, r0, r0 + dn, b0 + dn);
            b.F(edge, Tile, 0, b1, r1, r1 + dn, b1 + dn);
            Box(b, (r0 + r1) / 2 + Vector3.up * th * .35f, X * ex, Vector3.up * th * .45f, Vector3.Cross(X, Vector3.up) * th * .75f, Shade(roof, .72f), Tile);
        }

        private void Facade(Builder b, Builder d, Random rng, Vector3 o, Vector3 along, Vector3 outward, float width, float floor, int storeys, float sh,
            Look look, bool door, bool church, float rise, float eave)
        {
            int bays = Mathf.Max(1, Mathf.FloorToInt((width / u - .6f) / (church ? 4.4f : 2.7f)));
            float step = width / bays;
            int doorBay = door ? rng.Next(bays) : -1;
            for (int s = 0; s < storeys; s++)
            for (int k = 0; k < bays; k++)
            {
                var at = o + along * (-width / 2 + step * (k + .5f)) + Vector3.up * (floor + s * sh);
                if (s == 0 && k == doorBay) Door(b, d, rng, at, along, outward, look, church);
                else if (church) TallWindow(b, d, at + Vector3.up * sh * .5f, along, outward, sh);
                else if (rng.NextDouble() < .9) Window(b, d, rng, at + Vector3.up * sh * .55f, along, outward, look, 1);
            }
            if (rise > 0 && !church) Window(b, d, rng, o + Vector3.up * (eave + rise * .38f), along, outward, look, .72f);
            if (look.timber && storeys > 1) Timber(d, o, along, outward, width, floor + sh, floor + storeys * sh, bays, step, sh);
        }

        private void Window(Builder b, Builder d, Random rng, Vector3 c, Vector3 al, Vector3 n, Look look, float scale)
        {
            float k = u * scale, w = .5f * k, h = .7f * k;
            var up = Vector3.up;
            Box(d, c + n * .05f * u, al * (w + .12f * k), up * (h + .12f * k), n * .05f * u, look.trim, Wood, true);
            Quad(b, c + n * .125f * u, al * w, up * h, new Color(.2f, .24f, .3f), Glass, (float)rng.NextDouble());
            Quad(d, c + n * .15f * u, al * .04f * k, up * h, look.trim, Wood);
            Quad(d, c + n * .15f * u + up * h * .18f, al * w, up * .04f * k, look.trim, Wood);
            Box(d, c + n * .13f * u - up * (h + .2f * k), al * (w + .2f * k), up * .07f * k, n * .13f * u, new Color(.8f, .76f, .68f), Stone, true);
            if (look.shutters)
                for (int s = -1; s <= 1; s += 2) Quad(d, c + al * s * (w + .4f * k) + n * .07f * u, al * .32f * k, up * h, look.shutter, Wood);
            if (rng.NextDouble() < look.flowers)
            {
                var box = c - up * (h + .45f * k) + n * .32f * u;
                Box(d, box, al * w, up * .17f * k, n * .2f * u, new Color(.55f, .3f, .2f), Wood, true);
                for (int i = 0; i < 6; i++)
                    Quad(d, box + al * Rand(rng, -w, w) * .9f + up * .25f * k + n * .07f * u, al * .14f * k, up * .14f * k, Pennants[rng.Next(Pennants.Length)], Bloom);
                Quad(d, box + up * .22f * k + n * .05f * u, al * w * .95f, up * .1f * k, new Color(.25f, .42f, .16f), Bloom);
            }
        }

        private void TallWindow(Builder b, Builder d, Vector3 c, Vector3 al, Vector3 n, float sh)
        {
            float w = .75f * u, h = sh * .3f;
            Arch(d, c + n * .06f * u - Vector3.up * .1f * u, al, w + .2f * u, h + .2f * u, new Color(.76f, .70f, .6f), Stone, 0);
            Arch(b, c + n * .13f * u, al, w, h, new Color(.2f, .22f, .32f), Glass, .05f);
            Quad(d, c + n * .15f * u + Vector3.up * h * .3f, al * .05f * u, Vector3.up * h * 1.1f, new Color(.25f, .2f, .16f), Wood);
            // Buttress between bays.
            Box(b, c + al * (w + 1.3f * u) + n * .45f * u - Vector3.up * sh * .25f, al * .45f * u, Vector3.up * sh * .26f, n * .45f * u, new Color(.8f, .74f, .62f), Stone, true);
        }

        private void Door(Builder b, Builder d, Random rng, Vector3 at, Vector3 al, Vector3 n, Look look, bool church)
        {
            float k = u * (church ? 1.6f : 1), w = .6f * k, h = 1.12f * k;
            var up = Vector3.up;
            var c = at + up * h;
            var stone = new Color(.8f, .75f, .66f);
            Box(d, c + n * .05f * u + up * .08f * k, al * (w + .18f * k), up * (h + .1f * k), n * .05f * u, stone, Stone, true);
            Quad(d, c + n * .12f * u, al * w, up * h, Shade(look.trim, .85f), Wood);
            Box(d, at + n * .45f * u + up * .06f * u, al * (w + .35f * k), up * .14f * u, n * .45f * u, stone, Stone, true);
            var lamp = at + al * (w + .6f * k) + up * 2.5f * k + n * .3f * u;
            Box(b, lamp, al * .14f * u, up * .2f * u, n * .14f * u, new Color(1f, .85f, .55f), Lamp);
            Box(d, lamp - n * .2f * u + up * .26f * u, al * .04f * u, up * .04f * u, n * .2f * u, new Color(.2f, .18f, .16f), Wood);
            if (!church && rng.NextDouble() < .45)
                Box(d, c + up * (h + .45f * k) + n * .45f * u, al * (w + .45f * k), up * .08f * u, n * .45f * u, look.roof, Tile, true);
        }

        private void Timber(Builder d, Vector3 o, Vector3 al, Vector3 n, float width, float y0, float y1, int bays, float step, float sh)
        {
            var col = new Color(.30f, .21f, .15f);
            float t = .13f * u;
            var face = o + n * .035f * u;
            for (float y = y0; y < y1 + .01f * u; y += sh) Quad(d, face + Vector3.up * y, al * (width / 2), Vector3.up * t, col, Wood);
            for (int k = 0; k <= bays; k++)
                Quad(d, face + al * (-width / 2 + step * k) + Vector3.up * (y0 + y1) / 2, al * t, Vector3.up * (y1 - y0) / 2, col, Wood);
            for (float y = y0; y + sh <= y1 + .01f * u; y += sh)
            for (int e = 0; e < 2; e++)
            {
                float x0 = e == 0 ? -width / 2 : width / 2, x1 = x0 + (e == 0 ? 1 : -1) * step * .45f;
                Vector3 p0 = face + al * x0 + Vector3.up * y, p1 = face + al * x1 + Vector3.up * (y + sh);
                d.F(col, Wood, 0, p0 - al * t, p0 + al * t, p1 + al * t, p1 - al * t);
            }
        }

        private void StreetLamps(Builder b, Builder d, Random rng, List<Vector3> keep)
        {
            if (lanes.Count == 0) return;
            var lane = lanes[0];
            float total = Length(lane.p), k = u;
            var iron = new Color(.2f, .18f, .17f);
            float flip = 1;
            for (float s = 8 * k; s < total; s += 22 * k)
            {
                Along(lane.p, s, out var at, out var tan);
                var p = at + Perp(tan) * flip * (lane.half + .5f * k);
                var g = Surface(p);
                var arm = X3(-Perp(tan) * flip);
                flip = -flip;
                Box(d, g + Vector3.up * 2.2f * k, Vector3.right * .09f * k, Vector3.up * 2.2f * k, Vector3.forward * .09f * k, iron, Wood);
                Box(d, g + Vector3.up * 4.3f * k + arm * .45f * k, arm * .45f * k, Vector3.up * .05f * k, Vector3.Cross(arm, Vector3.up) * .05f * k, iron, Wood);
                Box(b, g + Vector3.up * 4f * k + arm * .85f * k, Vector3.right * .2f * k, Vector3.up * .26f * k, Vector3.forward * .2f * k, new Color(1f, .85f, .55f), Lamp);
            }
        }

        // Fenced fields in rows on the outskirts.
        private void Fields(Builder d, Random rng, GroundMap map, List<Vector3> keep)
        {
            int n = Mathf.Clamp(houses / 6 + 2, 2, 7);
            var post = new Color(.42f, .32f, .22f);
            for (int i = 0, tries = 0; i < n && tries < 120; tries++)
            {
                float a = Rand(rng, 0, 6.283f);
                var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Rand(rng, .3f, .72f);
                float hw = Rand(rng, 16, 30) * u, hd = Rand(rng, 10, 18) * u;
                var ax = Turn(side, Rand(rng, -.25f, .25f));
                var az = Perp(ax);
                if (Town(p) > .2f || LaneGap(p) < hd + 2 * u || !Free(p, Mathf.Max(hw, hd) * 1.05f, keep)) continue;
                bool inside = true;
                for (int c = 0; c < 4; c++)
                    inside &= Inside(p + ax * hw * ((c & 1) == 0 ? -1 : 1) + az * hd * ((c & 2) == 0 ? -1 : 1), .86f);
                if (!inside) continue;
                map.Plot(p, ax, hw, hd, rng.NextDouble() < .55 ? .6f : 1);
                keep.Add(new Vector3(p.x, p.y, Mathf.Max(hw, hd) * .9f));
                Vector2[] cs = { p - ax * hw - az * hd, p + ax * hw - az * hd, p + ax * hw + az * hd, p - ax * hw + az * hd };
                int gate = rng.Next(4);
                for (int e = 0; e < 4; e++)
                {
                    Vector2 e0 = cs[e], e1 = cs[(e + 1) % 4];
                    float len = (e1 - e0).magnitude;
                    int posts = Mathf.Max(2, Mathf.RoundToInt(len / (4.5f * u)));
                    var dir = X3((e1 - e0) / len);
                    for (int q = 0; q <= posts; q++)
                    {
                        float t = q / (float)posts;
                        if (e == gate && t > .4f && t < .6f) continue;
                        Box(d, Surface(Vector2.Lerp(e0, e1, t)) + Vector3.up * .55f * u, Vector3.right * .09f * u, Vector3.up * .7f * u, Vector3.forward * .09f * u, post, Wood);
                        if (q == posts || (e == gate && t >= .3f && t <= .6f)) continue;
                        Vector3 a0 = Surface(Vector2.Lerp(e0, e1, t)), a1 = Surface(Vector2.Lerp(e0, e1, (q + 1f) / posts));
                        for (int r = 0; r < 2; r++)
                        {
                            float y = (.45f + .5f * r) * u;
                            d.F(post, Wood, 0, a0 + Vector3.up * y, a1 + Vector3.up * y, a1 + Vector3.up * (y + .12f * u), a0 + Vector3.up * (y + .12f * u));
                        }
                    }
                }
                i++;
            }
        }

        // ---- shapes --------------------------------------------------------------------------
        private static void Quad(Builder b, Vector3 c, Vector3 x, Vector3 y, Color col, int cls, float tag = 0) =>
            b.F(col, cls, tag, c - x - y, c + x - y, c + x + y, c - x + y);

        // A box from half-extent vectors; open leaves out the face toward -z (against a wall).
        private static void Box(Builder b, Vector3 c, Vector3 x, Vector3 y, Vector3 z, Color col, int cls, bool open = false)
        {
            Vector3 P(int i, int j, int k) => c + x * i + y * j + z * k;
            b.F(col, cls, 0, P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));
            b.F(col, cls, 0, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
            if (!open) b.F(col, cls, 0, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1));
            b.F(col, cls, 0, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1));
            b.F(col, cls, 0, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
        }

        private static void Prism(Builder b, Vector3 foot, float yaw, int sides, float r0, float r1, float height, Color c, int cls, bool cap)
        {
            var top = foot + Vector3.up * height;
            var ring = cap && r1 > 0 ? new Vector3[sides] : null;
            for (int i = 0; i < sides; i++)
            {
                float a = yaw + (i + .5f) * Mathf.PI * 2 / sides, e = yaw + (i + 1.5f) * Mathf.PI * 2 / sides;
                var da = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var de = new Vector3(Mathf.Cos(e), 0, Mathf.Sin(e));
                if (r1 <= 0) b.F(c, cls, 0, foot + da * r0, foot + de * r0, top);
                else b.F(c, cls, 0, foot + da * r0, foot + de * r0, top + de * r1, top + da * r1);
                if (ring != null) ring[i] = top + da * r1;
            }
            if (ring != null) b.F(c, cls, 0, ring);
        }

        // ---- grass, flowers and shrubs ----------------------------------------------------------
        private void Dress(Builder d, Cards shrubs, Random rng, GroundMap map, List<TreeSpot> spots, List<Vector3> ledges)
        {
            var green = new Color(.30f, .43f, .17f);
            var tip = new Color(.64f, .66f, .30f);
            float g = u;
            // A hanging fringe of grass breaks the rim line.
            int fringe = Mathf.Clamp(Mathf.RoundToInt(2 * Mathf.PI * R / (2.4f * g)), 60, 1400);
            for (int i = 0; i < fringe; i++)
            {
                float a = (i + Rand(rng, 0, .9f)) * 2 * Mathf.PI / fringe, rim = Rim(a);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var p = dir * (rim + R * Rand(rng, .002f, .006f));
                var at = new Vector3(p.x, Height(dir * rim) - R * .003f, p.y);
                Tuft(d, rng, at, g * Rand(rng, .8f, 1.6f), X3(dir) * .8f + Vector3.down * .45f, green, tip);
            }
            foreach (var t in spots)
                for (int k = 0; k < 5; k++)
                {
                    var p = t.p + Turn(Vector2.right, Rand(rng, 0, 6.283f)) * Rand(rng, .35f, 1.4f) * t.s;
                    if (Inside(p, .99f)) Tuft(d, rng, Surface(p), g * Rand(rng, .6f, 1.1f), Vector3.zero, green, tip);
                }
            var eye = toward * R * .45f;
            bool overlook = kind == Kind.Overlook;
            for (int i = 0, n = overlook ? 1700 : 1500; i < n; i++)
            {
                Vector2 p = overlook
                    ? eye + Turn(Vector2.right, Rand(rng, 0, 6.283f)) * H * 4.5f * Mathf.Pow((float)rng.NextDouble(), 1.5f)
                    : Turn(Vector2.right, Rand(rng, 0, 6.283f)) * R * Mathf.Sqrt((float)rng.NextDouble());
                if (!Inside(p, .985f) || map.PathAt(p) > .3f || map.Built(p) || map.FieldAt(p) > .3f) continue;
                Tuft(d, rng, Surface(p), g * Rand(rng, .5f, 1.15f), Vector3.zero, green, tip);
            }
            Color[] petals = { new(.95f, .93f, .86f), new(.98f, .80f, .2f), new(.9f, .5f, .66f), new(.66f, .55f, .95f) };
            for (int i = 0, n = overlook ? 16 : 34; i < n; i++)
            {
                Vector2 c = overlook
                    ? eye + Turn(Vector2.right, Rand(rng, 0, 6.283f)) * H * Rand(rng, .5f, 3.5f)
                    : Turn(Vector2.right, Rand(rng, 0, 6.283f)) * R * Mathf.Sqrt(Rand(rng, .02f, .85f));
                if (!Inside(c, .95f) || map.PathAt(c) > .2f || map.Built(c) || map.FieldAt(c) > .2f) continue;
                var col = petals[rng.Next(petals.Length)];
                for (int f = 0, m = rng.Next(6, 15); f < m; f++)
                {
                    var p = c + Turn(Vector2.right, Rand(rng, 0, 6.283f)) * g * 3 * Mathf.Sqrt((float)rng.NextDouble());
                    Flower(d, rng, Surface(p), g * Rand(rng, .45f, .8f), col);
                }
            }
            // Shrubs on the cliff ledges, by the rim and along the lanes.
            foreach (var l in ledges) Shrub(shrubs, rng, l, Mathf.Min(R * .02f, g * Rand(rng, 1.4f, 2.8f)));
            for (int i = 0, n = Mathf.Clamp(Mathf.RoundToInt(R / (12 * g)), 6, 40); i < n; i++)
            {
                float a = Rand(rng, 0, 6.283f);
                var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Rand(rng, .93f, .985f);
                if (map.PathAt(p) < .2f && !map.Built(p)) Shrub(shrubs, rng, Surface(p), g * Rand(rng, 1.1f, 2.2f));
            }
            foreach (var lane in lanes)
            {
                float total = Length(lane.p);
                for (float s = Rand(rng, 0, 10 * g); s < total; s += Rand(rng, 9, 22) * g)
                {
                    Along(lane.p, s, out var at, out var tan);
                    var p = at + Perp(tan) * (rng.NextDouble() < .5 ? -1 : 1) * (lane.half + Rand(rng, .6f, 1.6f) * g);
                    if (!map.Built(p) && Inside(p, .95f)) Shrub(shrubs, rng, Surface(p), g * Rand(rng, .7f, 1.3f));
                }
            }
        }

        private static void Tuft(Builder d, Random rng, Vector3 at, float size, Vector3 lean, Color baseCol, Color tipCol)
        {
            var bc = Jitter(rng, baseCol, .05f);
            bc.a = .7f;
            var tc = Jitter(rng, tipCol, .07f);
            for (int i = 0, n = rng.Next(4, 7); i < n; i++)
            {
                float a = Rand(rng, 0, 6.283f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var perp = new Vector3(-dir.z, 0, dir.x);
                float h = size * Rand(rng, .55f, 1.05f), w = size * Rand(rng, .06f, .1f);
                var root = at + dir * size * Rand(rng, 0, .2f);
                var top = root + dir * h * Rand(rng, .2f, .55f) + Vector3.up * h + lean * h;
                var nrm = (Vector3.up + dir * .35f).normalized;
                d.Raw(d.V(root - perp * w, nrm, bc, Blade), d.V(root + perp * w, nrm, bc, Blade), d.V(top, nrm, tc, Blade));
            }
        }

        private static void Flower(Builder d, Random rng, Vector3 at, float size, Color petal)
        {
            var stem = new Color(.30f, .45f, .18f, .8f);
            var head = at + new Vector3(Rand(rng, -.15f, .15f), 1, Rand(rng, -.15f, .15f)) * size;
            var across = new Vector3(Rand(rng, -1, 1), 0, Rand(rng, -1, 1)).normalized * size * .035f;
            d.Raw(d.V(at - across, Vector3.up, stem, Blade), d.V(at + across, Vector3.up, stem, Blade), d.V(head, Vector3.up, stem, Blade));
            float r = size * Rand(rng, .16f, .24f), a0 = Rand(rng, 0, Mathf.PI);
            var col = Jitter(rng, petal, .04f);
            for (int k = 0; k < 2; k++)
            {
                float a = a0 + k * Mathf.PI / 2;
                var e1 = new Vector3(Mathf.Cos(a), .15f, Mathf.Sin(a)) * r;
                var e2 = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * r * .4f;
                int i0 = d.V(head - e1, Vector3.up, col, Bloom), i1 = d.V(head - e2, Vector3.up, col, Bloom);
                int i2 = d.V(head + e1, Vector3.up, col, Bloom), i3 = d.V(head + e2, Vector3.up, col, Bloom);
                d.Raw(i0, i1, i2);
                d.Raw(i0, i2, i3);
            }
        }

        private static void Shrub(Cards cards, Random rng, Vector3 at, float size)
        {
            var centre = at + Vector3.up * size * .55f;
            for (int i = 0, n = rng.Next(5, 9); i < n; i++)
            {
                var off = Vector3.Scale(Rnd3(rng), new Vector3(.7f, .4f, .7f)) * size;
                var nrm = (off.normalized + Rnd3(rng) * .7f + Vector3.up * .3f).normalized;
                var right = Vector3.Cross(nrm, Rnd3(rng)).normalized;
                if (right.sqrMagnitude < .5f) right = Vector3.Cross(nrm, Vector3.forward).normalized;
                var up = Vector3.Cross(right, nrm);
                float s = size * Rand(rng, .55f, .8f);
                cards.Card(rng, centre + off, right * s, up * s, centre, size * 1.1f, Mathf.Clamp01(.5f + off.y / size), .7f);
            }
        }

        // ---- trees --------------------------------------------------------------------------
        private struct TreeSpot
        {
            public Vector2 p;
            public float s, yaw;
        }

        private static float CrownRadius(float s) => 4.6f * s;

        private void PlanTrees(Random rng, List<Vector3> keep, List<TreeSpot> spots, GroundMap map)
        {
            if (trees <= 0) return;
            if (kind == Kind.Overlook)
            {
                Frame(rng, spots, keep, map);
                return;
            }
            TryTree(rng, spots, keep, plaza + side * 15 * u + toward * 3 * u, treeScale * .95f, map);
            int groves = Mathf.Clamp(trees / 9, 2, 14);
            for (int g = 0; g < groves && spots.Count < trees; g++)
            {
                Vector2 c = default;
                bool found = false;
                for (int tries = 0; tries < 60 && !found; tries++)
                {
                    float a = Rand(rng, 0, 6.283f);
                    c = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Rand(rng, .25f, .82f);
                    found = Town(c) < .3f && Free(c, 6 * u, keep) && LaneGap(c) > 5 * u;
                }
                if (!found) continue;
                int want = Mathf.Min(trees - spots.Count, Mathf.Max(3, (trees - spots.Count) / (groves - g) + rng.Next(-2, 3)));
                float spread = H * Rand(rng, .9f, 1.6f);
                for (int t = 0, tries = 0; t < want && tries < want * 25; tries++)
                {
                    var p = c + Turn(Vector2.right, Rand(rng, 0, 6.283f)) * spread * Mathf.Sqrt((float)rng.NextDouble());
                    if (TryTree(rng, spots, keep, p, treeScale * Rand(rng, .72f, 1.18f), map)) t++;
                }
            }
            for (int tries = 0; spots.Count < trees && tries < trees * 40; tries++)
            {
                float a = Rand(rng, 0, 6.283f);
                var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Mathf.Sqrt(Rand(rng, .02f, .8f));
                TryTree(rng, spots, keep, p, treeScale * Rand(rng, .65f, 1.1f), map);
            }
        }

        private bool TryTree(Random rng, List<TreeSpot> spots, List<Vector3> keep, Vector2 p, float s, GroundMap map, bool check = true)
        {
            float cr = CrownRadius(s);
            if (check)
            {
                if (!Inside(p, .9f) || !Free(p, cr * .55f, keep) || LaneGap(p) < 1.2f * u + cr * .25f || map.FieldAt(p) > .05f) return false;
                foreach (var t in spots)
                    if ((t.p - p).magnitude < (CrownRadius(t.s) + cr) * .6f) return false;
            }
            spots.Add(new TreeSpot { p = p, s = s, yaw = Rand(rng, 0, 360) });
            map.Tree(p, cr, 12.3f * s, 3.4f * s);
            return true;
        }

        // Overlook: heavy framing on the left of the view, a light touch on the right.
        private void Frame(Random rng, List<TreeSpot> spots, List<Vector3> keep, GroundMap map)
        {
            var eye = toward * R * .45f;
            // (degrees left of the view axis, distance in tree heights, scale)
            float[] f = { 33, 2.2f, 1.15f, 21, 3.1f, .95f, 50, 1.4f, 1.05f, 14, 4.3f, .75f, -40, 3.2f, .8f, -62, 1.6f, .95f, 75, 2.4f, 1f, 150, 2f, 1f };
            for (int i = 0; i + 2 < f.Length && spots.Count < trees; i += 3)
            {
                var p = ClampIn(eye + Turn(toward, f[i] * Mathf.Deg2Rad) * f[i + 1] * H, .86f);
                TryTree(rng, spots, keep, p, treeScale * f[i + 2], map, false);
            }
            for (int tries = 0; spots.Count < trees && tries < trees * 40; tries++)
            {
                float a = Rand(rng, 0, 6.283f);
                var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Mathf.Sqrt(Rand(rng, .02f, .75f));
                if (Vector2.Dot(p - eye, toward) < -.4f * H) TryTree(rng, spots, keep, p, treeScale * Rand(rng, .7f, 1.1f), map);
            }
        }

        // O4 leaf and crown sockets from O4.json, Blender (x, y, z, radius).
        private static readonly float[] Sockets =
        {
            -.211f, -1.5504f, 10.9375f, 1.5605f, 2.5488f, .4178f, 10.9148f, 1.1237f, 2.7117f, .9168f, 4.8126f, 2.054f,
            -2.6318f, -1.7506f, 5.9593f, 1.4734f, -2.4528f, .8627f, 6.3335f, 2.2255f, -1.394f, -1.8254f, 6.7269f, 1.7275f,
            2.4257f, .5039f, 7.3373f, 3.8595f, 2.0337f, -2.1405f, 8.8014f, 2.8881f, -.8845f, 1.8681f, 7.6386f, 2.6929f,
            1.8857f, 2.1044f, 10.8494f, 1.2651f, -.2378f, 1.8222f, 11.1776f, 1.7045f, -.495f, -2.5496f, 8.5486f, 1.7206f,
            -1.8314f, .0461f, 10.1391f, 2.0298f
        };
        private static readonly Vector3 CrownCentre = new(-.51484f, 8.06f, .08739f);

        // Neighbouring trees switch together: O4_LOD1 near, O4_LOD2 in the middle distance, cluster cards far.
        private void Plant(List<TreeSpot> spots, Material[] parts, Material cardLeaf, Material cardBark)
        {
            if (spots.Count == 0) return;
            var nearMats = Slots(nearParts, parts);
            var midMats = Slots(midParts, parts);
            var done = new bool[spots.Count];
            for (int i = 0; i < spots.Count; i++)
            {
                if (done[i]) continue;
                var members = new List<int> { i };
                done[i] = true;
                float reach = 12.34f * spots[i].s * 1.8f;
                for (int j = i + 1; j < spots.Count; j++)
                    if (!done[j] && (spots[j].p - spots[i].p).magnitude < reach)
                    {
                        members.Add(j);
                        done[j] = true;
                    }
                Grove(members, spots, nearMats, midMats, cardLeaf, cardBark);
            }
        }

        private static Material[] Slots(int[] slots, Material[] parts)
        {
            if (slots == null) return null;
            var m = new Material[slots.Length];
            for (int i = 0; i < m.Length; i++) m[i] = parts[Mathf.Clamp(slots[i], 0, 2)];
            return m;
        }

        private void Grove(List<int> members, List<TreeSpot> spots, Material[] nearMats, Material[] midMats, Material cardLeaf, Material cardBark)
        {
            var go = new GameObject("Grove") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(view.transform, false);
            var near = new List<Renderer>();
            var mid = new List<Renderer>();
            var cards = new Cards();
            var rng = new Random(seed * 31 + members[0]);
            float tall = 1;
            foreach (int i in members)
            {
                var s = spots[i];
                var root = new Vector3(s.p.x, Height(s.p) - .25f * s.s, s.p.y);
                var rot = Quaternion.Euler(0, s.yaw, 0);
                if (o4Near && nearMats != null) near.Add(Part(go.transform, "O4 near", o4Near, nearMats, root, rot, s.s));
                if (o4Mid && midMats != null) mid.Add(Part(go.transform, "O4 middle", o4Mid, midMats, root, rot, s.s));
                FarTree(cards, rng, root, rot, s.s);
                tall = Mathf.Max(tall, 12.34f * s.s);
            }
            var far = Part(go.transform, "O4 far", Keep(cards.Bake("Grove cards")), cardLeaf, cardBark);
            var group = go.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = false;
            var farSet = far ? new Renderer[] { far } : Array.Empty<Renderer>();
            group.SetLODs(new[] { new LOD(.5f, near.ToArray()), new LOD(.1f, mid.ToArray()), new LOD(.01f, farSet) });
            group.RecalculateBounds();
            // Thresholds follow the tree's own screen height whatever the size of the grove.
            float ratio = Mathf.Max(1, group.size / tall);
            float a = Mathf.Min(.98f, .17f * ratio), b = Mathf.Min(a * .6f, .022f * ratio), c = Mathf.Min(b * .5f, .0016f * ratio);
            group.SetLODs(new[]
            {
                new LOD(a, near.ToArray()) { fadeTransitionWidth = .12f },
                new LOD(b, mid.ToArray()) { fadeTransitionWidth = .15f },
                new LOD(c, farSet) { fadeTransitionWidth = .25f }
            });
        }

        // A compact far tree: two cluster cards on every O4 leaf mass, around a simple trunk.
        private static void FarTree(Cards cards, Random rng, Vector3 root, Quaternion q, float s)
        {
            var crown = root + q * (CrownCentre * s);
            float crownR = 5.4f * s;
            for (int k = 0; k < Sockets.Length; k += 4)
            {
                var c = root + q * (new Vector3(-Sockets[k], Sockets[k + 2], -Sockets[k + 1]) * s);
                float r = Sockets[k + 3] * s;
                var outward = c - crown;
                outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.up;
                float h = Mathf.InverseLerp(2.98f, 12.34f, (c.y - root.y) / s);
                for (int j = 0; j < 2; j++)
                {
                    var nrm = (outward + Rnd3(rng) * .9f).normalized;
                    var right = Vector3.Cross(nrm, Rnd3(rng)).normalized;
                    if (right.sqrMagnitude < .5f) right = Vector3.Cross(nrm, Vector3.forward).normalized;
                    var up = Vector3.Cross(right, nrm);
                    float size = r * Rand(rng, 1.05f, 1.35f);
                    cards.Card(rng, c + outward * r * .25f + Rnd3(rng) * r * .2f, right * size, up * size, crown, crownR, h, .8f);
                }
            }
            cards.Trunk(root, 7 * s, .42f * s, .24f * s);
        }

        // ---- palette ------------------------------------------------------------------------
        private static readonly int RampA = Shader.PropertyToID("_VoyageRampA"), RampB = Shader.PropertyToID("_VoyageRampB"),
            Sun = Shader.PropertyToID("_VoyageSun"), SkyTop = Shader.PropertyToID("_VoyageSkyTop"),
            SkyMid = Shader.PropertyToID("_VoyageSkyMid"), SkyHorizon = Shader.PropertyToID("_VoyageSkyHorizon"),
            Params = Shader.PropertyToID("_VoyageParams");

        private static void Palette(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!world) world = FindAnyObjectByType<LayeredCloudWorld>();
            if (!world) return;
            world.PalettePair(out var a, out var b, out float blend);
            if (!a || !b || !a.lut || !b.lut) return;
            Shader.SetGlobalTexture(RampA, a.lut);
            Shader.SetGlobalTexture(RampB, b.lut);
            Shader.SetGlobalVector(Sun, Vector3.Slerp(a.SunDirection, b.SunDirection, blend));
            Shader.SetGlobalVector(SkyTop, Color.Lerp(a.skyTop, b.skyTop, blend));
            Shader.SetGlobalVector(SkyMid, Color.Lerp(a.skyMid, b.skyMid, blend));
            Shader.SetGlobalVector(SkyHorizon, Color.Lerp(a.skyHorizon, b.skyHorizon, blend));
            Shader.SetGlobalVector(Params, new Vector4(blend, 1 - Mathf.Abs(world.TimeOfDay - 1), world.TimeOfDay, 0));
        }

        // ---- mesh building --------------------------------------------------------------------
        [StructLayout(LayoutKind.Sequential)]
        private struct Vtx
        {
            public Vector3 p;
            public uint n, c, k;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MVtx
        {
            public Vector3 p;
            public uint n, c, k;
            public Vector4 pivot, axis;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4)
        };

        private static readonly VertexAttributeDescriptor[] MotionLayout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4)
        };

        // Indexed, compact island geometry: smooth shared-vertex surfaces and flat faces with their own vertices.
        private sealed class Builder
        {
            private readonly bool motion;
            public readonly List<Vector3> p = new();
            private readonly List<Vector3> n = new();
            private readonly List<bool> fixedNormal = new();
            private readonly List<uint> c = new(), k = new();
            private readonly List<Vector4> pv = new(), ax = new();
            private readonly List<int> t = new();
            public Vector4 Pivot, Axis;

            public Builder(bool motion = false) => this.motion = motion;

            private static byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255);
            private static uint Pack(Color col) => B(col.r) | (uint)B(col.g) << 8 | (uint)B(col.b) << 16 | (uint)B(col.a) << 24;

            private static uint PackNormal(Vector3 v)
            {
                v = v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.up;
                static uint S(float f) => (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1, 1) * 127);
                return S(v.x) | S(v.y) << 8 | S(v.z) << 16;
            }

            private int Add(Vector3 pos, Vector3 normal, bool fixedN, Color col, int cls, float x, float y)
            {
                p.Add(pos);
                n.Add(normal);
                fixedNormal.Add(fixedN);
                c.Add(Pack(col));
                k.Add((uint)cls | (uint)B(x) << 8 | (uint)B(y) << 16);
                if (motion)
                {
                    pv.Add(Pivot);
                    ax.Add(Axis);
                }
                return p.Count - 1;
            }

            public int V(Vector3 pos, Color col, int cls, float x = 0, float y = 0) => Add(pos, Vector3.zero, false, col, cls, x, y);
            public int V(Vector3 pos, Vector3 normal, Color col, int cls, float x = 0, float y = 0) => Add(pos, normal, true, col, cls, x, y);

            // A smooth triangle on shared vertices, turned so its normal agrees with hint.
            public void T(int a, int b, int d, Vector3 hint)
            {
                var cr = Vector3.Cross(p[b] - p[a], p[d] - p[a]);
                if (Vector3.Dot(cr, hint) < 0)
                {
                    (b, d) = (d, b);
                    cr = -cr;
                }
                t.Add(a);
                t.Add(b);
                t.Add(d);
                if (!fixedNormal[a]) n[a] += cr;
                if (!fixedNormal[b]) n[b] += cr;
                if (!fixedNormal[d]) n[d] += cr;
            }

            public void Raw(int a, int b, int d)
            {
                t.Add(a);
                t.Add(b);
                t.Add(d);
            }

            // A flat convex polygon with its own vertices (Newell normal, so any winding works with two-sided shading).
            public void F(Color col, int cls, float tag, params Vector3[] q)
            {
                var nrm = Vector3.zero;
                for (int i = 0; i < q.Length; i++) nrm += Vector3.Cross(q[i], q[(i + 1) % q.Length]);
                if (nrm.sqrMagnitude < 1e-12f) return;
                nrm.Normalize();
                int i0 = p.Count;
                foreach (var v in q) Add(v, nrm, true, col, cls, tag, 0);
                for (int i = 1; i + 1 < q.Length; i++)
                {
                    t.Add(i0);
                    t.Add(i0 + i);
                    t.Add(i0 + i + 1);
                }
            }

            public void F4(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color ca, Color cb, Color cd, Color ce, int cls)
            {
                var nrm = Vector3.Cross(b - a, d - a) + Vector3.Cross(d - a, e - a);
                if (nrm.sqrMagnitude < 1e-12f) return;
                nrm.Normalize();
                int i0 = Add(a, nrm, true, ca, cls, 0, 0);
                Add(b, nrm, true, cb, cls, 0, 0);
                Add(d, nrm, true, cd, cls, 0, 0);
                Add(e, nrm, true, ce, cls, 0, 0);
                t.Add(i0);
                t.Add(i0 + 1);
                t.Add(i0 + 2);
                t.Add(i0);
                t.Add(i0 + 2);
                t.Add(i0 + 3);
            }

            public Mesh Bake(string label, float margin)
            {
                int count = p.Count;
                if (count == 0 || t.Count == 0) return null;
                var mesh = new Mesh { name = label, hideFlags = HideFlags.HideAndDontSave };
                Vector3 lo = p[0], hi = p[0];
                foreach (var v in p)
                {
                    lo = Vector3.Min(lo, v);
                    hi = Vector3.Max(hi, v);
                }
                if (motion)
                {
                    var data = new MVtx[count];
                    for (int i = 0; i < count; i++) data[i] = new MVtx { p = p[i], n = PackNormal(n[i]), c = c[i], k = k[i], pivot = pv[i], axis = ax[i] };
                    mesh.SetVertexBufferParams(count, MotionLayout);
                    mesh.SetVertexBufferData(data, 0, 0, count);
                }
                else
                {
                    var data = new Vtx[count];
                    for (int i = 0; i < count; i++) data[i] = new Vtx { p = p[i], n = PackNormal(n[i]), c = c[i], k = k[i] };
                    mesh.SetVertexBufferParams(count, Layout);
                    mesh.SetVertexBufferData(data, 0, 0, count);
                }
                bool wide = count > 65535;
                mesh.SetIndexBufferParams(t.Count, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
                if (wide) mesh.SetIndexBufferData(t, 0, 0, t.Count);
                else
                {
                    var s = new ushort[t.Count];
                    for (int i = 0; i < s.Length; i++) s[i] = (ushort)t[i];
                    mesh.SetIndexBufferData(s, 0, 0, s.Length);
                }
                var bounds = new Bounds((lo + hi) / 2, hi - lo + Vector3.one * (2 * margin));
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, t.Count) { bounds = bounds, firstVertex = 0, vertexCount = count }, MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        // Engine-built O4 cluster cards (far groves, shrubs) with the asset's channel layout, so the tree shader paints them alike.
        private sealed class Cards
        {
            private readonly List<Vector3> p = new(), n = new();
            private readonly List<Color32> c = new();
            private readonly List<Vector2> uv = new(), limb = new(), mask = new(), level = new(), visA = new(), visB = new();
            private readonly List<int> leaf = new(), wood = new();

            private void Add(Vector3 pos, Vector3 nrm, Color32 col, Vector2 tex, float tuft, Vector2 masks, Vector2 lv, Vector4 vis)
            {
                p.Add(pos);
                n.Add(nrm);
                c.Add(col);
                uv.Add(tex);
                limb.Add(new Vector2(0, tuft));
                mask.Add(masks);
                level.Add(lv);
                visA.Add(new Vector2(vis.x, vis.y));
                visB.Add(new Vector2(vis.z, vis.w));
            }

            private static byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255);

            // One card showing one of the two round leaf clusters of the atlas (bottom right).
            public void Card(Random rng, Vector3 centre, Vector3 right, Vector3 up, Vector3 crown, float crownRadius, float h, float deepBias)
            {
                float u0 = rng.Next(2) == 0 ? .5f : .75f, rnd = (float)rng.NextDouble(), tuft = (float)rng.NextDouble();
                var masks = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                float lod = (2 + .01f + .98f * (float)rng.NextDouble()) / 4;
                var face = Vector3.Cross(right, up).normalized;
                int i0 = p.Count;
                for (int k = 0; k < 4; k++)
                {
                    float sx = k == 1 || k == 2 ? 1 : -1, sy = k >= 2 ? 1 : -1;
                    var pos = centre + right * sx + up * sy;
                    var radial = pos - crown;
                    float dist = radial.magnitude;
                    radial = dist > 1e-4f ? radial / dist : Vector3.up;
                    var nrm = (radial * .8f + face * (.2f * Mathf.Sign(Vector3.Dot(face, radial) + 1e-4f))).normalized;
                    float sky = Mathf.Clamp01(.4f + .35f * nrm.y + .4f * Mathf.Clamp01(dist / crownRadius - .3f));
                    float deep = Mathf.Clamp01(1 - dist / crownRadius) * deepBias;
                    var nb = new Vector3(-nrm.x, -nrm.z, nrm.y);
                    Add(pos, nrm, new Color32(B(rnd), B(sky), B(sy > 0 ? .9f : .15f), B(deep)), new Vector2(u0 + (sx > 0 ? .25f : 0), sy > 0 ? .5f : 0),
                        tuft, masks, new Vector2(h, lod), new Vector4(.52f, nb.x * .55f, nb.y * .55f, nb.z * .55f));
                }
                leaf.Add(i0);
                leaf.Add(i0 + 1);
                leaf.Add(i0 + 2);
                leaf.Add(i0);
                leaf.Add(i0 + 2);
                leaf.Add(i0 + 3);
            }

            public void Trunk(Vector3 root, float height, float r0, float r1)
            {
                const int sides = 5;
                int i0 = p.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    for (int j = 0; j < 2; j++)
                        Add(root + dir * (j == 0 ? r0 : r1) + Vector3.up * height * j, dir, new Color32(0, 200, 70, 0), new Vector2(i / (float)sides * 2, j * height * .15f),
                            0, Vector2.zero, new Vector2(j * .4f, .5f), new Vector4(.45f, 0, 0, 0));
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = i0 + i * 2;
                    wood.Add(a);
                    wood.Add(a + 2);
                    wood.Add(a + 3);
                    wood.Add(a);
                    wood.Add(a + 3);
                    wood.Add(a + 1);
                }
            }

            public Mesh Bake(string label)
            {
                if (p.Count == 0) return null;
                var mesh = new Mesh { name = label, hideFlags = HideFlags.HideAndDontSave, indexFormat = p.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(p);
                mesh.SetNormals(n);
                mesh.SetColors(c);
                mesh.SetUVs(0, uv);
                mesh.SetUVs(1, limb);
                mesh.SetUVs(2, mask);
                mesh.SetUVs(5, level);
                mesh.SetUVs(6, visA);
                mesh.SetUVs(7, visB);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(leaf, 0, false);
                mesh.SetTriangles(wood, 1, false);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
