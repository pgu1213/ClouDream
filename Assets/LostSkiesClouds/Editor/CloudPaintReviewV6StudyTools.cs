using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>제안서의 조형/회화 목표를 별도 씬과 프리셋으로 구현합니다.</summary>
    public static class CloudPaintReviewV6StudyTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/PaintReviewV6";

        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudPaintReviewV6Study.unity";

        /// <summary>기존 연구를 보존하고 새 대구조·조명·광학 경계를 연결합니다.</summary>
        public static string Build()
        {
            return Build(false);
        }

        /// <summary>같은 외피 모델을 원통·원뿔·둥근 슬래브에 적용하는 별도 연구 씬을 만듭니다.</summary>
        public static string BuildPrimitives()
        {
            return Build(true);
        }

        /// <summary>이전 에셋을 분리하고 지정된 제어 형상의 연구를 구성합니다.</summary>
        private static string Build(bool primitives)
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before building the proposal study.");
            }
            string folder = Folder;
            string scenePath = ScenePath;
            string reports = "Docs/Validation/PaintReviewV6";
            if (primitives)
            {
                folder += "Primitives";
                scenePath = "Assets/LostSkiesClouds/Scenes/CloudPaintReviewV6PrimitiveStudy.unity";
                reports += "/Primitives";
            }
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets", System.IO.Path.GetFileName(folder));
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(CloudPaintReviewV5StudyTools.ScenePath, scenePath))
                {
                    throw new InvalidOperationException("Could not preserve the previous scene.");
                }
            }
            var scene = EditorSceneManager.OpenScene(scenePath);
            CloudMeshGuidedStudyControls controls = UnityEngine.Object.FindAnyObjectByType<CloudMeshGuidedStudyControls>();
            CloudPainterlyStudy study = controls.study;
            study.routing.Connect();
            LostSkiesCloudPass source = study.routing.Reference;
            source.skyProfile = Copy(source.skyProfile, "Sky.asset", folder);
            source.oceanProfile = Copy(source.oceanProfile, "Ocean.asset", folder);
            source.styleProfile = Copy(source.styleProfile, "Shape.asset", folder);
            CloudHybridQualityProfile quality = Copy(study.routing.Hybrid.quality, "Quality.asset", folder);
            quality.resolutionScale = 1f;
            study.routing.Hybrid.quality = quality;
            int environmentIndex = 0;
            foreach (Volume environment in UnityEngine.Object.FindObjectsByType<Volume>())
            {
                if (environment.sharedProfile != null)
                {
                    environment.sharedProfile = Copy(environment.sharedProfile, "Environment-" + environmentIndex + ".asset", folder);
                    environmentIndex++;
                }
            }
            CloudSurfaceFormationProfile previous = AssetDatabase.LoadAssetAtPath<CloudSurfaceFormationProfile>(
                CloudPaintReviewV5StudyTools.Folder + "/Surface.asset");
            CloudSurfaceFormationProfile surface = Copy(previous, "Surface.asset", folder);
            surface.foundation = Copy(previous.foundation, "Foundation.asset", folder);
            surface.foundation.placement = source.skyProfile;
            surface.foundation.radii = new Vector2(4200f, 4600f);
            surface.reliefDepth = 0f;
            surface.fibreDepth = 0f;
            surface.reliefPeriod = 620f;
            surface.fusion = 0.085f;
            CloudBillowFormationProfile volume = Copy(AssetDatabase.LoadAssetAtPath<CloudBillowFormationProfile>(
                CloudPaintReviewV5StudyTools.Folder + "/Formation.asset"), "VolumeSettings.asset", folder);
            volume.surface = surface;
            volume.primary = new CloudBillowFormationProfile.Mass[0];
            volume.envelopedSkin = true;
            volume.skinDisplacement = 0;
            volume.secondaryRadius = new Vector2(420, 820);
            volume.baseRipple = 40;
            volume.baseSoftness = 180;
            CloudOrganicFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudOrganicFormationProfile>(folder + "/Formation.asset");
            if (formation == null)
            {
                formation = ScriptableObject.CreateInstance<CloudOrganicFormationProfile>();
                formation.guide = Guides(primitives);
                AssetDatabase.CreateAsset(formation, folder + "/Formation.asset");
            }
            formation.volume = volume;
            CloudOrganicSkinTools.Bake(formation, folder, reports);
            CloudPainterlyStyleProfile palette = Copy(study.paintedStyle, "Palette.asset", folder);
            palette.dayShadow = new Color(0.36f, 0.57f, 0.74f);
            palette.dayMid = new Color(0.56f, 0.79f, 0.91f);
            palette.dayPenumbra = new Color(1.03f, 1.02f, 0.96f);
            palette.dayLight = new Color(1.22f, 1.18f, 1.09f);
            palette.boundaryWidth = 22f;
            palette.boundaryExtinction = 0.018f;
            palette.boundaryScattering = 0f;
            palette.shadingDimensionality = 0.40f;
            palette.paintSelfOcclusion = 0.8f;
            palette.paintSoftness = 0.041f;
            palette.paintShadowIntensity = 0.70f;
            palette.terminatorBrushStrength = 0.07f;
            palette.terminatorBrushScale = 140f;
            palette.paintBorderIntensity = 0.75f;
            palette.paintCreaseIntensity = 0.65f;
            palette.cellularPaint = null;
            CloudFormationProfile old = AssetDatabase.LoadAssetAtPath<CloudBillowFormationProfile>(
                CloudPaintReviewV5StudyTools.Folder + "/Formation.asset");
            study.formation = old;
            study.paintedFormation = formation;
            study.style = palette;
            study.paintedStyle = palette;
            study.painted = true;
            study.azimuth = 155f;
            study.elevation = -3f;
            study.distance = 16500f;
            study.lookOffset = new Vector3(0f, 650f, 0f);
            controls.cloud = formation;
            controls.guide = old;
            controls.view = 2;
            controls.orbitCamera = true;
            controls.rotateSun = false;
            controls.title = "ORGANIC DOMES / SUB-BILLOW SURFACE";
            controls.guideLabel = "Previous geometry";
            controls.cloudLabel = "Organic billows";
            GuidePreview(controls, formation, folder);
            CloudPaintStudyControls paintControls = study.GetComponent<CloudPaintStudyControls>();
            if (paintControls == null)
            {
                paintControls = study.gameObject.AddComponent<CloudPaintStudyControls>();
            }
            paintControls.controls = controls;
            controls.ApplyView();
            quality.formationOverride = formation;
            quality.painterlyStyle = palette;
            study.routing.Hybrid.surfaceShader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/LostSkiesClouds/Runtime/CloudPaintReviewV6.shader");
            study.ApplyPose();
            CloudSurfaceStudyTools.ConfigureCamera(study.studyCamera);
            EditorUtility.SetDirty(formation);
            EditorUtility.SetDirty(surface);
            EditorUtility.SetDirty(surface.foundation);
            EditorUtility.SetDirty(palette);
            EditorUtility.SetDirty(quality);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return scenePath;
        }

        /// <summary>표면 비교는 V5 배치를 계승하고 확장 프리셋은 긴 테이퍼와 평평한 끝 원뿔을 명시합니다.</summary>
        private static CloudGuidePrimitive[] Guides(bool primitives)
        {
            CloudBillowFormationProfile source = AssetDatabase.LoadAssetAtPath<CloudBillowFormationProfile>(
                CloudPaintReviewV5StudyTools.Folder + "/Formation.asset");
            if (!primitives)
            {
                CloudGuidePrimitive[] result = new CloudGuidePrimitive[source.primary.Length];
                for (int index = 0; index < result.Length; index++)
                {
                    result[index].kind = CloudGuidePrimitiveKind.Ellipsoid;
                    result[index].center = source.primary[index].center;
                    result[index].size = source.primary[index].radii;
                }
                return result;
            }
            CloudGuidePrimitive[] shapes = new CloudGuidePrimitive[8];
            shapes[0] = Segment(new Vector3(650, -500, 180), new Vector3(1150, 3650, 100), 950, 750,
                CloudGuidePrimitiveKind.RoundedCone);
            shapes[1] = Segment(new Vector3(-900, -1000, 100), new Vector3(-1350, 1450, 100), 900, 610,
                CloudGuidePrimitiveKind.CappedCone);
            shapes[2].kind = CloudGuidePrimitiveKind.RoundedBox;
            shapes[2].center = new Vector3(-100, -1150, 150);
            shapes[2].size = new Vector3(1400, 550, 1250);
            shapes[2].rounding = 350;

            // 반지름이 같은 평평한 원통도 둥근 끝의 캡슐과 구별하여 검증합니다.
            shapes[7] = Segment(new Vector3(-600, 300, 200), new Vector3(450, 1100, 130), 450, 450,
                CloudGuidePrimitiveKind.CappedCone);
            int[] indices = new int[] { 4, 5, 6, 8 };
            for (int index = 0; index < indices.Length; index++)
            {
                shapes[index + 3].kind = CloudGuidePrimitiveKind.Ellipsoid;
                shapes[index + 3].center = source.primary[indices[index]].center;
                shapes[index + 3].size = source.primary[indices[index]].radii;
            }
            return shapes;
        }

        /// <summary>양 끝점을 로컬 Y축의 중심·회전·반길이로 변환합니다.</summary>
        private static CloudGuidePrimitive Segment(Vector3 start, Vector3 end, float bottom, float top, CloudGuidePrimitiveKind kind)
        {
            CloudGuidePrimitive result = new CloudGuidePrimitive();
            result.kind = kind;
            result.center = (start + end) * 0.5f;
            result.euler = Quaternion.FromToRotation(Vector3.up, end - start).eulerAngles;
            result.size = new Vector3(bottom, Vector3.Distance(start, end) * 0.5f, top);
            return result;
        }

        /// <summary>원시 형상과 같은 파라미터의 입력 메시를 만들어 새 씬에만 저장합니다.</summary>
        private static void GuidePreview(CloudMeshGuidedStudyControls controls, CloudOrganicFormationProfile formation, string folder)
        {
            Mesh mesh = CloudOrganicPreviewTools.Build(formation);
            string path = folder + "/ControlPrimitives.asset";
            Mesh previous = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (previous == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                previous = mesh;
            }
            else
            {
                EditorUtility.CopySerialized(mesh, previous);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(previous);
            }
            controls.rawGuide.GetComponent<MeshFilter>().sharedMesh = previous;
            for (int child = 0; child < controls.rawGuide.transform.childCount; child++)
            {
                controls.rawGuide.transform.GetChild(child).gameObject.SetActive(false);
            }
        }

        /// <summary>하위 에셋까지 별도 복제해 이전 연구에 쓰기가 전파되지 않게 합니다.</summary>
        private static T Copy<T>(T source, string name, string folder) where T : UnityEngine.Object
        {
            string path = folder + "/" + name;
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

