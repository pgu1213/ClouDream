using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public static class CloudSkyEditor
    {
        public const string Root = "Assets/CloudSkyEnvironment";
        public const string ScenePath = Root + "/Scenes/CloudSkyFlight.unity";

        /// <summary>Create reusable environment settings with kilometer-scale clouds and an aligned, guarded streaming window.</summary>
        private static CloudSkyFormationProfile Profile()
        {
            string path = Root + "/Profiles/Sky.asset";
            CloudSkyFormationProfile profile = AssetDatabase.LoadAssetAtPath<CloudSkyFormationProfile>(path);
            if (profile != null) { return profile; }
            profile = ScriptableObject.CreateInstance<CloudSkyFormationProfile>();
            profile.Seed = 1184;
            profile.WorldSize = 72000;
            profile.CellSpacing = 1800;
            profile.BaseWidth = new Vector2(3200, 6800);
            profile.UpperWidth = new Vector2(2200, 5200);
            profile.SeaAltitude = 900;
            profile.AltitudeVariation = 900;
            profile.ShapeVariation = .65f;
            profile.WindowHeight = 22000;
            profile.Coverage = .73f;
            profile.Development = .72f;
            Directory.CreateDirectory(Root + "/Profiles");
            AssetDatabase.CreateAsset(profile, path);
            return profile;
        }

        /// <summary>Supply matching HDRP sky illumination/reflection data for ordinary scene objects in addition to the cloud camera's sky rendering.</summary>
        private static void AmbientSky(Transform parent)
        {
            string path = Root + "/Profiles/SkyLighting.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
                VisualEnvironment visual = profile.Add<VisualEnvironment>(true);
                visual.skyType.Override(SkySettings.GetUniqueID<GradientSky>());
                visual.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
                GradientSky sky = profile.Add<GradientSky>(true);
                sky.top.Override(new Color(.045f, .13f, .29f));
                sky.middle.Override(new Color(.42f, .49f, .57f));
                sky.bottom.Override(new Color(.29f, .36f, .49f));
                AssetDatabase.AddObjectToAsset(visual, profile);
                AssetDatabase.AddObjectToAsset(sky, profile);
                EditorUtility.SetDirty(profile);
            }
            Volume volume = new GameObject("Sky ambient and reflection environment").AddComponent<Volume>();
            volume.transform.SetParent(parent, false);
            volume.isGlobal = true;
            volume.priority = 10;
            volume.sharedProfile = profile;
        }

        /// <summary>Choose the nearest generated upper mass as a navigation start, without moving or authoring any cloud for the camera.</summary>
        public static void InitialPose(CloudProceduralRenderer renderer)
        {
            int selected = -1;
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < renderer.Formation.Nodes.Length; index++)
            {
                Vector4 recipe = renderer.Formation.Nodes[index].KindSeedDensityLayer;
                if (recipe.x != 1 || recipe.w != 1) { continue; }
                Vector3 center = renderer.Formation.NodeBounds[index].center;
                float distance = center.x * center.x + center.z * center.z;
                if (distance < nearest)
                {
                    nearest = distance;
                    selected = index;
                }
            }
            if (selected < 0)
            {
                renderer.transform.position = new Vector3(0, 2500, 0);
                renderer.transform.rotation = Quaternion.identity;
                return;
            }
            Bounds bounds = renderer.Formation.NodeBounds[selected];
            Vector3 target = bounds.center + Vector3.up * bounds.size.y * .18f;
            renderer.transform.position = target + new Vector3(-bounds.size.x * .8f, bounds.size.y * .65f, -bounds.size.z * 3);
            renderer.transform.LookAt(target);
        }

        /// <summary>Build the environment and a reusable prefab, leaving earlier studies and dirty user scenes intact.</summary>
        [MenuItem("Cloud Study/Build Streaming Sky Environment")]
        public static void Build()
        {
            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(Root + "/Prefabs");
            var previous = EditorSceneManager.GetActiveScene();
            if (previous.isDirty)
            {
                EditorSceneManager.SaveScene(previous, Root + "/Scenes/BeforeSky_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity", true);
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject environmentRoot = new GameObject("CloudSkyEnvironment");
            CloudSkyFormationProfile profile = Profile();
            AmbientSky(environmentRoot.transform);
            CloudConstantEnvironmentSource environment = new GameObject("Environment inputs").AddComponent<CloudConstantEnvironmentSource>();
            environment.transform.SetParent(environmentRoot.transform, false);
            GameObject cameraObject = new GameObject("Sky flight camera");
            cameraObject.transform.SetParent(environmentRoot.transform, false);
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = .5f;
            camera.farClipPlane = 100000;
            HDAdditionalCameraData additional = cameraObject.AddComponent<HDAdditionalCameraData>();
            additional.customRenderingSettings = true;
            additional.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, true);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ExposureControl, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ExposureControl] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;
            CloudProceduralRenderer renderer = cameraObject.AddComponent<CloudProceduralRenderer>();
            renderer.Profile = profile;
            renderer.Environment = environment;
            renderer.Sources = new CloudTransferAsset[3];
            string[] identifiers = { "S02", "M01", "L02" };
            for (int index = 0; index < 3; index++)
            {
                renderer.Sources[index] = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(Root + "/Data/Compact/" + identifiers[index] + "/Cloud.asset");
            }
            renderer.Integrator = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudProceduralWorld/Shaders/CloudProcedural.compute");
            renderer.DisplayShader = Shader.Find("Hidden/CloudTransfer/ProceduralDisplay");
            renderer.Brush = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/CloudProceduralWorld/Textures/Brush_DryGouache.png");
            renderer.AerialDensity = .000075f;
            renderer.VisibilityStep = 120;
            renderer.CacheVerticalResolution = 128;
            renderer.SkyEnvironmentBlend = 1;
            renderer.UseDistanceLod = true;
            renderer.LodStart = 7000;
            renderer.BrushWorldSize = 30;
            renderer.MicroNormalStrength = .10f;
            renderer.WorldDetailStrength = 1;
            renderer.SetQuality(1);
            renderer.Rebuild();
            InitialPose(renderer);
            CloudFieldFlightCamera flight = cameraObject.AddComponent<CloudFieldFlightCamera>();
            flight.Field = renderer;
            flight.BaseSpeed = 250;
            cameraObject.AddComponent<CloudSkyCruise>();
            CloudProceduralEditor.MapOverlay(flight, renderer);
            flight.HelpCanvas.transform.SetParent(environmentRoot.transform, true);
            foreach (Transform child in flight.HelpCanvas.transform)
            {
                UnityEngine.UI.Image panel = child.GetComponent<UnityEngine.UI.Image>();
                if (panel != null && child.name != "Distribution map")
                {
                    RectTransform rect = child.GetComponent<RectTransform>();
                    rect.sizeDelta = new Vector2(rect.sizeDelta.x, rect.sizeDelta.y + 22);
                }
            }
            Light light = new GameObject("Shared directional sun").AddComponent<Light>();
            light.transform.SetParent(environmentRoot.transform, false);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(-renderer.Sources[2].Sunlight[0].xzy(), Vector3.up);
            CustomPassVolume volume = new GameObject("Sky volume renderer").AddComponent<CustomPassVolume>();
            volume.transform.SetParent(environmentRoot.transform, false);
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            CloudProceduralPass pass = new CloudProceduralPass();
            pass.name = "World sky environment";
            pass.Renderer = renderer;
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            volume.customPasses.Add(pass);
            CloudSkyEnvironmentController controller = environmentRoot.AddComponent<CloudSkyEnvironmentController>();
            controller.Template = renderer;
            controller.TargetCamera = camera;
            PrefabUtility.SaveAsPrefabAsset(environmentRoot, Root + "/Prefabs/CloudSkyEnvironment.prefab");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            CloudTransferEditor.ConfigureGameView(1280, 820);
            Selection.activeObject = profile;
        }
    }
}
