using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using ClouDream.Core;

namespace ClouDream.Rendering
{
    /// <summary>
    /// Main scene controller for the ClouDream Hybrid Stylized Volumetric Cumulus Renderer.
    /// Coordinates GPU resources, HDRP CustomPass execution, 3-tier LOD culling/sorting,
    /// shared shader globals, and real-time performance telemetry.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class CloudRendererManager : MonoBehaviour, ICloudRenderTelemetryProvider
    {
        [Header("Configuration")]
        public CloudSystemConfig config;

        [Tooltip("Optional explicit CustomPassVolume reference. Auto-managed if EnsureCustomPassVolume is used.")]
        public CustomPassVolume customPassVolume;

        [Tooltip("If no ICloudTowerProvider is active in the scene, render a built-in hero showcase cluster for testing.")]
        public bool enableStandaloneFallbackCluster = true;

        private CloudResourceManager m_Resources;
        private CloudCullingAndLODSystem m_Culler;
        private MaterialPropertyBlock m_HeroMPB;
        private MaterialPropertyBlock m_MidMPB;
        private MaterialPropertyBlock m_FarMPB;
        private MaterialPropertyBlock m_CompositeMPB;
        private CloudSystemConfig m_FallbackConfig;
        private CloudLightingProfile m_FallbackLighting;
        private List<CloudTowerDescriptor> m_FallbackTowers;

        private readonly Stopwatch m_CpuTimer = new Stopwatch();
        private CloudRenderTelemetry m_LatestTelemetry;
        private float m_SmoothedFrameMs = 16.6f;
        private float m_SmoothedCpuPassMs = 0.2f;
        private float m_SmoothedMistFactor;
        private float m_AccumulatedTime;
        private bool m_ForceRebakeNextFrame;

        private void OnEnable()
        {
            EnsureInitialized();
            CloudSystemRegistry.RegisterRenderer(this, this);
            if (config != null)
            {
                CloudSystemRegistry.RegisterConfig(config);
            }
            EnsureCustomPassVolume();
        }

        private void OnDisable()
        {
            CloudSystemRegistry.UnregisterRenderer(this);
            if (config != null)
            {
                CloudSystemRegistry.UnregisterConfig(config);
            }
            DisposeResources();
        }

        private void OnDestroy()
        {
            CloudSystemRegistry.UnregisterRenderer(this);
            DisposeResources();
        }

        private void Update()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0.0166f;
            if (dt > 0.0001f && dt < 0.5f)
            {
                m_SmoothedFrameMs = Mathf.Lerp(m_SmoothedFrameMs, dt * 1000f, 0.12f);
            }
            m_AccumulatedTime += dt;

            CloudSystemConfig activeConfig = GetActiveConfig();
            if (activeConfig != null)
            {
                CloudSystemRegistry.RegisterConfig(activeConfig);
                CloudLightingProfile profile = GetActiveLightingProfile(activeConfig);

                // Push globals once per frame so Strata (Lower Deck, Cirrus, Sky) always stay in sync
                if (profile != null)
                {
                    profile.ApplyToGlobalShaders(activeConfig.ambientOcclusionRadius, activeConfig.thicknessProbeDistance);
                }

                Vector3 windDir = activeConfig.GetNormalizedWindDirection();
                Shader.SetGlobalVector(CloudShaderIDs.WindParams, new Vector4(
                    windDir.x * activeConfig.windSpeed,
                    windDir.y * activeConfig.windSpeed,
                    windDir.z * activeConfig.windSpeed,
                    m_AccumulatedTime * activeConfig.cloudMorphSpeed));

                Shader.SetGlobalVector(CloudShaderIDs.StrataAltitudes, new Vector4(
                    activeConfig.lowerDeckAltitude,
                    activeConfig.cumulusBaseAltitude,
                    activeConfig.cumulusMaxAltitude,
                    activeConfig.cirrusAltitude));
            }
        }

