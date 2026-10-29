using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>이전 결과를 보존하고 표면 군집과 광학 굴곡을 별도 씬에 연결합니다.</summary>
    public static class CloudSurfaceStudyTools
    {
        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudSurfaceRefinementStudy.unity";

        /// <summary>Unity MCP에서 기존 씬을 복제하고 독립 프로필을 베이크합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Surface Refinement/Create Independent Study")]
        public static string Build()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before building the surface refinement study.");
            }
            string folder = CloudSurfaceClusterTools.Folder;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets", "SurfaceRefinementStudy");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(CloudMeshGuidedStudyTools.ScenePath, ScenePath))
                {
                    throw new InvalidOperationException("Could not preserve the previous study and create a new scene.");
                }
            }
            var scene = EditorSceneManager.OpenScene(ScenePath);
            CloudMeshGuidedStudyControls controls = UnityEngine.Object.FindAnyObjectByType<CloudMeshGuidedStudyControls>();
            CloudPainterlyStudy study = controls.study;
            study.routing.Connect();
            LostSkiesCloudPass source = study.routing.Reference;
            source.skyProfile = Copy(source.skyProfile, "Sky.asset");
            source.oceanProfile = Copy(source.oceanProfile, "Ocean.asset");
            source.styleProfile = Copy(source.styleProfile, "Shape.asset");
            CloudHybridQualityProfile quality = Copy(study.routing.Hybrid.quality, "Quality.asset");
            study.routing.Hybrid.quality = quality;
            int environmentIndex = 0;
            foreach (Volume environment in UnityEngine.Object.FindObjectsByType<Volume>())
            {
                if (environment.sharedProfile != null)
                {
                    environment.sharedProfile = Copy(environment.sharedProfile, "Environment-" + environmentIndex + ".asset");
                    environmentIndex++;
                }
            }
            CloudPainterlyStyleProfile palette = Copy(study.paintedStyle, "Palette.asset");
            palette.boundaryWidth = 64f;
            palette.boundaryExtinction = 0.012f;
            CloudMeshGuidedFormationProfile previous = AssetDatabase.LoadAssetAtPath<CloudMeshGuidedFormationProfile>(
                CloudMeshGuidedStudyTools.Folder + "/Formation.asset");
            CloudMeshGuidedFormationProfile foundation = Copy(previous, "Foundation.asset");
            foundation.placement = source.skyProfile;
            string formationPath = folder + "/SurfaceFormation.asset";
            CloudSurfaceFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudSurfaceFormationProfile>(formationPath);
            if (formation == null)
            {
                formation = ScriptableObject.CreateInstance<CloudSurfaceFormationProfile>();
                AssetDatabase.CreateAsset(formation, formationPath);
            }
            formation.foundation = foundation;
            CloudSurfaceClusterTools.Bake(formation);

            study.formation = foundation;
            study.paintedFormation = formation;
            study.style = palette;
            study.paintedStyle = palette;
            study.painted = true;
            study.painterly = true;
            study.sculpted = true;
            study.volumeStudy = false;
            study.showControls = false;
            study.azimuth = 155f;
            study.elevation = -3f;
            study.distance = 14500f;
            study.lookOffset = new Vector3(0f, 250f, 0f);
            controls.cloud = formation;
            controls.guide = foundation;
            controls.view = 2;
            controls.orbitCamera = true;
            controls.rotateSun = false;
            controls.title = "CONNECTED CLOUD / SURFACE REFINEMENT";
            controls.guideLabel = "Base cloud";
            controls.cloudLabel = "Refined surface";
            controls.ApplyView();
            quality.formationOverride = formation;
            quality.painterlyStyle = palette;
            study.routing.Hybrid.surfaceShader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/LostSkiesClouds/Runtime/CloudSurfaceRefinement.shader");
            study.ApplyPose();
            ConfigureCamera(study.studyCamera);
            EditorUtility.SetDirty(foundation);
            EditorUtility.SetDirty(palette);
            EditorUtility.SetDirty(quality);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = controls.gameObject;
            return ScenePath;
        }

        /// <summary>동적 표면 검토에서 카메라 회전 블러가 세부 형태를 덮지 않도록 연구 카메라만 설정합니다.</summary>
        public static void ConfigureCamera(Camera camera)
        {
            HDAdditionalCameraData data = camera.GetComponent<HDAdditionalCameraData>();
            data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.allowDynamicResolution = false;
            data.allowDeepLearningSuperSampling = false;
            data.allowFidelityFX2SuperResolution = false;
            data.customRenderingSettings = true;
            data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.MotionBlur, false);
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.MotionBlur] = true;
            EditorUtility.SetDirty(data);
        }

        /// <summary>기존 필드와 표면 매개변수를 보존하며 현재 군집 설정으로만 재생성합니다.</summary>
        [MenuItem("ClouDream/Lost Skies/Surface Refinement/Rebake Surface")]
        public static string Rebake()
        {
            CloudSurfaceFormationProfile profile = AssetDatabase.LoadAssetAtPath<CloudSurfaceFormationProfile>(
                CloudSurfaceClusterTools.Folder + "/SurfaceFormation.asset");
            CloudSurfaceClusterTools.Bake(profile);
            return AssetDatabase.GetAssetPath(profile.volume);
        }

        /// <summary>하위 에셋도 함께 복제해 원래 환경과 프리셋에 쓰기가 전파되지 않게 합니다.</summary>
        private static T Copy<T>(T source, string name) where T : UnityEngine.Object
        {
            string path = CloudSurfaceClusterTools.Folder + "/" + name;
            T target = AssetDatabase.LoadAssetAtPath<T>(path);
            if (target == null)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path))
                {
                    throw new InvalidOperationException("Could not isolate " + name);
                }
                target = AssetDatabase.LoadAssetAtPath<T>(path);
            }
            return target;
        }
    }
}
