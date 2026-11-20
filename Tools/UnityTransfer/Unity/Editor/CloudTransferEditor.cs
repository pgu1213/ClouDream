using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace CloudTransferStudy
{
    [InitializeOnLoad]
    public static class CloudTransferEditor
    {
        private const string Root = "Assets/CloudVolumeTransfer";
        private const string Output = "D:/AI/Codex/CloudUnityTransfer_2026-11-11";

        [Serializable]
        private class TextureRecord
        {
            public string name;
            public string path;
            public int width;
            public int height;
            public int depth;
            public int channels;
        }

        [Serializable]
        private class ViewRecord
        {
            public string name;
            public float[] cameraCanonical;
            public float[] targetCanonical;
            public float orthoWidthCanonical;
        }

        [Serializable]
        private class SunRecord
        {
            public float x;
            public float y;
            public float z;
        }

        [Serializable]
        private class AssetRecord
        {
            public string id;
            public float worldScale;
            public string styleSha256;
            public float[] minimum;
            public float[] maximum;
            public TextureRecord[] textures;
            public ViewRecord[] views;
            public SunRecord[] sunlight;
        }

        [Serializable]
        private class ExportManifest
        {
            public AssetRecord[] assets;
        }

        /// <summary>Resume only the temporary test ticking policy after a Unity domain reload.</summary>
        static CloudTransferEditor()
        {
            if (SessionState.GetBool("CloudTransfer.AutoTick", false))
            {
                EditorApplication.update += Tick;
            }
        }

        /// <summary>Keep ordinary Unity game frames advancing while the tool client is active elsewhere.</summary>
        private static void Tick()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        /// <summary>Convert serialized canonical xyz arrays without changing their coordinate convention.</summary>
        private static Vector3 Vector(float[] values)
        {
            return new Vector3(values[0], values[1], values[2]);
        }

        /// <summary>Convert Blender's stored Z-up coordinates into Unity's Y-up left-handed scene frame.</summary>
        private static Vector3 World(Vector3 canonical)
        {
            return new Vector3(canonical.x, canonical.z, canonical.y);
        }

        /// <summary>Create half-float linear Texture3D assets through Unity's own asset database.</summary>
        public static string ImportAsset(string identifier)
        {
            ExportManifest manifest = JsonUtility.FromJson<ExportManifest>(File.ReadAllText(Output + "/02_Export/manifest.json"));
            AssetRecord source = null;

            foreach (AssetRecord entry in manifest.assets)
            {
                if (entry.id == identifier)
                {
                    source = entry;
                    break;
                }
            }

            if (source == null)
            {
                throw new ArgumentException("Unknown cloud identifier: " + identifier);
            }

            string directory = Root + "/Data/" + identifier;
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            CloudTransferAsset asset = ScriptableObject.CreateInstance<CloudTransferAsset>();
            asset.Identifier = identifier;
            asset.StyleSha256 = source.styleSha256;
            asset.WorldScale = source.worldScale;
            asset.Minimum = Vector(source.minimum);
            asset.Maximum = Vector(source.maximum);

            foreach (TextureRecord record in source.textures)
            {
                string path = directory + "/" + record.name + ".asset";
                Texture3D texture = AssetDatabase.LoadAssetAtPath<Texture3D>(path);

                if (texture == null)
                {
                    TextureFormat format = TextureFormat.RHalf;

                    if (record.channels == 4)
                    {
                        format = TextureFormat.RGBAHalf;
                    }

                    texture = new Texture3D(record.width, record.height, record.depth, format, false);
                    texture.name = identifier + "_" + record.name;
                    texture.filterMode = FilterMode.Trilinear;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.SetPixelData<byte>(File.ReadAllBytes(record.path), 0);
                    texture.Apply(false, false);
                    AssetDatabase.CreateAsset(texture, path);
                }

                switch (record.name)
                {
                    case "fine_density":
                    {
                        asset.FineDensity = texture;
                        break;
                    }
                    case "proxy_density":
                    {
                        asset.ProxyDensity = texture;
                        break;
                    }
                    case "base_normal":
                    {
                        asset.BaseNormal = texture;
                        break;
                    }
                    case "base_visibility":
                    {
                        asset.BaseVisibility = texture;
                        break;
                    }
                    case "paint_normal":
                    {
                        asset.PaintNormal = texture;
                        break;
                    }
                    case "paint_visibility":
                    {
                        asset.PaintVisibility = texture;
                        break;
                    }
                }
            }

            asset.Sunlight = new Vector3[source.sunlight.Length];

            for (int index = 0; index < source.sunlight.Length; index++)
            {
                SunRecord direction = source.sunlight[index];
                asset.Sunlight[index] = new Vector3(direction.x, direction.y, direction.z);
            }

            asset.Views = new CloudTransferView[source.views.Length];

            for (int index = 0; index < source.views.Length; index++)
            {
                ViewRecord view = source.views[index];
                asset.Views[index] = new CloudTransferView();
                asset.Views[index].Name = view.name;
                asset.Views[index].CameraCanonical = Vector(view.cameraCanonical);
                asset.Views[index].TargetCanonical = Vector(view.targetCanonical);
                asset.Views[index].OrthoWidthCanonical = view.orthoWidthCanonical;
            }

            AssetDatabase.CreateAsset(asset, directory + "/Cloud.asset");
            AssetDatabase.SaveAssets();
            return directory + "/Cloud.asset";
        }

        /// <summary>Create a standalone HDRP transfer test scene, preserving a dirty user scene as a separate copy.</summary>
        public static void BuildScene()
        {
            Scene previous = SceneManager.GetActiveScene();

            if (previous.isDirty)
            {
                Directory.CreateDirectory(Root + "/Backups");
                EditorSceneManager.SaveScene(previous, Root + "/Backups/SceneBeforeTransfer.unity", true);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "CloudVolumeTransferTest";
            GameObject cameraObject = new GameObject("Transfer Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.092f, .196f, .32f, 1);
            camera.allowDynamicResolution = false;

            HDAdditionalCameraData additional = cameraObject.AddComponent<HDAdditionalCameraData>();
            additional.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            additional.customRenderingSettings = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, true);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ExposureControl, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ExposureControl] = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;

            CloudTransferRenderer renderer = cameraObject.AddComponent<CloudTransferRenderer>();
            renderer.Integrator = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CloudTransfer.compute");
            renderer.DisplayShader = Shader.Find("Hidden/CloudTransfer/Display");
            renderer.VolumeRoot = new GameObject("Actual 3D cloud field root").transform;

            GameObject sunlight = new GameObject("Transfer Sun");
            Light light = sunlight.AddComponent<Light>();
            light.type = LightType.Directional;

            CustomPassVolume volume = new GameObject("HDRP Optical Moment Composite").AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            CloudTransferPass pass = new CloudTransferPass();
            pass.name = "Actual 3D fine and lighting volume integration";
            pass.Renderer = renderer;
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            volume.customPasses.Add(pass);

            SetView("L02", "Front", 0);
            Directory.CreateDirectory(Root + "/Scenes");
            EditorSceneManager.SaveScene(scene, Root + "/Scenes/CloudVolumeTransferTest.unity");
            ConfigureGameView(1024, 820);
        }

        /// <summary>Use only the asset's measured Blender camera profiles and shared light presets.</summary>
        public static void SetView(string identifier, string viewName, int sun)
        {
            CloudTransferRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudTransferRenderer>();
            CloudTransferAsset asset = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(Root + "/Data/" + identifier + "/Cloud.asset");
            CloudTransferView profile = null;

            foreach (CloudTransferView view in asset.Views)
            {
                if (view.Name == viewName)
                {
                    profile = view;
                    break;
                }
            }

            if (profile == null || sun < 0 || sun >= asset.Sunlight.Length)
            {
                throw new ArgumentException("Unknown view or unbaked light direction");
            }

            renderer.Asset = asset;
            renderer.SunIndex = sun;
            renderer.SampleCount = 0;
            renderer.VolumeRoot.localScale = Vector3.one * asset.WorldScale;
            Camera camera = renderer.GetComponent<Camera>();
            camera.orthographic = true;
            camera.transform.position = World(profile.CameraCanonical) * asset.WorldScale;
            camera.transform.LookAt(World(profile.TargetCanonical) * asset.WorldScale, Vector3.up);
            camera.orthographicSize = profile.OrthoWidthCanonical * asset.WorldScale / (1024f / 820f) * .5f;
            camera.nearClipPlane = .01f * asset.WorldScale;
            camera.farClipPlane = 100f * asset.WorldScale;
            Vector3 sunDirection = World(asset.Sunlight[sun]).normalized;
            UnityEngine.Object.FindAnyObjectByType<Light>().transform.rotation = Quaternion.LookRotation(-sunDirection, Vector3.up);
        }

        /// <summary>Request a settled normal game-loop screenshot with explicit frame and sample evidence.</summary>
        public static string RequestCapture(string identifier, string view, int sun, string label)
        {
            SetView(identifier, view, sun);
            CloudTransferRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudTransferRenderer>();
            renderer.CaptureRequest = Output + "/03_Captures/" + label + ".png";
            return renderer.CaptureRequest;
        }

        /// <summary>Test the same source fields with an actual perspective game camera, not a view-aligned image.</summary>
        public static string RequestPerspectiveCapture()
        {
            SetView("M01", "Front", 0);
            CloudTransferRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudTransferRenderer>();
            Camera camera = renderer.GetComponent<Camera>();
            camera.orthographic = false;
            camera.fieldOfView = Mathf.Atan(camera.orthographicSize / (26f * renderer.Asset.WorldScale)) * 2 * Mathf.Rad2Deg;
            renderer.SampleCount = 0;
            renderer.CaptureRequest = Output + "/03_Captures/Unity_M01_Perspective_L0.png";
            return renderer.CaptureRequest;
        }

        /// <summary>Keep Play mode live during the task and retain the user's prior background setting for restoration.</summary>
        public static void PreparePlay()
        {
            if (!SessionState.GetBool("CloudTransfer.AutoTick", false))
            {
                SessionState.SetBool("CloudTransfer.PreviousBackground", Application.runInBackground);
            }
            Application.runInBackground = true;
            SessionState.SetBool("CloudTransfer.AutoTick", true);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Restore session-only ticking/background policy when the transfer Play test ends.</summary>
        public static void FinishPlay()
        {
            Application.runInBackground = SessionState.GetBool("CloudTransfer.PreviousBackground", false);
            SessionState.SetBool("CloudTransfer.AutoTick", false);
            EditorApplication.update -= Tick;
        }

        /// <summary>Match Blender's actual render dimensions in the ordinary Unity Game view.</summary>
        public static void ConfigureGameView(int width, int height)
        {
            Assembly assembly = typeof(Editor).Assembly;
            Type sizesType = assembly.GetType("UnityEditor.GameViewSizes");
            Type singleton = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            object sizes = singleton.GetProperty("instance").GetValue(null, null);
            Type groupType = assembly.GetType("UnityEditor.GameViewSizeGroupType");
            object standalone = Enum.Parse(groupType, "Standalone");
            object group = sizesType.GetMethod("GetGroup").Invoke(sizes, new object[] { standalone });
            Type sizeType = assembly.GetType("UnityEditor.GameViewSize");
            Type modeType = assembly.GetType("UnityEditor.GameViewSizeType");
            object mode = Enum.Parse(modeType, "FixedResolution");
            object size = Activator.CreateInstance(sizeType, new object[] { mode, width, height, "Cloud transfer reference" });
            group.GetType().GetMethod("AddCustomSize").Invoke(group, new object[] { size });
            int count = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null);
            Type gameType = assembly.GetType("UnityEditor.GameView");
            EditorWindow window = EditorWindow.GetWindow(gameType);
            gameType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(window, count - 1, null);
            window.Show();
            window.Focus();
        }
    }
}
