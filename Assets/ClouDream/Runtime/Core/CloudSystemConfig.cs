using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// Master configuration ScriptableObject for the ClouDream Hybrid Stylized Cloud System.
    /// Shared across Rendering, Distribution, Strata, Flight Navigation, and Editor Scene Builders.
    /// </summary>
    [CreateAssetMenu(fileName = "ClouDreamSystemConfig", menuName = "ClouDream/Cloud System Config", order = 0)]
    public class CloudSystemConfig : ScriptableObject
    {
        [Header("Shared Lighting Profile")]
        public CloudLightingProfile lightingProfile;

        [Header("Quality Preset")]
        public CloudQualityPreset qualityPreset = CloudQualityPreset.High;

        [Header("Priority #1: Surface Precision & Cauliflower Marching")]
        [Range(12, 48)]
        public int heroMaxSteps = 34;

        [Range(6, 24)]
        public int midMaxSteps = 16;

        [Range(0, 4)]
        public int surfaceRefineSteps = 3;

        [Tooltip("Sphere-trace Lipschitz relaxation (<0.52 guarantees zero surface overshoot with deep cauliflower displacement).")]
        [Range(0.35f, 0.95f)]
        public float stepRelaxation = 0.48f;

        [Tooltip("Cauliflower 3D Worley billow displacement strength in normalized tower units.")]
        [Range(0.05f, 0.55f)]
        public float cauliflowerDetailStrength = 0.37f;

        [Range(0.8f, 6f)]
        public float cauliflowerMacroFreq = 3.15f;

        [Range(2f, 12f)]
        public float cauliflowerFineFreq = 6.8f;

        [Tooltip("Subtle dry-brush painterly silhouette edge erosion amplitude.")]
        [Range(0f, 0.16f)]
        public float brushErosionStrength = 0.020f;

        [Tooltip("Velvety anti-aliased edge transition width (crisp gouache feel, never blurry fog or 1px hard cutout).")]
        [Range(0.003f, 0.06f)]
        public float silhouetteEdgeSoftness = 0.026f;

        [Tooltip("Normal finite-difference epsilon controlling crisp sculpted cauliflower lobe facets.")]
        [Range(0.010f, 0.12f)]
        public float normalSmoothness = 0.019f;

        [Tooltip("Global multiplier on lobe smooth-min blend radii (0.30-0.38 keeps plump overlapping spheres crisp & distinct!).")]
        [Range(0.20f, 1.8f)]
        public float sdfSmoothnessScale = 0.32f;

        [Range(0.1f, 0.6f)]
        public float ambientOcclusionRadius = 0.22f;

        [Range(0.15f, 1.0f)]
        public float thicknessProbeDistance = 0.50f;

        [Header("Priority #3: LOD, Culling & Real-Time Optimization")]
        [Tooltip("Distance (m) where Hero LOD transitions to Mid LOD.")]
        public float lod0MaxDistance = 1550f;

        [Tooltip("Distance (m) where Mid LOD transitions to Far Impostor LOD.")]
        public float lod1MaxDistance = 3400f;

        [Tooltip("Maximum render distance (m) for distant horizon impostors.")]
        public float maxRenderDistance = 7800f;

        [Tooltip("Cross-fade width (m) between LOD tiers.")]
        public float lodTransitionWidth = 200f;

        [Tooltip("Render target resolution scale for cumulus pass (1.0 = full native crispness, 0.75 = performance).")]
        [Range(0.5f, 1.0f)]
        public float resolutionScale = 1.0f;

        public bool enableFrustumCulling = true;
        public bool enableDistanceSorting = true;

        [Range(32, 512)]
        public int maxVisibleTowers = 256;

        [Header("3D Volume & Impostor Baking")]
        [Tooltip("Resolution of the baked 3D Worley+Curl cauliflower detail volume (64 or 128).")]
        public int noiseVolumeResolution = 64;

        [Tooltip("Tile resolution per azimuth view in the baked archetype impostor atlas.")]
        public int impostorTileSize = 192;

        [Tooltip("Number of azimuth angles baked per archetype for smooth distant impostor rotation.")]
        public int impostorAzimuthCount = 8;

        public bool enableBakedImpostorAtlas = true;

        [Header("Priority #2: Multi-Strata Altitudes & Wind")]
        public float lowerDeckAltitude = -95f;
        public float cumulusBaseAltitude = -10f;
        public float cumulusMaxAltitude = 460f;
        public float cirrusAltitude = 1350f;
        public float worldCoverageRadius = 6000f;

        public Vector3 windDirection = new Vector3(0.84f, 0f, 0.54f);
        public float windSpeed = 5.5f;
        public float cloudMorphSpeed = 0.025f;

        [Header("Shader & Baked Asset References (Auto-Resolved if Null)")]
        public Shader cumulusMarchShader;
        public Shader cumulusImpostorShader;
        public Shader interiorMistShader;
        public Shader bilateralCompositeShader;
        public ComputeShader noiseBakerCompute;
        public ComputeShader impostorBakerCompute;

        [Tooltip("Optional pre-baked 3D detail volume asset; auto-generated via Compute if unassigned.")]
        public Texture3D bakedDetailVolume;

        [Tooltip("Optional pre-baked impostor color/mask atlas; auto-generated via Compute if unassigned.")]
        public Texture2D bakedImpostorColorAtlas;

        [Tooltip("Optional pre-baked impostor normal/depth atlas; auto-generated via Compute if unassigned.")]
        public Texture2D bakedImpostorNormalAtlas;

        public Vector3 GetNormalizedWindDirection()
        {
            return windDirection.sqrMagnitude > 0.0001f ? windDirection.normalized : new Vector3(0.84f, 0f, 0.54f);
        }

        public void ApplyQualityPreset(CloudQualityPreset preset)
        {
            qualityPreset = preset;
            switch (preset)
            {
                case CloudQualityPreset.Ultra:
                    heroMaxSteps = 40;
                    midMaxSteps = 20;
                    surfaceRefineSteps = 3;
                    resolutionScale = 1.0f;
                    lod0MaxDistance = 2000f;
                    lod1MaxDistance = 4000f;
                    maxVisibleTowers = 320;
                    break;
                case CloudQualityPreset.High:
                    heroMaxSteps = 34;
                    midMaxSteps = 16;
                    surfaceRefineSteps = 3;
                    resolutionScale = 1.0f;
                    lod0MaxDistance = 1550f;
                    lod1MaxDistance = 3400f;
                    maxVisibleTowers = 256;
                    break;
                case CloudQualityPreset.Balanced:
                    heroMaxSteps = 26;
                    midMaxSteps = 13;
                    surfaceRefineSteps = 2;
                    resolutionScale = 0.85f;
                    lod0MaxDistance = 1250f;
                    lod1MaxDistance = 2800f;
                    maxVisibleTowers = 192;
                    break;
                case CloudQualityPreset.Performance:
                    heroMaxSteps = 20;
                    midMaxSteps = 10;
                    surfaceRefineSteps = 1;
                    resolutionScale = 0.70f;
                    lod0MaxDistance = 950f;
                    lod1MaxDistance = 2200f;
                    maxVisibleTowers = 144;
                    break;
            }
        }
    }
}
