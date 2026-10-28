using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>동일 포즈의 실제 HDRP 출력·투과율·표시 LOD·원식 오차를 함께 기록합니다. 성능 측정과 분리합니다.</summary>
    public static class CloudGeometryReview
    {
        [Serializable]
        public sealed class Shot
        {
            public string mode;
            public string image;
            public string transmission;
            public string quality;
            public Vector3 position;
            public Quaternion rotation;
            public int pending;
            public int missing;
            public long bytes;
            public bool finite;
            public int transmissionWidth;
            public int transmissionHeight;
            public bool transmissionAlignedToImage = true;
            public CloudMeshDiagnostic[] meshes;
            public CloudGeometryProbe probe;
        }

        [Serializable]
        public sealed class Report
        {
            public string meaning = "Same-pose actual HDRP frames and physical transmission. Native mask dimensions are recorded; use the Reference transmission red channel and Hybrid alpha. PNGs quantize T to 8 bits. Probes are not depth-tested silhouette error.";
            public bool completed;
            public string failure;
            public int width = 1280;
            public int height = 720;
            public float hour;
            public string runtimeSourceSha256;
            public string imageEncoding = "sRGB PNG from linear HDRP final target; physical transmission stays linear";
            public List<Shot> shots = new List<Shot>();
        }

        public static bool Running { get; private set; }

        public static string Status { get; private set; } = "Idle";

        public static float StudyHour = 12f;

        private static CloudHybridSwitch routing;
        private static CloudTimeOfDayController clock;
        private static Camera camera;
        private static ClouDream.CloudSeaFlight flight;
        private static CloudComparisonPanel panel;
        private static CloudTimeOfDayInput input;
        private static RenderTexture target;
        private static RenderTexture oldTarget;
        private static Vector3 oldPosition;
        private static Quaternion oldRotation;
        private static bool oldCamera, oldFlight, oldPanel, oldInput, oldAuto, oldOverride, oldBackground;
        private static bool oldHybrid;
        private static float oldHour, oldTime, oldScale;
        private static string oldQuality;
        private static CloudComparisonVariant oldVariant;
        private static CloudComparisonView oldView;
        private static int shotIndex;
        private static int warm;
        private static double started;
        private static Report report;
        private static string folder;
        private static readonly string[] originalNames = { "Smooth75", "ScreenLod", "Indirect", "Adaptive2px", "Adaptive1px", "Filtered1px", "FilteredHalfPx", "Reference" };

        private static bool displacementStudy;
        private static Vector4 oldSelection;
        private static readonly string[] studyNames = { "A-Baseline", "B-Adaptive1", "C-Corrected", "D-CorrectedTwoStage", "E-ThicknessLight", "F-ConceptArt", "G-Combined", "Reference" };

        private static string[] names
        {
            get
            {
                if (displacementStudy)
                {
                    return studyNames;
                }
                return originalNames;
            }
        }

        /// <summary>기존 전체 장면 검사를 유지합니다.</summary>
        public static string Begin()
        {
            displacementStudy = false;
            return BeginInternal();
        }

        /// <summary>같은 근거리 포즈에서 대표 구름/운해/전체를 분리해 A/B/C/D와 Reference를 기록합니다.</summary>
        public static string BeginDisplacementStudy()
        {
            displacementStudy = true;
            return BeginInternal();
        }

        /// <summary>Play 복사본과 입력 상태를 보관하고 두 포즈의 8가지 실제 화면 기록을 예약합니다.</summary>
        private static string BeginInternal()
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
            oldSelection = Shader.GetGlobalVector("_CloudReviewSelection");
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
            oldScale = Time.timeScale;
            oldBackground = Application.runInBackground;
            oldQuality = JsonUtility.ToJson(routing.Hybrid.quality);
            oldVariant = routing.variant;
            oldView = routing.view;
            oldHybrid = routing.useHybrid;
            Running = true;
            try
            {
                panel.enabled = false;
                flight.enabled = false;
                input.enabled = false;
                clock.autoAdvance = false;
                float hour = 12f;
                if (displacementStudy)
                {
                    hour = StudyHour;
                }
                clock.SetTime(hour);
                Time.timeScale = 0f;
                Application.runInBackground = true;
                routing.Reference.useSimulationTimeOverride = true;
                routing.Reference.simulationTimeOverride = 0f;
                report = new Report();
                report.hour = clock.TimeOfDay;
                report.runtimeSourceSha256 = CloudHybridTools.RuntimeHash();
                folder = "Screenshots/CloudGeometry/Review-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.CreateDirectory(folder);
                target = new RenderTexture(report.width, report.height, 24, RenderTextureFormat.ARGBHalf);
                target.name = "Geometry review owned target";
                target.Create();
                camera.targetTexture = target;
                camera.enabled = true;
                shotIndex = 0;
                Configure();
                EditorApplication.update += Tick;
                EditorApplication.playModeStateChanged += PlayChanged;
                return folder;
            }
            catch
            {
                Restore();
                throw;
            }
        }

        /// <summary>같은 시드·팔레트·시간·바람에서 계획/분할/필터만 바꿉니다.</summary>
        private static void Configure()
        {
            int mode = shotIndex % names.Length;
            CloudHybridQualityProfile quality = routing.Hybrid.quality;
            quality.SetStabilityPreset(true);
            quality.SetSurfacePreset(3);
            quality.SetOptimizationPreset(true);
            quality.SetSurfaceGraphicsPreset(true);
            quality.SetGeometryPreset(Mathf.Min(mode, 4));
            quality.geometryErrorPixels = 1f;
            if (mode == 3)
            {
                quality.geometryErrorPixels = 2f;
            }
            if (mode == 4)
            {
                quality.curvatureFilteredNormals = false;
            }
            if (mode == 6)
            {
                quality.geometryErrorPixels = 0.5f;
            }
            if (displacementStudy)
            {
                quality.SetDisplacementStudy(Mathf.Min(mode, 3));
                if (mode >= 4)
                {
                    int geometry = 2;
                    if (mode == 6)
                    {
                        geometry = 3;
                    }
                    quality.SetDisplacementStudy(geometry);
                    quality.volumeInspiredSurface = true;
                    quality.conceptArtPalette = mode >= 5;
                }
                Vector4 selection = Vector4.zero;
                if (shotIndex / names.Length == 0)
                {
                    selection = new Vector4(1f, 0f, -1f, 0f);
                }
                if (shotIndex / names.Length == 1)
                {
                    selection.x = 2f;
                }
                Shader.SetGlobalVector("_CloudReviewSelection", selection);
            }
            CloudComparisonView view = CloudComparisonView.Full;
            if (mode == names.Length - 1)
            {
                view = CloudComparisonView.Reference;
            }
            routing.SetComparison(CloudComparisonVariant.HybridA, view);
            Vector3 direction = new Vector3(2940f, 0f, -1700f).normalized;
            float distance = 3400f;
            if (!displacementStudy && shotIndex >= names.Length)
            {
                distance = 10000f;
            }
            Vector3 position = new Vector3(5031f, 6550f, -5390f) - direction * distance;
            if (routing.Reference.worldOrigin != null)
            {
                position -= routing.Reference.worldOrigin.SamplingOffset;
            }
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            warm = 0;
            started = EditorApplication.timeSinceStartup;
        }

        /// <summary>기존 두 포즈와 새 세 가지 분리 검사의 샷 수를 구합니다.</summary>
        private static int TotalShots()
        {
            if (displacementStudy)
            {
                return names.Length * 3;
            }
            return names.Length * 2;
        }

        /// <summary>실제 생성이 안정된 뒤 캡처합니다. 준비 실패를 빈 이미지의 성공으로 기록하지 않습니다.</summary>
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
                int mode = shotIndex % names.Length;
                Status = shotIndex + "/" + TotalShots() + " " + names[mode] + " / " + routing.Hybrid.Status;
                if (warm < 20 || (mode != names.Length - 1 && (routing.Hybrid.Pending > 0 || routing.Hybrid.Missing > 0 || !CountsReady())))
                {
                    if (EditorApplication.timeSinceStartup - started > 120)
                    {
                        throw new InvalidOperationException("Geometry review prewarm timed out: " + Status);
                    }
                    return;
                }
                Capture(mode);
                shotIndex++;
                if (shotIndex == TotalShots())
                {
                    report.completed = true;
                    WriteReport();
                    Status = "Completed: " + folder;
                    Restore();
                    return;
                }
                Configure();
            }
            catch (Exception exception)
            {
                report.failure = exception.ToString();
                WriteReport();
                Status = "Failed: " + exception.Message;
                Restore();
                Debug.LogException(exception);
            }
        }

        /// <summary>런타임 ready와 비동기 진단 수신을 구분합니다. 캡처 도구만 메타데이터 수신을 기다립니다.</summary>
        private static bool CountsReady()
        {
            foreach (CloudMeshDiagnostic mesh in routing.Hybrid.ReadMeshDiagnostics())
            {
                if (!mesh.proxy && !mesh.countsAvailable)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>합성된 색, 실제 투과율, 준비 상태, 원식 투영 표본을 동일 포즈에서 기록합니다.</summary>
        private static void Capture(int mode)
        {
            Shot shot = new Shot();
            string prefix = "Near-";
            if (!displacementStudy && shotIndex >= names.Length)
            {
                prefix = "Wide-";
            }
            if (displacementStudy)
            {
                prefix = "Hero-";
                if (shotIndex / names.Length == 1)
                {
                    prefix = "Ocean-";
                }
                if (shotIndex / names.Length == 2)
                {
                    prefix = "All-";
                }
            }
            shot.mode = prefix + names[mode];
            shot.quality = JsonUtility.ToJson(routing.Hybrid.quality);
            shot.position = camera.transform.position;
            shot.rotation = camera.transform.rotation;
            shot.pending = routing.Hybrid.Pending;
            shot.missing = routing.Hybrid.Missing;
            shot.bytes = routing.Hybrid.Bytes;
            shot.image = shot.mode + ".png";
            shot.transmission = shot.mode + "-T.png";
            CloudDisplayCapture.Save(target, Path.Combine(folder, shot.image));
            RenderTexture transmission = routing.Hybrid.LastOutput;
            if (mode == names.Length - 1)
            {
                transmission = routing.Reference.LastTransmittance;
            }
            SaveTransmission(transmission, mode == names.Length - 1, shot);
            if (mode != names.Length - 1)
            {
                shot.meshes = routing.Hybrid.ReadMeshDiagnostics();
                if (!displacementStudy || shotIndex / names.Length != 1)
                {
                    shot.probe = routing.Hybrid.ProbeGeometry(new Vector3Int(0, -1, 1));
                    if (shot.probe.triangles == 0 || !shot.probe.finiteAndDeterministic)
                    {
                        throw new InvalidOperationException("The isolated hero has no valid settled GPU geometry.");
                    }
                }
            }
            report.shots.Add(shot);
            WriteReport();
        }

        /// <summary>오프라인 검사만 GPU를 기다립니다. mask는 원래 RT 해상도와 물리 투과율을 보존합니다.</summary>
        private static void SaveTransmission(RenderTexture transmission, bool reference, Shot shot)
        {
            if (transmission == null)
            {
                throw new InvalidOperationException("No physical cloud transmission target.");
            }
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(transmission, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Transmission readback failed.");
            }
            var data = request.GetData<Color>();
            shot.transmissionWidth = transmission.width;
            shot.transmissionHeight = transmission.height;
            shot.finite = true;
            Color[] pixels = new Color[transmission.width * transmission.height];
            for (int index = 0; index < pixels.Length; index++)
            {
                float value = data[index].a;
                if (reference)
                {
                    // D3D12의 Reference compute 출력은 최종 HDRP 이미지와 Y 방향이 반대입니다.
                    // 실제 화면/Hybrid mask와 대조한 좌표 변환만 적용하고 정합 최적화는 하지 않습니다.
                    int y = index / transmission.width;
                    int x = index % transmission.width;
                    value = data[(transmission.height - 1 - y) * transmission.width + x].r;
                }
                shot.finite &= !float.IsNaN(value) && !float.IsInfinity(value);
                pixels[index] = new Color(value, value, value, 1f);
            }
            Texture2D mask = new Texture2D(transmission.width, transmission.height, TextureFormat.RGB24, false, true);
            try
            {
                mask.SetPixels(pixels);
                mask.Apply();
                File.WriteAllBytes(Path.Combine(folder, shot.transmission), mask.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mask);
            }
        }

        /// <summary>완료 전 결과도 미완료 상태와 함께 기록합니다.</summary>
        private static void WriteReport()
        {
            File.WriteAllText(Path.Combine(folder, "Report.json"), JsonUtility.ToJson(report, true));
            string directory = "Docs/Validation/CloudGeometry";
            if (displacementStudy)
            {
                directory = "Docs/Validation/CloudDisplacement";
            }
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "Review.json"), JsonUtility.ToJson(report, true));
        }

        /// <summary>사용자 Play 종료도 같은 복원 경로를 거칩니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                report.failure = "Cancelled by Play exit";
                WriteReport();
                Restore();
            }
        }

        /// <summary>입력·시간·카메라·품질 복사본을 복원하고 이 도구가 소유한 RT만 해제합니다.</summary>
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