        private void EnsureInitialized()
        {
            if (m_Resources == null) m_Resources = new CloudResourceManager();
            if (m_Culler == null) m_Culler = new CloudCullingAndLODSystem();
            if (m_HeroMPB == null) m_HeroMPB = new MaterialPropertyBlock();
            if (m_MidMPB == null) m_MidMPB = new MaterialPropertyBlock();
            if (m_FarMPB == null) m_FarMPB = new MaterialPropertyBlock();
            if (m_CompositeMPB == null) m_CompositeMPB = new MaterialPropertyBlock();
        }

        private void DisposeResources()
        {
            if (m_Resources != null)
            {
                m_Resources.Dispose();
                m_Resources = null;
            }

            if (m_FallbackConfig != null)
            {
                CoreUtils.Destroy(m_FallbackConfig);
                m_FallbackConfig = null;
            }

            if (m_FallbackLighting != null)
            {
                CoreUtils.Destroy(m_FallbackLighting);
                m_FallbackLighting = null;
            }
        }

        /// <summary>
        /// Ensures a global HDRP CustomPassVolume exists at AfterOpaqueAndSky (priority 0) with CloudRenderingCustomPass.
        /// Safe to call from Editor scene builders or runtime initialization.
        /// </summary>
        public CustomPassVolume EnsureCustomPassVolume()
        {
            if (customPassVolume == null)
            {
                customPassVolume = GetComponent<CustomPassVolume>();
            }
            if (customPassVolume == null)
            {
                customPassVolume = gameObject.AddComponent<CustomPassVolume>();
            }

            customPassVolume.isGlobal = true;
            customPassVolume.injectionPoint = CustomPassInjectionPoint.AfterOpaqueAndSky;
            customPassVolume.priority = 0f;

            CloudRenderingCustomPass existing = null;
            for (int i = 0; i < customPassVolume.customPasses.Count; i++)
            {
                if (customPassVolume.customPasses[i] is CloudRenderingCustomPass pass)
                {
                    existing = pass;
                    break;
                }
            }

            if (existing == null)
            {
                existing = new CloudRenderingCustomPass
                {
                    name = "ClouDream Hybrid Cumulus",
                    enabled = true,
                    targetColorBuffer = CustomPass.TargetBuffer.Camera,
                    targetDepthBuffer = CustomPass.TargetBuffer.Camera,
                    clearFlags = ClearFlag.None,
                    rendererOverride = this
                };
                customPassVolume.customPasses.Add(existing);
            }
            else
            {
                existing.enabled = true;
                existing.targetColorBuffer = CustomPass.TargetBuffer.Camera;
                existing.targetDepthBuffer = CustomPass.TargetBuffer.Camera;
                existing.rendererOverride = this;
            }

            return customPassVolume;
        }

