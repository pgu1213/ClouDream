using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace ClouDream.LayeredClouds
{
    // An original floating island rebuilt from its seed: a grass-topped cliff that
    // tapers into rocky teeth, an optional hill village with a bell tower, and O4
    // trees. One mesh and one material; shading follows the active cloud palette.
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

        private GameObject view;
        private Mesh mesh;
        private Material material;
        private float o, R, D;
        private Vector2 toward, ridge;
        private static int users;
        private static LayeredCloudWorld world;

        private void OnEnable()
        {
            Rebuild();
            if (users++ == 0) RenderPipelineManager.beginContextRendering += Palette;
        }

        private void OnDisable()
        {
            if (--users == 0) RenderPipelineManager.beginContextRendering -= Palette;
            CoreUtils.Destroy(view);
            CoreUtils.Destroy(mesh);
            CoreUtils.Destroy(material);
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
            Setup();
            var b = new Builder();
            var rng = new Random(seed);
            var avoid = new List<Vector3>();
            Body(b, rng);
            if (kind == Kind.Village) Village(b, rng, avoid);
            Forest(b, rng, avoid);
            if (!mesh) mesh = new Mesh { name = name + " island", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            mesh.SetVertices(b.v);
            mesh.SetNormals(b.n);
            mesh.SetColors(b.c);
            mesh.SetTriangles(b.t, 0);
            mesh.RecalculateBounds();
            if (!material) material = new Material(Resources.Load<Shader>("CloudVoyageIsland")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_HazePerKm", hazePerKm);
            material.SetFloat("_TornMetres", Mathf.Max(.5f, treeScale * 1.1f));
            if (!view)
            {
                view = new GameObject("Island surface") { hideFlags = HideFlags.HideAndDontSave };
                view.transform.SetParent(transform, false);
                view.AddComponent<MeshFilter>();
                var r = view.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            view.GetComponent<MeshFilter>().sharedMesh = mesh;
            view.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // ---- shape ----------------------------------------------------------
        private void Setup()
        {
            R = radiusMetres;
            D = depthMetres;
            o = 3.1f + seed % 97 * 1.37f;
            toward = new Vector2(facing.x, facing.z);
            toward = toward.sqrMagnitude > 1e-6f ? toward.normalized : Vector2.down;
            ridge = kind == Kind.Village ? -toward * R * .34f + Perp(toward) * R * .1f : Vector2.zero;
        }

        private static Vector2 Perp(Vector2 v) => new(-v.y, v.x);
        private static Vector2 Turn(Vector2 v, float a) => new(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a));
        private static float Ring(float a, float f, float o) => Mathf.PerlinNoise(o + f * Mathf.Cos(a), o * 1.37f + f * Mathf.Sin(a)) * 2 - 1;
        private static float Field(Vector2 p, float f, float o) => Mathf.PerlinNoise(o + p.x * f, o * .71f + p.y * f) * 2 - 1;
        private static float Rand(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        private float Rim(float a) => R * (1 + .15f * Ring(a, 1.2f, o) + .06f * Ring(a, 3.3f, o + 4));
        // Uneven teeth: two lobe families of different counts and strengths.
        private float Lobe(float a) => Mathf.Max(Mathf.Pow(.5f + .5f * Mathf.Cos((6 + seed % 3) * a + 1.4f * Ring(a, .8f, o + 2)), 2.2f),
            .7f * Mathf.Pow(.5f + .5f * Mathf.Cos(3 * a + o), 3));

        private float Height(Vector2 p)
        {
            float rho = Mathf.Clamp01(p.magnitude / Rim(Mathf.Atan2(p.y, p.x)));
            bool village = kind == Kind.Village;
            float h = R * (village ? .048f : .06f) * (1 - rho * rho) - R * .026f * Mathf.Pow(rho, 8)
                      + R * .014f * Field(p, 1 / (.23f * R), o) + R * .005f * Field(p, 1 / (.08f * R), o + 3);
            h -= (village ? .1f : .03f) * Vector2.Dot(p, toward);
            if (village) h += R * .105f * Mathf.Exp(-(p - ridge).sqrMagnitude / (2 * .33f * R * .33f * R));
            return h;
        }

        private Color Grass(Vector2 p, float ao)
        {
            float n = .5f + .35f * Field(p, 1 / (.11f * R), o + 7) + .15f * Field(p, 1 / (.035f * R), o + 9);
            var c = Color.Lerp(new Color(.36f, .47f, .18f), new Color(.72f, .66f, .27f), n);
            c.a = ao;
            return c;
        }

        private void Body(Builder b, Random rng)
        {
            const int S = 128, J = 12, K = 30;
            var top = new Vector3[J + 1, S];
            var side = new Vector3[K + 1, S];
            var tone = new Color[K + 1, S];
            // The underside leans away from the centre, so no two islands hang alike.
            var lean = new Vector2(Mathf.Cos(o * 2.3f), Mathf.Sin(o * 2.3f)) * R * .14f;
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2 / S, rim = Rim(a), lobe = Lobe(a);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                for (int j = 0; j <= J; j++)
                {
                    var p = dir * (rim * j / J);
                    top[j, i] = new Vector3(p.x, Height(p), p.y);
                }
                float rimY = top[J, i].y, deepest = D * (.32f + .68f * lobe + .1f * Ring(a, 2.1f, o + 7));
                float drape = 14 + 10 * Ring(a, 4, o + 12), wall = .26f + .08f * Ring(a, 1.7f, o + 5);
                for (int k = 0; k <= K; k++)
                {
                    float u = k / (float)K;
                    float y = Mathf.Lerp(rimY, -deepest, u);
                    // A grass lip over a softly bulging cliff wall, then lobes that
                    // narrow into separate rocky teeth.
                    float r;
                    if (u < wall) r = rim * (1 + .05f * Mathf.Sin(u / wall * Mathf.PI) - .12f * u / wall);
                    else
                    {
                        float v = (u - wall) / (1 - wall);
                        r = rim * .88f * Mathf.Pow(1 - v, .5f + 1.2f * (1 - lobe)) * Mathf.Lerp(1, .2f + .8f * lobe, Mathf.SmoothStep(0, .55f, v));
                    }
                    r *= (1 + .08f * Mathf.Exp(-u * 30)) * (1 + .06f * Ring(a, 2.5f, o + 11 + y * .004f));
                    var at = dir * r + lean * (u * u);
                    side[k, i] = new Vector3(at.x, y, at.y);
                    float below = rimY - y;
                    var rock = Color.Lerp(new Color(.68f, .56f, .44f), new Color(.42f, .37f, .40f), Mathf.SmoothStep(.15f, .95f, u))
                               * (.88f + .12f * Ring(a, 5, o + y * .02f));
                    var c = Color.Lerp(new Color(.66f, .47f, .28f), rock, Mathf.Clamp01((below - 18) / (.05f * D)));
                    c = Color.Lerp(c, Grass(dir * rim, 1), Mathf.Clamp01(1 - (below - drape) / 10));
                    c.a = Mathf.Lerp(1, .45f, (1 - lobe) * Mathf.SmoothStep(.15f, 1, u));
                    tone[k, i] = c;
                }
            }
            var centre = new Vector3(0, Height(Vector2.zero), 0);
            for (int i = 0; i < S; i++)
            {
                int n = (i + 1) % S;
                b.Tri(centre, top[1, n], top[1, i], Grass(Vector2.zero, 1), Grass(XZ(top[1, n]), 1), Grass(XZ(top[1, i]), 1));
                for (int j = 1; j < J; j++)
                    b.Quad(top[j, i], top[j, n], top[j + 1, n], top[j + 1, i],
                        Grass(XZ(top[j, i]), 1), Grass(XZ(top[j, n]), 1), Grass(XZ(top[j + 1, n]), 1), Grass(XZ(top[j + 1, i]), 1));
                for (int k = 0; k < K; k++)
                    b.Quad(side[k, i], side[k, n], side[k + 1, n], side[k + 1, i], tone[k, i], tone[k, n], tone[k + 1, n], tone[k + 1, i]);
            }
            // Separate hanging teeth under the rim.
            int spikes = kind == Kind.Village ? 6 : 3;
            for (int s = 0; s < spikes; s++)
            {
                float a = Rand(rng, 0, Mathf.PI * 2), r = Rim(a) * Rand(rng, .55f, .8f);
                var root = new Vector3(Mathf.Cos(a) * r, -D * Rand(rng, .22f, .34f), Mathf.Sin(a) * r);
                Spike(b, rng, root, R * Rand(rng, .07f, .12f), D * Rand(rng, .18f, .4f));
            }
        }

        private static Vector2 XZ(Vector3 v) => new(v.x, v.z);

        private void Spike(Builder b, Random rng, Vector3 root, float radius, float length)
        {
            const int sides = 7, rings = 5;
            var ring = new Vector3[rings, sides];
            var drift = new Vector3(Rand(rng, -.2f, .2f), 0, Rand(rng, -.2f, .2f)) * length;
            for (int k = 0; k < rings; k++)
            {
                float u = k / (float)rings;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides, r = radius * Mathf.Pow(1 - u, .8f) * Rand(rng, .75f, 1.2f);
                    ring[k, i] = root + drift * u * u + new Vector3(Mathf.Cos(a) * r, -length * u, Mathf.Sin(a) * r);
                }
            }
            var tip = root + drift + Vector3.down * length;
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                for (int k = 0; k + 1 < rings; k++)
                {
                    Color c = Color.Lerp(new Color(.55f, .47f, .40f, .8f), new Color(.38f, .34f, .36f, .55f), k / (float)rings);
                    b.Quad(ring[k, i], ring[k, n], ring[k + 1, n], ring[k + 1, i], c);
                }
                b.Tri(ring[rings - 1, i], ring[rings - 1, n], tip, new Color(.36f, .33f, .35f, .5f));
            }
        }

        // ---- village ----------------------------------------------------------
        private static readonly Color[] Roofs =
            { new(.66f, .24f, .13f), new(.80f, .38f, .14f), new(.58f, .17f, .11f), new(.84f, .50f, .18f), new(.74f, .30f, .12f) };
        private static readonly Color[] Walls =
            { new(.90f, .85f, .72f), new(.86f, .78f, .62f), new(.83f, .70f, .50f), new(.93f, .90f, .82f) };

        private void Village(Builder b, Random rng, List<Vector3> avoid)
        {
            // Buildings are drawn larger than life so roofs and spire read from 15 km.
            float k = R / 1150 * 1.3f;
            Tower(b, ridge, Mathf.Atan2(toward.y, toward.x), k);
            avoid.Add(new Vector3(ridge.x, ridge.y, 70 * k));
            var nave = ridge + toward * 70 * k;
            House(b, rng, nave, Mathf.Atan2(toward.y, toward.x), 115 * k, 46 * k, 40 * k, 1.05f, Walls[0], Roofs[2]);
            avoid.Add(new Vector3(nave.x, nave.y, 70 * k));
            for (int h = 0, tries = 0; h < houses && tries < houses * 40; tries++)
            {
                float t = Rand(rng, .1f, 1);
                var dir = Turn(toward, Rand(rng, -.8f, .8f) * (.3f + .7f * t));
                var c = ridge + dir * R * (.1f + .7f * t) + Perp(dir) * Rand(rng, -30, 30) * k;
                if (c.magnitude > Rim(Mathf.Atan2(c.y, c.x)) * .84f) continue;
                float w = Rand(rng, 34, 62) * k, d = Rand(rng, 24, 38) * k, radius = .55f * Mathf.Sqrt(w * w + d * d);
                bool clear = true;
                foreach (var a in avoid)
                    if ((new Vector2(a.x, a.y) - c).magnitude < radius + a.z * .9f + 5 * k) { clear = false; break; }
                if (!clear) continue;
                float yaw = Mathf.Atan2(dir.y, dir.x) + Mathf.PI / 2 + Rand(rng, -.3f, .3f);
                House(b, rng, c, yaw, w, d, Rand(rng, 18, 32) * k, Rand(rng, .85f, 1.25f),
                    Walls[rng.Next(Walls.Length)], Roofs[rng.Next(Roofs.Length)]);
                avoid.Add(new Vector3(c.x, c.y, radius));
                h++;
            }
        }

        private void House(Builder b, Random rng, Vector2 c, float yaw, float w, float d, float wall, float pitch, Color walls, Color roof)
        {
            var ax = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
            var az = Perp(ax);
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float g = Height(c + ax * (w * ((i & 1) - .5f)) + az * (d * ((i >> 1) - .5f)));
                low = Mathf.Min(low, g);
                high = Mathf.Max(high, g);
            }
            float baseY = low - 6, eave = high + wall, ov = .1f * d + 2, rise = .5f * d * pitch;
            Vector3 P(float x, float z, float y) { var p = c + ax * x + az * z; return new Vector3(p.x, y, p.y); }
            float hw = w / 2, hd = d / 2;
            walls.a = .9f;
            b.Quad(P(-hw, -hd, baseY), P(hw, -hd, baseY), P(hw, -hd, eave), P(-hw, -hd, eave), walls);
            b.Quad(P(hw, hd, baseY), P(-hw, hd, baseY), P(-hw, hd, eave), P(hw, hd, eave), walls);
            b.Quad(P(-hw, hd, baseY), P(-hw, -hd, baseY), P(-hw, -hd, eave), P(-hw, hd, eave), walls);
            b.Quad(P(hw, -hd, baseY), P(hw, hd, baseY), P(hw, hd, eave), P(hw, -hd, eave), walls);
            // Gables and a slightly uneven ridge.
            float r0 = eave + rise + Rand(rng, -1.5f, 1.5f), r1 = eave + rise + Rand(rng, -1.5f, 1.5f);
            b.Tri(P(-hw, -hd, eave), P(-hw, hd, eave), P(-hw, 0, r0), walls);
            b.Tri(P(hw, hd, eave), P(hw, -hd, eave), P(hw, 0, r1), walls);
            float lo = eave - ov * pitch, ex = hw + ov * .6f;
            roof.a = 1;
            b.Quad(P(-ex, -hd - ov, lo), P(ex, -hd - ov, lo), P(ex, 0, r1), P(-ex, 0, r0), roof);
            b.Quad(P(ex, hd + ov, lo), P(-ex, hd + ov, lo), P(-ex, 0, r0), P(ex, 0, r1), roof * .97f);
            if (rng.NextDouble() < .4)
            {
                float x = Rand(rng, -.6f, .6f) * hw, z = hd * .45f, s = .09f * d;
                Box(b, P(x, z, eave), ax, az, s, s, rise * .95f, new Color(.55f, .42f, .34f, .85f));
            }
        }

        private static void Box(Builder b, Vector3 foot, Vector2 ax, Vector2 az, float hx, float hz, float height, Color c)
        {
            var x = new Vector3(ax.x, 0, ax.y) * hx;
            var z = new Vector3(az.x, 0, az.y) * hz;
            var up = Vector3.up * height;
            Vector3[] q = { foot - x - z, foot + x - z, foot + x + z, foot - x + z };
            for (int i = 0; i < 4; i++)
                b.Quad(q[i], q[(i + 1) % 4], q[(i + 1) % 4] + up, q[i] + up, c);
            b.Quad(q[0] + up, q[1] + up, q[2] + up, q[3] + up, c);
        }

        private static void Prism(Builder b, Vector3 foot, float yaw, int sides, float r0, float r1, float height, Color c, bool cap)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = yaw + (i + .5f) * Mathf.PI * 2 / sides, e = yaw + (i + 1.5f) * Mathf.PI * 2 / sides;
                var da = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var de = new Vector3(Mathf.Cos(e), 0, Mathf.Sin(e));
                var top = foot + Vector3.up * height;
                if (r1 <= 0) b.Tri(foot + da * r0, foot + de * r0, top, c);
                else b.Quad(foot + da * r0, foot + de * r0, top + de * r1, top + da * r1, c);
                if (cap && r1 > 0) b.Tri(top + da * r1, top + de * r1, top, c);
            }
        }

        private void Tower(Builder b, Vector2 at, float yaw, float k)
        {
            float g = Height(at) - 8 * k;
            var foot = new Vector3(at.x, g, at.y);
            var stone = new Color(.88f, .80f, .64f, .95f);
            var spire = new Color(.83f, .34f, .13f, 1);
            Prism(b, foot, yaw, 4, 26 * k, 22 * k, 160 * k, stone, false);
            var belfry = foot + Vector3.up * 160 * k;
            Prism(b, belfry - Vector3.up * 4 * k, yaw, 4, 25 * k, 25 * k, 6 * k, new Color(.95f, .90f, .78f, 1), false);
            Prism(b, belfry, yaw, 4, 22 * k, 21 * k, 40 * k, stone, false);
            // Dark arched openings on each face of the belfry.
            for (int i = 0; i < 4; i++)
            {
                float a = yaw + i * Mathf.PI / 2;
                var n = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var t = new Vector3(-n.z, 0, n.x);
                var o0 = belfry + n * 15.6f * k + Vector3.up * 8 * k;
                var dark = new Color(.24f, .20f, .24f, .4f);
                b.Quad(o0 - t * 6 * k, o0 + t * 6 * k, o0 + t * 6 * k + Vector3.up * 22 * k, o0 - t * 6 * k + Vector3.up * 22 * k, dark);
                b.Tri(o0 - t * 6 * k + Vector3.up * 22 * k, o0 + t * 6 * k + Vector3.up * 22 * k, o0 + Vector3.up * 28 * k, dark);
            }
            var crown = belfry + Vector3.up * 40 * k;
            Prism(b, crown, yaw, 4, 26 * k, 26 * k, 7 * k, new Color(.95f, .90f, .78f, 1), true);
            crown += Vector3.up * 7 * k;
            Prism(b, crown, yaw + Mathf.PI / 8, 8, 22 * k, 0, 150 * k, spire, false);
            for (int i = 0; i < 4; i++)
            {
                float a = yaw + (i + .5f) * Mathf.PI / 2;
                var corner = crown + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 21 * k;
                Prism(b, corner, yaw, 4, 4.5f * k, 0, 40 * k, spire, false);
            }
            Prism(b, crown + Vector3.up * 146 * k, yaw, 4, 1.2f * k, .4f * k, 22 * k, new Color(.92f, .75f, .40f, 1), true);
        }

        // ---- trees ------------------------------------------------------------
        private void Forest(Builder b, Random rng, List<Vector3> avoid)
        {
            float k = R / 1150;
            string lod = kind == Kind.Village ? "O4_LOD2" : "O4_LOD1";
            if (kind == Kind.Overlook)
            {
                // Frame the view toward the approach from both sides of the eye point.
                var eye = toward * R * .45f;
                // (degrees from the view axis, metres, scale): dark crowns into both edges.
                float[] frame = { -31, 34, 1.25f, -38, 62, 1, -45, 96, .9f, -29, 150, .8f, -62, 24, 1.3f, 40, 46, 1.15f, 47, 86, 1, 37, 140, .85f };
                for (int i = 0; i + 2 < frame.Length && i / 3 < trees; i += 3)
                {
                    var p = eye + Turn(toward, frame[i] * Mathf.Deg2Rad) * frame[i + 1];
                    float rim = Rim(Mathf.Atan2(p.y, p.x)) * .88f;
                    if (p.magnitude > rim) p *= rim / p.magnitude;
                    Tree(b, rng, p, treeScale * frame[i + 2], lod);
                }
                return;
            }
            int placed = 0;
            for (int grove = 0; grove < 12 && placed < trees; grove++)
            {
                float a = Rand(rng, 0, Mathf.PI * 2);
                var centre = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rim(a) * Rand(rng, .35f, .85f);
                int count = rng.Next(5, 12);
                for (int t = 0, tries = 0; t < count && placed < trees && tries < 60; tries++)
                {
                    var p = centre + Turn(Vector2.right, Rand(rng, 0, 6.3f)) * Rand(rng, 0, 110 * k);
                    if (p.magnitude > Rim(Mathf.Atan2(p.y, p.x)) * .9f) continue;
                    bool clear = true;
                    foreach (var v in avoid)
                        if ((new Vector2(v.x, v.y) - p).magnitude < v.z + 12 * k) { clear = false; break; }
                    if (!clear) continue;
                    Tree(b, rng, p, treeScale * Rand(rng, .75f, 1.2f), lod);
                    avoid.Add(new Vector3(p.x, p.y, 10 * k));
                    t++;
                    placed++;
                }
            }
        }

        // O4 leaf and crown sockets from O4.json, Blender (x, y, z, radius).
        private static readonly float[] Sockets =
        {
            -.211f, -1.5504f, 10.9375f, 1.5605f, 2.5488f, .4178f, 10.9148f, 1.1237f, 2.7117f, .9168f, 4.8126f, 2.054f,
            -2.6318f, -1.7506f, 5.9593f, 1.4734f, -2.4528f, .8627f, 6.3335f, 2.2255f, -1.394f, -1.8254f, 6.7269f, 1.7275f,
            2.4257f, .5039f, 7.3373f, 3.8595f, 2.0337f, -2.1405f, 8.8014f, 2.8881f, -.8845f, 1.8681f, 7.6386f, 2.6929f,
            1.8857f, 2.1044f, 10.8494f, 1.2651f, -.2378f, 1.8222f, 11.1776f, 1.7045f, -.495f, -2.5496f, 8.5486f, 1.7206f,
            -1.8314f, .0461f, 10.1391f, 2.0298f, .5148f, -.0874f, 8.06f, 2.9f
        };

        private void Tree(Builder b, Random rng, Vector2 at, float scale, string lod)
        {
            var root = new Vector3(at.x, Height(at) - .3f * scale, at.y);
            var q = Quaternion.Euler(0, Rand(rng, 0, 360), 0);
            var bark = new Color(.33f, .25f, .19f, .7f);
            var wood = Wood(lod);
            if (wood != null)
                for (int i = 0; i + 2 < wood.t.Length; i += 3)
                    b.Tri(root + q * (wood.v[wood.t[i]] * scale), root + q * (wood.v[wood.t[i + 1]] * scale),
                        root + q * (wood.v[wood.t[i + 2]] * scale), bark);
            else Prism(b, root, 0, 6, .5f * scale, .25f * scale, 7 * scale, bark, false);
            var crown = root + q * (new Vector3(-.5148f, 8.06f, .0874f) * scale);
            bool near = lod == "O4_LOD1";
            for (int s = 0; s < Sockets.Length; s += 4)
            {
                var c = root + q * (new Vector3(-Sockets[s], Sockets[s + 2], -Sockets[s + 1]) * scale);
                float r = Sockets[s + 3] * scale * Rand(rng, .85f, 1.05f);
                if (!near) Clump(b, rng, c, r, crown);
                else
                    // Close trees: each leaf mass is a few overlapping tufts.
                    for (int t = 0; t < 4; t++)
                        Clump(b, rng, c + new Vector3(Rand(rng, -.5f, .5f), Rand(rng, -.25f, .45f), Rand(rng, -.5f, .5f)) * r, r * Rand(rng, .5f, .68f), crown);
            }
        }

        private static void Clump(Builder b, Random rng, Vector3 centre, float radius, Vector3 crown)
        {
            Ico();
            var p = new Vector3[icoV.Length];
            for (int i = 0; i < p.Length; i++)
            {
                var v = icoV[i];
                p[i] = centre + Vector3.Scale(v, new Vector3(1, .82f, 1)) * radius * Rand(rng, .82f, 1.12f);
            }
            var outward = (centre - crown).normalized;
            for (int i = 0; i < icoT.Length; i += 3)
            {
                var m = (icoV[icoT[i]] + icoV[icoT[i + 1]] + icoV[icoT[i + 2]]).normalized;
                var c = Color.Lerp(new Color(.20f, .30f, .14f), Color.Lerp(new Color(.40f, .48f, .18f), new Color(.72f, .67f, .27f), .5f + .5f * m.y),
                    .55f + .45f * m.y);
                c.a = Mathf.Lerp(.45f, 1, .5f + .5f * Vector3.Dot(m, outward));
                b.Tri(p[icoT[i]], p[icoT[i + 1]], p[icoT[i + 2]], c);
            }
        }

        private static Vector3[] icoV;
        private static int[] icoT;

        private static void Ico()
        {
            if (icoV != null) return;
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var v = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
                new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var mid = new Dictionary<long, int>();
            int Mid(int a, int c)
            {
                long key = a < c ? (long)a << 32 | (uint)c : (long)c << 32 | (uint)a;
                if (mid.TryGetValue(key, out int i)) return i;
                v.Add((v[a] + v[c]).normalized);
                return mid[key] = v.Count - 1;
            }
            var tris = new List<int>();
            for (int i = 0; i < f.Length; i += 3)
            {
                int a = f[i], c = f[i + 1], d = f[i + 2], ab = Mid(a, c), bc = Mid(c, d), ca = Mid(d, a);
                tris.AddRange(new[] { a, ab, ca, c, bc, ab, d, ca, bc, ab, bc, ca });
            }
            icoV = v.ToArray();
            icoT = tris.ToArray();
        }

        private sealed class WoodMesh { public Vector3[] v; public int[] t; }
        private static readonly Dictionary<string, WoodMesh> woods = new();

        // The wood sub-mesh of the user's O4 tree, upright in metres.
        private static WoodMesh Wood(string lod)
        {
            if (woods.TryGetValue(lod, out var wood)) return wood;
            var prefab = Resources.Load<GameObject>("VoyageTrees/" + lod);
            var filter = prefab ? prefab.GetComponentInChildren<MeshFilter>() : null;
            var source = filter ? filter.sharedMesh : null;
            if (source && source.isReadable)
            {
                var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                int sub = -1;
                for (int i = 0; i < materials.Length && i < source.subMeshCount; i++)
                    if (materials[i] && materials[i].name.Contains("Wood")) sub = i;
                var m = filter.transform.localToWorldMatrix;
                var v = source.vertices;
                float low = float.MaxValue, high = float.MinValue;
                for (int i = 0; i < v.Length; i++)
                {
                    v[i] = m.MultiplyPoint3x4(v[i]);
                    low = Mathf.Min(low, v[i].y);
                    high = Mathf.Max(high, v[i].y);
                }
                float fit = high - low > .01f ? 12.34f / (high - low) : 1;
                for (int i = 0; i < v.Length; i++) v[i] = new Vector3(v[i].x, v[i].y - low, v[i].z) * fit;
                wood = new WoodMesh { v = v, t = sub >= 0 ? source.GetTriangles(sub) : source.triangles };
            }
            else Debug.LogWarning($"ClouDream: {lod} is missing or not readable. Using a simple trunk.");
            return woods[lod] = wood;
        }

        // ---- palette ----------------------------------------------------------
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
            Shader.SetGlobalVector(Params, new Vector4(blend, 1 - Mathf.Abs(world.TimeOfDay - 1), 0, 0));
        }

        private sealed class Builder
        {
            public readonly List<Vector3> v = new(), n = new();
            public readonly List<Color> c = new();
            public readonly List<int> t = new();

            public void Tri(Vector3 a, Vector3 b, Vector3 d, Color col) => Tri(a, b, d, col, col, col);

            public void Tri(Vector3 a, Vector3 b, Vector3 d, Color ca, Color cb, Color cd)
            {
                var normal = Vector3.Cross(b - a, d - a);
                if (normal.sqrMagnitude < 1e-10f) return;
                normal.Normalize();
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(d);
                n.Add(normal); n.Add(normal); n.Add(normal);
                c.Add(ca); c.Add(cb); c.Add(cd);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color col) => Quad(a, b, d, e, col, col, col, col);

            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color ca, Color cb, Color cd, Color ce)
            {
                Tri(a, b, d, ca, cb, cd);
                Tri(a, d, e, ca, cd, ce);
            }
        }
    }
}
