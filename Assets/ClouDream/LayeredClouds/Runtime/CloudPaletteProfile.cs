using UnityEngine;

namespace ClouDream.LayeredClouds
{
    [CreateAssetMenu(menuName = "ClouDream/Cloud Palette Profile")]
    public sealed class CloudPaletteProfile : ScriptableObject
    {
        public string code;
        public string label;
        [ColorUsage(false, true)] public Color[] stops = new Color[10];
        public float[] positions = { .035f, .07f, .16f, .27f, .37f, .46f, .60f, .79f, .89f, .975f };
        [ColorUsage(false, true)] public Color skyTop;
        [ColorUsage(false, true)] public Color skyMid;
        [ColorUsage(false, true)] public Color skyHorizon;
        [ColorUsage(false, true)] public Color sunRadiance;
        [ColorUsage(false, true)] public Color skySun;
        public Vector2 sunAzimuthElevation;
        [HideInInspector] public Texture2D lut;

        public Vector3 SunDirection =>
            Quaternion.Euler(-sunAzimuthElevation.y, sunAzimuthElevation.x, 0) * Vector3.forward;

        public Color Evaluate(float key)
        {
            int count = Mathf.Min(positions?.Length ?? 0, stops?.Length ?? 0);
            if (count == 0) return Color.black;
            if (key <= positions[0]) return stops[0];
            for (int i = 1; i < count; i++)
            {
                if (key == positions[i]) return stops[i];
                if (key < positions[i])
                {
                    float t = Mathf.InverseLerp(positions[i - 1], positions[i], key);
                    Color a = stops[i - 1], b = stops[i];
                    return CloudOklab.ToLinear(Vector3.LerpUnclamped(CloudOklab.FromLinear(a), CloudOklab.FromLinear(b), t),
                        Mathf.LerpUnclamped(a.a, b.a, t));
                }
            }
            return stops[count - 1];
        }
    }

    internal static class CloudOklab
    {
        internal static Vector3 FromLinear(Color color)
        {
            float l = CubeRoot(.4122214708f * color.r + .5363325363f * color.g + .0514459929f * color.b);
            float m = CubeRoot(.2119034982f * color.r + .6806995451f * color.g + .1073969566f * color.b);
            float s = CubeRoot(.0883024619f * color.r + .2817188376f * color.g + .6299787005f * color.b);
            return new Vector3(.2104542553f * l + .7936177850f * m - .0040720468f * s,
                1.9779984951f * l - 2.4285922050f * m + .4505937099f * s,
                .0259040371f * l + .7827717662f * m - .8086757660f * s);
        }

        internal static Color ToLinear(Vector3 lab, float alpha)
        {
            float l = lab.x + .3963377774f * lab.y + .2158037573f * lab.z;
            float m = lab.x - .1055613458f * lab.y - .0638541728f * lab.z;
            float s = lab.x - .0894841775f * lab.y - 1.2914855480f * lab.z;
            l = l * l * l;
            m = m * m * m;
            s = s * s * s;
            return new Color(4.0767416621f * l - 3.3077115913f * m + .2309699292f * s,
                -1.2684380046f * l + 2.6097574011f * m - .3413193965f * s,
                -.0041960863f * l - .7034186147f * m + 1.7076147010f * s, alpha);
        }

        private static float CubeRoot(float value) => Mathf.Sign(value) * Mathf.Pow(Mathf.Abs(value), 1f / 3f);
    }
}
