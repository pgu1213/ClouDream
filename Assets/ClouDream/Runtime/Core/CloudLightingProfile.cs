using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.Core
{
    /// <summary>
    /// Calibrated painterly lighting & color palette ScriptableObject shared across all cloud strata.
    /// Defaults are calibrated to the warm cream-ivory crests, peach-apricot terminators,
    /// luminous cerulean-cyan shadows, saturated aqua-teal crevice AO, and golden-cream backlit rims
    /// of the ClouDream reference art direction.
    /// </summary>
    [CreateAssetMenu(fileName = "ClouDreamLightingProfile", menuName = "ClouDream/Cloud Lighting Profile", order = 1)]
    public class CloudLightingProfile : ScriptableObject
    {
        [Header("Sun & Sky Atmosphere (sRGB Swatches -> Auto-Converted to Linear in Shaders)")]
        [Tooltip("Direction FROM origin TOWARD the sun (normalized automatically). Upper-right 3/4 cross-lighting (yaw=45.4 deg, elev=22.3 deg).")]
        public Vector3 sunDirection = new Vector3(0.66f, 0.38f, 0.65f);

        [ColorUsage(false, true)]
        public Color sunColor = new Color(1.000f, 0.980f, 0.902f, 1f); // #FFFAE6 Warm Golden-Cream Core

        [Min(0f)]
        public float sunIntensity = 1.30f;

        [ColorUsage(false, true)]
        public Color sunCoronaColor = new Color(1.000f, 0.906f, 0.784f, 1f); // Warm Peach-Gold Starburst Corona

        public Color skyZenithColor = new Color(0.140f, 0.680f, 0.950f, 1f); // Pre-Neutral-tonemap -> #51BBE0 (C*~29, h=232 deg)
        public Color skyMidColor = new Color(0.260f, 0.780f, 0.960f, 1f); // Pre-Neutral-tonemap -> #7ECDE3
        public Color skyHorizonColor = new Color(0.440f, 0.850f, 0.970f, 1f); // Pre-Neutral-tonemap -> #93D5E9

        [Header("Aerial Perspective Haze")]
        public Color horizonHazeColor = new Color(0.440f, 0.850f, 0.970f, 1f);
        public float hazeStartDistance = 1050f;
        public float hazeEndDistance = 7000f;
        [Range(0.0002f, 0.01f)]
        public float hazeHeightFalloff = 0.0018f;
        [Range(0f, 1f)]
        public float maxHazeBlend = 0.72f;

        [Header("4-Zone Cumulus Painterly Ramp (Pre-Compensated for HDRP Neutral Tonemapping)")]
        [Tooltip("Zone 1: Bold warm luminous cream-ivory sunlit crest (#FFF7E8).")]
        [ColorUsage(false, true)]
        public Color sunlitCrestColor = new Color(1.000f, 0.965f, 0.898f, 1f); // #FFF6E5

        [Tooltip("Zone 2: Warm luminous peach-apricot bounce along painterly terminator.")]
        [ColorUsage(false, true)]
        public Color terminatorBounceColor = new Color(1.000f, 0.905f, 0.770f, 1f);

        [Tooltip("Zone 3: Luminous pastel cerulean-turquoise shadow body (L*~81, C*~17, h~217 deg, zero neon/mud).")]
        public Color shadowBodyColor = new Color(0.450f, 0.805f, 0.905f, 1f);

        [Tooltip("Zone 4: Saturated cerulean-teal deep crevice AO (C*~23, h~219 deg).")]
        public Color creviceAoColor = new Color(0.270f, 0.685f, 0.815f, 1f);

        [Tooltip("Upward cerulean-aqua bounce light reflected from sunlit lower cloud deck.")]
        public Color lowerBounceColor = new Color(0.560f, 0.840f, 0.900f, 1f);

        [Tooltip("Negative offset wraps warm sunlit cream across 45-55% of 3/4 cross-lit puff clusters while directional self-shadow carves deep cyan crevices!")]
        [Range(-0.5f, 0.5f)]
        public float terminatorOffset = -0.07f;

        [Range(0.05f, 0.7f)]
        public float terminatorWidth = 0.135f;

        [Tooltip("Controls crisp painterly shading softness (lower = crisp gouache break between cream & cyan).")]
        [Range(0.05f, 0.8f)]
        public float painterlyStepSoftness = 0.095f;

        [Range(0f, 0.75f)]
        public float shadowSaturationBoost = 0.30f;

        [Range(0f, 1.5f)]
        public float creviceAoStrength = 1.12f;

        [Range(0f, 1f)]
        public float lowerBounceStrength = 0.22f;

        [Range(0f, 0.35f)]
        public float ambientLift = 0.04f;

        [Header("Backlit Golden-Cream SSS & Silver Lining")]
        [ColorUsage(false, true)]
        public Color backlitRimColor = new Color(1.000f, 0.938f, 0.780f, 1f); // Radiant golden-cream rim

        [Range(0f, 3f)]
        public float backlitIntensity = 1.65f;

        [Range(0.1f, 0.92f)]
        public float backlitPhaseG = 0.75f;

        [Range(0.5f, 8f)]
        public float silverLiningSharpness = 3.0f;

        [Range(0f, 2f)]
        public float hdrBloomBoost = 0.82f;

        [Range(0.2f, 2.5f)]
        public float rimThicknessScale = 1.20f;

        [Range(0f, 1.5f)]
        public float forwardScatterBoost = 0.52f;

        [Tooltip("Master pre-exposed linear HDR calibration scale under Neutral tonemapping.")]
        [Range(0.25f, 4f)]
        public float exposureOutputScale = 1.28f;

        [Header("Lower Sweeping Cloud-Floor Deck Palette")]
        [ColorUsage(false, true)]
        public Color lowerDeckTopColor = new Color(0.992f, 0.945f, 0.886f, 1f); // #FDF1E2
        public Color lowerDeckShadowColor = new Color(0.400f, 0.785f, 0.920f, 1f); // Vibrant cerulean underside
        public Color lowerDeckEdgeColor = new Color(0.988f, 0.918f, 0.862f, 1f); // #FBEADC

        [Header("Upper High-Altitude Cirrus Palette")]
        [ColorUsage(false, true)]
        public Color cirrusBaseColor = new Color(0.753f, 0.859f, 0.886f, 1f); // #C0DBE2
        [ColorUsage(false, true)]
        public Color cirrusSunTintColor = new Color(0.961f, 0.886f, 0.898f, 1f); // #F5E2E5 Rose Rim
        public Color cirrusShadowTintColor = new Color(0.690f, 0.824f, 0.875f, 1f); // #B0D2DF

        [Header("Fly-Through Interior Mist")]
        public Color interiorMistColor = new Color(0.840f, 0.940f, 0.965f, 1f);
        public Color interiorMistSunTint = new Color(0.992f, 0.949f, 0.882f, 1f);
        [Range(0f, 0.95f)]
        public float interiorMistMaxAlpha = 0.68f;
        [Range(5f, 120f)]
        public float interiorMistFadeDistance = 35f;

        /// <summary>
        /// Converts an sRGB Color swatch into exact Unity Linear RGB Vector4.
        /// Passed via SetGlobalVector (NOT SetGlobalColor) to guarantee zero double-gamma conversion in Linear HDRP.
        /// </summary>
        public static Vector4 ToLinearVector(Color srgbColor)
        {
            return new Vector4(
                Mathf.GammaToLinearSpace(Mathf.Max(0f, srgbColor.r)),
                Mathf.GammaToLinearSpace(Mathf.Max(0f, srgbColor.g)),
                Mathf.GammaToLinearSpace(Mathf.Max(0f, srgbColor.b)),
                srgbColor.a);
        }

        public Vector3 GetNormalizedSunDirection()
        {
            return sunDirection.sqrMagnitude > 0.0001f ? sunDirection.normalized : new Vector3(0.45f, 0.42f, 0.79f).normalized;
        }

        /// <summary>
        /// Pushes all calibrated palette & lighting parameters into a CommandBuffer for HDRP CustomPass execution.
        /// </summary>
        public void ApplyToCommandBuffer(CommandBuffer cmd, float aoRadius = 0.28f, float thicknessProbeDist = 0.45f)
        {
            Vector3 sunDir = GetNormalizedSunDirection();
            cmd.SetGlobalVector(CloudShaderIDs.SunDir, new Vector4(sunDir.x, sunDir.y, sunDir.z, sunIntensity));
            cmd.SetGlobalVector(CloudShaderIDs.SunColor, ToLinearVector(sunColor));
            cmd.SetGlobalVector(CloudShaderIDs.SunCoronaColor, ToLinearVector(sunCoronaColor));
            cmd.SetGlobalVector(CloudShaderIDs.SkyZenithColor, ToLinearVector(skyZenithColor));
            cmd.SetGlobalVector(CloudShaderIDs.SkyMidColor, ToLinearVector(skyMidColor));
            cmd.SetGlobalVector(CloudShaderIDs.SkyHorizonColor, ToLinearVector(skyHorizonColor));
            cmd.SetGlobalVector(CloudShaderIDs.HorizonHazeColor, ToLinearVector(horizonHazeColor));
            cmd.SetGlobalVector(CloudShaderIDs.HazeParams, new Vector4(
                hazeStartDistance,
                Mathf.Max(hazeStartDistance + 100f, hazeEndDistance),
                hazeHeightFalloff,
                maxHazeBlend));

            cmd.SetGlobalVector(CloudShaderIDs.SunlitCrestColor, ToLinearVector(sunlitCrestColor));
            cmd.SetGlobalVector(CloudShaderIDs.TerminatorBounceColor, ToLinearVector(terminatorBounceColor));
            cmd.SetGlobalVector(CloudShaderIDs.ShadowBodyColor, ToLinearVector(shadowBodyColor));
            cmd.SetGlobalVector(CloudShaderIDs.CreviceAoColor, ToLinearVector(creviceAoColor));
            cmd.SetGlobalVector(CloudShaderIDs.LowerBounceColor, ToLinearVector(lowerBounceColor));

            cmd.SetGlobalVector(CloudShaderIDs.RampParams, new Vector4(
                terminatorOffset,
                terminatorWidth,
                painterlyStepSoftness,
                shadowSaturationBoost));

            cmd.SetGlobalVector(CloudShaderIDs.AoAndShadowParams, new Vector4(
                creviceAoStrength,
                aoRadius,
                lowerBounceStrength,
                ambientLift));

            cmd.SetGlobalVector(CloudShaderIDs.BacklitRimColor, ToLinearVector(backlitRimColor));
            cmd.SetGlobalVector(CloudShaderIDs.BacklitParams, new Vector4(
                backlitIntensity,
                backlitPhaseG,
                silverLiningSharpness,
                hdrBloomBoost));

            cmd.SetGlobalVector(CloudShaderIDs.ThicknessParams, new Vector4(
                thicknessProbeDist,
                rimThicknessScale,
                forwardScatterBoost,
                exposureOutputScale));

            cmd.SetGlobalVector(CloudShaderIDs.LowerDeckTopColor, ToLinearVector(lowerDeckTopColor));
            cmd.SetGlobalVector(CloudShaderIDs.LowerDeckShadowColor, ToLinearVector(lowerDeckShadowColor));
            cmd.SetGlobalVector(CloudShaderIDs.LowerDeckEdgeColor, ToLinearVector(lowerDeckEdgeColor));

            cmd.SetGlobalVector(CloudShaderIDs.CirrusBaseColor, ToLinearVector(cirrusBaseColor));
            cmd.SetGlobalVector(CloudShaderIDs.CirrusSunTintColor, ToLinearVector(cirrusSunTintColor));
            cmd.SetGlobalVector(CloudShaderIDs.CirrusShadowTintColor, ToLinearVector(cirrusShadowTintColor));

            cmd.SetGlobalVector(CloudShaderIDs.InteriorMistColor, ToLinearVector(interiorMistColor));
            cmd.SetGlobalVector(CloudShaderIDs.InteriorMistSunTint, ToLinearVector(interiorMistSunTint));
        }

        /// <summary>
        /// Pushes all calibrated palette & lighting parameters globally for regular Unity shaders (Lower Deck, Cirrus, Sky).
        /// </summary>
        public void ApplyToGlobalShaders(float aoRadius = 0.28f, float thicknessProbeDist = 0.45f)
        {
            Vector3 sunDir = GetNormalizedSunDirection();
            Shader.SetGlobalVector(CloudShaderIDs.SunDir, new Vector4(sunDir.x, sunDir.y, sunDir.z, sunIntensity));
            Shader.SetGlobalVector(CloudShaderIDs.SunColor, ToLinearVector(sunColor));
            Shader.SetGlobalVector(CloudShaderIDs.SunCoronaColor, ToLinearVector(sunCoronaColor));
            Shader.SetGlobalVector(CloudShaderIDs.SkyZenithColor, ToLinearVector(skyZenithColor));
            Shader.SetGlobalVector(CloudShaderIDs.SkyMidColor, ToLinearVector(skyMidColor));
            Shader.SetGlobalVector(CloudShaderIDs.SkyHorizonColor, ToLinearVector(skyHorizonColor));
            Shader.SetGlobalVector(CloudShaderIDs.HorizonHazeColor, ToLinearVector(horizonHazeColor));
            Shader.SetGlobalVector(CloudShaderIDs.HazeParams, new Vector4(
                hazeStartDistance,
                Mathf.Max(hazeStartDistance + 100f, hazeEndDistance),
                hazeHeightFalloff,
                maxHazeBlend));

            Shader.SetGlobalVector(CloudShaderIDs.SunlitCrestColor, ToLinearVector(sunlitCrestColor));
            Shader.SetGlobalVector(CloudShaderIDs.TerminatorBounceColor, ToLinearVector(terminatorBounceColor));
            Shader.SetGlobalVector(CloudShaderIDs.ShadowBodyColor, ToLinearVector(shadowBodyColor));
            Shader.SetGlobalVector(CloudShaderIDs.CreviceAoColor, ToLinearVector(creviceAoColor));
            Shader.SetGlobalVector(CloudShaderIDs.LowerBounceColor, ToLinearVector(lowerBounceColor));

            Shader.SetGlobalVector(CloudShaderIDs.RampParams, new Vector4(
                terminatorOffset,
                terminatorWidth,
                painterlyStepSoftness,
                shadowSaturationBoost));

            Shader.SetGlobalVector(CloudShaderIDs.AoAndShadowParams, new Vector4(
                creviceAoStrength,
                aoRadius,
                lowerBounceStrength,
                ambientLift));

            Shader.SetGlobalVector(CloudShaderIDs.BacklitRimColor, ToLinearVector(backlitRimColor));
            Shader.SetGlobalVector(CloudShaderIDs.BacklitParams, new Vector4(
                backlitIntensity,
                backlitPhaseG,
                silverLiningSharpness,
                hdrBloomBoost));

            Shader.SetGlobalVector(CloudShaderIDs.ThicknessParams, new Vector4(
                thicknessProbeDist,
                rimThicknessScale,
                forwardScatterBoost,
                exposureOutputScale));

            Shader.SetGlobalVector(CloudShaderIDs.LowerDeckTopColor, ToLinearVector(lowerDeckTopColor));
            Shader.SetGlobalVector(CloudShaderIDs.LowerDeckShadowColor, ToLinearVector(lowerDeckShadowColor));
            Shader.SetGlobalVector(CloudShaderIDs.LowerDeckEdgeColor, ToLinearVector(lowerDeckEdgeColor));

            Shader.SetGlobalVector(CloudShaderIDs.CirrusBaseColor, ToLinearVector(cirrusBaseColor));
            Shader.SetGlobalVector(CloudShaderIDs.CirrusSunTintColor, ToLinearVector(cirrusSunTintColor));
            Shader.SetGlobalVector(CloudShaderIDs.CirrusShadowTintColor, ToLinearVector(cirrusShadowTintColor));

            Shader.SetGlobalVector(CloudShaderIDs.InteriorMistColor, ToLinearVector(interiorMistColor));
            Shader.SetGlobalVector(CloudShaderIDs.InteriorMistSunTint, ToLinearVector(interiorMistSunTint));
        }
    }
}
