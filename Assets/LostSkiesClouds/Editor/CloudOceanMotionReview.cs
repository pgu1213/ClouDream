using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>운해 위의 느린 병진 이동을 30Hz로 기록하고 시간·바람·메시 갱신을 독립적으로 분리합니다.</summary>
    public static class CloudOceanMotionReview
    {
        [Serializable]
        public sealed class MeshState
        {
            public Vector3Int cell;
            public int displayed;
            public int planned;
            public int requested;
            public bool proxy;
            public int adoptedTarget;
            public int version;
            public bool transitioning;
            public int transitionTarget;
            public float fineWeight;
        }

        [Serializable]
        public sealed class Frame
        {
            public int index;
            public int engineFrame;
            public float seconds;
            public Vector3 position;
            public int missing;
            public int pending;
            public int builds;
            public int volumeObjects;
            public int gridChanges;
            public int orderInversions;
            public int discardedJobs;
            public int emergencyReleases;
            public long bytes;
            public int anchors;
            public int nearbyMatches;
            public float heightDifferenceP95;
            public float worldDifferenceP95;
            public float matchedLightMean;
            public float matchedLightP95;
            public float allLightMean;
            public float screenLightMean;
            public List<MeshState> meshes = new List<MeshState>();
        }

        [Serializable]
        public sealed class Case
        {
            public string name;
            public string quality;
            public bool completed;
            public int warmFrames;
            public bool warmReady;
            public float projectionErrorPixels;
            public bool flipped;
            public List<Frame> frames = new List<Frame>();
        }

        [Serializable]
        public sealed class Report
        {
            public string meaning = "Slow ocean translation. Fixed 30Hz sample time; offline capture wall time is not performance evidence. All cases keep the same camera path and frozen input except their named intervention. Height/depth changes include real parallax and disocclusion; they are not an automatic artifact verdict. SurfaceOnly also locks mesh generation in the existing renderer, so that case explicitly names both interventions.";
            public string runtimeSourceSha256;
            public bool completed;
            public string failure;
            public int renderWidth = 1920;
            public int renderHeight = 1080;
            public int storedWidth = 960;
            public int storedHeight = 540;
            public int fps = 30;
            public int framesPerCase = 181;
            public float metresPerSecond = 182f;
            public float initialHour = 18.4f;
            public float initialSimulation = 90f;
            public bool worldDiagnostics;
            public bool stabilityFixes;
            public string motionPattern;
            public Vector3 startPosition;
            public Vector3 startRotation;
            public List<Case> cases = new List<Case>();
        }

        private static readonly string[] Names = { "Moving-Frozen", "Moving-SurfaceLocked", "Moving-Fixed16", "Static-Frozen", "Static-SunOnly", "Static-WindOnly", "Moving-SunWind" };

        public static bool Running { get; private set; }
        public static string Status { get; private set; } = "Idle";
        public static string Folder { get; private set; }

        public static bool CaptureWorld;

        public static bool UseStabilityFixes = true;

        public static bool UseMaterialStudy;

        public static int[] SelectedModes = { 0, 1, 2, 3, 4, 5, 6 };

        public static int DurationFrames = 181;

        public static bool SaveImages = true;

        public static bool OscillatingPath;

        public static Vector3 StartPosition = new Vector3(0f, 8754f, -3200f);

        public static Vector3 StartRotation = new Vector3(10f, 15f, 0f);

        private static CloudHybridSwitch routing;
        private static CloudTimeOfDayController clock;
        private static CloudComparisonPanel panel;
        private static CloudTimeOfDayInput input;
        private static ClouDream.CloudSeaFlight flight;
        private static Camera camera;
        private static RenderTexture target;
        private static RenderTexture display;
        private static RenderTexture analysis;
        private static Texture2D reader;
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
        private static bool oldDiagnostics;
        private static float oldHour;
        private static float oldTime;
        private static float oldScale;
        private static string oldQuality;
        private static bool oldStreamingOverride;
        private static double oldStreamingTime;
        private static CloudComparisonVariant oldVariant;
        private static CloudComparisonView oldView;
        private static Vector4 oldSelection;
        private static Report report;
        private static Case current;
        private static int mode;
        private static int selectedMode;
        private static int frame;
        private static int warm;
        private static int lastEngineFrame = -1;
        private static Color[] previousWorld;
        private static Color[] previousLight;
        private static Dictionary<Vector3Int, int> previousGrids;
        private static List<Vector3Int> previousOrder;

        /// <summary>Play 상태를 보관하고 운해만 그리는 독립 비교를 시작합니다。</summary>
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
            oldStreamingOverride = routing.Hybrid.quality.useStreamingTimeOverride;
            oldStreamingTime = routing.Hybrid.quality.streamingTimeOverride;
            oldVariant = routing.variant;
            oldView = routing.view;
            oldHybrid = routing.useHybrid;
            oldDiagnostics = routing.Hybrid.captureDiagnostics;
            oldSelection = Shader.GetGlobalVector("_CloudReviewSelection");
            Running = true;
            try
            {
                panel.enabled = false;
                flight.enabled = false;
                input.enabled = false;
                camera.enabled = false;
                clock.autoAdvance = false;
                routing.Reference.useSimulationTimeOverride = true;
                routing.Hybrid.captureDiagnostics = CaptureWorld;
                Application.runInBackground = true;
                Time.timeScale = 0f;
                Shader.SetGlobalVector("_CloudReviewSelection", new Vector4(2f, 0f, 0f, 0f));
                report = new Report();
                report.runtimeSourceSha256 = CloudHybridTools.RuntimeHash();
                report.worldDiagnostics = CaptureWorld;
                report.stabilityFixes = UseStabilityFixes;
                report.framesPerCase = DurationFrames;
                report.motionPattern = "Forward";
                if (OscillatingPath)
                {
                    report.motionPattern = "Eight-second smooth forward/back cycles";
                }
                report.startPosition = StartPosition;
                report.startRotation = StartRotation;
                Folder = "Screenshots/CloudOceanMotion/" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.CreateDirectory(Folder);
                target = CreateTarget(1920, 1080, RenderTextureFormat.ARGBHalf, 24);
                display = CreateTarget(960, 540, RenderTextureFormat.ARGBHalf, 0);
                analysis = CreateTarget(480, 270, RenderTextureFormat.ARGBFloat, 0);
                reader = new Texture2D(480, 270, TextureFormat.RGBAFloat, false, true);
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

        /// <summary>선형 HDRP 타깃을 만들며 저장 PNG만 별도로 sRGB 인코딩합니다.</summary>
        private static RenderTexture CreateTarget(int width, int height, RenderTextureFormat format, int depth)
        {
            RenderTexture result = new RenderTexture(width, height, depth, format, RenderTextureReadWrite.Linear);
            result.Create();
            return result;
        }

        /// <summary>모든 비교는 같은 A 기준선에서 시작하고 해당 원인만 변경합니다.</summary>
        private static void Configure()
        {
            CloudHybridQualityProfile quality = routing.Hybrid.quality;
            JsonUtility.FromJsonOverwrite(oldQuality, quality);
            quality.SetStabilityPreset(true);
            quality.SetSurfacePreset(3);
            quality.SetOptimizationPreset(true);
            quality.SetSurfaceGraphicsPreset(true);
            quality.SetDisplacementStudy(0);
            if (UseMaterialStudy)
            {
                quality.SetDisplacementStudy(3);
                quality.volumeInspiredSurface = true;
                quality.conceptArtPalette = true;
            }
            quality.stableMeshStreaming = UseStabilityFixes;
            quality.oceanLodMorph = UseStabilityFixes;
            quality.useStreamingTimeOverride = true;
            quality.streamingTimeOverride = 0;
            quality.ownSkyBackground = true;
            selectedMode = SelectedModes[mode];
            if (selectedMode == 2)
            {
                quality.screenSpaceLod = false;
                quality.nearGrid = 16;
                quality.middleGrid = 16;
                quality.farGrid = 16;
            }
            routing.Hybrid.ReleaseRenderer();
            routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.Full);
            current = new Case();
            current.name = Names[selectedMode];
            current.quality = JsonUtility.ToJson(quality);
            report.cases.Add(current);
            Directory.CreateDirectory(Path.Combine(Folder, current.name));
            frame = 0;
            warm = 0;
            previousWorld = null;
            previousLight = null;
            previousGrids = null;
            previousOrder = null;
            Pose(0f);
        }

        /// <summary>182m/s 전진과 약 5.7m/s 상승을 사용합니다. 원본 영상의 정확한 입력 복원이라고 주장하지 않습니다.</summary>
        private static void Pose(float seconds)
        {
            float travel = seconds;
            if (OscillatingPath)
            {
                travel = Mathf.Sin(seconds * Mathf.PI / 4f) * 4f / Mathf.PI;
            }
            if (selectedMode >= 3 && selectedMode <= 5)
            {
                travel = 0f;
            }
            Vector3 direction = Quaternion.Euler(0f, 15f, 0f) * Vector3.forward;
            Vector3 position = report.startPosition + direction * (travel * 182f) + Vector3.up * (travel * 5.7f);
            if (routing.Reference.worldOrigin != null)
            {
                position -= routing.Reference.worldOrigin.SamplingOffset;
            }
            camera.transform.SetPositionAndRotation(position, Quaternion.Euler(report.startRotation));
            float hour = 18.4f;
            float simulation = 90f;
            if (selectedMode == 4 || selectedMode == 6)
            {
                hour += seconds * 0.05f;
            }
            if (selectedMode == 5 || selectedMode == 6)
            {
                simulation += seconds;
            }
            clock.SetTime(hour);
            routing.Reference.simulationTimeOverride = simulation;
        }

        /// <summary>고정 1/30초 포즈를 모두 렌더합니다. 이동 중 준비를 기다려 팝을 숨기지 않습니다.</summary>
        private static void Tick()
        {
            if (!Running)
            {
                return;
            }
            if (lastEngineFrame == Time.frameCount)
            {
                return;
            }
            lastEngineFrame = Time.frameCount;
            try
            {
                if (warm < 1800)
                {
                    Pose(0f);
                    routing.Hybrid.quality.streamingTimeOverride = warm / 30.0;
                    camera.Render();
                    warm++;
                    current.warmFrames = warm;
                    Status = current.name + " warm " + warm + " / " + routing.Hybrid.Status;
                    current.warmReady = warm >= 60 && routing.Hybrid.Pending == 0
                        && routing.Hybrid.Missing == 0 && routing.Hybrid.ResidencyMissing == 0;
                    if (!current.warmReady)
                    {
                        return;
                    }
                    warm = 1800;
                }
                if (frame == 0)
                {
                    if (selectedMode == 1)
                    {
                        routing.SetComparison(CloudComparisonVariant.HybridA, CloudComparisonView.SurfaceOnly);
                    }
                }
                float seconds = frame / 30f;
                routing.Hybrid.quality.streamingTimeOverride = current.warmFrames / 30.0 + seconds;
                Pose(seconds);
                camera.Render();
                Status = current.name + " " + (frame + 1) + "/" + DurationFrames;
                Capture(seconds);
                frame++;
                if (frame == DurationFrames)
                {
                    current.completed = true;
                    Write();
                    mode++;
                    if (mode == SelectedModes.Length)
                    {
                        report.completed = true;
                        Write();
                        Status = "Completed: " + Folder;
                        Restore();
                        return;
                    }
                    Configure();
                }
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

        /// <summary>GPU 좌표는 최근접 표본으로 축소해 깊이와 좌표를 평활화하지 않습니다.</summary>
        private static Color[] Read(RenderTexture source)
        {
            FilterMode previous = source.filterMode;
            RenderTexture active = RenderTexture.active;
            try
            {
                source.filterMode = FilterMode.Point;
                Graphics.Blit(source, analysis);
                RenderTexture.active = analysis;
                reader.ReadPixels(new Rect(0, 0, 480, 270), 0, 0, false);
                reader.Apply();
                return reader.GetPixels();
            }
            finally
            {
                source.filterMode = previous;
                RenderTexture.active = active;
            }
        }

        /// <summary>실제 표시 순서·LOD와 운해 표면 재투영을 함께 기록합니다.</summary>
        private static void Capture(float seconds)
        {
            Frame sample = new Frame();
            sample.index = frame;
            sample.engineFrame = Time.frameCount;
            sample.seconds = seconds;
            sample.position = camera.transform.position;
            sample.missing = routing.Hybrid.Missing;
            sample.pending = routing.Hybrid.Pending;
            sample.builds = routing.Hybrid.Builds;
            sample.volumeObjects = routing.Hybrid.VolumeObjects;
            sample.bytes = routing.Hybrid.Bytes;
            Dictionary<Vector3Int, int> grids = new Dictionary<Vector3Int, int>();
            List<Vector3Int> order = new List<Vector3Int>();
            foreach (CloudMeshDiagnostic mesh in routing.Hybrid.ReadMeshDiagnostics())
            {
                if (mesh.cell.z != 0)
                {
                    continue;
                }
                MeshState state = new MeshState();
                state.cell = mesh.cell;
                state.displayed = mesh.displayedGrid;
                state.adoptedTarget = mesh.adoptedTargetGrid;
                state.version = mesh.presentationVersion;
                state.transitioning = mesh.oceanTransition;
                state.transitionTarget = mesh.transitionTargetGrid;
                state.fineWeight = mesh.oceanFineWeight;
                sample.discardedJobs = mesh.discardedJobs;
                sample.emergencyReleases = mesh.emergencyTransitionReleases;
                state.planned = mesh.plannedGrid;
                state.requested = mesh.requestedGrid;
                state.proxy = mesh.proxy;
                sample.meshes.Add(state);
                grids[mesh.cell] = mesh.displayedGrid;
                order.Add(mesh.cell);
                if (previousGrids != null && previousGrids.TryGetValue(mesh.cell, out int oldGrid) && oldGrid != mesh.displayedGrid)
                {
                    sample.gridChanges++;
                }
            }
            if (previousOrder != null)
            {
                for (int first = 0; first < order.Count; first++)
                {
                    int oldFirst = previousOrder.IndexOf(order[first]);
                    for (int second = first + 1; second < order.Count; second++)
                    {
                        int oldSecond = previousOrder.IndexOf(order[second]);
                        if (oldFirst >= 0 && oldSecond >= 0 && oldFirst > oldSecond)
                        {
                            sample.orderInversions++;
                        }
                    }
                }
            }
            Color[] light = Read(routing.Hybrid.LastOutput);
            Color[] world = null;
            if (report.worldDiagnostics)
            {
                world = Read(routing.Hybrid.LastSurfaceWorld);
                if (previousWorld == null)
                {
                    Calibrate(world);
                }
                else
                {
                    Compare(world, light, sample);
                }
            }
            if (previousLight != null)
            {
                double difference = 0;
                for (int index = 0; index < 480 * 175; index++)
                {
                    difference += Math.Abs(previousLight[index].r - light[index].r)
                        + Math.Abs(previousLight[index].g - light[index].g)
                        + Math.Abs(previousLight[index].b - light[index].b);
                }
                sample.screenLightMean = (float)(difference / (480 * 175 * 3));
            }
            previousWorld = world;
            previousLight = light;
            previousGrids = grids;
            previousOrder = order;
            if (SaveImages)
            {
                Graphics.Blit(target, display);
                CloudDisplayCapture.Save(display, Path.Combine(Folder, current.name, frame.ToString("D4") + ".png"));
            }
            current.frames.Add(sample);
            if (frame % 30 == 0)
            {
                Write();
            }
        }

        /// <summary>읽은 GPU 좌표와 현재 카메라의 Y 방향 및 투영 오차를 확인합니다.</summary>
        private static void Calibrate(Color[] world)
        {
            double normal = 0;
            double flipped = 0;
            int count = 0;
            for (int index = 0; index < world.Length; index += 127)
            {
                if (world[index].a <= 1f)
                {
                    continue;
                }
                Vector3 uv = Project(world[index]);
                float x = (index % 480 + 0.5f) / 480;
                float y = (index / 480 + 0.5f) / 270;
                normal += Mathf.Abs(uv.x - x) * 480 + Mathf.Abs(uv.y - y) * 270;
                flipped += Mathf.Abs(uv.x - x) * 480 + Mathf.Abs(1 - uv.y - y) * 270;
                count++;
            }
            current.flipped = flipped < normal;
            current.projectionErrorPixels = (float)(Math.Min(normal, flipped) / Math.Max(1, count));
        }

        /// <summary>큰 좌표 차이를 제거하지 않고 따로 기록하여 기존 검사가 숨기던 표면 교체도 드러냅니다.</summary>
        private static void Compare(Color[] world, Color[] light, Frame sample)
        {
            List<float> heights = new List<float>();
            List<float> distances = new List<float>();
            List<float> changes = new List<float>();
            double allLight = 0;
            double matchedLight = 0;
            for (int index = 0; index < previousWorld.Length; index += 7)
            {
                if (index / 480 > 270 * 0.65f || previousWorld[index].a <= 1f)
                {
                    continue;
                }
                Color point = previousWorld[index];
                Vector3 uv = Project(point);
                if (current.flipped)
                {
                    uv.y = 1 - uv.y;
                }
                if (uv.z <= 0 || uv.x < 0 || uv.x >= 1 || uv.y < 0 || uv.y >= 1)
                {
                    continue;
                }
                int pixel = Mathf.FloorToInt(uv.y * 270) * 480 + Mathf.FloorToInt(uv.x * 480);
                Color actual = world[pixel];
                if (actual.a <= 1f)
                {
                    continue;
                }
                float distance = Vector3.Distance(new Vector3(point.r, point.g, point.b), new Vector3(actual.r, actual.g, actual.b));
                heights.Add(Mathf.Abs(point.g - actual.g));
                distances.Add(distance);
                float first = previousLight[index].r * 0.2126f + previousLight[index].g * 0.7152f + previousLight[index].b * 0.0722f;
                float second = light[pixel].r * 0.2126f + light[pixel].g * 0.7152f + light[pixel].b * 0.0722f;
                float change = Mathf.Abs(first - second) / Mathf.Max(0.05f, Mathf.Max(first, second));
                allLight += change;
                sample.anchors++;
                float tolerance = Mathf.Max(20f, uv.z * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 2f / 270);
                if (distance <= tolerance)
                {
                    sample.nearbyMatches++;
                    matchedLight += change;
                    changes.Add(change);
                }
            }
            sample.heightDifferenceP95 = Percentile(heights);
            sample.worldDifferenceP95 = Percentile(distances);
            sample.matchedLightMean = (float)(matchedLight / Math.Max(1, sample.nearbyMatches));
            sample.allLightMean = (float)(allLight / Math.Max(1, sample.anchors));
            sample.matchedLightP95 = Percentile(changes);
        }

        /// <summary>GPU 절대 좌표를 현재 카메라에 재투영합니다.</summary>
        private static Vector3 Project(Color point)
        {
            Vector3 position = new Vector3(point.r, point.g, point.b);
            if (routing.Reference.worldOrigin != null)
            {
                position -= routing.Reference.worldOrigin.SamplingOffset;
            }
            return camera.WorldToViewportPoint(position);
        }

        /// <summary>빈 측정은 -1로 두어 차이가 없는 결과 0과 구분합니다.</summary>
        private static float Percentile(List<float> values)
        {
            if (values.Count == 0)
            {
                return -1;
            }
            values.Sort();
            return values[Mathf.Min(values.Count - 1, Mathf.CeilToInt(values.Count * 0.95f) - 1)];
        }

        /// <summary>중간 중단도 미완료 기록으로 남깁니다.</summary>
        private static void Write()
        {
            File.WriteAllText(Path.Combine(Folder, "Report.json"), JsonUtility.ToJson(report, true));
        }

        /// <summary>Play 중단 시 진단을 취소하고 소유한 상태를 복원합니다.</summary>
        private static void PlayChanged(PlayModeStateChange state)
        {
            if (Running && state == PlayModeStateChange.ExitingPlayMode)
            {
                report.failure = "Cancelled by Play exit";
                Write();
                Restore();
            }
        }

        /// <summary>성공·예외·중단에서 동일하게 입력·품질·카메라와 임시 GPU 자원을 복원합니다.</summary>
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
            routing.Hybrid.quality.useStreamingTimeOverride = oldStreamingOverride;
            routing.Hybrid.quality.streamingTimeOverride = oldStreamingTime;
            routing.Hybrid.captureDiagnostics = oldDiagnostics;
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
            foreach (RenderTexture texture in new RenderTexture[] { target, display, analysis })
            {
                if (texture != null)
                {
                    if (RenderTexture.active == texture)
                    {
                        RenderTexture.active = null;
                    }
                    texture.Release();
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            if (reader != null)
            {
                UnityEngine.Object.DestroyImmediate(reader);
            }
        }
    }
}
