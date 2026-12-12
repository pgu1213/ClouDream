using System;
using UnityEngine;

namespace ClouDream.Runtime.Distribution
{
    /// <summary>
    /// Continuous, deterministic 2D/3D navigable flight-corridor and macro-cluster field.
    /// Carves winding open sky canyons across an endless sky plane so players always have
    /// dramatic cloud-framed vistas (never trapped in impenetrable walls), while boosting
    /// cloud formation density along canyon rims.
    /// </summary>
    [Serializable]
    public class FlightCorridorField
    {
        [Header("Primary Hero Skyway")]
        [Tooltip("Primary corridor half-width near origin (total width = 2x).")]
        [Min(120f)]
        public float primaryHalfWidth = 310f;

        [Tooltip("Azimuth direction of the hero skyway in XZ.")]
        public Vector2 primaryDirection = new Vector2(0.32f, 0.947f);

        [Header("Endless Skyway Network")]
        [Tooltip("Spacing (m) between winding secondary corridor channels across the world.")]
        [Min(900f)]
        public float networkSpacing = 2000f;

        [Tooltip("Half-width (m) of secondary winding corridors.")]
        [Min(100f)]
        public float secondaryHalfWidth = 220f;

        [Tooltip("Domain warp amplitude (m) for organic meandering canyon paths.")]
        [Range(0f, 650f)]
        public float warpAmplitude = 260f;

        [Tooltip("Spatial frequency of macro cloud-bank density waves.")]
        [Range(0.0002f, 0.003f)]
        public float macroDensityFrequency = 0.00085f;

        public struct Sample
        {
            /// <summary>Signed distance to nearest open corridor edge (&lt; 0 inside open corridor, &gt; 0 inside cloud zone).</summary>
            public float signedDistance;

            /// <summary>True when XZ lies inside a carved navigable flight corridor.</summary>
            public bool isInsideCorridor;

            /// <summary>Normalized [0..1] ridge boost peaking right along corridor walls (frames vistas dramatically).</summary>
            public float rimWallBoost;

            /// <summary>Macro cluster density [0..1] controlling large-scale cloud archipelagos vs clear sky basins.</summary>
            public float macroDensity;

            /// <summary>Effective minimum corridor width (m) in this region.</summary>
            public float localCorridorWidth;
        }

        private readonly int _seed;

        public FlightCorridorField(int seed = 1337)
        {
            _seed = seed;
        }

        public Sample Evaluate(Vector2 xz)
        {
            Vector2 dir = primaryDirection.sqrMagnitude > 0.0001f ? primaryDirection.normalized : new Vector2(0.32f, 0.947f);
            Vector2 perp = new Vector2(-dir.y, dir.x);

            // Domain warp for natural meandering S-curves (zero grid artifacts)
            float warpX = (Fbm2D(xz * 0.00042f + new Vector2(11.3f, 5.7f)) - 0.5f) * 2f * warpAmplitude;
            float warpZ = (Fbm2D(xz * 0.00042f + new Vector2(29.1f, 41.9f)) - 0.5f) * 2f * warpAmplitude;

            // 1. Primary Hero Corridor passing smoothly through origin vista
            float along = Vector2.Dot(xz, dir);
            float across = Vector2.Dot(xz, perp);

            // Gentle S-curve keeping (-20..+120) open near z in [-400..+500] for reference camera presets
            float sCurve = Mathf.Sin(along * 0.00145f) * 140f + Mathf.Sin(along * 0.00055f + 0.9f) * 190f;
            float originWeight = Mathf.Exp(-(along * along) / (950f * 950f));
            float dampedWarp = warpX * (1f - 0.85f * originWeight);
            float primaryCenterOffset = sCurve * (1f - 0.65f * originWeight) + dampedWarp;

            float distFromPrimaryAxis = Mathf.Abs(across - primaryCenterOffset);
            float widthMod = 1f + 0.18f * Mathf.Sin(along * 0.0021f + 0.4f);
            float localPrimaryHalf = primaryHalfWidth * widthMod;
            float sdPrimary = distFromPrimaryAxis - localPrimaryHalf;

            // 2. Infinite Warped Orthogonal/Diagonal Corridor Lattice (connected navigable canyons everywhere)
            Vector2 wPos = xz + new Vector2(warpX, warpZ);
            float rotAngle = 0.42f;
            float ca = Mathf.Cos(rotAngle);
            float sa = Mathf.Sin(rotAngle);
            Vector2 rPos = new Vector2(wPos.x * ca - wPos.y * sa, wPos.x * sa + wPos.y * ca);

            float cellA = Mathf.Abs(ModCentered(rPos.x, networkSpacing));
            float cellB = Mathf.Abs(ModCentered(rPos.y + networkSpacing * 0.5f, networkSpacing));
            float sdNetA = cellA - secondaryHalfWidth;
            float sdNetB = cellB - secondaryHalfWidth;
            float sdNetwork = Mathf.Min(sdNetA, sdNetB);

            // Smoothly fade network corridors inside the immediate hero vista so primary framing stays crisp
            float sdCombined = Mathf.Min(sdPrimary, Mathf.Lerp(sdPrimary, sdNetwork, 1f - 0.55f * originWeight));

            // 3. Macro-cluster archipelago field (creates natural alternating dense walls and open sky basins)
            float macro = Fbm2D(xz * macroDensityFrequency + new Vector2(_seed * 0.013f, _seed * 0.029f));
            macro = Mathf.SmoothStep(0.18f, 0.82f, macro);

            // Rim boost peaks 40m..240m outside corridor boundaries to form flanking cumulus walls
            float outsideDist = Mathf.Max(0f, sdCombined);
            float rimBoost = Mathf.Exp(-Mathf.Pow((outsideDist - 125f) / 145f, 2f));

            float localWidth = sdPrimary <= sdNetwork ? localPrimaryHalf * 2f : secondaryHalfWidth * 2f;

            return new Sample
            {
                signedDistance = sdCombined,
                isInsideCorridor = sdCombined < 0f,
                rimWallBoost = rimBoost,
                macroDensity = macro,
                localCorridorWidth = localWidth
            };
        }

        private static float ModCentered(float value, float period)
        {
            float m = value - period * Mathf.Floor(value / period);
            if (m > period * 0.5f)
            {
                m -= period;
            }
            return m;
        }

        private float Fbm2D(Vector2 p)
        {
            float sum = 0f;
            float amp = 0.55f;
            float freq = 1f;
            float norm = 0f;

            for (int i = 0; i < 3; i++)
            {
                sum += amp * ValueNoise2D(p * freq + new Vector2(i * 17.3f + _seed * 0.1f, i * 31.7f));
                norm += amp;
                freq *= 2.07f;
                amp *= 0.5f;
            }

            return sum / Mathf.Max(0.0001f, norm);
        }

        private static float ValueNoise2D(Vector2 p)
        {
            Vector2 i = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
            Vector2 f = new Vector2(p.x - i.x, p.y - i.y);
            Vector2 u = new Vector2(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y));

            float a = Hash21(i);
            float b = Hash21(i + new Vector2(1f, 0f));
            float c = Hash21(i + new Vector2(0f, 1f));
            float d = Hash21(i + new Vector2(1f, 1f));

            return Mathf.Lerp(Mathf.Lerp(a, b, u.x), Mathf.Lerp(c, d, u.x), u.y);
        }

        private static float Hash21(Vector2 p)
        {
            float h = Vector2.Dot(p, new Vector2(127.1f, 311.7f));
            float s = Mathf.Sin(h) * 43758.5453123f;
            return s - Mathf.Floor(s);
        }
    }
}
