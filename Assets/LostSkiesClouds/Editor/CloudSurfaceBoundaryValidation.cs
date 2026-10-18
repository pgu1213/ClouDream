using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>실제 메시 hit를 기준으로 같은 경계를 10m 간격으로 진입·탈출합니다. 반대편 탈출 검사의 대체는 아닙니다.</summary>
    public static class CloudSurfaceBoundaryValidation
    {
        [Serializable]
        public sealed class Sample
        {
            public int frame;
            public float offset;
            public bool returning;
            public bool actual;
            public int missing;
            public int pending;
            public float centerTransmission;
            public float upperTransmission;
            public float probeLuminance;
            public bool probeFinite = true;
        }

        [Serializable]
        public sealed class Result
        {
            public string mode;
            public string quality;
            public bool completed;
            public bool probeFinite = true;
            public bool insideOpaque;
            public float samePoseProbeDifference;
            public float outsideSurfaceDifference;
            public float insideSurfaceDifference;
            public float fullVsFrozenVolumeDifference;
            public int maximumMissing;
            public int maximumPending;
            public List<Sample> frames = new List<Sample>();
        }

        [Serializable]
        public sealed class Report
        {
            public string createdUtc;
            public string meaning = "Actual camera boundary round trip, same edge. 5 x 3x3 L/T probes and PNG frames. Probe/opacity tests do not establish visual acceptance or opposite-side exit quality.";
            public Vector3 surfaceAnchor;
            public Vector3 direction;
            public bool completed;
            public string failure;
            public List<Result> results = new List<Result>();
        }

        public static bool Running { get; private set; }

        public static string Status { get; private set; } = "Idle";

        public static string OutputDirectory = "Docs/Validation/CloudSurface";

        private static CloudHybridSwitch routing;
        private static Camera camera;
        private static CloudTimeOfDayController clock;
        private static CloudSeaFlight flight;
        private static CloudComparisonPanel panel;
        private static CloudTimeOfDayInput input;
        private static Vector3 oldPosition;
        private static Quaternion oldRotation;
        private static RenderTexture oldTarget;
        private static bool oldFlight, oldPanel, oldInput, oldAuto, oldOverride, oldCamera, oldHybrid;
        private static float oldScale, oldSimulation;
        private static CloudComparisonVariant oldVariant;
        private static CloudComparisonView oldView;
        private static string oldQuality;
        private static RenderTexture target;
        private static Texture2D probe;
        private static Texture2D image;
        private static Report report;
        private static string folder;
        private static int stage;
        private static int frame;
        private static int warm;
        private static double warmStarted;
        private static bool anchored;
        private static Result result;
        private static readonly Color[][] outbound = new Color[61][];

        /// <summary>Play 복사본과 카메라 상태를 보존하고 실제 표면을 찾는 준비 단계를 시작합니다.</summary>
        public static string Begin()
        {
            if (!Application.isPlaying || Running)
            {
                throw new InvalidOperationException("An idle Play session is required.");
            }
            routing = UnityEngine.Object.FindAnyObjectByType<CloudHybridSwitch>();
            routing.Connect();
            camera = Camera.main;
            clock = routing.GetComponent<CloudTimeOfDayController>();
            flight = camera.GetComponent<CloudSeaFlight>();
            panel = routing.GetComponent<CloudComparisonPanel>();
            input = routing.GetComponent<CloudTimeOfDayInput>();
            oldPosition = camera.transform.position;
            oldRotation = camera.transform.rotation;
            oldTarget = camera.targetTexture;
            oldCamera = camera.enabled;
            oldAuto = clock.autoAdvance;
            oldScale = Time.timeScale;
            oldOverride = routing.Reference.useSimulationTimeOverride;
            oldSimulation = routing.Reference.simulationTimeOverride;
            oldVariant = routing.variant;
            oldView = routing.view;
            oldHybrid = routing.useHybrid;
            oldQuality = JsonUtility.ToJson(routing.Hybrid.quality);
            oldFlight = flight.enabled;
            oldPanel = panel.enabled;
            oldInput = input.enabled;
            Running = true;
            try
            {
                panel.enabled = false;
                flight.enabled = false;
                input.enabled = false;
                clock.autoAdvance = false;
                routing.Reference.simulationTimeOverride = routing.Reference.GetSimulationTime();
                routing.Reference.useSimulationTimeOverride = true;
                Time.timeScale = 0f;
                target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGBHalf);
                target.Create();
                camera.targetTexture = target;
                camera.enabled = true;
                probe = new Texture2D(3, 3, TextureFormat.RGBAFloat, false, true);
                image = new Texture2D(1280, 720, TextureFormat.RGBA32, false, true);
                report = new Report();
                report.createdUtc = DateTime.UtcNow.ToString("O");
                report.direction = new Vector3(1f, 0.015f, 0.95f).normalized;
                folder = "Screenshots/CloudSurface-Boundary/" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.CreateDirectory(folder);
                stage = 0;
                frame = 0;
                anchored = false;
                warm = 0;
                warmStarted = EditorApplication.timeSinceStartup;
                routing.Hybrid.quality.SetSurfacePreset(0);
                routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.Full);
                routing.Hybrid.captureDiagnostics = true;
                Vector3 origin = Origin();
                camera.transform.SetPositionAndRotation(new Vector3(5031f, 6550f, -5390f) - report.direction * 6500f - origin,
                    Quaternion.LookRotation(report.direction));
                EditorApplication.update += Tick;
                EditorApplication.playModeStateChanged += PlayChanged;
                return "Queued boundary round trip";
            }
            catch
            {
                Restore();
                throw;
            }
        }

        /// <summary>명시적 원점 이동 이후에도 기록 경로의 절대 구름 좌표를 유지합니다.</summary>
        private static Vector3 Origin()
        {
            if (routing.Reference.worldOrigin != null)
            {
                return routing.Reference.worldOrigin.SamplingOffset;
            }
            return Vector3.zero;
        }

        /// <summary>프레임을 나누어 GPU 생성 완료를 기다리고 각 위치의 실제 합성 결과를 읽습니다.</summary>
        private static void Tick()
        {
            if (!Running)
            {
                return;
            }
            try
            {
                camera.Render();
                if (warm >= 0)
                {
                    warm++;
                    if (!routing.Hybrid.actual || warm < 16 || routing.Hybrid.Missing > 0 || routing.Hybrid.Pending > 0)
                    {
                        if (EditorApplication.timeSinceStartup - warmStarted > 60)
                        {
                            throw new InvalidOperationException("Boundary prewarm timed out: " + routing.Hybrid.Status);
                        }
                        return;
                    }
                    if (!anchored)
                    {
                        Color point = ReadProbe(routing.Hybrid.LastSurfaceWorld, 0.5f, 0.5f)[4];
                        if (point.a <= 1f)
                        {
                            throw new InvalidOperationException("Hero ray did not hit a rendered surface.");
                        }
                        report.surfaceAnchor = new Vector3(point.r, point.g, point.b);
                        anchored = true;
                        routing.Hybrid.captureDiagnostics = false;
                        StartStage();
                        return;
                    }
                    warm = -1;
                }
                Capture();
                frame++;
                if (frame >= 122)
                {
                    result.completed = true;
                    report.results.Add(result);
                    stage++;
                    WriteReport();
                    if (stage >= 3)
                    {
                        report.completed = true;
                        WriteReport();
                        Status = "Completed: " + folder;
                        Restore();
                        return;
                    }
                    StartStage();
                    return;
                }
                ApplyPose();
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

        /// <summary>같은 표면 기준으로 기존/해상도 증가/표면 유지의 세 표시 방식을 시작합니다.</summary>
        private static void StartStage()
        {
            int[] presets = { 0, 1, 3 };
            string[] names = { "Legacy50", "Resolution75", "Exterior75" };
            routing.Hybrid.quality.SetStabilityPreset(true);
            routing.Hybrid.quality.SetSurfacePreset(presets[stage]);
            result = new Result();
            result.mode = names[stage];
            result.quality = JsonUtility.ToJson(routing.Hybrid.quality);
            Directory.CreateDirectory(folder + "/" + result.mode);
            frame = 0;
            warm = 0;
            warmStarted = EditorApplication.timeSinceStartup;
            ApplyPose();
        }

        /// <summary>카메라 방향은 고정하고 같은 경계의 앞뒤 300m를 10m 간격으로 왕복합니다.</summary>
        private static void ApplyPose()
        {
            int pose = frame;
            if (frame >= 61)
            {
                pose = 121 - frame;
            }
            float offset = -300f + pose * 10f;
            camera.transform.SetPositionAndRotation(report.surfaceAnchor + report.direction * offset - Origin(),
                Quaternion.LookRotation(report.direction));
            Status = result.mode + " " + frame + "/122 / " + offset.ToString("0") + "m";
        }

        /// <summary>프로브는 제한된 범위의 수치 검사이고 전체 PNG는 사람이 구멍·명암·전환을 검토할 자료입니다.</summary>
        private static void Capture()
        {
            Color[] colors = new Color[45];
            Vector2[] positions = { new Vector2(0.5f, 0.5f), new Vector2(0.1f, 0.9f),
                new Vector2(0.9f, 0.9f), new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.1f) };
            for (int index = 0; index < positions.Length; index++)
            {
                Color[] values = ReadProbe(routing.Hybrid.LastOutput, positions[index].x, positions[index].y);
                Array.Copy(values, 0, colors, index * 9, 9);
            }
            if (frame == 0 || frame == 60)
            {
                // 같은 포즈/같은 캐시에서 표면과 국소 볼륨을 비교해 스트리밍·재투영 오차를 제거합니다.
                routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.SurfaceOnly);
                camera.Render();
                float difference = ProbeDifference(colors, positions);
                if (frame == 0)
                {
                    result.outsideSurfaceDifference = difference;
                }
                else
                {
                    result.insideSurfaceDifference = difference;
                }
                routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.SurfaceAndVolume);
                camera.Render();
                result.fullVsFrozenVolumeDifference = Mathf.Max(result.fullVsFrozenVolumeDifference, ProbeDifference(colors, positions));
                routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.Full);
            }
            Sample sample = new Sample();
            sample.frame = frame;
            sample.offset = Vector3.Dot(camera.transform.position + Origin() - report.surfaceAnchor, report.direction);
            sample.returning = frame >= 61;
            sample.actual = routing.Hybrid.actual;
            sample.missing = routing.Hybrid.Missing;
            sample.pending = routing.Hybrid.Pending;
            foreach (Color value in colors)
            {
                sample.probeFinite &= !float.IsNaN(value.r) && !float.IsInfinity(value.r)
                    && !float.IsNaN(value.g) && !float.IsInfinity(value.g)
                    && !float.IsNaN(value.b) && !float.IsInfinity(value.b)
                    && value.a >= 0f && value.a <= 1.0001f;
                sample.probeLuminance += (value.r * 0.2126f + value.g * 0.7152f + value.b * 0.0722f) / colors.Length;
            }
            sample.centerTransmission = colors[4].a;
            sample.upperTransmission = Mathf.Max(colors[13].a, colors[22].a);
            result.probeFinite &= sample.probeFinite;
            result.maximumMissing = Mathf.Max(result.maximumMissing, sample.missing);
            result.maximumPending = Mathf.Max(result.maximumPending, sample.pending);
            result.frames.Add(sample);
            if (frame < 61)
            {
                outbound[frame] = colors;
            }
            else
            {
                Color[] first = outbound[121 - frame];
                for (int index = 0; index < colors.Length; index++)
                {
                    Color difference = colors[index] - first[index];
                    result.samePoseProbeDifference = Mathf.Max(result.samePoseProbeDifference,
                        Mathf.Max(Mathf.Abs(difference.r), Mathf.Max(Mathf.Abs(difference.g), Mathf.Abs(difference.b))));
                }
            }
            if (frame == 60)
            {
                result.insideOpaque = sample.centerTransmission < 0.02f && sample.upperTransmission < 0.02f;
            }
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                image.Apply();
                Color32[] display = image.GetPixels32();
                for (int index = 0; index < display.Length; index++)
                {
                    display[index].a = 255;
                }
                image.SetPixels32(display);
                image.Apply();
                File.WriteAllBytes(folder + "/" + result.mode + "/" + frame.ToString("D4") + ".png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        /// <summary>동일 포즈의 원시 L/T 프로브를 비교합니다. alpha도 포함해 불투명도 교체를 숨기지 않습니다.</summary>
        private static float ProbeDifference(Color[] reference, Vector2[] positions)
        {
            float difference = 0f;
            for (int index = 0; index < positions.Length; index++)
            {
                Color[] values = ReadProbe(routing.Hybrid.LastOutput, positions[index].x, positions[index].y);
                for (int sample = 0; sample < values.Length; sample++)
                {
                    Color delta = values[sample] - reference[index * 9 + sample];
                    difference = Mathf.Max(difference, Mathf.Max(Mathf.Abs(delta.r), Mathf.Abs(delta.g)));
                    difference = Mathf.Max(difference, Mathf.Max(Mathf.Abs(delta.b), Mathf.Abs(delta.a)));
                }
            }
            return difference;
        }

        /// <summary>실제 L/T의 3×3 영역만 동기 읽습니다. 정상 렌더 경로에서는 호출하지 않습니다.</summary>
        private static Color[] ReadProbe(RenderTexture source, float u, float v)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = source;
                probe.ReadPixels(new Rect(Mathf.RoundToInt(u * source.width) - 1, Mathf.RoundToInt(v * source.height) - 1, 3, 3), 0, 0, false);
                probe.Apply();
                return probe.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        /// <summary>진행 결과와 실패를 같은 파일에 기록하여 부분 캡처를 완료로 오인하지 않게 합니다.</summary>
        private static void WriteReport()
        {
            Directory.CreateDirectory(OutputDirectory);
            File.WriteAllText(Path.Combine(OutputDirectory, "Boundary.json"), JsonUtility.ToJson(report, true));
        }

        /// <summary>Play 종료 전에 소유한 복사본을 복구합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode && Running)
            {
                report.failure = "Cancelled by Play exit";
                WriteReport();
                Restore();
            }
        }

        /// <summary>종료·실패·중단 모두 원본 에셋에 값을 쓰지 않고 카메라·입력·시간과 GPU 자원을 복원합니다.</summary>
        private static void Restore()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= PlayChanged;
            if (!Running)
            {
                return;
            }
            Running = false;
            routing.Hybrid.captureDiagnostics = false;
            if (Application.isPlaying && !AssetDatabase.Contains(routing.Hybrid.quality))
            {
                JsonUtility.FromJsonOverwrite(oldQuality, routing.Hybrid.quality);
            }
            routing.SetComparison(oldVariant, oldView);
            routing.SetHybrid(oldHybrid);
            clock.autoAdvance = oldAuto;
            routing.Reference.useSimulationTimeOverride = oldOverride;
            routing.Reference.simulationTimeOverride = oldSimulation;
            Time.timeScale = oldScale;
            camera.targetTexture = oldTarget;
            camera.enabled = oldCamera;
            camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
            panel.enabled = oldPanel;
            flight.enabled = oldFlight;
            input.enabled = oldInput;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(probe);
            UnityEngine.Object.DestroyImmediate(image);
            routing.Hybrid.ReleaseRenderer();
        }
    }
}
