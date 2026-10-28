using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>시간·바람을 고정한 같은 구름을 왕복하며 동일 카메라 포즈의 실제 렌더를 짝지어 비교합니다.</summary>
    public static class CloudRoundtripReview
    {
        [Serializable]
        public sealed class Shot
        {
            public string mode;
            public int frame;
            public int pose;
            public string image;
            public string transmission;
            public Vector3 position;
            public Quaternion rotation;
            public int missing;
            public int pending;
            public long bytes;
            public bool finite;
        }

        [Serializable]
        public sealed class Report
        {
            public string meaning = "Frozen time/wind/sun. A/G forward and reverse orbit pairs at identical poses. This tests rendered path dependence; it is not adjacent-frame world-point reprojection or performance evidence.";
            public string runtimeSourceSha256;
            public bool completed;
            public string failure;
            public int width = 800;
            public int height = 450;
            public int poses = 31;
            public string[] qualities = new string[2];
            public List<Shot> shots = new List<Shot>();
        }

        public static bool Running { get; private set; }
        public static string Status { get; private set; } = "Idle";
        public static string Folder { get; private set; }
        private static CloudHybridSwitch routing;
        private static CloudTimeOfDayController clock;
        private static CloudComparisonPanel panel;
        private static CloudTimeOfDayInput input;
        private static ClouDream.CloudSeaFlight flight;
        private static Camera camera;
        private static RenderTexture target;
        private static RenderTexture oldTarget;
        private static Vector3 oldPosition;
        private static Quaternion oldRotation;
        private static bool oldCamera;
        private static bool oldFlight;
        private static bool oldPanel;
        private static bool oldInput;
        private static bool oldAuto;
        private static bool oldOverride;
        private static bool oldBackground;
        private static bool oldHybrid;
        private static float oldHour;
        private static float oldTime;
        private static float oldScale;
        private static string oldQuality;
        private static CloudComparisonVariant oldVariant;
        private static CloudComparisonView oldView;
        private static Vector4 oldSelection;
        private static Report report;
        private static int mode;
        private static int frame;
        private static int warm;
        private static double started;

        /// <summary>기존 Play 상태를 보관하고 A/G의 같은 120도 왕복 기록을 예약합니다.</summary>
        public static string Begin()
        {
            if (!Application.isPlaying || Running)
            {
                throw new InvalidOperationException("An idle Play session is required.");
            }
            routing = UnityEngine.Object.FindFirstObjectByType<CloudHybridSwitch>();
            routing.Connect();
            camera = Camera.main;
            clock = routing.GetComponent<CloudTimeOfDayController>();
            panel = routing.GetComponent<CloudComparisonPanel>();
            input = routing.GetComponent<CloudTimeOfDayInput>();
            flight = camera.GetComponent<ClouDream.CloudSeaFlight>();
            oldTarget = camera.targetTexture;
            oldPosition = camera.transform.position;
            oldRotation = camera.transform.rotation;
            oldCamera = camera.enabled;
            oldFlight = flight.enabled;
            oldPanel = panel.enabled;
            oldInput = input.enabled;
            oldAuto = clock.autoAdvance;
            oldHour = clock.TimeOfDay;
            oldTime = routing.Reference.simulationTimeOverride;
            oldOverride = routing.Reference.useSimulationTimeOverride;
            oldBackground = Application.runInBackground;
            oldScale = Time.timeScale;
            oldQuality = JsonUtility.ToJson(routing.Hybrid.quality);
            oldVariant = routing.variant;
            oldView = routing.view;
            oldHybrid = routing.useHybrid;
            oldSelection = Shader.GetGlobalVector("_CloudReviewSelection");
            Running = true;
            try
            {
                panel.enabled = false;
                input.enabled = false;
                flight.enabled = false;
                camera.enabled = false;
                clock.autoAdvance = false;
                clock.SetTime(12f);
                routing.Reference.useSimulationTimeOverride = true;
                routing.Reference.simulationTimeOverride = 0f;
                Time.timeScale = 0f;
                Application.runInBackground = true;
                Shader.SetGlobalVector("_CloudReviewSelection", Vector4.zero);
                report = new Report();
                report.runtimeSourceSha256 = CloudHybridTools.RuntimeHash();
                Folder = "Screenshots/CloudGeometry/Roundtrip-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.CreateDirectory(Folder);
                target = new RenderTexture(report.width, report.height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                target.Create();
                camera.targetTexture = target;
                mode = 0;
                Configure();
                EditorApplication.update += Tick;
                EditorApplication.playModeStateChanged += PlayChanged;
                return Folder;
            }
            catch
            {
                Restore();
                throw;
            }
        }

        /// <summary>품질 복사본만 바꾸고 원본 프리셋과 환경을 보존합니다.</summary>
        private static void Configure()
        {
            CloudHybridQualityProfile quality = routing.Hybrid.quality;
            quality.SetStabilityPreset(true);
            quality.SetSurfacePreset(3);
            quality.SetOptimizationPreset(true);
            quality.SetSurfaceGraphicsPreset(true);
            quality.SetDisplacementStudy(0);
            if (mode == 1)
            {
                quality.SetDisplacementStudy(3);
                quality.volumeInspiredSurface = true;
                quality.conceptArtPalette = true;
            }
            quality.ownSkyBackground = true;
            routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.Full);
            report.qualities[mode] = JsonUtility.ToJson(quality);
            frame = 0;
            warm = 0;
            started = EditorApplication.timeSinceStartup;
            Pose();
        }

        /// <summary>왕복의 같은 번호가 정확히 같은 카메라 포즈가 되도록 인덱스를 계산합니다.</summary>
        private static int PoseIndex()
        {
            if (frame < report.poses)
            {
                return frame;
            }
            return report.poses * 2 - 1 - frame;
        }

        /// <summary>기존 Orbit의 중심과 시작 각도에서 절대 카메라 위치를 배치합니다.</summary>
        private static void Pose()
        {
            float progress = PoseIndex() / (float)(report.poses - 1);
            float angle = (-133f + progress * 120f) * Mathf.Deg2Rad;
            Vector3 center = new Vector3(5031f, 6550f, -5390f);
            if (routing.Reference.worldOrigin != null)
            {
                center -= routing.Reference.worldOrigin.SamplingOffset;
            }
            camera.transform.position = center + new Vector3(Mathf.Sin(angle) * 5400f, -50f, Mathf.Cos(angle) * 5400f);
            camera.transform.LookAt(center);
        }

        /// <summary>시작 준비만 기다리며 이동 중 생성 대기는 실제 경로 의존성으로 기록합니다.</summary>
        private static void Tick()
        {
            if (!Running)
            {
                return;
            }
            try
            {
                camera.Render();
                warm++;
                Status = "mode " + mode + "/2 frame " + frame + "/62 " + routing.Hybrid.Status;
                if (frame == 0 && (warm < 20 || routing.Hybrid.Pending > 0 || routing.Hybrid.Missing > 0))
                {
                    if (EditorApplication.timeSinceStartup - started > 180)
                    {
                        throw new TimeoutException(Status);
                    }
                    return;
                }
                Capture();
                frame++;
                if (frame == report.poses * 2)
                {
                    mode++;
                    if (mode == 2)
                    {
                        report.completed = true;
                        Write();
                        Status = "Completed: " + Folder;
                        Restore();
                        return;
                    }
                    Configure();
                    return;
                }
                Pose();
            }
            catch (Exception exception)
            {
                report.failure = exception.ToString();
                Status = "Failed: " + exception.Message;
                Write();
                Restore();
                Debug.LogException(exception);
            }
        }

        /// <summary>디스플레이 색과 선형 투과율을 구분해 저장합니다. 동기 readback은 오프라인 진단에만 사용합니다.</summary>
        private static void Capture()
        {
            Shot shot = new Shot();
            shot.mode = "A";
            if (mode == 1)
            {
                shot.mode = "G";
            }
            shot.frame = frame;
            shot.pose = PoseIndex();
            shot.image = shot.mode + "-" + frame.ToString("D3") + ".png";
            shot.transmission = shot.mode + "-" + frame.ToString("D3") + "-T.png";
            shot.position = camera.transform.position;
            shot.rotation = camera.transform.rotation;
            shot.missing = routing.Hybrid.Missing;
            shot.pending = routing.Hybrid.Pending;
            shot.bytes = routing.Hybrid.Bytes;
            CloudDisplayCapture.Save(target, Path.Combine(Folder, shot.image));
            RenderTexture transmission = routing.Hybrid.LastOutput;
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(transmission, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Transmission readback failed.");
            }
            var data = request.GetData<Color>();
            Color[] pixels = new Color[data.Length];
            shot.finite = true;
            for (int index = 0; index < pixels.Length; index++)
            {
                Color value = data[index];
                shot.finite &= !float.IsNaN(value.r) && !float.IsInfinity(value.r) && !float.IsNaN(value.g) && !float.IsInfinity(value.g) && !float.IsNaN(value.b) && !float.IsInfinity(value.b) && !float.IsNaN(value.a) && !float.IsInfinity(value.a);
                pixels[index] = new Color(value.a, value.a, value.a, 1f);
            }
            Texture2D mask = new Texture2D(transmission.width, transmission.height, TextureFormat.RGB24, false, true);
            try
            {
                mask.SetPixels(pixels);
                mask.Apply();
                File.WriteAllBytes(Path.Combine(Folder, shot.transmission), mask.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mask);
            }
            report.shots.Add(shot);
            Write();
        }

        /// <summary>완료 전 중단도 미완료 기록으로 남깁니다.</summary>
        private static void Write()
        {
            File.WriteAllText(Path.Combine(Folder, "Report.json"), JsonUtility.ToJson(report, true));
        }

        /// <summary>사용자의 Play 종료도 같은 복원 경로를 사용합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                report.failure = "Cancelled by Play exit";
                Write();
                Restore();
            }
        }

        /// <summary>입력·품질·시간·카메라를 복원하고 소유한 타깃만 해제합니다.</summary>
        private static void Restore()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayChanged;
            if (!Running)
            {
                return;
            }
            Running = false;
            Shader.SetGlobalVector("_CloudReviewSelection", oldSelection);
            JsonUtility.FromJsonOverwrite(oldQuality, routing.Hybrid.quality);
            routing.Reference.useSimulationTimeOverride = oldOverride;
            routing.Reference.simulationTimeOverride = oldTime;
            routing.SetComparison(oldVariant, oldView);
            routing.SetHybrid(oldHybrid);
            clock.SetTime(oldHour);
            clock.autoAdvance = oldAuto;
            camera.targetTexture = oldTarget;
            camera.enabled = oldCamera;
            camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
            panel.enabled = oldPanel;
            flight.enabled = oldFlight;
            input.enabled = oldInput;
            Time.timeScale = oldScale;
            Application.runInBackground = oldBackground;
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                target = null;
            }
        }
    }
}
