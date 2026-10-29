using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>동일한 연속 궤적으로 회전·고도 변화·접근을 기록합니다. 정지 사진으로 유사도를 판정하지 않습니다.</summary>
    public static class CloudMotionCapture
    {
        public static bool Running { get; private set; }

        public static string Status { get; private set; } = "Idle";

        private static CloudPainterlyStudy study;

        private static RenderTexture target;

        private static RenderTexture previousTarget;

        private static string savedStudy;

        private static string folder;

        private static int index;

        private static int frames;

        private static int warm;

        private static double started;

        private static bool savedBackground;

        private static bool referenceMotion;

        private static int frameRate = 24;

        // 첨부 GIF의 관찰 키프레임입니다. 원본 카메라 메타데이터를 복원한 값은 아닙니다.
        private static readonly float[] ReferenceTimes = { 0f, 0.6f, 1.2f, 1.9f, 2.5f, 3.1f, 3.7f, 4.3f, 4.9f, 5.6f, 6.9f };

        private static readonly float[] ReferenceAzimuth = { 155f, 150f, 125f, 65f, 150f, 155f, 155f, 155f, 155f, 160f, 155f };

        private static readonly float[] ReferenceElevation = { -4f, -3f, 8f, 22f, 5.5f, 4.5f, 2f, -1f, -4f, -9f, -11f };

        private static readonly float[] ReferenceDistance = { 13500f, 13500f, 14300f, 14300f, 13800f, 5500f, 5500f, 5500f, 5500f, 5900f, 5500f };

        /// <summary>variant 0은 이전 형태, 1은 구름 덩어리 코팅, 2는 같은 필드의 볼륨 적분입니다.</summary>
        public static string Begin(string label, int variant, int frameCount = 384, int height = 540)
        {
            if (!Application.isPlaying || Running)
            {
                throw new InvalidOperationException("An idle Play session is required for a moving-camera recording.");
            }
            study = UnityEngine.Object.FindAnyObjectByType<CloudPainterlyStudy>();
            savedStudy = JsonUtility.ToJson(study);
            savedBackground = Application.runInBackground;
            Application.runInBackground = true;
            study.orbit = false;
            study.showControls = false;
            study.sculpted = true;
            study.painted = variant != 0;
            study.volumeStudy = variant == 2;
            study.painterly = true;
            study.lightPreset = 0;
            frames = frameCount;
            referenceMotion = false;
            frameRate = 24;
            index = 0;
            warm = 0;
            folder = "Docs/Validation/PainterlyStudy/Dynamic/" + label;
            Directory.CreateDirectory(folder + "/frames");
            previousTarget = study.studyCamera.targetTexture;
            target = new RenderTexture(960, height, 24, RenderTextureFormat.ARGBHalf);
            target.name = "Continuous cloud motion capture";
            target.Create();
            study.studyCamera.targetTexture = target;
            Running = true;
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += PlayChanged;
            return folder;
        }

        /// <summary>GIF의 측면 회전·정면 복귀·근접 구간을 추정한 6.9초 연속 경로를 30fps로 기록합니다.</summary>
        public static string BeginReference(string label)
        {
            string path = Begin(label, 1, 207, 600);
            referenceMotion = true;
            frameRate = 30;
            return path;
        }

        /// <summary>공개 화면에서 관찰한 키프레임 사이를 보간하며 근접 시 작은 기둥 쪽으로 초점을 옮깁니다.</summary>
        private static void ReferencePose(float t)
        {
            float seconds = t * 6.9f;
            int segment = ReferenceTimes.Length - 2;
            for (int candidate = 0; candidate < ReferenceTimes.Length - 1; candidate++)
            {
                if (seconds <= ReferenceTimes[candidate + 1])
                {
                    segment = candidate;
                    break;
                }
            }
            float u = Mathf.InverseLerp(ReferenceTimes[segment], ReferenceTimes[segment + 1], seconds);
            u = Mathf.SmoothStep(0f, 1f, u);
            study.azimuth = Mathf.LerpAngle(ReferenceAzimuth[segment], ReferenceAzimuth[segment + 1], u);
            study.elevation = Mathf.Lerp(ReferenceElevation[segment], ReferenceElevation[segment + 1], u);
            study.distance = Mathf.Lerp(ReferenceDistance[segment], ReferenceDistance[segment + 1], u);
            float close = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 3.1f, seconds));
            study.lookOffset = Vector3.Lerp(new Vector3(0f, 350f, 0f), new Vector3(2200f, 950f, 400f), close);
            study.ApplyPose();
        }

        /// <summary>전 방향의 시차와 접근 시 세부 형태를 같은 시간 곡선으로 비교합니다.</summary>
        private static void Pose(float t)
        {
            if (referenceMotion)
            {
                ReferencePose(t);
                return;
            }
            study.azimuth = 155f;
            study.elevation = 10f;
            study.distance = 14500f;
            if (t <= 0.75f)
            {
                float u = t / 0.75f;
                study.azimuth += 360f * u;
                study.elevation += Mathf.Sin(u * Mathf.PI * 2f) * 20f;
            }
            else
            {
                float u = (t - 0.75f) / 0.25f;
                study.distance -= Mathf.Sin(u * Mathf.PI) * 5000f;
                study.elevation += Mathf.Sin(u * Mathf.PI * 2f) * 5f;
            }
            study.ApplyPose();
        }

        /// <summary>메시 준비 후 실제 HDRP 프레임을 연속 기록하고 컴파일/준비 실패는 중단 원인으로 남깁니다.</summary>
        private static void Tick()
        {
            try
            {
                if (!Application.isPlaying)
                {
                    throw new InvalidOperationException("Play ended during motion capture.");
                }
                study.ApplyRenderingSettings();
                Pose(index / (float)(frames - 1));
                study.studyCamera.Render();
                warm++;
                CloudHybridPass hybrid = study.routing.Hybrid;
                Status = Path.GetFileName(folder) + ": " + index + "/" + frames + " / " + hybrid.Status;
                CloudMeshDiagnostic[] meshes = hybrid.ReadMeshDiagnostics();
                bool ready = meshes.Length == 1 && !meshes[0].proxy && meshes[0].countsAvailable
                    && meshes[0].displayedGrid == hybrid.quality.GridForDistance(0f);
                if (warm < 24 || hybrid.Pending > 0 || hybrid.Missing > 0 || !ready)
                {
                    if (EditorApplication.timeSinceStartup - started > 180)
                    {
                        throw new TimeoutException(Status);
                    }
                    return;
                }
                CloudDisplayCapture.Save(target, folder + "/frames/" + index.ToString("D4") + ".png");
                index++;
                if (index >= frames)
                {
                    string trajectory = "360-degree changing-elevation orbit, then approach and retreat.";
                    if (referenceMotion)
                    {
                        trajectory = "Inferred attached-GIF camera path: side orbit, frontal return, close approach. Original camera metadata unavailable.";
                    }
                    File.WriteAllText(folder + "/Capture.txt", "Actual Unity HDRP camera render. " + frames
                        + " continuous poses at " + frameRate + " fps; " + trajectory + "\n");
                    Finish("Completed " + folder);
                }
            }
            catch (Exception exception)
            {
                Finish("Failed: " + exception.Message);
                Debug.LogException(exception);
            }
        }

        /// <summary>사용자가 Play를 멈추면 동일한 복구 경로를 사용합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                Finish("Cancelled by Play exit");
            }
        }

        /// <summary>렌더 타깃과 사용자 시점·표현 선택을 복원합니다.</summary>
        private static void Finish(string status)
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayChanged;
            if (study != null)
            {
                JsonUtility.FromJsonOverwrite(savedStudy, study);
                study.studyCamera.targetTexture = previousTarget;
                study.ApplyPose();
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
