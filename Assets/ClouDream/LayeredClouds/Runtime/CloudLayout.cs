using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace ClouDream.LayeredClouds
{
    internal sealed class CloudLayout
    {
        internal const float Low = -2.7f;
        internal const float Mid = 2.5f;
        internal const float High = 7f;
        private const int Size = 512;
        private const float CanyonSpacing = 420f;
        internal static readonly Vector2 HomeRadius = new Vector2(150f, 280f);
        private readonly float edge, texel;
        private readonly int seed;
        private readonly Vector2 phase;
        private readonly float[] surface = new float[Size * Size];
        private readonly float[] land = new float[Size * Size];
        private readonly float[] ceiling = new float[Size * Size];
        private readonly float[] primaryRidge = new float[Size * Size];
        private readonly float[] secondaryRidge = new float[Size * Size];
        // Rolling hills on top of the shelves. They raise the clouds but leave
        // the shelf logic (cliffs, ridges, canyons) to the shelves alone.
        private readonly float[] relief;
        private readonly float hillWavelength, ceilingBase;
        private readonly float flotillaCut;
        internal float ReliefRange { get; }
        internal readonly List<Well> SeaWells = new();
        internal readonly List<Well> LightWells = new();

        internal readonly struct Well
        {
            internal readonly Vector2 position;
            internal readonly float radius;
            internal Well(Vector2 position, float radius)
            {
                this.position = position;
                this.radius = radius;
            }
        }

        internal CloudLayout(float edge, int seed, CloudFieldProfile profile)
        {
            this.edge = edge;
            this.seed = seed;
            hillWavelength = profile.hillWavelength;
            ceilingBase = profile.ceilingBase;
            if (profile.hillHeight > 0) relief = new float[Size * Size];
            texel = 2 * edge / Size;
            var random = new Random(seed ^ 72041);
            phase = new Vector2((float)random.NextDouble() * 6, (float)random.NextDouble() * 6);
            var macro = new float[surface.Length];
            var deck = new float[surface.Length];
            var flotilla = new float[surface.Length];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = Point(x, y);
                int i = y * Size + x;
                macro[i] = Fbm(p, 900, 1103);
                deck[i] = CeilingNoise(p);
                flotilla[i] = Fbm(p, 650, 8311);
                Vector2 warp = new Vector2(Noise(p, 620, 8149) - .5f, Noise(p, 620, 9419) - .5f) * 420;
                Vector2 q = p + warp;
                primaryRidge[i] = Noise(q, 420, 1917) - .50f;
                secondaryRidge[i] = Noise(new Vector2(.68f * q.x + .73f * q.y,
                    -.73f * q.x + .68f * q.y), 210, 3671) - .50f;
            }
            float abyssCut = Quantile(macro, .125f);
            float ceilingCut = Quantile(deck, .76f);
            flotillaCut = Quantile(flotilla, .65f);

            for (int attempt = 0; attempt < 1200 && SeaWells.Count < 8; attempt++)
            {
                Vector2 p = RandomPoint(random, edge * .82f);
                if (Fbm(p, 900, 1103) < abyssCut + .025f || LegacyWellRouteDistance(p) < 35 || p.magnitude < HomeRadius.y + 40 ||
                    NearWell(SeaWells, p, 175)) continue;
                SeaWells.Add(new Well(p, 15 + 15 * (float)random.NextDouble()));
            }
            int wellCount = Mathf.Clamp(Mathf.RoundToInt(edge * edge / 68000f), 8, 46);
            for (int attempt = 0; attempt < 2000 && LightWells.Count < wellCount; attempt++)
            {
                Vector2 p = RandomPoint(random, edge * .96f);
                if (CeilingNoise(p) < ceilingCut + .022f || NearWell(LightWells, p, 105)) continue;
                LightWells.Add(new Well(p, 9 + 11 * (float)random.NextDouble()));
            }

            var canyonBlend = new float[surface.Length];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = Point(x, y);
                int i = y * Size + x;
                float halfWidth = 10 + 12.5f * Noise(p, 175, 9441);
                // The three origin views keep today's low sea underfoot (their
                // palette was tuned there); the terrain rises behind them.
                float home = CloudField.SmoothRange(HomeRadius.x, HomeRadius.y,
                    p.magnitude * (1 + .18f * (Noise(p, 90, 5303) - .5f)));
                float canyonDistance = CanyonAt(p).distance;
                canyonBlend[i] = home * CloudField.SmoothRange(halfWidth - 2, halfWidth + 4, canyonDistance);
                if (relief != null)
                {
                    // Canyon floors stay at the low shelf; the rims rise with the hills.
                    float floor = Mathf.Lerp(1, CloudField.SmoothRange(halfWidth, halfWidth + 30, canyonDistance), home);
                    float valley = CloudField.SmoothRange(profile.hillValleyRadius, profile.hillValleyRadius + 110,
                        p.magnitude);
                    relief[i] = profile.hillHeight * Hill(p) * floor * valley;
                    ReliefRange = Mathf.Max(ReliefRange, relief[i]);
                }
                land[i] = Mathf.Max(1 - home, Mathf.Min(
                    CloudField.SmoothRange(abyssCut - .006f, abyssCut + .006f, macro[i]),
                    CloudField.SmoothRange(-texel * .5f, texel, WellDistance(SeaWells, p))));
                ceiling[i] = CloudField.SmoothRange(ceilingCut - .013f, ceilingCut + .013f, deck[i]) *
                    CloudField.SmoothRange(0, texel * 1.7f, WellDistance(LightWells, p));
            }
            // Solve the shelf cuts after carving. Channel density can vary
            // from seed to seed while the three altitude bands retain their area.
            float highCut = ShelfCut(.1616f, 4.75f, true, 0);
            float midCut = ShelfCut(.4710f, 0, false, highCut);
            for (int i = 0; i < surface.Length; i++)
                surface[i] = Shelves(i, midCut, highCut);

            float ShelfCut(float area, float elevation, bool high, float fixedHigh)
            {
                float lo = 0, hi = 1;
                int target = Mathf.RoundToInt(area * surface.Length);
                for (int iteration = 0; iteration < 15; iteration++)
                {
                    float cut = (lo + hi) * .5f;
                    int count = 0;
                    for (int i = 0; i < surface.Length; i++)
                        if (land[i] >= .5f && Shelves(i, high ? 0 : cut, high ? cut : fixedHigh) >= elevation) count++;
                    if (count > target) lo = cut;
                    else hi = cut;
                }
                return (lo + hi) * .5f;
            }

            float Shelves(int i, float mid, float high)
            {
                float shaped = Low + (Mid - Low) * CloudField.SmoothRange(mid - .008f, mid + .008f, macro[i])
                    + (High - Mid) * CloudField.SmoothRange(high - .008f, high + .008f, macro[i]);
                return Mathf.Lerp(Low, shaped, canyonBlend[i]);
            }
        }

        // The shelf level, without the hills: cliffs, ridges and canyons follow it.
        internal float SurfaceAt(Vector2 p) => Lookup(surface, p);
        internal float ReliefAt(Vector2 p) => relief != null ? Lookup(relief, p) : 0;
        // The height the clouds stand on.
        internal float GroundAt(Vector2 p) => SurfaceAt(p) + ReliefAt(p);

        // Slope of the hills, rise per unit along x and y.
        internal Vector2 ReliefSlope(Vector2 p)
        {
            if (relief == null) return Vector2.zero;
            var dx = new Vector2(texel, 0);
            var dy = new Vector2(0, texel);
            return new Vector2(Lookup(relief, p + dx) - Lookup(relief, p - dx),
                Lookup(relief, p + dy) - Lookup(relief, p - dy)) / (2 * texel);
        }
        internal float LandAt(Vector2 p) => Lookup(land, p);
        internal float CeilingAt(Vector2 p) => Lookup(ceiling, p);
        internal float FlotillaAt(Vector2 p) => Fbm(p, 650, 8311) - flotillaCut;
        internal float CeilingBaseAt(Vector2 p) => ceilingBase + 2.8f * (Noise(p, 180, 407) - .5f);
        // Height range of the surface channel of UploadSurface.
        internal float SurfaceRange => High - Low + ReliefRange;

        // Hill country over a warped value noise: massifs of rounded hills
        // with open plains between them (the lower 60% of the noise stays
        // flat). The top is eased, so the highest massifs keep the height of
        // Round 12 while the slopes are about twice as steep.
        private float Hill(Vector2 p)
        {
            float w = hillWavelength;
            var warp = new Vector2(Noise(p, w * 1.7f, 6211) - .5f, Noise(p, w * 1.7f, 6229) - .5f) * (w * .6f);
            Vector2 q = p + warp;
            // Two lattices turned apart: a grid line of the value noise shows
            // as a straight crease, and the two octaves no longer share one.
            var a = new Vector2(.80f * q.x + .60f * q.y, -.60f * q.x + .80f * q.y);
            var b = new Vector2(.28f * q.x - .96f * q.y, .96f * q.x + .28f * q.y);
            float n = .75f * Noise(a, w, 6203) + .25f * Noise(b, w * .47f, 6247);
            float x = Mathf.Max(0, (n - .44f) / .28f);
            x = 1.35f * (float)Math.Tanh(x / 1.35f);
            return Mathf.Pow(x, 1.35f);
        }
        internal float LightWellDistance(Vector2 p) => WellDistance(LightWells, p);
        internal float CanyonDistance(Vector2 p)
        {
            return CanyonAt(p).distance;
        }

        internal Vector2 CanyonCenter(Vector2 p)
        {
            var ridge = CanyonAt(p);
            return p - ridge.gradient * Mathf.Clamp(ridge.offset, -22, 22);
        }

        internal Vector2 CanyonDirection(Vector2 p)
        {
            Vector2 normal = CanyonAt(p).gradient;
            return new Vector2(-normal.y, normal.x);
        }

        // A ridge is the narrow trough around a signed-noise zero contour.
        // The warped contours have no preferred axis. An independent envelope
        // fades their ends and introduces junctions with the second octave.
        private (float distance, float offset, Vector2 gradient) CanyonAt(Vector2 p)
        {
            var first = Ridge(primaryRidge, 1 - CloudField.SmoothRange(.26f, .42f, Noise(p, 580, 7801)));
            var second = Ridge(secondaryRidge, 1 - CloudField.SmoothRange(.49f, .64f, Noise(p, 460, 7823)));
            return first.distance < second.distance ? first : second;

            (float distance, float offset, Vector2 gradient) Ridge(float[] map, float fade)
            {
                var dx = new Vector2(texel, 0);
                var dy = new Vector2(0, texel);
                var change = new Vector2(Lookup(map, p + dx) - Lookup(map, p - dx),
                    Lookup(map, p + dy) - Lookup(map, p - dy));
                float offset = Lookup(map, p) * (2 * texel) / Mathf.Max(.005f, change.magnitude);
                return (Mathf.Abs(offset) + 36 * fade, offset, change.normalized);
            }
        }

        // Preserve the established sea wells and the following ceiling-well
        // random sequence. The old route calculation is used only for this.
        private float LegacyWellRouteDistance(Vector2 p)
        {
            int lane = Mathf.RoundToInt(p.x / CanyonSpacing);
            float distance = Mathf.Abs(p.x - CanyonX(lane, p.y));
            int closest = lane;
            for (int i = lane - 1; i <= lane + 1; i += 2)
            {
                float candidate = Mathf.Abs(p.x - CanyonX(i, p.y));
                if (candidate >= distance) continue;
                distance = candidate;
                closest = i;
            }
            float slope = (CanyonX(closest, p.y + 3) - CanyonX(closest, p.y - 3)) / 6;
            return distance * new Vector2(slope, 1).normalized.y;
        }

        private float CanyonX(int channel, float y)
        {
            var p = new Vector2(channel * CanyonSpacing, y);
            float broad = 170 * (Noise(p, 410, 116) - .5f);
            float twist = 66 * (Noise(p, 195, 2411) - .5f);
            return channel * CanyonSpacing + broad + twist + 32 * Mathf.Sin(y / 145 + phase.x + channel * 2.4f)
                + 19 * Mathf.Sin(y / 77 + phase.y - channel * 1.7f);
        }

        internal Vector2 CurrentAt(Vector2 p)
        {
            float a = 6 * Noise(p, 510, 5823);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        internal Vector2 Gradient(Vector2 p, float step) =>
            new Vector2(SurfaceAt(p + new Vector2(step, 0)) - SurfaceAt(p - new Vector2(step, 0)),
                SurfaceAt(p + new Vector2(0, step)) - SurfaceAt(p - new Vector2(0, step)));

        internal Texture2D UploadSurface(byte[] coverage, byte[] roots, int sourceSize)
        {
            // The far march sees a wider footprint than the placed puffs.
            // Filter only the macro and abyss channels over five terrain texels.
            var farSurface = SmoothFarChannel(surface);
            if (relief != null)
                for (int i = 0; i < farSurface.Length; i++) farSurface[i] += relief[i];
            var farLand = SmoothFarChannel(land);
            var pixels = new Color32[surface.Length];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                float sx = Mathf.Clamp((x + .5f) * sourceSize / Size - .5f, 0, sourceSize - 1);
                float sy = Mathf.Clamp((y + .5f) * sourceSize / Size - .5f, 0, sourceSize - 1);
                int x0 = (int)sx, y0 = (int)sy;
                int x1 = Mathf.Min(x0 + 1, sourceSize - 1), y1 = Mathf.Min(y0 + 1, sourceSize - 1);
                pixels[i] = new Color32(ToByte((farSurface[i] - Low) / SurfaceRange), ToByte(farLand[i]),
                    Sample(coverage), Sample(roots));

                byte Sample(byte[] map) => (byte)(.5f + Mathf.Lerp(
                    Mathf.Lerp(map[y0 * sourceSize + x0], map[y0 * sourceSize + x1], sx - x0),
                    Mathf.Lerp(map[y1 * sourceSize + x0], map[y1 * sourceSize + x1], sx - x0), sy - y0));
            }
            if (relief == null)
                return Upload("Cloud terrain, abyss and far coverage", TextureFormat.RGBA32, pixels);

            // One 8-bit step of the hill range is a 1.2 m terrace. The far banks
            // take their normals from this height, so the terraces drew contour
            // stripes that slid over the hills in flight. Half floats keep the
            // height to a few centimetres; the other channels keep their bytes.
            var precise = new ushort[pixels.Length * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                precise[i * 4] = Mathf.FloatToHalf(Mathf.Clamp01((farSurface[i] - Low) / SurfaceRange));
                precise[i * 4 + 1] = Mathf.FloatToHalf(pixels[i].g / 255f);
                precise[i * 4 + 2] = Mathf.FloatToHalf(pixels[i].b / 255f);
                precise[i * 4 + 3] = Mathf.FloatToHalf(pixels[i].a / 255f);
            }
            return Upload("Cloud terrain, abyss and far coverage", TextureFormat.RGBAHalf, precise);
        }

        // The hills alone (R) and their height over the hills around them (G),
        // in shape units. The shaders take one smooth slope and the crests and
        // hollows from it, for the near sheets and the far banks alike.
        internal Texture2D UploadRelief()
        {
            if (relief == null) return null;
            // About a third of a hill: a crest stands above it, a foot below.
            int radius = Mathf.Max(2, Mathf.RoundToInt(hillWavelength * .35f / texel));
            float[] around = BoxBlur(BoxBlur(relief, radius), radius);
            var pixels = new ushort[relief.Length * 2];
            for (int i = 0; i < relief.Length; i++)
            {
                pixels[i * 2] = Mathf.FloatToHalf(relief[i]);
                pixels[i * 2 + 1] = Mathf.FloatToHalf(relief[i] - around[i]);
            }
            return Upload("Cloud hill relief", TextureFormat.RGHalf, pixels);
        }

        private static float[] BoxBlur(float[] source, int radius)
        {
            var horizontal = new float[source.Length];
            var result = new float[source.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                float[] input = pass == 0 ? source : horizontal, output = pass == 0 ? horizontal : result;
                for (int line = 0; line < Size; line++)
                for (int i = 0; i < Size; i++)
                {
                    float sum = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int j = Mathf.Clamp(i + k, 0, Size - 1);
                        sum += pass == 0 ? input[line * Size + j] : input[j * Size + line];
                    }
                    output[pass == 0 ? line * Size + i : i * Size + line] = sum / (2 * radius + 1);
                }
            }
            return result;
        }

        internal float Texel => texel;

        private static float[] SmoothFarChannel(float[] source)
        {
            var horizontal = new float[source.Length];
            var result = new float[source.Length];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                horizontal[i] = Filter(source, y * Size, 1, x);
            }
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                result[y * Size + x] = Filter(horizontal, x, Size, y);
            return result;

            static float Filter(float[] input, int start, int stride, int i)
            {
                float a = input[start + Mathf.Max(0, i - 2) * stride];
                float b = input[start + Mathf.Max(0, i - 1) * stride];
                float c = input[start + i * stride];
                float d = input[start + Mathf.Min(Size - 1, i + 1) * stride];
                float e = input[start + Mathf.Min(Size - 1, i + 2) * stride];
                return (a + 4 * b + 6 * c + 4 * d + e) / 16;
            }
        }

        internal Texture2D UploadCeiling()
        {
            // The mask's smooth edge and the hardware interpolation keep the
            // projected light pools continuous across the coverage texels.
            var pixels = new byte[ceiling.Length];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = ToByte(ceiling[i]);
            return Upload("Cloud ceiling coverage", TextureFormat.R8, pixels);
        }

        private static Texture2D Upload<T>(string name, TextureFormat format, T[] pixels) where T : struct
        {
            var texture = new Texture2D(Size, Size, format, false, true)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(false, true);
            return texture;
        }

        private float CeilingNoise(Vector2 p)
        {
            float reservation = 1 - CloudField.SmoothRange(410, 620, p.magnitude);
            float border = 1 - CloudField.SmoothRange(0, 90, edge - Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)));
            return .72f * Noise(p, 860, 3099) + .20f * Noise(p, 365, 4913) +
                .08f * Noise(p, 96, 5339) - .75f * Mathf.Max(reservation, border);
        }

        private float Fbm(Vector2 p, float wavelength, int salt) =>
            .64f * Noise(p, wavelength, salt) + .26f * Noise(p, wavelength * .46f, salt + 41) +
            .10f * Noise(p, wavelength * .21f, salt + 127);

        private float Noise(Vector2 p, float scale, int salt) => CloudField.SeaNoise(p / scale, seed ^ salt);

        private Vector2 Point(int x, int y) => new Vector2((x + .5f) * texel - edge, (y + .5f) * texel - edge);

        private float Lookup(float[] map, Vector2 p)
        {
            float x = Mathf.Clamp((p.x + edge) / texel - .5f, 0, Size - 1);
            float y = Mathf.Clamp((p.y + edge) / texel - .5f, 0, Size - 1);
            int x0 = (int)x, y0 = (int)y;
            int x1 = Mathf.Min(x0 + 1, Size - 1), y1 = Mathf.Min(y0 + 1, Size - 1);
            return Mathf.Lerp(Mathf.Lerp(map[y0 * Size + x0], map[y0 * Size + x1], x - x0),
                Mathf.Lerp(map[y1 * Size + x0], map[y1 * Size + x1], x - x0), y - y0);
        }

        private static float Quantile(float[] map, float fraction)
        {
            var sorted = (float[])map.Clone();
            Array.Sort(sorted);
            return sorted[(int)(fraction * (sorted.Length - 1))];
        }

        private static Vector2 RandomPoint(Random random, float extent) => new Vector2(
            (2 * (float)random.NextDouble() - 1) * extent, (2 * (float)random.NextDouble() - 1) * extent);

        private static bool NearWell(List<Well> wells, Vector2 p, float gap) => WellDistance(wells, p) < gap;

        private static float WellDistance(List<Well> wells, Vector2 p)
        {
            float closest = float.PositiveInfinity;
            foreach (Well well in wells)
            {
                Vector2 offset = p - well.position;
                // Texture-sized subregions can skip distant square roots.
                if (Mathf.Abs(offset.x) >= closest + well.radius ||
                    Mathf.Abs(offset.y) >= closest + well.radius) continue;
                closest = Mathf.Min(closest, offset.magnitude - well.radius);
            }
            return closest;
        }

        private static byte ToByte(float value) => (byte)(255 * Mathf.Clamp01(value) + .5f);
    }
}
