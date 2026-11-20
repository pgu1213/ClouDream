using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CloudTransferStudy
{
    public static class CloudFieldEditor
    {
        public const string Root = "Assets/CloudVolumeField";
        public const string ScenePath = Root + "/Scenes/CloudFieldExplore.unity";

        /// <summary>Use the validated immutable cloud asset instead of duplicating dense volume textures per instance.</summary>
        private static CloudTransferAsset Asset(string identifier)
        {
            CloudTransferAsset asset = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>("Assets/CloudVolumeTransfer/Data/" + identifier + "/Cloud.asset");
            if (asset == null)
            {
                throw new InvalidOperationException("Missing validated 3D cloud field: " + identifier);
            }
            return asset;
        }

        /// <summary>Add a translated/uniformly scaled field while retaining the common world sunlight orientation.</summary>
        private static CloudFieldInstance Place(Transform parent, CloudTransferAsset asset, Vector3 center, float variation)
        {
            GameObject item = new GameObject(asset.Identifier + " cloud");
            item.transform.SetParent(parent, false);
            float scale = asset.WorldScale * variation;
            item.transform.localScale = Vector3.one * scale;
            Vector3 canonicalCenter = (asset.Minimum + asset.Maximum) * .5f;
            Vector3 offset = new Vector3(canonicalCenter.x, canonicalCenter.z, canonicalCenter.y) * scale;
            item.transform.position = center - offset;
            CloudFieldInstance instance = item.AddComponent<CloudFieldInstance>();
            instance.Asset = asset;
            return instance;
        }

        /// <summary>Reject intersecting volume boxes so object-sorted compositing has an explicit valid layout contract.</summary>
        private static bool IsClear(CloudFieldInstance candidate, List<CloudFieldInstance> existing)
        {
            Bounds bounds = candidate.WorldBounds();
            bounds.Expand(3);
            foreach (CloudFieldInstance other in existing)
            {
                if (bounds.Intersects(other.WorldBounds()))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Create a readable input/speed overlay in ordinary uGUI without scene-wide input interception.</summary>
        public static void BuildHelp(CloudFieldFlightCamera flight)
        {
            GameObject root = new GameObject("Flight controls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 820);
            scaler.matchWidthOrHeight = .5f;

            GameObject panel = new GameObject("Controls panel", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            panel.transform.SetParent(root.transform, false);
            RectTransform rectangle = panel.GetComponent<RectTransform>();
            rectangle.anchorMin = new Vector2(0, 1);
            rectangle.anchorMax = new Vector2(1, 1);
            rectangle.pivot = new Vector2(.5f, 1);
            rectangle.offsetMin = new Vector2(12, -108);
            rectangle.offsetMax = new Vector2(-12, -12);
            UnityEngine.UI.Image backdrop = panel.GetComponent<UnityEngine.UI.Image>();
            backdrop.color = new Color(.025f, .05f, .09f, .83f);
            backdrop.raycastTarget = false;

            GameObject label = new GameObject("Live controls and speed", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            label.transform.SetParent(panel.transform, false);
            RectTransform textRect = label.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14, 8);
            textRect.offsetMax = new Vector2(-14, -8);
            UnityEngine.UI.Text text = label.GetComponent<UnityEngine.UI.Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 17;
            text.color = new Color(.91f, .95f, 1, 1);
            text.raycastTarget = false;
            text.text = "CLOUD FIELD / WASD fly / RMB look / SHIFT boost / Wheel speed / R reset";
            flight.Status = text;
            flight.HelpCanvas = canvas;
        }

        /// <summary>Open the saved exploration scene without regenerating a user's field arrangement.</summary>
        [MenuItem("Cloud Study/Open Cloud Field Explorer")]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                BuildScene();
                return;
            }
            Scene previous = SceneManager.GetActiveScene();
            if (previous.isDirty)
            {
                string backup = Root + "/Scenes/BeforeField_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity";
                EditorSceneManager.SaveScene(previous, backup, true);
            }
            EditorSceneManager.OpenScene(ScenePath);
            CloudTransferEditor.ConfigureGameView(1280, 820);
        }

        /// <summary>Build an isolated navigable field and preserve any unsaved previously open scene as a copy.</summary>
        [MenuItem("Cloud Study/Rebuild Cloud Field Explorer")]
        public static void BuildScene()
        {
            Scene previous = SceneManager.GetActiveScene();
            Directory.CreateDirectory(Root + "/Scenes");
            if (previous.isDirty)
            {
                string backup = Root + "/Scenes/BeforeField_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity";
                EditorSceneManager.SaveScene(previous, backup, true);
            }
            CloudTransferAsset small = Asset("S02");
            CloudTransferAsset medium = Asset("M01");
            CloudTransferAsset large = Asset("L02");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject cameraObject = new GameObject("Cloud field flight camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = false;
            camera.fieldOfView = 65;
            camera.nearClipPlane = .08f;
            camera.farClipPlane = 1200;
            camera.allowHDR = true;
            camera.transform.position = new Vector3(0, 48, -65);
            camera.transform.LookAt(new Vector3(0, 46, 75));
            HDAdditionalCameraData additional = cameraObject.AddComponent<HDAdditionalCameraData>();
            additional.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            additional.customRenderingSettings = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, true);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ExposureControl, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ExposureControl] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;

            CloudFieldRenderer renderer = cameraObject.AddComponent<CloudFieldRenderer>();
            renderer.Integrator = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CloudField.compute");
            renderer.CompositeShader = Shader.Find("Hidden/CloudTransfer/FieldComposite");
            CloudFieldFlightCamera flight = cameraObject.AddComponent<CloudFieldFlightCamera>();
            flight.Field = renderer;
            BuildHelp(flight);

            Transform fieldRoot = new GameObject("Cloud field - shared volume instances").transform;
            List<CloudFieldInstance> instances = new List<CloudFieldInstance>();
            instances.Add(Place(fieldRoot, large, new Vector3(30, 39, 22), 1));
            instances.Add(Place(fieldRoot, medium, new Vector3(-20, 44, 28), 1));
            instances.Add(Place(fieldRoot, small, new Vector3(-4, 43, 7), 1));
            System.Random random = new System.Random(11011);
            CloudTransferAsset[] pool = new CloudTransferAsset[] { small, medium, large };
            for (int row = 0; row < 7; row++)
            {
                for (int column = -3; column <= 3; column++)
                {
                    Vector3 center = new Vector3(column * 45 + (float)random.NextDouble() * 20 - 10,
                        29 + (float)random.NextDouble() * 30, row * 48 + 38 + (float)random.NextDouble() * 20);
                    CloudTransferAsset asset = pool[random.Next(0, pool.Length)];
                    float variation = .82f + (float)random.NextDouble() * .36f;
                    CloudFieldInstance instance = Place(fieldRoot, asset, center, variation);
                    if (IsClear(instance, instances))
                    {
                        instances.Add(instance);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(instance.gameObject);
                    }
                }
            }
            for (int index = 0; index < 8; index++)
            {
                Vector3 center = new Vector3(-110 + index * 32, 94 + (index % 3) * 8, 90 + (index % 2) * 105);
                CloudFieldInstance instance = Place(fieldRoot, pool[index % 3], center, 1);
                if (IsClear(instance, instances))
                {
                    instances.Add(instance);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(instance.gameObject);
                }
            }
            renderer.Instances = instances.ToArray();

            Light light = new GameObject("Baked reference sun L0").AddComponent<Light>();
            light.type = LightType.Directional;
            Vector3 sunlight = large.Sunlight[0];
            sunlight = new Vector3(sunlight.x, sunlight.z, sunlight.y);
            light.transform.rotation = Quaternion.LookRotation(-sunlight, Vector3.up);

            CustomPassVolume volume = new GameObject("Multi-volume field composite").AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            CloudFieldPass pass = new CloudFieldPass();
            pass.name = "Shared 3D cloud fields";
            pass.Renderer = renderer;
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            volume.customPasses.Add(pass);

            EditorSceneManager.SaveScene(scene, ScenePath);
            CloudTransferEditor.ConfigureGameView(1280, 820);
            Selection.activeGameObject = cameraObject;
            Debug.Log("Cloud field explorer created: " + instances.Count + " shared-volume instances, default35/sprint140 m/s.");
        }
    }
}