        /// <summary>
        /// Core HDRP CustomPass execution entrypoint called by CloudRenderingCustomPass.
        /// Zero GC allocations per frame.
        /// </summary>
        public void ExecuteCustomPass(CustomPassContext ctx)
        {
            m_CpuTimer.Restart();
            EnsureInitialized();

            CloudSystemConfig activeConfig = GetActiveConfig();
            CloudLightingProfile activeProfile = GetActiveLightingProfile(activeConfig);
            if (activeConfig == null || activeProfile == null)
                return;

            if (!m_Resources.EnsureShadersAndMaterials(activeConfig))
                return;

            Camera cam = ctx.hdCamera.camera;
            ICloudTowerProvider provider = CloudSystemRegistry.ActiveTowerProvider;
            IReadOnlyList<CloudTowerDescriptor> towers;
            IReadOnlyList<CloudLobeDescriptor> customLobes = null;
            int dataVersion = 0;

            if (provider != null)
            {
                provider.UpdateStreamingCenter(cam.transform.position);
                towers = provider.ActiveTowers;
                customLobes = provider.CustomLobes;
                dataVersion = provider.DataVersion;
            }
            else if (enableStandaloneFallbackCluster)
            {
                towers = GetOrBuildFallbackTowers();
                dataVersion = -1;
            }
            else
            {
                return;
            }

            // 1. Ensure Lobe Buffer & GPU-baked 3D Detail Volume + Multi-Azimuth Impostor Atlas
            m_Resources.RebuildLobeBuffer(customLobes, dataVersion);
            m_Resources.EnsureBakedVolumesAndAtlases(ctx.cmd, activeConfig, m_ForceRebakeNextFrame);
            m_ForceRebakeNextFrame = false;

            if (m_Resources.ActiveDetailVolume == null)
                return;

            // 2. Frustum Cull + 3-Tier LOD Classification + Back-to-Front Sort
            var dispatch = m_Culler.CullSortAndPack(
                cam,
                towers,
                customLobes,
                activeConfig,
                m_Resources.ArchetypeRanges,
                m_Resources.GetCustomLobeBaseOffset());

            // Smooth interior mist transitions when flying into/out of a cloud
            float mistBlendSpeed = Application.isPlaying ? Mathf.Clamp01(Time.deltaTime * 6f) : 1f;
            m_SmoothedMistFactor = Mathf.Lerp(m_SmoothedMistFactor, dispatch.interiorMistFactor, mistBlendSpeed);

            // 3. Upload visible sorted towers to GPU StructuredBuffer in one transfer
            if (dispatch.visibleTowers > 0)
            {
                m_Resources.EnsureTowerBufferCapacity(dispatch.visibleTowers);
                m_Resources.TowerBuffer.SetData(m_Culler.PackedUploadArray, 0, 0, dispatch.visibleTowers);
            }

            // 4. Bind Shared Palette, Lighting, Marching & Volume Globals to CommandBuffer
            BindCommandBufferGlobals(ctx.cmd, activeConfig, activeProfile);

            // 5. Optional Adaptive Resolution Scale Target (default 1.0 renders directly into full-res CameraColor!)
            float resScale = Mathf.Clamp(activeConfig.resolutionScale, 0.5f, 1.0f);
            bool useScaledTarget = resScale < 0.99f && m_Resources.BilateralCompositeMaterial != null;
            RTHandle scaledTarget = null;

            if (useScaledTarget && dispatch.visibleTowers > 0)
            {
                int scaledW = Mathf.Max(64, Mathf.RoundToInt(ctx.hdCamera.actualWidth * resScale));
                int scaledH = Mathf.Max(64, Mathf.RoundToInt(ctx.hdCamera.actualHeight * resScale));
                scaledTarget = m_Resources.GetOrAllocateScaledTarget(scaledW, scaledH);
                CoreUtils.SetRenderTarget(ctx.cmd, scaledTarget, ClearFlag.Color, Color.clear);
            }
            else
            {
                CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ctx.cameraDepthBuffer, ClearFlag.None);
            }

            int drawCalls = 0;

            // 6. Draw Pass A: LOD 2 Distant Horizon Volumetric Impostors (1 GPU-instanced draw call, 0 raymarch steps!)
            if (dispatch.farCount > 0 && m_Resources.CumulusImpostorMaterial != null)
            {
                m_FarMPB.Clear();
                m_FarMPB.SetInt(CloudShaderIDs.InstanceOffset, dispatch.farStart);
                ctx.cmd.DrawProcedural(
                    Matrix4x4.identity,
                    m_Resources.CumulusImpostorMaterial,
                    0,
                    MeshTopology.Triangles,
                    6,
                    dispatch.farCount,
                    m_FarMPB);
                drawCalls++;
            }

            // 7. Draw Pass B: LOD 1 Mid-Field Coarse Multi-Lobe SDF Shell (1 GPU-instanced draw call)
            if (dispatch.midCount > 0 && m_Resources.CumulusMarchMaterial != null)
            {
                m_MidMPB.Clear();
                m_MidMPB.SetInt(CloudShaderIDs.InstanceOffset, dispatch.midStart);
                ctx.cmd.DrawMeshInstancedProcedural(
                    m_Resources.ProxyCubeMesh,
                    0,
                    m_Resources.CumulusMarchMaterial,
                    1, // Pass 1: CumulusMid
                    dispatch.midCount,
                    m_MidMPB);
                drawCalls++;
            }

