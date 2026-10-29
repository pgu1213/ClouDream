using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>제안서의 조형/회화 목표를 별도 씬과 프리셋으로 구현합니다.</summary>
    public static class CloudPaintReviewV2StudyTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/PaintReviewV2";

        public const string ScenePath = "Assets/LostSkiesClouds/Scenes/CloudPaintReviewV2Study.unity";

        /// <summary>기존 연구를 보존하고 새 대구조·조명·광학 경계를 연결합니다.</summary>
        public static string Build()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Stop Play before building the proposal study.");
            }
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets/LostSkiesClouds/Presets", "PaintReviewV2");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(CloudPaintProposalStudyTools.ScenePath, ScenePath))
                {
                    throw new InvalidOperationException("Could not preserve the previous scene.");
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
                CloudPaintProposalStudyTools.Folder + "/Surface.asset");
            CloudSurfaceFormationProfile surface = Copy(previous, "Surface.asset");
            surface.foundation = Copy(previous.foundation, "Foundation.asset");
            surface.foundation.placement = source.skyProfile;
            surface.foundation.radii = new Vector2(4200f, 4200f);
            surface.reliefDepth = 0f;
            surface.fibreDepth = 0f;
            surface.reliefPeriod = 620f;
            surface.fusion = 0.12f;
            CloudBillowFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudBillowFormationProfile>(Folder + "/Formation.asset");
            if (formation == null)
            {
                formation = ScriptableObject.CreateInstance<CloudBillowFormationProfile>();
                AssetDatabase.CreateAsset(formation, Folder + "/Formation.asset");
                formation.primary = new CloudBillowFormationProfile.Mass[8];
                Mass(formation, 0, new Vector3(400, 800, 250), new Vector3(1400, 1900, 1350));
                Mass(formation, 1, new Vector3(500, 2400, 0), new Vector3(1300, 1100, 1250));
                Mass(formation, 2, new Vector3(-800, -400, -1250), new Vector3(1550, 1100, 1400));
                Mass(formation, 3, new Vector3(-1550, -500, 150), new Vector3(1400, 1050, 1450));
                Mass(formation, 4, new Vector3(-450, -400, 1400), new Vector3(1500, 1100, 1550));
                Mass(formation, 5, new Vector3(1500, -500, 750), new Vector3(1500, 1000, 1350));
                Mass(formation, 6, new Vector3(1300, -900, -1100), new Vector3(1450, 700, 1500));
                Mass(formation, 7, new Vector3(0, -1300, 0), new Vector3(2400, 650, 2200));
            }
            formation.surface = surface;
            formation.envelopedSkin = true;
            formation.skinDisplacement = 0.18f;
            formation.secondaryRadius = new Vector2(450f, 750f);
            formation.tertiaryRadius = new Vector2(220f, 420f);
            formation.tertiaryPerSecondary = 2;
            CloudEnvelopedSkinTools.Bake(formation, Folder);
            CloudPainterlyStyleProfile palette = Copy(study.paintedStyle, "Palette.asset");
            palette.dayShadow = new Color(0.32f, 0.47f, 0.70f);
            palette.dayMid = new Color(0.50f, 0.69f, 0.81f);
            palette.dayPenumbra = new Color(1.02f, 0.97f, 0.86f);
            palette.dayLight = new Color(1.25f, 1.10f, 0.93f);
            palette.boundaryWidth = 22f;
            palette.boundaryExtinction = 0.018f;
            palette.boundaryScattering = 0f;
            palette.shadingDimensionality = 0.80f;
            palette.paintSelfOcclusion = 0.8f;
            palette.paintSoftness = 0.075f;
            palette.paintShadowIntensity = 0.70f;
            palette.terminatorBrushStrength = 0.16f;
            palette.terminatorBrushScale = 650f;
            palette.paintBorderIntensity = 0.90f;
            palette.paintCreaseIntensity = 0.65f;
            palette.cellularPaint = CloudCellularPatchTools.Bake(Folder);
            CloudFormationProfile old = AssetDatabase.LoadAssetAtPath<CloudBillowFormationProfile>(
                CloudPaintProposalStudyTools.Folder + "/Formation.asset");
            study.formation = old;
            study.paintedFormation = formation;
            study.style = palette;
            study.paintedStyle = palette;
            study.painted = true;
            study.azimuth = 155f;
            study.elevation = -3f;
            study.distance = 14500f;
            study.lookOffset = new Vector3(0f, 250f, 0f);
            controls.cloud = formation;
            controls.guide = old;
            controls.view = 2;
            controls.orbitCamera = true;
            controls.rotateSun = false;
            controls.title = "ENVELOPED VOLUME / FOUR-BAND PAINT";
            controls.guideLabel = "Previous geometry";
            controls.cloudLabel = "Enveloped cloud";
            GuidePreview(controls, formation);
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
                "Assets/LostSkiesClouds/Runtime/CloudPaintReviewV2.shader");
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
            return ScenePath;
        }

        /// <summary>주 봉우리의 위치와 각 축 반경을 조형 프로필에 기록합니다.</summary>
        private static void Mass(CloudBillowFormationProfile profile, int index, Vector3 center, Vector3 radii)
        {
            profile.primary[index].center = center;
            profile.primary[index].radii = radii;
        }

        /// <summary>실제 생성에 사용한 대구조를 입력 메시 보기에도 동일하게 표시합니다.</summary>
        private static void GuidePreview(CloudMeshGuidedStudyControls controls, CloudBillowFormationProfile formation)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh template = sphere.GetComponent<MeshFilter>().sharedMesh;
            CombineInstance[] parts = new CombineInstance[formation.primary.Length];
            Quaternion rotation = Quaternion.Euler(0, formation.orientation, 0);
            for (int index = 0; index < parts.Length; index++)
            {
                parts[index].mesh = template;
                parts[index].transform = Matrix4x4.TRS(rotation * formation.primary[index].center,
                    rotation, formation.primary[index].radii * 2f);
            }
            Mesh mesh = new Mesh();
            mesh.name = "Structural kitbash";
            mesh.CombineMeshes(parts, true, true);
            UnityEngine.Object.DestroyImmediate(sphere);
            string path = Folder + "/ControlMasses.asset";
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
    }
}
