using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>형태와 분포를 바꾸지 않고 독립 표면 셰이더의 회화풍 명암만 조절합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Painterly Surface Style")]
    public sealed class CloudPainterlyStyleProfile : ScriptableObject
    {
        [Range(0f, 1f)] public float amount = 1f;

        [Range(0.05f, 1f)] public float occlusion = 0.42f;

        [Range(0f, 0.25f)] public float variation = 0.065f;

        [Min(100f)] public float brushScale = 750f;

        [Min(80f)] public float grainScale = 700f;

        [Range(0f, 0.6f)] public float grainNormalStrength = 0.045f;

        [Range(0.5f, 2f)] public float lightGain = 1.2f;

        [Header("Coated cloud shadow")]
        [Range(0f, 0.3f)] public float shadowDetail = 0.035f;

        [Min(100f)] public float shadowFormScale = 480f;

        [Range(0f, 0.3f)] public float shadowGrain = 0f;

        [Header("Layered formation lighting")]
        public bool layeredShadows;

        [Range(0f, 1f)] public float reliefStrength = 0.7f;

        [Min(40f)] public float reliefScale = 100f;

        [Range(0f, 1f)] public float cavityStrength = 0.65f;

        [Range(0f, 1f)] public float penumbraSoftness = 0.45f;

        [ColorUsage(false, true)] public Color dayPenumbra = new Color(0.66f, 0.73f, 0.89f);

        [ColorUsage(false, true)] public Color sunsetPenumbra = new Color(0.96f, 0.77f, 0.79f);

        [ColorUsage(false, true)] public Color nightPenumbra = new Color(0.44f, 0.57f, 0.82f);

        [Header("Porous cotton boundary")]
        public bool cottonBoundary;

        [Range(15f, 120f)] public float boundaryWidth = 40f;

        [Range(0f, 180f)] public float boundaryErosion = 90f;

        [Range(0.003f, 0.08f)] public float boundaryExtinction = 0.022f;

        [Min(200f)] public float boundaryNoiseScale = 1200f;

        [Range(0f, 1f)] public float boundaryNormalBlend = 0.55f;

        [Range(0f, 1f)] public float boundaryScattering = 0.4f;

        [Range(24, 256)] public int boundarySamples = 128;

        [Header("Study atmosphere")]
        public bool sharpLowerHorizon;

        [Min(2f)] public float lowerHorizonFalloff = 14f;

        [Header("Localized painterly study")]
        [Range(0f, 1f)] public float shadingDimensionality = 0.45f;

        [Range(0f, 1f)] public float paintSelfOcclusion = 0.8f;

        [Range(0.015f, 0.25f)] public float paintSoftness = 0.08f;

        [Range(0f, 1f)] public float paintShadowIntensity = 0.65f;

        [Range(0f, 0.5f)] public float terminatorBrushStrength = 0.22f;

        [Min(40f)] public float terminatorBrushScale = 180f;

        [Range(0f, 1f)] public float paintBorderIntensity = 0.65f;

        [Range(0f, 1f)] public float paintCreaseIntensity = 0.65f;

        public Texture3D cellularPaint;

        /// <summary>실제 광학 경계가 활성화된 경우에만 독립 밀도 적분 패스를 선택합니다.</summary>
        public bool UsesCottonBoundary
        {
            get { return cottonBoundary && layeredShadows && amount > 0.5f; }
        }

        // Shared verified noise assets are borrowed, never owned or destroyed by the Play copy.
        [System.NonSerialized] private Texture3D boundaryNoise;

        [System.NonSerialized] private Texture3D boundaryFlow;

        [ColorUsage(false, true)] public Color dayShadow = new Color(0.37f, 0.46f, 0.68f);

        [ColorUsage(false, true)] public Color dayMid = new Color(0.78f, 0.82f, 0.91f);

        [ColorUsage(false, true)] public Color dayLight = new Color(1.08f, 1.03f, 0.91f);

        [ColorUsage(false, true)] public Color sunsetShadow = new Color(0.37f, 0.38f, 0.63f);

        [ColorUsage(false, true)] public Color sunsetMid = new Color(0.90f, 0.67f, 0.72f);

        [ColorUsage(false, true)] public Color sunsetLight = new Color(1.25f, 0.96f, 0.67f);

        [ColorUsage(false, true)] public Color nightShadow = new Color(0.10f, 0.16f, 0.34f);

        [ColorUsage(false, true)] public Color nightMid = new Color(0.31f, 0.42f, 0.66f);

        [ColorUsage(false, true)] public Color nightLight = new Color(0.68f, 0.81f, 1.0f);

        /// <summary>색은 sRGB에서 한 번만 선형화하고 Vector로 보내 이중 색 변환을 방지합니다.</summary>
        public void Bind(MaterialPropertyBlock properties, CloudLightingState lighting)
        {
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 24f, lighting.sunElevation));
            float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -13f, lighting.sunElevation));
            properties.SetVector("_PainterlySettings", new Vector4(amount, occlusion, variation, Mathf.Max(100f, brushScale)));
            properties.SetVector("_PainterlyMicro", new Vector4(Mathf.Max(80f, grainScale), grainNormalStrength, lightGain, 0f));
            // Only the independent localized-paint shader consumes these controls; existing shaders retain their behavior.
            properties.SetVector("_PainterlyPaint", new Vector4(shadingDimensionality, paintSelfOcclusion, paintSoftness, paintShadowIntensity));
            properties.SetVector("_PainterlyBrush", new Vector4(terminatorBrushStrength, Mathf.Max(40f, terminatorBrushScale), paintBorderIntensity, paintCreaseIntensity));
            if (cellularPaint != null)
            {
                properties.SetTexture("_PainterlyCellularPatch", cellularPaint);
            }
            // 그늘의 형태 해상도와 색 조직을 분리합니다. 기본 그늘에는 점 모양 색 노이즈를 곱하지 않습니다.
            properties.SetVector("_PainterlyShadowShape", new Vector4(shadowDetail, Mathf.Max(100f, shadowFormScale), shadowGrain, 0f));
            // x=0은 이전 표면 실험을 보존합니다. 새 경로는 입체 필드로만 그늘의 조직을 만듭니다.
            float relief = 0f;
            if (layeredShadows)
            {
                relief = Mathf.Max(0.001f, reliefStrength);
            }
            properties.SetVector("_PainterlyReliefSettings", new Vector4(relief, Mathf.Max(40f, reliefScale), cavityStrength, penumbraSoftness));
            properties.SetVector("_PainterlyPenumbra", Blend(sunsetPenumbra, dayPenumbra, nightPenumbra, day, night).linear);
            float cotton = 0f;
            if (cottonBoundary)
            {
                cotton = 1f;
                if (boundaryNoise == null)
                {
                    boundaryNoise = CloudNoiseLibrary.Load("PERLIN3D", 64, 12f, 4, 0.75f);
                    boundaryFlow = CloudNoiseLibrary.Load("CURL3D", 32, 8f, 3, 0.3f);
                }
                properties.SetTexture("_PainterlyDensityNoise", boundaryNoise);
                properties.SetTexture("_PainterlyDensityFlow", boundaryFlow);
            }
            properties.SetVector("_PainterlyBody", new Vector4(cotton, boundaryWidth, boundaryErosion, boundaryExtinction));
            properties.SetVector("_PainterlyBodyDetail", new Vector4(boundaryNoiseScale, boundaryNormalBlend, boundaryScattering, boundarySamples));
            float horizon = 0f;
            if (sharpLowerHorizon)
            {
                horizon = 1f;
            }
            properties.SetVector("_PainterlySky", new Vector4(horizon, Mathf.Max(2f, lowerHorizonFalloff), 0f, 0f));
            properties.SetVector("_PainterlyShadow", Blend(sunsetShadow, dayShadow, nightShadow, day, night).linear);
            properties.SetVector("_PainterlyMid", Blend(sunsetMid, dayMid, nightMid, day, night).linear);
            properties.SetVector("_PainterlyLight", Blend(sunsetLight, dayLight, nightLight, day, night).linear);
        }

        /// <summary>낮과 밤의 팔레트를 태양 고도에 따라 석양 중간색에서 연속 보간합니다.</summary>
        private static Color Blend(Color sunset, Color day, Color night, float dayWeight, float nightWeight)
        {
            return Color.Lerp(Color.Lerp(sunset, day, dayWeight), night, nightWeight);
        }
    }
}