            // 8. Draw Pass C: LOD 0 Hero Full Cauliflower SDF Shell (1 GPU-instanced draw call)
            if (dispatch.heroCount > 0 && m_Resources.CumulusMarchMaterial != null)
            {
                m_HeroMPB.Clear();
                m_HeroMPB.SetInt(CloudShaderIDs.InstanceOffset, dispatch.heroStart);
                ctx.cmd.DrawMeshInstancedProcedural(
                    m_Resources.ProxyCubeMesh,
                    0,
                    m_Resources.CumulusMarchMaterial,
                    0, // Pass 0: CumulusHero
                    dispatch.heroCount,
                    m_HeroMPB);
                drawCalls++;
            }

            // 9. Composite Scaled Target back to Full-Res HDR Camera Buffer if resolutionScale < 1.0
            if (useScaledTarget && scaledTarget != null && dispatch.visibleTowers > 0)
            {
                CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ctx.cameraDepthBuffer, ClearFlag.None);
                m_CompositeMPB.Clear();
                m_CompositeMPB.SetTexture(CloudShaderIDs.CloudColorTarget, scaledTarget);
                Vector2 rtScale = scaledTarget.rtHandleProperties.rtHandleScale;
                m_CompositeMPB.SetVector(CloudShaderIDs.CloudTargetScale, new Vector4(
                    rtScale.x,
                    rtScale.y,
                    1f / Mathf.Max(1, scaledTarget.rt.width),
                    1f / Mathf.Max(1, scaledTarget.rt.height)));

