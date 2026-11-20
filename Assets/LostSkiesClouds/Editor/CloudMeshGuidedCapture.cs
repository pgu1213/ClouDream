using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>입력과 생성 결과를 동일한 연속 카메라·조명 궤적으로 기록합니다.</summary>
    public static class CloudMeshGuidedCapture
    {
        public static bool Running { get; private set; }

        public static string Status { get; private set; } = "Idle";

        private static CloudMeshGuidedStudyControls controls;

        private static string savedControls;

        private static string savedStudy;

        private static RenderTexture target;

        private static RenderTexture previousTarget;

        private static string folder;

        private static int frame;

        private static int warm;

        private static int total;

        private static bool savedBackground;

        private static bool highAngle;

        private static float framingDistance;

        private static float framingHeight;

        private static double started;

        private static CloudFormationProfile exampleFormation;

        private static CloudFormationProfile previousPreview;

        /// <summary>원본 메시 0·입력 부피 1·생성 구름 2를 20fps의 같은 12초 경로로 기록합니다.</summary>
        public static string Begin(string label, int view, int count = 240)
        {
            if (!Application.isPlaying || Running)
            {
                throw new InvalidOperationException("An idle Play session is required.");
            }
            highAngle = false;
            framingDistance = 14500f;
            framingHeight = 250f;
            controls = UnityEngine.Object.FindAnyObjectByType<CloudMeshGuidedStudyControls>();
            exampleFormation = null;
            previousPreview = controls.previewFormation;
            controls.previewFormation = null;
            savedControls = JsonUtility.ToJson(controls);
            savedStudy = JsonUtility.ToJson(controls.study);
            controls.view = view;
            controls.orbitCamera = false;
            controls.rotateSun = false;
            controls.showControls = false;
            controls.study.orbit = false;
            controls.study.showControls = false;
            controls.ApplyView();
            savedBackground = Application.runInBackground;
            Application.runInBackground = true;
            total = count;
            frame = 0;
            warm = 0;
            folder = "Docs/Validation/MeshGuidedStudy/" + label;
            Directory.CreateDirectory(folder + "/frames");
            previousTarget = controls.study.studyCamera.targetTexture;
            target = new RenderTexture(960, 600, 24, RenderTextureFormat.ARGBHalf);
            target.Create();
            controls.study.studyCamera.targetTexture = target;
            started = EditorApplication.timeSinceStartup;
            Running = true;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += PlayChanged;
            return folder;
        }

        /// <summary>서로 다른 높이의 구름도 같은 거리·주시점으로 공정하게 비교하며 기존 경로 기본값을 보존합니다.</summary>
        public static string BeginFramed(string label, int view, int count, float distance, float targetHeight)
        {
            string result = Begin(label, view, count);
            framingDistance = distance;
            framingHeight = targetHeight;
            return result;
        }

        /// <summary>기존 표준 경로를 보존하고 상방 14~42도에서 전 방향 외피를 별도로 비교합니다.</summary>
        public static string BeginHighAngle(string label, int count = 120, float distance = 14500f, float targetHeight = 250f)
        {
            string result = Begin(label, 2, count);
            highAngle = true;
            framingDistance = distance;
            framingHeight = targetHeight;
            return result;
        }

        /// <summary>구 하나와 연결된 두 덩어리도 같은 볼륨 렌더러와 움직이는 시점으로 확인합니다.</summary>
        public static string BeginExample(int example)
        {
            string path = Begin("Example-" + example, 2, 120);
            exampleFormation = AssetDatabase.LoadAssetAtPath<CloudMeshGuidedFormationProfile>(
                CloudMeshGuidedStudyTools.Folder + "/Example-" + example + ".asset");
            if (exampleFormation == null)
            {
                Finish("Missing example field");
                throw new InvalidOperationException("Bake the simple mesh examples before recording them.");
            }
            controls.previewFormation = exampleFormation;
            return path;
        }

        /// <summary>전 방향 회전은 고정 조명, 태양 회전은 고정 카메라, 마지막은 접근·후퇴를 사용합니다.</summary>
        private static void Pose(float t)
        {
            CloudPainterlyStudy study = controls.study;
            study.azimuth = 155f;
            study.elevation = -3f;
            study.distance = 14500f;
            study.lookOffset = new Vector3(0f, 250f, 0f);
            study.studySunAzimuth = 105f;
            study.studySunElevation = 32f;
            if (t < 0.5f)
            {
                float u = t * 2f;
                study.azimuth += u * 360f;
                study.elevation += Mathf.Sin(u * Mathf.PI * 2f) * 18f;
            }
            else if (t < 0.75f)
            {
                float u = (t - 0.5f) * 4f;
                study.studySunAzimuth += u * 360f;
                study.studySunElevation += Mathf.Sin(u * Mathf.PI * 2f) * 12f;
            }
            else
            {
                float u = (t - 0.75f) * 4f;
                study.distance -= Mathf.Sin(u * Mathf.PI) * 5000f;
                study.elevation += Mathf.Sin(u * Mathf.PI * 2f) * 7f;
            }
            if (highAngle)
            {
                study.azimuth = 155f + t * 360f;
                study.elevation = 28f + Mathf.Sin(t * Mathf.PI * 2f) * 14f;
                study.distance = 14500f;
                study.studySunAzimuth = 105f;
                study.studySunElevation = 32f;
            }
            study.distance += framingDistance - 14500f;
            study.lookOffset = new Vector3(0, framingHeight, 0);
            study.ApplyPose();
        }

        /// <summary>준비 후 실제 HDRP 렌더를 저장하며 메시 준비 실패는 타임아웃으로 명시합니다.</summary>
        private static void Tick()
        {
            try
            {
                controls.ApplyView();
                Pose(frame / (float)(total - 1));
                controls.study.studyCamera.Render();
                warm++;
                CloudHybridPass hybrid = controls.study.routing.Hybrid;
                Status = frame + "/" + total + " / " + hybrid.Status;
                bool ready = controls.view == 0;
                if (!ready)
                {
                    CloudMeshDiagnostic[] meshes = hybrid.ReadMeshDiagnostics();
                    ready = meshes.Length == 1 && !meshes[0].proxy && meshes[0].countsAvailable
                        && hybrid.Pending == 0 && hybrid.Missing == 0;
                }
                if (warm < 16 || !ready)
                {
                    if (EditorApplication.timeSinceStartup - started > 180)
                    {
                        throw new TimeoutException(Status);
                    }
                    return;
                }
                CloudDisplayCapture.Save(target, folder + "/frames/" + frame.ToString("D4") + ".png");
                frame++;
                if (frame >= total)
                {
                    File.WriteAllText(folder + "/Capture.txt", "Actual Unity HDRP camera renders. " + total
                        + " poses at 20 fps: first half 360-degree camera orbit, next quarter 360-degree sun rotation, last quarter approach/retreat.\n");
                    if (highAngle)
                    {
                        File.WriteAllText(folder + "/Capture.txt", "Actual Unity HDRP camera renders. " + total
                            + " poses at 20 fps: 360-degree camera orbit, elevation 14 to 42 degrees, fixed sun.\n");
                    }
                    Finish("Completed " + folder);
                }
            }
            catch (Exception exception)
            {
                Finish("Failed " + exception.Message);
                Debug.LogException(exception);
            }
        }

        /// <summary>Play가 끝나면 캡처 자원을 해제합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                Finish("Cancelled by Play exit");
            }
        }

        /// <summary>연구 조작과 렌더 타깃을 캡처 전 상태로 되돌립니다.</summary>
        private static void Finish(string status)
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayChanged;
            if (controls != null)
            {
                JsonUtility.FromJsonOverwrite(savedControls, controls);
                JsonUtility.FromJsonOverwrite(savedStudy, controls.study);
                controls.previewFormation = previousPreview;
                controls.study.studyCamera.targetTexture = previousTarget;
                controls.ApplyView();
                controls.study.ApplyPose();
            }
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            Application.runInBackground = savedBackground;
            Running = false;
            Status = status;
        }
    }
}
