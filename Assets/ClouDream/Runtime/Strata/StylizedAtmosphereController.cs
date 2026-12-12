using ClouDream.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.Runtime.Strata
{
    /// <summary>
    /// Stylized HDRP Sky, Sun, Atmospheric Haze & Global Strata Synchronizer.
    /// Implements ICloudAtmosphereBridge, configures HDRP Volume overrides (VisualEnvironment,
    /// GradientSky, Fixed Exposure, Bloom, Neutral Tonemapping, Height Fog), rotates the Directional Sun Light,
    /// and pushes calibrated global shader uniforms across all three cloud strata.
    /// </summary>
    [ExecuteAlways]
    public class StylizedAtmosphereController : MonoBehaviour, ICloudAtmosphereBridge
    {
        [Header("Shared Configuration")]
        [SerializeField] private CloudSystemConfig systemConfig;
        [SerializeField] private CloudLightingProfile lightingProfile;

        [Header("Scene References")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Volume skyVolume;

        [Header("Stylized Sun Corona Settings")]
        [SerializeField] private Shader sunCoronaShader;
        [Range(0.005f, 0.08f)]
        [SerializeField] private float sunDiscSize = 0.024f;
        [Range(0.004f, 0.04f)]
        [SerializeField] private float sunDiscSoftness = 0.016f;
        [Range(1.0f, 12.0f)]
        [SerializeField] private float sunCoreIntensity = 4.8f;
        [Range(0.0f, 2.5f)]
        [SerializeField] private float coronaStrength = 1.15f;
        [Range(0.0f, 1.0f)]
        [SerializeField] private float rayStrength = 0.38f;
        [Range(0.0f, 1.0f)]
        [SerializeField] private float skyGradientBlend = 1.0f;

        [Header("HDRP Post-Processing Calibration")]
        [SerializeField] private bool manageHdrpVolume = true;
        [Range(0.0f, 1.0f)]
        [SerializeField] private float bloomIntensity = 0.24f;
        [Range(0.5f, 2.5f)]
        [SerializeField] private float bloomThreshold = 1.12f;
        [Range(0.0f, 1.0f)]
        [SerializeField] private float bloomScatter = 0.66f;
        [SerializeField] private bool useNeutralTonemapping = true;

        private Material _sunCoronaMaterial;
        private float _accumulatedTime;

        private static readonly int SunDiscSizeId = Shader.PropertyToID("_SunDiscSize");
        private static readonly int SunDiscSoftnessId = Shader.PropertyToID("_SunDiscSoftness");
        private static readonly int SunCoreIntensityId = Shader.PropertyToID("_SunCoreIntensity");
        private static readonly int CoronaStrengthId = Shader.PropertyToID("_CoronaStrength");
        private static readonly int RayStrengthId = Shader.PropertyToID("_RayStrength");
        private static readonly int SkyReplacementBlendId = Shader.PropertyToID("_SkyReplacementBlend");

        public CloudSystemConfig SystemConfig => systemConfig;
        public CloudLightingProfile LightingProfile => lightingProfile;

        private void OnEnable()
        {
            ResolveReferences();
            CloudSystemRegistry.RegisterAtmosphereBridge(this);
            ApplyAll();
        }

        private void OnDisable()
        {
            CloudSystemRegistry.UnregisterAtmosphereBridge(this);
            if (_sunCoronaMaterial != null)
            {
                if (Application.isPlaying) Destroy(_sunCoronaMaterial);
                else DestroyImmediate(_sunCoronaMaterial);
                _sunCoronaMaterial = null;
            }
        }

        private void Update()
        {
            if (Application.isPlaying)
            {
                _accumulatedTime += Time.deltaTime;
            }
            else
            {
                _accumulatedTime = Time.realtimeSinceStartup;
            }

            ApplyGlobalsOnly();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
            {
                ApplyAll();
            }
        }

        public void SetReferences(CloudSystemConfig config, CloudLightingProfile profile, Light sun = null, Volume volume = null)
        {
            systemConfig = config;
            lightingProfile = profile;
            if (sun != null) sunLight = sun;
            if (volume != null) skyVolume = volume;
            ApplyAll();
        }

        /// <summary>
        /// Idempotently creates or updates the 3 depth-ordered HDRP CustomPassVolumes for Sky/Cirrus (priority 10),
        /// Lower Deck Above (priority 5), and Lower Deck Below (priority -5) at AfterOpaqueAndSky.
        /// </summary>
        public void EnsureStrataCustomPassVolumes(Transform parent = null)
        {
            Transform host = parent != null ? parent : transform;
            EnsureStageVolume(host, "ClouDream_Strata_SkyAndCirrus", 10f, CloudStrataCustomPass.StrataRenderStage.SkyAndCirrus);
            EnsureStageVolume(host, "ClouDream_Strata_LowerDeckAbove", 5f, CloudStrataCustomPass.StrataRenderStage.LowerDeckAbove);
            EnsureStageVolume(host, "ClouDream_Strata_LowerDeckBelow", -5f, CloudStrataCustomPass.StrataRenderStage.LowerDeckBelow);
        }

        private static void EnsureStageVolume(
            Transform parent,
            string childName,
            float priority,
            CloudStrataCustomPass.StrataRenderStage stage)
        {
            Transform existing = parent.Find(childName);
            GameObject go = existing != null ? existing.gameObject : new GameObject(childName);
            if (existing == null)
            {
                go.transform.SetParent(parent, false);
            }

            CustomPassVolume vol = go.GetComponent<CustomPassVolume>();
            if (vol == null)
            {
                vol = go.AddComponent<CustomPassVolume>();
            }

            vol.isGlobal = true;
            vol.injectionPoint = CustomPassInjectionPoint.AfterOpaqueAndSky;
            vol.priority = priority;

            CloudStrataCustomPass pass = null;
            for (int i = 0; i < vol.customPasses.Count; i++)
            {
                if (vol.customPasses[i] is CloudStrataCustomPass sp)
                {
                    pass = sp;
                    break;
                }
            }

            if (pass == null)
            {
                pass = new CloudStrataCustomPass();
                vol.customPasses.Add(pass);
            }

            pass.name = childName;
            pass.enabled = true;
            pass.stage = stage;
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            pass.clearFlags = ClearFlag.None;
        }

        public void SyncFromLightingProfile(CloudLightingProfile profile, CloudSystemConfig config)
        {
            if (profile != null) lightingProfile = profile;
            if (config != null) systemConfig = config;
            ApplyAll();
        }

        public CloudStrataState GetCurrentStrataState()
        {
            CloudLightingProfile lp = ResolveLightingProfile();
            CloudSystemConfig cfg = ResolveSystemConfig();

            Vector3 sunDir = lp != null ? lp.GetNormalizedSunDirection() : new Vector3(0.46f, 0.44f, 0.77f).normalized;
            Color sunCol = lp != null ? lp.sunColor : new Color(1f, 0.96f, 0.86f, 1f);
            float sunInt = lp != null ? lp.sunIntensity : 1.25f;

            return new CloudStrataState
            {
                sunDirection = sunDir,
                sunColor = sunCol,
                sunIntensity = sunInt,
                windDirection = cfg != null ? cfg.GetNormalizedWindDirection() : new Vector3(0.84f, 0f, 0.54f).normalized,
                windSpeed = cfg != null ? cfg.windSpeed : 5.5f,
                lowerDeckAltitude = cfg != null ? cfg.lowerDeckAltitude : -150f,
                cumulusBaseAltitude = cfg != null ? cfg.cumulusBaseAltitude : -10f,
                cumulusMaxAltitude = cfg != null ? cfg.cumulusMaxAltitude : 460f,
                cirrusAltitude = cfg != null ? cfg.cirrusAltitude : 1350f,
                timeSeconds = _accumulatedTime
            };
        }

        public Material GetOrCreateSunCoronaMaterial()
        {
            if (sunCoronaShader == null)
            {
                sunCoronaShader = Shader.Find("ClouDream/Strata/StylizedSunCorona");
            }

            if (_sunCoronaMaterial == null && sunCoronaShader != null)
            {
                _sunCoronaMaterial = new Material(sunCoronaShader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            if (_sunCoronaMaterial != null)
            {
                _sunCoronaMaterial.SetFloat(SunDiscSizeId, sunDiscSize);
                _sunCoronaMaterial.SetFloat(SunDiscSoftnessId, sunDiscSoftness);
                _sunCoronaMaterial.SetFloat(SunCoreIntensityId, sunCoreIntensity);
                _sunCoronaMaterial.SetFloat(CoronaStrengthId, coronaStrength);
                _sunCoronaMaterial.SetFloat(RayStrengthId, rayStrength);
                _sunCoronaMaterial.SetFloat(SkyReplacementBlendId, skyGradientBlend);
            }

            return _sunCoronaMaterial;
        }

        public void ApplyAll()
        {
            ResolveReferences();
            ApplyGlobalsOnly();
            SyncDirectionalSunLight();
            SyncHdrpVolume();
        }

        private void ApplyGlobalsOnly()
        {
            CloudSystemConfig cfg = ResolveSystemConfig();
            CloudLightingProfile lp = ResolveLightingProfile();

            if (lp != null)
            {
                float aoRadius = cfg != null ? cfg.ambientOcclusionRadius : 0.28f;
                float thicknessDist = cfg != null ? cfg.thicknessProbeDistance : 0.48f;
                lp.ApplyToGlobalShaders(aoRadius, thicknessDist);
            }

            Vector3 windDir = cfg != null ? cfg.GetNormalizedWindDirection() : new Vector3(0.84f, 0f, 0.54f).normalized;
            float windSpeed = cfg != null ? cfg.windSpeed : 5.5f;
            float morphSpeed = cfg != null ? cfg.cloudMorphSpeed : 0.025f;

            Shader.SetGlobalVector(CloudShaderIDs.WindParams, new Vector4(
                windDir.x * windSpeed,
                windDir.y * windSpeed,
                windDir.z * windSpeed,
                _accumulatedTime * (morphSpeed * 20f)));

            float lowerDeck = cfg != null ? cfg.lowerDeckAltitude : -150f;
            float cumMin = cfg != null ? cfg.cumulusBaseAltitude : -10f;
            float cumMax = cfg != null ? cfg.cumulusMaxAltitude : 460f;
            float cirrus = cfg != null ? cfg.cirrusAltitude : 1350f;

            Shader.SetGlobalVector(CloudShaderIDs.StrataAltitudes, new Vector4(lowerDeck, cumMin, cumMax, cirrus));
        }

        private void SyncDirectionalSunLight()
        {
            CloudLightingProfile lp = ResolveLightingProfile();
            if (sunLight == null || lp == null)
            {
                return;
            }

            Vector3 sunDir = lp.GetNormalizedSunDirection();
            sunLight.transform.rotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            sunLight.color = lp.sunColor;
            sunLight.intensity = Mathf.Max(1000f, lp.sunIntensity * 12000f);
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(true);
            }
            return component;
        }

        private void SyncHdrpVolume()
        {
            if (!manageHdrpVolume || skyVolume == null)
            {
                return;
            }

            VolumeProfile profile = skyVolume.sharedProfile != null ? skyVolume.sharedProfile : skyVolume.profile;
            if (profile == null)
            {
                return;
            }

            CloudLightingProfile lp = ResolveLightingProfile();
            if (lp == null)
            {
                return;
            }

            VisualEnvironment visualEnv = GetOrAddVolumeComponent<VisualEnvironment>(profile);
            visualEnv.active = true;
            visualEnv.skyType.Override((int)SkyType.Gradient);
            visualEnv.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            GradientSky gradientSky = GetOrAddVolumeComponent<GradientSky>(profile);
            gradientSky.active = true;
            gradientSky.top.Override(lp.skyZenithColor);
            gradientSky.middle.Override(lp.skyMidColor);
            gradientSky.bottom.Override(lp.skyHorizonColor);
            gradientSky.gradientDiffusion.Override(1.65f);
            gradientSky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
            gradientSky.exposure.Override(0f);
            gradientSky.multiplier.Override(1f);

            Exposure exposure = GetOrAddVolumeComponent<Exposure>(profile);
            exposure.active = true;
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(0f);

            Bloom bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(bloomThreshold);
            bloom.intensity.Override(bloomIntensity);
            bloom.scatter.Override(bloomScatter);
            bloom.tint.Override(new Color(1.0f, 0.94f, 0.85f, 1f));

            // Disable HDRP scene Fog so it never double-fogs our calibrated sky & lower cloud floor
            Fog fog = GetOrAddVolumeComponent<Fog>(profile);
            fog.active = true;
            fog.enabled.Override(false);

            if (useNeutralTonemapping)
            {
                Tonemapping tonemap = GetOrAddVolumeComponent<Tonemapping>(profile);
                tonemap.active = true;
                tonemap.mode.Override(TonemappingMode.Neutral);
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(profile);
#endif
        }

        private void ResolveReferences()
        {
            if (systemConfig == null && CloudSystemRegistry.ActiveConfig != null)
            {
                systemConfig = CloudSystemRegistry.ActiveConfig;
            }
            if (lightingProfile == null && systemConfig != null)
            {
                lightingProfile = systemConfig.lightingProfile;
            }
            if (sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional)
                    {
                        sunLight = lights[i];
                        break;
                    }
                }
            }
            if (skyVolume == null)
            {
                Volume[] volumes = FindObjectsByType<Volume>();
                for (int i = 0; i < volumes.Length; i++)
                {
                    if (volumes[i].isGlobal)
                    {
                        skyVolume = volumes[i];
                        break;
                    }
                }
            }
        }

        private CloudSystemConfig ResolveSystemConfig()
        {
            return systemConfig != null ? systemConfig : CloudSystemRegistry.ActiveConfig;
        }

        private CloudLightingProfile ResolveLightingProfile()
        {
            if (lightingProfile != null) return lightingProfile;
            CloudSystemConfig cfg = ResolveSystemConfig();
            return cfg != null ? cfg.lightingProfile : null;
        }
    }
}