                ctx.cmd.DrawProcedural(
                    Matrix4x4.identity,
                    m_Resources.BilateralCompositeMaterial,
                    0,
                    MeshTopology.Triangles,
                    3,
                    1,
                    m_CompositeMPB);
                drawCalls++;
            }

            // 10. Seamless Interior Fly-Through Mist Veil (only draws when camera penetrates a cloud!)
            if (m_SmoothedMistFactor > 0.002f && m_Resources.InteriorMistMaterial != null)
            {
                ctx.cmd.SetGlobalVector(CloudShaderIDs.InteriorMistParams, new Vector4(
                    m_SmoothedMistFactor,
                    activeProfile.interiorMistMaxAlpha,
                    1.0f,
                    0.0f));

                ctx.cmd.DrawProcedural(
                    Matrix4x4.identity,
                    m_Resources.InteriorMistMaterial,
                    0,
                    MeshTopology.Triangles,
                    3,
                    1);
                drawCalls++;
            }

            m_CpuTimer.Stop();
            float cpuMs = (float)m_CpuTimer.Elapsed.TotalMilliseconds;
            m_SmoothedCpuPassMs = Mathf.Lerp(m_SmoothedCpuPassMs, cpuMs, 0.18f);

            // Update telemetry snapshot
            float avgSteps = 0f;
            if (dispatch.visibleTowers > 0)
            {
                float weighted = dispatch.heroCount * (activeConfig.heroMaxSteps * 0.65f)
                               + dispatch.midCount * (activeConfig.midMaxSteps * 0.65f);
                avgSteps = weighted / dispatch.visibleTowers;
            }

            // Conservative GPU cost estimate for headless/MCP capture telemetry (real profiler timing overrides when available)
            float estGpuMs = (dispatch.heroCount * 0.045f + dispatch.midCount * 0.015f + dispatch.farCount * 0.002f) * (resScale * resScale);

            m_LatestTelemetry = new CloudRenderTelemetry
            {
                fps = m_SmoothedFrameMs > 0.01f ? 1000f / m_SmoothedFrameMs : 60f,
                frameTimeMs = m_SmoothedFrameMs,
                cloudPassCpuMs = m_SmoothedCpuPassMs,
                cloudPassGpuMs = estGpuMs,
                totalTowers = dispatch.totalTowers,
                visibleTowers = dispatch.visibleTowers,
                heroLodCount = dispatch.heroCount,
                midLodCount = dispatch.midCount,
                farImpostorCount = dispatch.farCount,
                culledCount = dispatch.culledTowers,
                totalDrawCalls = drawCalls,
                avgMarchStepsEstimate = avgSteps,
                resolutionScale = resScale,
                cameraInsideCloud = dispatch.cameraInsideCloud,
                interiorMistFactor = m_SmoothedMistFactor
            };
        }

        private void BindCommandBufferGlobals(CommandBuffer cmd, CloudSystemConfig activeConfig, CloudLightingProfile activeProfile)
        {
            activeProfile.ApplyToCommandBuffer(cmd, activeConfig.ambientOcclusionRadius, activeConfig.thicknessProbeDistance);

            Vector3 windDir = activeConfig.GetNormalizedWindDirection();
            cmd.SetGlobalVector(CloudShaderIDs.WindParams, new Vector4(
                windDir.x * activeConfig.windSpeed,
                windDir.y * activeConfig.windSpeed,
                windDir.z * activeConfig.windSpeed,
                m_AccumulatedTime * activeConfig.cloudMorphSpeed));

            cmd.SetGlobalVector(CloudShaderIDs.StrataAltitudes, new Vector4(
                activeConfig.lowerDeckAltitude,
                activeConfig.cumulusBaseAltitude,
                activeConfig.cumulusMaxAltitude,
                activeConfig.cirrusAltitude));

            cmd.SetGlobalVector(CloudShaderIDs.MarchParams, new Vector4(
                activeConfig.heroMaxSteps,
                activeConfig.surfaceRefineSteps,
                activeConfig.stepRelaxation,
                activeConfig.silhouetteEdgeSoftness));

            cmd.SetGlobalVector(CloudShaderIDs.DetailParams, new Vector4(
                activeConfig.cauliflowerDetailStrength,
                activeConfig.cauliflowerMacroFreq,
                activeConfig.cauliflowerFineFreq,
                activeConfig.brushErosionStrength));

            cmd.SetGlobalVector(CloudShaderIDs.SurfaceParams, new Vector4(
                activeConfig.normalSmoothness,
                activeConfig.sdfSmoothnessScale,
                activeConfig.lod0MaxDistance,
                activeConfig.lod1MaxDistance));

            cmd.SetGlobalVector(CloudShaderIDs.LodParams, new Vector4(
                activeConfig.lod0MaxDistance,
                activeConfig.lod1MaxDistance,
                activeConfig.maxRenderDistance,
                activeConfig.lodTransitionWidth));

            cmd.SetGlobalVector(CloudShaderIDs.ImpostorAtlasParams, new Vector4(
                CloudArchetypeLibrary.ArchetypeCount,
                Mathf.Clamp(activeConfig.impostorAzimuthCount, 4, 16),
                1f,
                (activeConfig.enableBakedImpostorAtlas && m_Resources.HasValidImpostorAtlas) ? 1f : 0f));

            if (m_Resources.TowerBuffer != null && m_Resources.TowerBuffer.IsValid())
                cmd.SetGlobalBuffer(CloudShaderIDs.TowerBuffer, m_Resources.TowerBuffer);

            if (m_Resources.LobeBuffer != null && m_Resources.LobeBuffer.IsValid())
                cmd.SetGlobalBuffer(CloudShaderIDs.LobeBuffer, m_Resources.LobeBuffer);

            if (m_Resources.ActiveDetailVolume != null)
                cmd.SetGlobalTexture(CloudShaderIDs.DetailVolumeTex, m_Resources.ActiveDetailVolume);

            if (m_Resources.ActiveImpostorColorAtlas != null)
                cmd.SetGlobalTexture(CloudShaderIDs.ImpostorColorAtlas, m_Resources.ActiveImpostorColorAtlas);

            if (m_Resources.ActiveImpostorNormalAtlas != null)
                cmd.SetGlobalTexture(CloudShaderIDs.ImpostorNormalAtlas, m_Resources.ActiveImpostorNormalAtlas);
        }

        public CloudSystemConfig GetActiveConfig()
        {
            if (config != null)
                return config;

            if (m_FallbackConfig == null)
            {
                m_FallbackConfig = ScriptableObject.CreateInstance<CloudSystemConfig>();
                m_FallbackConfig.hideFlags = HideFlags.HideAndDontSave;
            }
            return m_FallbackConfig;
        }

        public CloudLightingProfile GetActiveLightingProfile(CloudSystemConfig activeConfig)
        {
            if (activeConfig != null && activeConfig.lightingProfile != null)
                return activeConfig.lightingProfile;

            if (m_FallbackLighting == null)
            {
                m_FallbackLighting = ScriptableObject.CreateInstance<CloudLightingProfile>();
                m_FallbackLighting.hideFlags = HideFlags.HideAndDontSave;
            }
            return m_FallbackLighting;
        }

        public CloudResourceManager GetResourceManager()
        {
            EnsureInitialized();
            return m_Resources;
        }

        public void ForceRebakeAssets()
        {
            m_ForceRebakeNextFrame = true;
            m_Resources?.InvalidateBakes();
        }

        public void ApplyQualityPreset(CloudQualityPreset preset)
        {
            CloudSystemConfig activeConfig = GetActiveConfig();
            activeConfig?.ApplyQualityPreset(preset);
        }

        public CloudRenderTelemetry GetRenderTelemetry()
        {
            return m_LatestTelemetry;
        }

        public void ForceRefreshBuffers()
        {
            m_Resources?.InvalidateBakes();
            m_ForceRebakeNextFrame = true;
        }

        public void ResetTelemetryAccumulators()
        {
            m_SmoothedFrameMs = 16.6f;
            m_SmoothedCpuPassMs = 0.2f;
        }

        private List<CloudTowerDescriptor> GetOrBuildFallbackTowers()
        {
            if (m_FallbackTowers != null)
                return m_FallbackTowers;

            m_FallbackTowers = new List<CloudTowerDescriptor>
            {
                CloudTowerDescriptor.CreateDefault(0, new Vector3(-340f,  95f,  520f), CloudTowerArchetypeId.CathedralSpire,  new Vector3(190f, 275f, 180f),  0.4f, 0.13f),
                CloudTowerDescriptor.CreateDefault(1, new Vector3( 360f, 115f,  640f), CloudTowerArchetypeId.GrandPillar,     new Vector3(225f, 300f, 210f), -0.6f, 0.37f),
                CloudTowerDescriptor.CreateDefault(2, new Vector3(-120f,  55f, 1280f), CloudTowerArchetypeId.BillowingIsland, new Vector3(210f, 180f, 195f),  1.2f, 0.61f),
                CloudTowerDescriptor.CreateDefault(3, new Vector3( 680f, 130f, 1450f), CloudTowerArchetypeId.TwinCrown,       new Vector3(250f, 240f, 185f),  0.9f, 0.82f),
                CloudTowerDescriptor.CreateDefault(4, new Vector3(-720f, 100f, 1180f), CloudTowerArchetypeId.WideBank,        new Vector3(290f, 145f, 175f), -1.1f, 0.29f),
                CloudTowerDescriptor.CreateDefault(5, new Vector3( 190f,  30f,  420f), CloudTowerArchetypeId.CompanionPuff,   new Vector3( 95f,  90f,  95f),  0.2f, 0.54f),
                CloudTowerDescriptor.CreateDefault(6, new Vector3(-480f, 150f, 2450f), CloudTowerArchetypeId.AnvilTower,      new Vector3(280f, 340f, 250f),  0.7f, 0.91f),
                CloudTowerDescriptor.CreateDefault(7, new Vector3( 520f, 145f, 2800f), CloudTowerArchetypeId.LeaningColumn,   new Vector3(200f, 310f, 185f), -0.3f, 0.44f),
            };
            return m_FallbackTowers;
        }
    }
}
