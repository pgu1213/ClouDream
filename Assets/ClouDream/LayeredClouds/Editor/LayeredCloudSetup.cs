using System;
using System.IO;
using System.Linq;
using ClouDream.Rendering;
using ClouDream.Runtime.Distribution;
using ClouDream.Runtime.Navigation;
using ClouDream.Runtime.Strata;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ClouDream.LayeredClouds.Editor
{
    public static class LayeredCloudSetup
    {
        internal const string Root = "Assets/ClouDream/LayeredClouds/";
        internal const string ScenePath = "Assets/ClouDream/Scenes/ClouDreamSky.unity";
        internal static readonly string[] ThemeCodes = { "A6", "D1", "D2", "D3", "D4", "D5" };

        [MenuItem("ClouDream/Layered Clouds/Install Tree Style")]
        public static void InstallTreeStyle()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                throw new InvalidOperationException("Open ClouDreamSky before installing the tree style.");
            var world = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LayeredCloudWorld>(true))
                .FirstOrDefault();
            if (world == null)
                throw new InvalidOperationException("Install the layered renderer in ClouDreamSky before installing the tree style.");

            AssignTreeStyle(world);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Could not save ClouDreamSky after installing the tree style.");
        }

        [MenuItem("ClouDream/Layered Clouds/Apply Round 2 Settings")]
        public static void ApplyRound2Settings()
        {
            var world = UnityEngine.Object.FindAnyObjectByType<LayeredCloudWorld>();
            if (SceneManager.GetActiveScene().path != ScenePath || world == null || world.field == null)
                throw new InvalidOperationException("Open the layered ClouDreamSky scene before applying Round 2 settings.");

            var field = new SerializedObject(world.field);
            field.FindProperty(nameof(CloudFieldProfile.towerCoverageGate)).floatValue = .50f;
            field.FindProperty(nameof(CloudFieldProfile.towerClusterSpacing)).floatValue = 202f;
            field.FindProperty(nameof(CloudFieldProfile.towerCompanionChance)).floatValue = .32f;
            field.FindProperty(nameof(CloudFieldProfile.extinction)).floatValue = 27f;
            field.FindProperty(nameof(CloudFieldProfile.softness)).floatValue = .105f;
            field.FindProperty(nameof(CloudFieldProfile.minimumStep)).floatValue = .043f;
            field.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(world.field);
        }

        [MenuItem("ClouDream/Layered Clouds/Install in ClouDreamSky")]
        public static void Install()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                throw new InvalidOperationException("Open ClouDreamSky before installing layered clouds.");

            CloudFieldProfile field = Asset<CloudFieldProfile>("Cloud Field", out _);
            field.towerNear = Atlas("TowerNear");
            field.towerFar = Atlas("TowerFar");
            field.seaNear = Atlas("SeaNear");
            field.seaFar = Atlas("SeaFar");
            field.coverage = Coverage();
            EditorUtility.SetDirty(field);

            CloudCapturePoses poses = Asset<CloudCapturePoses>("Capture Poses", out bool newPoses);
            if (newPoses)
            {
                poses.views = new[] { Pose("hor", new Vector3(3.1f, 12f, 0), 0, -4),
                    Pose("among", new Vector3(20, 10, -30), 15, 5),
                    Pose("high", new Vector3(3.1f, 45, 0), 0, -16) };
                EditorUtility.SetDirty(poses);
            }
            LayeredCloudWorld world = UnityEngine.Object.FindAnyObjectByType<LayeredCloudWorld>();
            if (world == null)
                world = new GameObject("ClouDream Layered Clouds").AddComponent<LayeredCloudWorld>();

            world.field = field;
            world.column = Asset<CloudColumnProfile>("Cloud Column", out _);
            AssignTreeStyle(world);
            world.capturePoses = poses;
            world.cirrus = UnityEngine.Object.FindAnyObjectByType<UpperCirrusLayer>();
            world.atmosphere = UnityEngine.Object.FindAnyObjectByType<StylizedAtmosphereController>();
            world.directionalLight = RenderSettings.sun ?? UnityEngine.Object.FindObjectsByType<Light>()
                .First(light => light.type == LightType.Directional);
            CloudRendererManager oldRenderer = UnityEngine.Object.FindAnyObjectByType<CloudRendererManager>(FindObjectsInactive.Include);
            world.legacyComponents = new Behaviour[] { oldRenderer, oldRenderer.GetComponent<CloudDistributionManager>(),
                oldRenderer.GetComponent<CustomPassVolume>(), Camera.main.GetComponent<CloudInteriorMistController>() };
            world.legacyStrata = new[] { "ClouDream_Strata_SkyAndCirrus", "ClouDream_Strata_LowerDeckAbove",
                "ClouDream_Strata_LowerDeckBelow", "ClouDream_LowerDeck" }
                .Select(name => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                    .First(t => t.name == name).gameObject).ToArray();

            var passVolume = world.GetComponent<CustomPassVolume>() ?? world.gameObject.AddComponent<CustomPassVolume>();
            passVolume.isGlobal = true;
            passVolume.priority = 0;
            passVolume.injectionPoint = CustomPassInjectionPoint.AfterOpaqueAndSky;
            LayeredCloudPass pass = passVolume.customPasses.OfType<LayeredCloudPass>().FirstOrDefault();
            if (pass == null)
            {
                pass = new LayeredCloudPass { name = "Layered Cloud Field" };
                passVolume.customPasses.Add(pass);
            }
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            pass.world = world;
            pass.shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "Shaders/LayeredClouds.shader");
            world.layeredPassVolume = passVolume;

            Volume postVolume = world.GetComponent<Volume>() ?? world.gameObject.AddComponent<Volume>();
            postVolume.isGlobal = true;
            postVolume.priority = 20;
            var postProfile = Asset<VolumeProfile>("Layered Post Effects", out bool newPostProfile);
            if (newPostProfile)
            {
                postProfile.Add<Tonemapping>(true).mode.Override(TonemappingMode.None);
                EditorUtility.SetDirty(postProfile);
            }
            // HDRP's default motion blur smeared the clouds whenever the
            // camera climbed or sank. Raise the intensity here to bring it back.
            if (!postProfile.Has<MotionBlur>())
            {
                var motionBlur = postProfile.Add<MotionBlur>();
                motionBlur.intensity.Override(0f);
                if (!AssetDatabase.Contains(motionBlur))
                    AssetDatabase.AddObjectToAsset(motionBlur, postProfile);
                EditorUtility.SetDirty(postProfile);
            }
            ConfigureExposure(postProfile);
            postVolume.sharedProfile = postProfile;
            world.layeredPostVolume = postVolume;
            world.UseLegacyRenderer = false;

            if (newPoses && Camera.main != null)
                CloudColumnProfile.ApplyView(Camera.main, 0);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Installed ClouDream vertical clouds.");
        }

        // The palette shader works in display-linear colour, as do the tree
        // looks. Expose ordinary HDRP Lit terrain for the same 16,000 lux sun.
        public static void ConfigureExposure(VolumeProfile profile)
        {
            if (profile.Has<Exposure>()) return;
            var exposure = profile.Add<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(10.7f);
            if (!AssetDatabase.Contains(exposure))
                AssetDatabase.AddObjectToAsset(exposure, profile);
            EditorUtility.SetDirty(profile);
        }

        private static CloudCapturePoses.Pose Pose(string name, Vector3 position, float yaw, float pitch) =>
            new() { name = name, fieldPosition = position, yawPitch = new Vector2(yaw, pitch), verticalFov = 38.45f };

        private static CloudSdfAtlas Atlas(string name)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<CloudSdfAtlas>(
                Root + "Textures/Resources/ClouDreamSdf/" + name + ".cloudsdf");
            return atlas != null ? atlas : throw new FileNotFoundException("Bake and import " + name + ".cloudsdf first.");
        }

        private static T Asset<T>(string name, out bool created) where T : ScriptableObject
        {
            string path = Root + "Data/" + name + ".asset";
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (created)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static void AssignTreeStyle(LayeredCloudWorld world)
        {
            var source = JObject.Parse(File.ReadAllText("Docs/CloudArtStyle/cloud_style.json"));
            if (!AssetDatabase.IsValidFolder(Root + "Data/Themes"))
                AssetDatabase.CreateFolder(Root + "Data", "Themes");
            var radiance = new[] { new Color(16, 15.4f, 14.1f), new Color(16, 9.9f, 4.8f), new Color(16, 15.6f, 15),
                new Color(16, 13.2f, 9.6f), new Color(2.75f, 3.6f, 5), new Color(10, 9.9f, 9.3f) };
            var skySun = new[] { new Color(.30f, .30f, .26f), new Color(.45f, .27f, .12f), new Color(.25f, .25f, .24f),
                new Color(.35f, .28f, .18f), new Color(.12f, .18f, .32f), new Color(.16f, .16f, .14f) };
            var themes = new CloudPaletteProfile[ThemeCodes.Length];
            for (int i = 0; i < themes.Length; i++)
            {
                string code = ThemeCodes[i];
                JToken theme = source["themes"][code];
                var profile = Asset<CloudPaletteProfile>("Themes/" + code, out _);
                themes[i] = profile;
                profile.code = code;
                profile.label = (string)theme["name"];
                profile.stops = theme["cloud_linear"].Select(Linear).ToArray();
                profile.positions = theme["pos"].Values<float>().ToArray();
                profile.skyTop = Linear(theme["sky_top_linear"]);
                profile.skyMid = Linear(theme["sky_mid_linear"]);
                profile.skyHorizon = Linear(theme["sky_low_linear"]);
                var sun = theme["sun_az_el"];
                profile.sunAzimuthElevation = new Vector2(-(float)sun[0], (float)sun[1]);
                profile.sunRadiance = radiance[i];
                profile.skySun = skySun[i];
                CloudPaletteEditor.BakeLut(profile);
            }

            const string shadingPath = Root + "Data/Cloud Shading.asset";
            var shading = AssetDatabase.LoadAssetAtPath<CloudShadingProfile>(shadingPath);
            if (shading == null)
            {
                shading = ScriptableObject.CreateInstance<CloudShadingProfile>();
                ReadShading(shading, source["shading"]);
                AssetDatabase.CreateAsset(shading, shadingPath);
            }
            int dayTheme = world.DayTheme;
            world.shading = shading;
            world.palettes = new[] { themes[0], themes[1], themes[4] };
            world.dayThemes = new[] { themes[0], themes[2], themes[3], themes[5] };
            world.DayTheme = dayTheme;
        }

        private static Color Linear(JToken color) => new Color((float)color[0], (float)color[1], (float)color[2]);

        private static void ReadShading(CloudShadingProfile profile, JToken values)
        {
            var normals = values["normals"];
            profile.rawNormal = (float)normals["raw"];
            profile.puffNormal = (float)normals["puff"];
            profile.massNormal = (float)normals["mass"];
            profile.upNormal = (float)normals["up"];
            profile.wrap = (float)values["wrap"];
            profile.threshold = (float)values["threshold"];
            profile.puffJitter = (float)values["puff_jitter"];
            profile.borderSoft = (float)values["border_soft"];
            profile.skyOcclusion = (float)values["sky_ao"];
            profile.puffGap = (float)values["puff_gap"];
            profile.castShadow = (float)values["cast_shadow"];
            profile.shadowSoft = (float)values["shadow_soft"];
            var lit = values["lit"];
            profile.litLow = (float)lit[0];
            profile.litHigh = (float)lit[1];
            var shade = values["shade"];
            profile.shadeLow = (float)shade[0];
            profile.shadeHigh = (float)shade[1];
            profile.shadeTwoTone = (float)values["shade_two_tone"];
            profile.fillTowardsSun = (float)values["fill_towards_sun"];
            profile.rimTowardsSun = (float)values["rim_towards_sun"];
            var brush = values["brush"];
            profile.brushFrequency = (float)brush["freq"];
            profile.brushCoarse = (float)brush["coarse"];
            profile.brushFine = (float)brush["fine"];
            profile.brushOnShadow = (float)brush["on_shadow"];
            var edge = values["edge"];
            profile.edgeLit = (float)edge["lit_side"];
            profile.edgeShade = (float)edge["shade_side"];
            profile.edgeFoot = (float)edge["foot"];
        }

        private static Texture2D Coverage()
        {
            const string path = Root + "Textures/Coverage.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (saved != null) return saved;
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "Sea and Tower Coverage",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float bands = Mathf.PerlinNoise(u * 39 + v * 6, v * 27 + 7);
                float masses = Mathf.PerlinNoise(u * 12 + 9, v * 17 - u * 4);
                float towers = Mathf.PerlinNoise(u * 23 + 17, v * 23 + 12);
                float shore = Mathf.SmoothStep(0, 1, Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 19);
                pixels[y * size + x] = new Color(shore * Mathf.Clamp01(.12f + bands * .43f + masses * .53f),
                    shore * Mathf.Clamp01(.10f + towers * .55f + masses * .38f), 0, 1);
            }
            texture.SetPixels(pixels);
            texture.Apply(false);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }
    }

    internal sealed class LayeredCloudShaderImport : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted,
            string[] moved, string[] movedFrom)
        {
            if (imported.Any(IsShader) || deleted.Any(IsShader) || moved.Any(IsShader) || movedFrom.Any(IsShader))
                LayeredCloudPass.NotifyShaderImport();
        }

        private static bool IsShader(string path) =>
            Path.GetExtension(path) is ".shader" or ".hlsl" or ".cginc" or ".shadergraph";
    }
}
