using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>이전 연구를 보존하고 입자 재구성과 두 색상군 조명을 독립 씬에 구성합니다.</summary>
    public static class CloudComicStudyTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/ComicStudy";

        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudComicStudy.unity";

        /// <summary>독립 환경/형태/팔레트와 조밀/희박 입자 부피를 연결합니다.</summary>
        public static string Build()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before building the comic cloud study.");
            }
            EnsureFolder(Folder);
            EnsureFolder(Folder + "/Dense");
            EnsureFolder(Folder + "/Sparse");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(CloudSurfaceStudyTools.ScenePath, ScenePath))
                {
                    throw new InvalidOperationException("Could not create an independent cloud scene.");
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
            quality.resolutionScale = 1f;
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
            CloudSurfaceFormationProfile previous = AssetDatabase.LoadAssetAtPath<CloudSurfaceFormationProfile>(
                CloudSurfaceClusterTools.Folder + "/SurfaceFormation.asset");
            CloudMeshGuidedFormationProfile foundation = Copy(previous.foundation, "Foundation.asset");
            foundation.volume = AssetDatabase.LoadAssetAtPath<Texture3D>(CloudMeshGuidedStudyTools.Folder + "/Cloud-Guide.asset");
            foundation.placement = source.skyProfile;
            CloudParticleFormationProfile dense = Particle(previous, foundation, "Dense", 0.85f);
            CloudParticleFormationProfile sparse = Particle(previous, foundation, "Sparse", 0.10f);
            CloudParticleFieldTools.Bake(dense, Folder + "/Dense", 384, "Docs/Validation/ComicStudy/Dense");
            CloudParticleFieldTools.Bake(sparse, Folder + "/Sparse", 256, "Docs/Validation/ComicStudy/Sparse");
            CloudPainterlyStyleProfile palette = Copy(study.paintedStyle, "Palette.asset");
            palette.dayShadow = new Color(0.31f, 0.43f, 0.75f);
            palette.dayMid = new Color(0.40f, 0.52f, 0.82f);
            palette.dayPenumbra = new Color(0.76f, 0.72f, 0.84f);
            palette.dayLight = new Color(1.2f, 1.06f, 0.86f);
            palette.boundaryWidth = 52f;
            palette.boundaryExtinction = 0.018f;
            palette.boundaryScattering = 0.14f;
            palette.lightGain = 1.2f;
            study.formation = sparse;
            study.paintedFormation = dense;
            study.style = palette;
            study.paintedStyle = palette;
            study.painted = true;
            study.azimuth = 185f;
            study.elevation = -3f;
            study.distance = 14500f;
            study.lookOffset = new Vector3(0f, 250f, 0f);
            controls.cloud = dense;
            controls.guide = sparse;
            controls.view = 2;
            controls.orbitCamera = true;
            controls.rotateSun = false;
            controls.title = "CLOUDLET RECONSTRUCTION / COMIC LIGHT";
            controls.guideLabel = "Sparse cloudlets";
            controls.cloudLabel = "Dense cloud";
            controls.ApplyView();
            quality.formationOverride = dense;
            quality.painterlyStyle = palette;
            study.routing.Hybrid.surfaceShader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/LostSkiesClouds/Runtime/CloudComicSurface.shader");
            study.ApplyPose();
            CloudSurfaceStudyTools.ConfigureCamera(study.studyCamera);
            EditorUtility.SetDirty(foundation);
            EditorUtility.SetDirty(palette);
            EditorUtility.SetDirty(quality);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return ScenePath;
        }

        /// <summary>재구성 전용 광학 표면과 입자 배치 프로필을 만들고 시드/크기 계약을 공유합니다.</summary>
        private static CloudParticleFormationProfile Particle(CloudSurfaceFormationProfile previous,
            CloudMeshGuidedFormationProfile foundation, string name, float density)
        {
            CloudSurfaceFormationProfile surface = Copy(previous, name + "/Surface.asset");
            surface.foundation = foundation;
            surface.reliefDepth = 75f;
            surface.fibreDepth = 23f;
            surface.reliefPeriod = 300f;
            surface.fusion = 0.30f;
            surface.clusterSpacing = 480f;
            surface.parentRadius = new Vector2(140f, 260f);
            surface.children = 5;
            string path = Folder + "/" + name + "/Formation.asset";
            CloudParticleFormationProfile profile = AssetDatabase.LoadAssetAtPath<CloudParticleFormationProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<CloudParticleFormationProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            profile.surface = surface;
            profile.density = density;
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>하위 프로필까지 복제하여 이전 연구 에셋을 보호합니다.</summary>
        private static T Copy<T>(T source, string name) where T : UnityEngine.Object
        {
            string path = Folder + "/" + name;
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

        /// <summary>부모부터 필요한 에셋 폴더만 생성합니다.</summary>
        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
