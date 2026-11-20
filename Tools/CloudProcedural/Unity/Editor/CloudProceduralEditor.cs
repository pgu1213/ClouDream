using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CloudTransferStudy.Procedural
{
    public static class CloudProceduralEditor
    {
        public const string Root = "Assets/CloudProceduralWorld";
        public const string ScenePath = Root + "/Scenes/CloudDistributionExplore.unity";

        /// <summary>Create a reusable profile asset without replacing an existing user's edited formation settings.</summary>
        private static CloudDistributionFormationProfile Profile()
        {
            string path = Root + "/Profiles/Distribution.asset";
            CloudDistributionFormationProfile profile = AssetDatabase.LoadAssetAtPath<CloudDistributionFormationProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<CloudDistributionFormationProfile>();
                Directory.CreateDirectory(Root + "/Profiles");
                AssetDatabase.CreateAsset(profile, path);
            }
            return profile;
        }

        /// <summary>Display the actual map used for generation, separately from camera-relative artwork.</summary>
        public static void MapOverlay(CloudFieldFlightCamera flight, CloudProceduralRenderer renderer)
        {
            CloudFieldEditor.BuildHelp(flight);
            GameObject panel = new GameObject("Distribution map", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            panel.transform.SetParent(flight.HelpCanvas.transform, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1, 0);
            rect.anchorMax = new Vector2(1, 0);
            rect.pivot = new Vector2(1, 0);
            rect.anchoredPosition = new Vector2(-16, 16);
            rect.sizeDelta = new Vector2(280, 345);
            panel.GetComponent<UnityEngine.UI.Image>().color = new Color(.02f, .04f, .08f, .9f);
            GameObject image = new GameObject("Generated linear RGB map", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(panel.transform, false);
            RectTransform imageRect = image.GetComponent<RectTransform>();
            imageRect.anchorMin = new Vector2(0, 1);
            imageRect.anchorMax = new Vector2(0, 1);
            imageRect.pivot = new Vector2(0, 1);
            imageRect.anchoredPosition = new Vector2(12, -12);
            imageRect.sizeDelta = new Vector2(256, 256);
            RawImage raw = image.GetComponent<RawImage>();
            raw.texture = renderer.Profile.DistributionMap;
            raw.raycastTarget = false;
            GameObject label = new GameObject("Map legend", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            label.transform.SetParent(panel.transform, false);
            RectTransform textRect = label.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = new Vector2(1, 0);
            textRect.offsetMin = new Vector2(12, 8);
            textRect.offsetMax = new Vector2(-10, 70);
            UnityEngine.UI.Text text = label.GetComponent<UnityEngine.UI.Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 16;
            text.color = Color.white;
            text.raycastTarget = false;
            text.text = "N next seed / M map / F4 above\nR coverage / G growth / B size";
            CloudWorldExplorerControls controls = flight.gameObject.AddComponent<CloudWorldExplorerControls>();
            controls.Renderer = renderer;
            controls.MapImage = raw;
            controls.MapPanel = panel;
            controls.Legend = text;
            panel.SetActive(false);
        }

        /// <summary>Keep edited scenes as copies before opening or generating the separate procedural study.</summary>
        private static void PreserveScene()
        {
            Scene previous = SceneManager.GetActiveScene();
            if (previous.isDirty)
            {
                EditorSceneManager.SaveScene(previous, Root + "/Scenes/BeforeDistribution_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity", true);
            }
        }

        /// <summary>Open the saved procedural scene while retaining user-authored profile changes.</summary>
        [MenuItem("Cloud Study/Open Procedural Distribution Explorer")]
        public static void Open()
        {
            if (!File.Exists(ScenePath))
            {
                Build();
                return;
            }
            PreserveScene();
            EditorSceneManager.OpenScene(ScenePath);
            CloudTransferEditor.ConfigureGameView(1280, 820);
        }

        /// <summary>Create a camera-independent distribution world; no cloud centers or special reference arches are hand-authored.</summary>
        [MenuItem("Cloud Study/Rebuild Procedural Distribution Explorer")]
        public static void Build()
        {
            Directory.CreateDirectory(Root + "/Scenes");
            PreserveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CloudDistributionFormationProfile profile = Profile();
            Texture2D map = profile.CreateDistributionMap();
            string mapPath = Root + "/Profiles/Distribution_Seed" + profile.Seed + ".png";
            File.WriteAllBytes(mapPath, map.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(map);
            AssetDatabase.ImportAsset(mapPath);
            TextureImporter importer = AssetImporter.GetAtPath(mapPath) as TextureImporter;
            importer.sRGBTexture = false;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            profile.DistributionMap = AssetDatabase.LoadAssetAtPath<Texture2D>(mapPath);
            EditorUtility.SetDirty(profile);

            GameObject cameraObject = new GameObject("Procedural cloud flight camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 65;
            camera.nearClipPlane = .2f;
            camera.farClipPlane = 8000;
            camera.transform.position = new Vector3(0, profile.SeaAltitude + 280, -profile.WorldSize * .36f);
            camera.transform.LookAt(new Vector3(0, profile.SeaAltitude + 120, profile.WorldSize * .12f));
            HDAdditionalCameraData additional = cameraObject.AddComponent<HDAdditionalCameraData>();
            additional.customRenderingSettings = true;
            additional.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, true);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ExposureControl, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ExposureControl] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;

            CloudConstantEnvironmentSource environment = new GameObject("Constant study environment").AddComponent<CloudConstantEnvironmentSource>();
            CloudProceduralRenderer renderer = cameraObject.AddComponent<CloudProceduralRenderer>();
            renderer.Profile = profile;
            renderer.Environment = environment;
            renderer.Sources = new CloudTransferAsset[3];
            string[] identifiers = { "S02", "M01", "L02" };
            for (int index = 0; index < identifiers.Length; index++)
            {
                renderer.Sources[index] = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>("Assets/CloudVolumeTransfer/Data/" + identifiers[index] + "/Cloud.asset");
            }
            renderer.Integrator = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CloudProcedural.compute");
            renderer.DisplayShader = Shader.Find("Hidden/CloudTransfer/ProceduralDisplay");
            renderer.Brush = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/Brush_DryGouache.png");
            renderer.SetQuality(1);
            renderer.Rebuild();
            CloudFieldFlightCamera flight = cameraObject.AddComponent<CloudFieldFlightCamera>();
            flight.Field = renderer;
            flight.BaseSpeed = 100;
            flight.SprintMultiplier = 4;
            MapOverlay(flight, renderer);

            Light light = new GameObject("Shared source sun L0").AddComponent<Light>();
            light.type = LightType.Directional;
            Vector3 canonical = renderer.Sources[2].Sunlight[0];
            light.transform.rotation = Quaternion.LookRotation(-new Vector3(canonical.x, canonical.z, canonical.y), Vector3.up);
            CustomPassVolume volume = new GameObject("Unified procedural medium").AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            CloudProceduralPass pass = new CloudProceduralPass();
            pass.name = "Map generated continuous cloud medium";
            pass.Renderer = renderer;
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            volume.customPasses.Add(pass);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            CloudTransferEditor.ConfigureGameView(1280, 820);
            Selection.activeObject = profile;
        }
    }
}
