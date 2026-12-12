using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// Centralized pre-hashed Shader Property IDs shared across Cumulus, Lower Deck, Cirrus, and Sky shaders.
    /// Zero runtime string hashing or GC allocation.
    /// </summary>
    public static class CloudShaderIDs
    {
        // Global Sun, Sky & Wind uniforms
        public static readonly int SunDir = Shader.PropertyToID("_ClouDreamSunDir");
        public static readonly int SunColor = Shader.PropertyToID("_ClouDreamSunColor");
        public static readonly int SunCoronaColor = Shader.PropertyToID("_ClouDreamSunCoronaColor");
        public static readonly int SkyZenithColor = Shader.PropertyToID("_ClouDreamSkyZenithColor");
        public static readonly int SkyMidColor = Shader.PropertyToID("_ClouDreamSkyMidColor");
        public static readonly int SkyHorizonColor = Shader.PropertyToID("_ClouDreamSkyHorizonColor");
        public static readonly int HorizonHazeColor = Shader.PropertyToID("_ClouDreamHorizonHazeColor");
        public static readonly int HazeParams = Shader.PropertyToID("_ClouDreamHazeParams"); // x=start, y=end, z=heightFalloff, w=skyBlend
        public static readonly int WindParams = Shader.PropertyToID("_ClouDreamWindParams"); // xyz=windDir*speed, w=morphTime
        public static readonly int StrataAltitudes = Shader.PropertyToID("_ClouDreamStrataAltitudes"); // x=lowerDeck, y=cumulusMin, z=cumulusMax, w=cirrus

        // 4-Zone Painterly Lighting Ramp
        public static readonly int SunlitCrestColor = Shader.PropertyToID("_ClouDreamSunlitCrestColor");
        public static readonly int TerminatorBounceColor = Shader.PropertyToID("_ClouDreamTerminatorColor");
        public static readonly int ShadowBodyColor = Shader.PropertyToID("_ClouDreamShadowBodyColor");
        public static readonly int CreviceAoColor = Shader.PropertyToID("_ClouDreamCreviceAoColor");
        public static readonly int LowerBounceColor = Shader.PropertyToID("_ClouDreamLowerBounceColor");
        public static readonly int RampParams = Shader.PropertyToID("_ClouDreamRampParams"); // x=termOffset, y=termWidth, z=stepSoftness, w=shadowSatBoost
        public static readonly int AoAndShadowParams = Shader.PropertyToID("_ClouDreamAoParams"); // x=aoStrength, y=aoRadius, z=lowerBounceStrength, w=ambientLift

        // Backlit SSS & Silver Lining
        public static readonly int BacklitRimColor = Shader.PropertyToID("_ClouDreamBacklitRimColor");
        public static readonly int BacklitParams = Shader.PropertyToID("_ClouDreamBacklitParams"); // x=intensity, y=phaseG, z=rimSharpness, w=hdrBloomBoost
        public static readonly int ThicknessParams = Shader.PropertyToID("_ClouDreamThicknessParams"); // x=probeDist, y=thicknessScale, z=forwardScatterBoost, w=exposureScale

        // Strata-specific palette globals (consumed by @strata-world shaders)
        public static readonly int LowerDeckTopColor = Shader.PropertyToID("_ClouDreamLowerDeckTopColor");
        public static readonly int LowerDeckShadowColor = Shader.PropertyToID("_ClouDreamLowerDeckShadowColor");
        public static readonly int LowerDeckEdgeColor = Shader.PropertyToID("_ClouDreamLowerDeckEdgeColor");
        public static readonly int CirrusBaseColor = Shader.PropertyToID("_ClouDreamCirrusBaseColor");
        public static readonly int CirrusSunTintColor = Shader.PropertyToID("_ClouDreamCirrusSunTintColor");
        public static readonly int CirrusShadowTintColor = Shader.PropertyToID("_ClouDreamCirrusShadowTintColor");

        // Interior Fly-Through Mist
        public static readonly int InteriorMistColor = Shader.PropertyToID("_ClouDreamInteriorMistColor");
        public static readonly int InteriorMistSunTint = Shader.PropertyToID("_ClouDreamInteriorMistSunTint");
        public static readonly int InteriorMistParams = Shader.PropertyToID("_ClouDreamInteriorMistParams"); // x=factor, y=maxAlpha, z=sunGlow, w=unused

        // Cumulus Marching & Geometry Params
        public static readonly int MarchParams = Shader.PropertyToID("_ClouDreamMarchParams"); // x=maxSteps, y=refineSteps, z=relaxation, w=edgeSoftness
        public static readonly int DetailParams = Shader.PropertyToID("_ClouDreamDetailParams"); // x=detailAmp, y=macroFreq, z=fineFreq, w=brushErosion
        public static readonly int SurfaceParams = Shader.PropertyToID("_ClouDreamSurfaceParams"); // x=normalSmooth, y=sdfSmoothScale, z=lod0Dist, w=lod1Dist
        public static readonly int LodParams = Shader.PropertyToID("_ClouDreamLodParams"); // x=lod0Dist, y=lod1Dist, z=maxDist, w=lodTransitionWidth
        public static readonly int InstanceOffset = Shader.PropertyToID("_ClouDreamInstanceOffset");

        // GPU Buffers & Textures
        public static readonly int TowerBuffer = Shader.PropertyToID("_ClouDreamTowerBuffer");
        public static readonly int LobeBuffer = Shader.PropertyToID("_ClouDreamLobeBuffer");
        public static readonly int DetailVolumeTex = Shader.PropertyToID("_ClouDreamDetailVolume");
        public static readonly int ImpostorColorAtlas = Shader.PropertyToID("_ClouDreamImpostorColorAtlas");
        public static readonly int ImpostorNormalAtlas = Shader.PropertyToID("_ClouDreamImpostorNormalAtlas");
        public static readonly int ImpostorAtlasParams = Shader.PropertyToID("_ClouDreamImpostorAtlasParams"); // x=archetypeCount, y=azimuthCount, z=elevationCount, w=hasBakedAtlas
        public static readonly int CloudColorTarget = Shader.PropertyToID("_ClouDreamCloudColorTex");
        public static readonly int CloudTargetScale = Shader.PropertyToID("_ClouDreamTargetScale");
    }
}
