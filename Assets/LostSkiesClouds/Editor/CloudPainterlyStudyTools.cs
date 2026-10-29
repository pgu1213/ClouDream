using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>원본 A/B 씬과 에셋을 보존하며 독립적인 단일 구름 연구 씬을 연결합니다.</summary>
    public static class CloudPainterlyStudyTools
    {
        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudPainterlyStudy.unity";

        private const string Folder = "Assets/LostSkiesClouds/Presets/PainterlyStudy";

        /// <summary>기존 연구 설정을 보존하며 새 조형 프로필과 독립적인 96 격자 연구를 연결합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Painterly/Apply Sculpted Formation")]
        public static string ApplySculptedFormation()
        {
            CreateOrOpen();
            CloudPainterlyStudy study = UnityEngine.Object.FindAnyObjectByType<CloudPainterlyStudy>();
            study.routing.Connect();
            CloudHybridQualityProfile quality = study.routing.Hybrid.quality;
            string path = Folder + "/SculptedFormation.asset";
            CloudSculptedFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudSculptedFormationProfile>(path);
            if (formation == null)
            {
                formation = ScriptableObject.CreateInstance<CloudSculptedFormationProfile>();
                AssetDatabase.CreateAsset(formation, path);
            }
            formation.placement = study.routing.Reference.skyProfile;
            study.formation = formation;
            study.sculpted = true;
            quality.formationOverride = formation;
            quality.studyGrid = CloudHybridQualityProfile.StudyMeshGrid.Grid96;
            quality.screenSpaceLod = false;
            quality.normalDetailWeight = 0f;
            EditorUtility.SetDirty(formation);
            EditorUtility.SetDirty(quality);
            EditorUtility.SetDirty(study);
            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return ScenePath;
        }

        /// <summary>Unity MCP에서 호출하며 기존 연구 씬이 있으면 덮어쓰지 않고 열기만 합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Painterly/Create Or Open Single Cloud Study")]
        public static string CreateOrOpen()
        {
            if (EditorApplication.isPlaying || SceneManager.GetActiveScene().isDirty)
            {
                throw new InvalidOperationException("Stop Play and preserve unsaved scene changes before opening the study.");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                return ScenePath;
            }
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets", "PainterlyStudy");
            }
            if (!AssetDatabase.CopyAsset("Assets/LostSkiesClouds/Scenes/CloudABComparison.unity", ScenePath))
            {
                throw new InvalidOperationException("Could not create the separate study scene.");
            }
            Scene scene = EditorSceneManager.OpenScene(ScenePath);
            CloudHybridSwitch routing = UnityEngine.Object.FindAnyObjectByType<CloudHybridSwitch>();
            routing.Connect();
            LostSkiesCloudPass source = routing.Reference;
            CloudHybridPass hybrid = routing.Hybrid;
            source.oceanProfile = CopyAsset(source.oceanProfile, "Ocean.asset");
            source.skyProfile = CopyAsset(source.skyProfile, "Sky.asset");
            source.styleProfile = CopyAsset(source.styleProfile, "Shape.asset");
            hybrid.quality = CopyAsset(hybrid.quality, "Quality.asset");

            foreach (Volume volume in UnityEngine.Object.FindObjectsByType<Volume>())
            {
                if (volume.sharedProfile != null)
                {
                    string path = AssetDatabase.GetAssetPath(volume.sharedProfile);
                    string destination = Folder + "/Environment.asset";
                    if (!AssetDatabase.CopyAsset(path, destination))
                    {
                        throw new InvalidOperationException("Could not copy the HDRP environment.");
                    }
                    volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(destination);
                }
            }
            // 새 씬에서만 게임 입력과 운해/시간/날씨 컨트롤러를 제거합니다. 패스·HDRP 환경은 재사용합니다.
            string[] removedTypes = { "CloudSeaWorld", "CloudSeaFlight", "CloudWeatherController", "CloudTimeOfDayController",
                "CloudTimeOfDayInput", "CloudOptimizationPanel", "CloudBenchmark", "CloudComparisonPanel", "CloudABBenchmark" };
            foreach (MonoBehaviour component in UnityEngine.Object.FindObjectsByType<MonoBehaviour>())
            {
                foreach (string type in removedTypes)
                {
                    if (component != null && component.GetType().Name == type)
                    {
                        UnityEngine.Object.DestroyImmediate(component);
                        break;
                    }
                }
            }
            CloudPainterlyStyleProfile style = ScriptableObject.CreateInstance<CloudPainterlyStyleProfile>();
            AssetDatabase.CreateAsset(style, Folder + "/Painterly.asset");
            CloudHybridQualityProfile quality = hybrid.quality;
            quality.painterlyStyle = style;
            quality.singleCloudStudy = true;
            quality.studyCell = new Vector2Int(0, -1);
            quality.surfaceResolutionScale = 1f;
            quality.volumeInspiredSurface = false;
            quality.conceptArtPalette = false;
            quality.ownSkyBackground = true;
            quality.nearGrid = 64;
            quality.middleGrid = 64;
            quality.farGrid = 64;
            // 형상과 셰이딩 비교를 분리하기 위해 연구에서는 동일한 64 격자를 고정합니다.
            quality.screenSpaceLod = false;
            quality.Sanitize();
            hybrid.surfaceShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/LostSkiesClouds/Runtime/CloudPainterlySurface.shader");
            routing.useHybrid = true;
            routing.variant = CloudComparisonVariant.HybridA;
            // Full은 메시 스트리밍을 활성화합니다. 기본 카메라는 국소 볼륨 범위 밖에 있습니다.
            routing.view = CloudComparisonView.Full;
            routing.Connect();
            source.windSpeed = 0f;
            source.useSimulationTimeOverride = true;
            source.simulationTimeOverride = 0f;
            CloudPainterlyStudy study = routing.gameObject.AddComponent<CloudPainterlyStudy>();
            study.routing = routing;
            study.style = style;
            study.studyCamera = Camera.main;
            CloudHybridGeometry sky;
            source.skyProfile.TryGetHybridGeometry(out sky);
            int seed = Mathf.RoundToInt(sky.placement.z);
            Vector2Int cell = quality.studyCell;
            if (CellRandom(cell, seed, 0) >= sky.placement.y)
            {
                throw new InvalidOperationException("The selected original cloud cell is empty.");
            }
            study.center = new Vector3((cell.x + 0.5f + (CellRandom(cell, seed, 1) - 0.5f) * 0.12f) * sky.placement.x,
                Mathf.Lerp(sky.bounds.x, sky.bounds.y, CellRandom(cell, seed, 3)),
                (cell.y + 0.5f + (CellRandom(cell, seed, 2) - 0.5f) * 0.12f) * sky.placement.x);
            study.studyCamera.fieldOfView = 40f;
            study.ApplyPose();
            source.environmentSource = study;
            source.renderInEditor = false;
            EditorUtility.SetDirty(quality);
            EditorUtility.SetDirty(source.skyProfile);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = study.gameObject;
            return ScenePath;
        }

        /// <summary>원래 형태 프로필의 다형성 계약을 유지하고 연구 전용 복사본만 편집합니다.</summary>
        private static T CopyAsset<T>(T original, string name) where T : UnityEngine.Object
        {
            string destination = Folder + "/" + name;
            if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(original), destination))
            {
                throw new InvalidOperationException("Could not copy " + name);
            }
            return AssetDatabase.LoadAssetAtPath<T>(destination);
        }

        /// <summary>GPU CellRandom과 같은 32비트 연산으로 기존 셀 중심만 복원합니다. 형태는 생성하지 않습니다.</summary>
        private static float CellRandom(Vector2Int cell, int seed, uint salt)
        {
            unchecked
            {
                uint value = (uint)cell.x * 747796405u + (uint)cell.y * 2891336453u;
                value += (uint)seed * 277803737u + salt * 1597334677u;
                value = (value ^ (value >> 16)) * 2246822519u;
                value = (value ^ (value >> 13)) * 3266489917u;
                value ^= value >> 16;
                return (value & 0x00ffffffu) / 16777216f;
            }
        }
    }
}
