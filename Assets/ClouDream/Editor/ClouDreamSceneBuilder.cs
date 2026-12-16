using System.Collections.Generic;
using ClouDream.Core;
using ClouDream.Rendering;
using ClouDream.Runtime.Distribution;
using ClouDream.Runtime.Navigation;
using ClouDream.Runtime.Strata;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ClouDream.Editor
{
    /// <summary>
    /// Automated one-click / MCP / batchmode scene assembler for Assets/ClouDream/Scenes/ClouDreamSky.unity.
    /// Creates or loads ScriptableObject presets, bakes missing textures, wires all 3 strata,
    /// configures HDRP Sun/Sky/Post-Processing Volume, attaches the Flight Rig, and updates EditorBuildSettings.
    /// </summary>
    public static class ClouDreamSceneBuilder
    {
        public const string ScenePath = "Assets/ClouDream/Scenes/ClouDreamSky.unity";
        public const string PresetsFolder = "Assets/ClouDream/Presets";
        public const string SettingsFolder = "Assets/ClouDream/Settings";
        public const string LightingProfilePath = PresetsFolder + "/ClouDream_LightingProfile.asset";
        public const string SystemConfigPath = PresetsFolder + "/ClouDream_SystemConfig.asset";
        public const string CameraPresetsPath = PresetsFolder + "/ClouDream_CameraPresets.asset";
        public const string VolumeProfilePath = SettingsFolder + "/ClouDream_VolumeProfile.asset";

        [MenuItem("ClouDream/Camera/Use Editor-Style Controller")]
        public static void UseEditorStyleController()
        {
            Scene scene = SceneManager.GetActiveScene();
            Camera camera = Camera.main;
            if (camera == null || camera.gameObject.scene != scene)
            {
                camera = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Camera candidate in root.GetComponentsInChildren<Camera>(true))
                    {
                        if (!candidate.CompareTag("MainCamera")) continue;
                        camera = candidate;
                        break;
                    }
                    if (camera != null) break;
                }
            }
            if (camera == null)
            {
                Debug.LogWarning("The open scene needs a camera tagged MainCamera.");
                return;
            }

            var legacy = camera.GetComponent<CloudFlightController>();
            if (legacy != null && legacy.enabled)
            {
                Undo.RecordObject(legacy, "Use Editor-Style Camera Controller");
                legacy.enabled = false;
            }
            var controller = camera.GetComponent<EditorStyleCameraController>();
            if (controller == null)
            {
                controller = Undo.AddComponent<EditorStyleCameraController>(camera.gameObject);
                var set = legacy != null
                    ? new SerializedObject(legacy).FindProperty("_presetSet").objectReferenceValue as CloudCameraPresetSet
                    : AssetDatabase.LoadAssetAtPath<CloudCameraPresetSet>(CameraPresetsPath);
                controller.SetPresets(set, legacy != null ? legacy.Presets : null);
            }
            Undo.RecordObject(controller, "Use Editor-Style Camera Controller");
            controller.enabled = true;
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        [MenuItem("ClouDream/Build All And Save Scene", priority = 10)]
        public static void BuildAllAndSave()
        {
            BuildAllAndSaveInternal(resetPresets: false, forceRebakeTextures: false, overwrite2DPngs: false);
        }

        [MenuItem("ClouDream/Reset Presets & Rebuild Scene", priority = 11)]
        public static void ResetPresetsAndRebuildScene()
        {
            BuildAllAndSaveInternal(resetPresets: true, forceRebakeTextures: false, overwrite2DPngs: false);
        }

        [MenuItem("ClouDream/Full Reset Rebake & Rebuild Scene", priority = 12)]
        public static void FullResetRebakeAndRebuild()
        {
            BuildAllAndSaveInternal(resetPresets: true, forceRebakeTextures: true, overwrite2DPngs: false);
        }

        [MenuItem("ClouDream/Rebuild Scene (Preserve Custom Textures)", priority = 13)]
        public static void RebuildPreservingAITextures()
        {
            BuildAllAndSaveInternal(resetPresets: true, forceRebakeTextures: true, overwrite2DPngs: false);
        }

        public static void BuildAllAndSaveInternal(bool resetPresets, bool forceRebakeTextures, bool overwrite2DPngs = false)
        {
            EnsureFolder("Assets/ClouDream");
            EnsureFolder("Assets/ClouDream/Scenes");
            EnsureFolder(PresetsFolder);
            EnsureFolder(SettingsFolder);
            EnsureFolder(ClouDreamTextureBaker.TexturesFolder);

            // 1. Lighting Profile & System Config & Camera Preset Set
            CloudLightingProfile lightingProfile = GetOrCreateAsset<CloudLightingProfile>(LightingProfilePath, resetPresets);
            CloudSystemConfig systemConfig = GetOrCreateAsset<CloudSystemConfig>(SystemConfigPath, resetPresets);
            CloudCameraPresetSet cameraPresetSet = GetOrCreateAsset<CloudCameraPresetSet>(CameraPresetsPath, resetPresets);
            if (resetPresets || cameraPresetSet.Presets == null || cameraPresetSet.Presets.Length < 6)
            {
                cameraPresetSet.Presets = CloudCameraPreset.CreateDefaultPresets();
                EditorUtility.SetDirty(cameraPresetSet);
            }

            // 2. Bake 3D Cauliflower Detail Volume & LUT (preserves AI-generated / custom 2D PNGs unless overwrite2DPngs is true)
            ClouDreamTextureSet textures = ClouDreamTextureBaker.BakeAllTextures(forceRebakeTextures, lightingProfile, overwrite2DPngs);

            // 3. Wire CloudSystemConfig shaders, compute shaders, lighting profile, and baked 3D detail volume
            systemConfig.lightingProfile = lightingProfile;
            systemConfig.bakedDetailVolume = textures.DetailVolume3D;
            systemConfig.cumulusMarchShader = ResolveShader(systemConfig.cumulusMarchShader, "Hidden/ClouDream/CumulusHybridMarch");
            systemConfig.cumulusImpostorShader = ResolveShader(systemConfig.cumulusImpostorShader, "Hidden/ClouDream/CumulusImpostor");
            systemConfig.interiorMistShader = ResolveShader(systemConfig.interiorMistShader, "Hidden/ClouDream/CloudInteriorMist");
            systemConfig.bilateralCompositeShader = ResolveShader(systemConfig.bilateralCompositeShader, "Hidden/ClouDream/CloudBilateralComposite");
            if (systemConfig.noiseBakerCompute == null)
            {
                systemConfig.noiseBakerCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ClouDream/Shaders/Cumulus/CloudNoiseBaker.compute");
            }
            if (systemConfig.impostorBakerCompute == null)
            {
                systemConfig.impostorBakerCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/ClouDream/Shaders/Cumulus/CloudImpostorBaker.compute");
            }
            EditorUtility.SetDirty(systemConfig);

            // 4. Create/Load HDRP Volume Profile
            VolumeProfile volumeProfile = GetOrCreateAsset<VolumeProfile>(VolumeProfilePath, resetPresets);

            // 5. Assemble Clean Scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional Sun Light
            GameObject sunGo = new GameObject("Sun");
            Light sunLight = sunGo.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.shadows = LightShadows.Soft;
            sunLight.useColorTemperature = false;
            sunLight.intensity = 130000f;
            HDAdditionalLightData hdSun = sunGo.AddComponent<HDAdditionalLightData>();
            hdSun.angularDiameter = 2.5f;
            hdSun.interactsWithSky = true;

            // Global Sky & Post-Processing Volume
            GameObject skyVolGo = new GameObject("Sky and Fog Volume");
            Volume skyVolume = skyVolGo.AddComponent<Volume>();
            skyVolume.isGlobal = true;
            skyVolume.priority = 0f;
            skyVolume.weight = 1f;
            skyVolume.sharedProfile = volumeProfile;

            // ClouDream World Root (Distribution + Hybrid Renderer + Strata + CustomPasses)
            GameObject worldRoot = new GameObject("ClouDream_WorldRoot");

            CloudDistributionManager distManager = worldRoot.AddComponent<CloudDistributionManager>();
            distManager.SetConfig(systemConfig);

            CloudRendererManager rendererManager = worldRoot.AddComponent<CloudRendererManager>();
            rendererManager.config = systemConfig;
            rendererManager.EnsureCustomPassVolume();

            StylizedAtmosphereController atmosphere = worldRoot.AddComponent<StylizedAtmosphereController>();
            atmosphere.SetReferences(systemConfig, lightingProfile, sunLight, skyVolume);
            // VolumeProfile.Add creates transient objects. Persist the sky settings
            // so a build or scene reload cannot replace them with missing references.
            volumeProfile.name = "ClouDream_VolumeProfile";
            foreach (var component in volumeProfile.components)
                if (component != null && !AssetDatabase.Contains(component))
                    AssetDatabase.AddObjectToAsset(component, volumeProfile);
            atmosphere.EnsureStrataCustomPassVolumes(worldRoot.transform);

            GameObject lowerDeckGo = new GameObject("ClouDream_LowerDeck");
            lowerDeckGo.transform.SetParent(worldRoot.transform, false);
            LowerCloudDeckController lowerDeck = lowerDeckGo.AddComponent<LowerCloudDeckController>();
            lowerDeck.DeckPatternTexture = textures.LowerDeckCutout;
            lowerDeck.GetOrCreateMaterial();

            GameObject upperCirrusGo = new GameObject("ClouDream_UpperCirrus");
            upperCirrusGo.transform.SetParent(worldRoot.transform, false);
            UpperCirrusLayer upperCirrus = upperCirrusGo.AddComponent<UpperCirrusLayer>();
            upperCirrus.CirrusMaskTexture = textures.UpperCirrusStreaks;
            upperCirrus.GetOrCreateMaterial();

            // Main Camera & Playable Flight Rig
            GameObject camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera mainCam = camGo.AddComponent<Camera>();
            mainCam.nearClipPlane = 0.5f;
            mainCam.farClipPlane = 12000f;
            mainCam.fieldOfView = 58f;
            mainCam.allowHDR = true;

            HDAdditionalCameraData hdCam = camGo.AddComponent<HDAdditionalCameraData>();
            hdCam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            hdCam.volumeLayerMask = -1;
            hdCam.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            hdCam.dithering = true;

            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CloudInteriorMistController>();

            EditorStyleCameraController flight = camGo.AddComponent<EditorStyleCameraController>();
            flight.SetPresets(cameraPresetSet);
            flight.ApplyPreset(0);

            // Sync streaming & atmosphere after camera is placed at Preset 0
            distManager.RebuildAroundPosition(camGo.transform.position);
            atmosphere.ApplyAll();

            // 6. Save Scene & Configure EditorBuildSettings
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureSceneInBuildSettings(ScenePath);

            EditorUtility.SetDirty(volumeProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ClouDream] Scene built and saved cleanly at {ScenePath}. Active towers: {distManager.ActiveTowers.Count}");
        }

        private static Shader ResolveShader(Shader current, string shaderName)
        {
            if (current != null)
            {
                return current;
            }
            return Shader.Find(shaderName);
        }

        private static T GetOrCreateAsset<T>(string assetPath, bool resetIfExisting) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                if (resetIfExisting)
                {
                    T fresh = ScriptableObject.CreateInstance<T>();
                    EditorUtility.CopySerialized(fresh, existing);
                    Object.DestroyImmediate(fresh);
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            EditorUtility.SetDirty(created);
            return created;
        }

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int existingIdx = scenes.FindIndex(s => s.path == scenePath);
            if (existingIdx == 0 && scenes[0].enabled)
            {
                return;
            }

            if (existingIdx > 0)
            {
                scenes.RemoveAt(existingIdx);
            }

            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
