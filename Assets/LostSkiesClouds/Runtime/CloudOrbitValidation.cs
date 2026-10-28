using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>실제 A/B 렌더를 고정 환경에서 기록하고 표면 재투영으로 명암·가림 변화를 분리합니다.</summary>
    [RequireComponent(typeof(CloudHybridSwitch))]
    public sealed class CloudOrbitValidation : MonoBehaviour
    {
        public int frames = 121;

        public int width = 1280;

        public int height = 720;

        public float degrees = 120f;

        public Vector3 absoluteCenter = new Vector3(5031f, 6550f, -5390f);

        public float radius = 3400f;

        public bool surfaceSuite;

        public bool proposalSuite;

        public bool geometrySuite;

        public bool displacementSuite;

        public string outputDirectory = "Screenshots/CloudOrbit";

        public bool Running { get; private set; }

        public string Status { get; private set; } = "Idle";

        /// <summary>긴 오프라인 촬영의 진행 상태와 명시적 중단을 Game 뷰에 표시합니다.</summary>
        private void OnGUI()
        {
            if (!Running)
            {
                return;
            }
            GUILayout.BeginArea(new Rect(20, 20, 700, 100), GUI.skin.box);
            GUILayout.Label("Offline rendered Orbit: " + Status);
            if (GUILayout.Button("Cancel / restore camera and environment"))
            {
                Cancel();
            }
            GUILayout.EndArea();
        }

        /// <summary>중단도 정상 종료와 같은 복원 경로를 사용하고 부분 결과를 완료로 표시하지 않습니다.</summary>
        public void Cancel()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
            }
            Restore();
            Status = "Cancelled: partial frames retained";
        }

        [Serializable]
        public sealed class Result
        {
            public string mode;
            public string quality;
            public int frames;
            public int matched;
            public int rejected;
            public int offscreen;
            public int nonFinite;
            public int missingMaximum;
            public int pendingMaximum;
            public int volumeObjectsMaximum;
            public int warpedMaskSamples;
            public int warpedMaskChanges;
            public float warpedMaskChangeFraction;
            public float baseMean;
            public float baseP95;
            public float baseP99;
            public float finalMean;
            public float finalP95;
            public float controlMean;
            public float positiveControlMean;
            public int strictMatches;
            public float strictBaseMean;
            public float strictBaseP95;
            public float projectionErrorPixels;
            public bool flipped;
            public bool measurementValid;
        }

        [Serializable]
        private sealed class Report
        {
            public string meaning = "Rendered motion diagnostic, not an artistic acceptance test. Full colors retain rim/air; base colors disable only rim/air. Surface anchors reject disocclusion/depth-winner changes. Rejections are candidates, not proven artifacts. Baseline reproduces 9cc792e stable flags (4-tap, single owner).";
            public int width;
            public int height;
            public float degrees;
            public float timeOfDay;
            public float simulationTime;
            public List<Result> results = new List<Result>();
        }

        private sealed class Snapshot
        {
            public Color[] world;
            public Color[] final;
            public Color[] lighting;
            public int width;
            public int height;
        }

        private CloudHybridSwitch routing;
        private CloudTimeOfDayController clock;
        private Camera camera;
        private CloudSeaFlight flight;
        private CloudComparisonPanel panel;
        private CloudWorldOrigin origin;
        private Coroutine routine;
        private RenderTexture target;
        private RenderTexture savedTarget;
        private Texture2D reader;
        private Vector3 savedPosition;
        private Quaternion savedRotation;
        private bool savedCamera, savedFlight, savedPanel, savedAuto, savedOverride;
        private float savedScale, savedSimulation;
        private bool savedCentral, savedOverlap, savedCapture, savedBase, savedHybrid;
        private CloudComparisonVariant savedVariant;
        private CloudComparisonView savedView;
        private string folder;

        private string savedQuality;

        private CloudTimeOfDayInput timeInput;

        private bool savedTimeInput;

        /// <summary>같은 씬의 입력을 사용하고 중복 실행을 막아 진단을 시작합니다.</summary>
        public void Begin()
        {
            if (!Running)
            {
                routine = StartCoroutine(Run());
            }
        }

        /// <summary>시간·입력·출력 대상을 저장하고 baseline/current의 Surface/Full을 같은 경로에서 기록합니다.</summary>
        private IEnumerator Run()
        {
            routing = GetComponent<CloudHybridSwitch>();
            routing.Connect();
            camera = Camera.main;
            clock = GetComponent<CloudTimeOfDayController>();
            flight = camera.GetComponent<CloudSeaFlight>();
            panel = GetComponent<CloudComparisonPanel>();
            origin = routing.Reference.worldOrigin;
            savedPosition = camera.transform.position;
            savedRotation = camera.transform.rotation;
            savedTarget = camera.targetTexture;
            savedCamera = camera.enabled;
            savedAuto = clock.autoAdvance;
            savedScale = Time.timeScale;
            savedSimulation = routing.Reference.simulationTimeOverride;
            savedOverride = routing.Reference.useSimulationTimeOverride;
            savedCentral = routing.Hybrid.quality.centralDifferenceNormals;
            savedOverlap = routing.Hybrid.quality.blendOverlapLighting;
            savedCapture = routing.Hybrid.captureDiagnostics;
            savedBase = routing.Hybrid.baseLightingOnly;
            savedVariant = routing.variant;
            savedView = routing.view;
            savedHybrid = routing.useHybrid;
            savedQuality = JsonUtility.ToJson(routing.Hybrid.quality);
            if (flight != null)
            {
                savedFlight = flight.enabled;
                flight.enabled = false;
            }
            if (panel != null)
            {
                savedPanel = panel.enabled;
                panel.enabled = false;
            }
            // 패널 Disable의 입력 복원보다 뒤에서 비행·시간 키를 잠가 촬영 중 외부 입력이 개입하지 않게 합니다.
            if (flight != null)
            {
                flight.enabled = false;
            }
            timeInput = GetComponent<CloudTimeOfDayInput>();
            if (timeInput != null)
            {
                savedTimeInput = timeInput.enabled;
                timeInput.enabled = false;
            }
            Running = true;
            try
            {
                clock.autoAdvance = false;
                Time.timeScale = 0f;
                routing.Reference.simulationTimeOverride = routing.Reference.GetSimulationTime();
                routing.Reference.useSimulationTimeOverride = true;
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf);
                target.Create();
                camera.targetTexture = target;
                // HDRP는 첫 활성 카메라의 볼륨 등록 전에 비활성 Camera.Render를 건너뛸 수 있습니다.
                camera.enabled = true;
                routing.Hybrid.captureDiagnostics = true;
                folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", outputDirectory, DateTime.Now.ToString("yyyyMMdd-HHmmss")));
                Directory.CreateDirectory(folder);
                Report report = new Report();
                report.width = width;
                report.height = height;
                report.degrees = degrees;
                report.timeOfDay = clock.TimeOfDay;
                report.simulationTime = routing.Reference.GetSimulationTime();
                if (proposalSuite)
                {
                    report.meaning = "Rendered A optimization / root-only / normal-only / combined diagnostic. Same frozen environment and path. Reprojection rejections are not proven artifacts; metrics do not establish artistic acceptance.";
                }
                if (geometrySuite || displacementSuite)
                {
                    report.meaning = "Rendered geometry or displaced-field diagnostic; consult mode names and recorded settings. Same frozen environment. One-level refinement has no guaranteed subpixel silhouette bound.";
                }
                int variants = 2;
                int stages = 2;
                int views = 2;
                if (surfaceSuite)
                {
                    variants = 1;
                    stages = 3;
                }
                if (proposalSuite || geometrySuite || displacementSuite)
                {
                    variants = 1;
                    stages = 4;
                    views = 1;
                }
                for (int variant = 0; variant < variants; variant++)
                {
                    for (int current = 0; current < stages; current++)
                    {
                        for (int full = 0; full < views; full++)
                        {
                            CloudComparisonVariant selected = (CloudComparisonVariant)variant;
                            CloudComparisonView view = CloudComparisonView.SurfaceOnly;
                            if (full == 1 || proposalSuite || geometrySuite || displacementSuite)
                            {
                                view = CloudComparisonView.Full;
                            }
                            routing.SetComparison(selected, CloudComparisonView.Full);
                            routing.Hybrid.quality.centralDifferenceNormals = current == 1;
                            routing.Hybrid.quality.blendOverlapLighting = current == 1;
                            routing.Hybrid.quality.SetSurfacePreset(0);
                            routing.Hybrid.quality.SetOptimizationPreset(false);
                            routing.Hybrid.quality.SetSurfaceGraphicsPreset(false);
                            string surfaceLabel = "Legacy50";
                            if (surfaceSuite)
                            {
                                routing.Hybrid.quality.SetStabilityPreset(true);
                                routing.Hybrid.quality.SetSurfacePreset(0);
                                if (current == 1)
                                {
                                    routing.Hybrid.quality.SetSurfacePreset(1);
                                    surfaceLabel = "Resolution75";
                                }
                                if (current == 2)
                                {
                                    routing.Hybrid.quality.SetSurfacePreset(3);
                                    surfaceLabel = "Exterior75";
                                }
                            }
                            if (proposalSuite)
                            {
                                CloudHybridQualityProfile quality = routing.Hybrid.quality;
                                quality.SetStabilityPreset(true);
                                quality.SetSurfacePreset(3);
                                quality.SetOptimizationPreset(true);
                                quality.rootRefinementSteps = 0;
                                quality.normalDetailWeight = 1f;
                                quality.ownSkyBackground = true;
                                if (current == 1 || current == 3)
                                {
                                    quality.rootRefinementSteps = 2;
                                }
                                if (current == 2 || current == 3)
                                {
                                    quality.normalDetailWeight = 0.5f;
                                }
                                string[] labels = { "Optimized75", "RootOnly75", "NormalOnly75", "Smooth75" };
                                surfaceLabel = labels[current];
                            }
                            if (geometrySuite || displacementSuite)
                            {
                                CloudHybridQualityProfile quality = routing.Hybrid.quality;
                                quality.SetStabilityPreset(true);
                                quality.SetSurfacePreset(3);
                                quality.SetOptimizationPreset(true);
                                quality.SetSurfaceGraphicsPreset(true);
                                int[] stagesByMode = { 0, 1, 3, 4 };
                                quality.SetGeometryPreset(stagesByMode[current]);
                                quality.geometryErrorPixels = 1f;
                                quality.ownSkyBackground = true;
                                string[] labels = { "GeometrySmooth75", "ScreenLod", "Adaptive1px", "Filtered1px" };
                                surfaceLabel = labels[current];
                            }
                            if (displacementSuite)
                            {
                                CloudHybridQualityProfile quality = routing.Hybrid.quality;
                                quality.SetDisplacementStudy(2);
                                if (current == 0)
                                {
                                    quality.SetDisplacementStudy(0);
                                }
                                quality.volumeInspiredSurface = current >= 2;
                                quality.conceptArtPalette = current == 3;
                                string[] labels = { "DisplacementA", "DisplacementC", "ThicknessLight", "ConceptArt" };
                                surfaceLabel = labels[current];
                            }
                            // 먼저 전체 궤도를 준비합니다. 준비 누락은 결과에 기록하여 조명 오차와 섞지 않습니다.
                            for (int stop = 0; stop <= 4; stop++)
                            {
                                Status = "Prewarm " + selected + " / " + (stop + 1) + "/5";
                                Pose(stop / 4f);
                                int maximumWarm = 180;
                                if (geometrySuite || displacementSuite)
                                {
                                    maximumWarm = 600;
                                }
                                for (int warm = 0; warm < maximumWarm; warm++)
                                {
                                    camera.Render();
                                    yield return null;
                                    if (warm >= 8 && routing.Hybrid.actual && routing.Hybrid.Pending == 0 && routing.Hybrid.Missing == 0)
                                    {
                                        break;
                                    }
                                }
                            }
                            routing.SetComparison(selected, view);
                            string label = selected + "-" + view + "-Baseline9cc";
                            if (current == 1)
                            {
                                label = selected + "-" + view + "-Current";
                            }
                            if (surfaceSuite || proposalSuite || geometrySuite || displacementSuite)
                            {
                                label = "A-" + surfaceLabel + "-" + view;
                            }
                            string modeFolder = Path.Combine(folder, label);
                            Directory.CreateDirectory(modeFolder);
                            Result result = new Result();
                            result.mode = label;
                            result.quality = JsonUtility.ToJson(routing.Hybrid.quality);
                            List<float> baseChanges = new List<float>();
                            List<float> finalChanges = new List<float>();
                            List<float> strictChanges = new List<float>();
                            StringBuilder csv = new StringBuilder("frame,angle,anchors,matched,rejected,offscreen,baseMean,finalMean,surfacePixels,cloudOpacityPixels,warpedMaskSamples,warpedMaskChanges,missing,pending\n");
                            Snapshot previous = null;
                            Pose(0f);
                            for (int frame = 0; frame < frames; frame++)
                            {
                                Pose(frame / (float)Mathf.Max(1, frames - 1));
                                Status = label + " " + (frame + 1) + "/" + frames;
                                camera.Render();
                                SaveImage(Path.Combine(modeFolder, frame.ToString("D4") + ".png"));
                                Snapshot snapshot = ReadSnapshot();
                                if (frame == 0)
                                {
                                    Calibrate(snapshot, result);
                                    camera.Render();
                                    Snapshot control = ReadSnapshot();
                                    result.controlMean = SamePoseDifference(snapshot, control);
                                    bool macro = routing.Hybrid.quality.macroLighting;
                                    try
                                    {
                                        routing.Hybrid.quality.macroLighting = !macro;
                                        camera.Render();
                                        result.positiveControlMean = SamePoseDifference(snapshot, ReadSnapshot());
                                    }
                                    finally
                                    {
                                        routing.Hybrid.quality.macroLighting = macro;
                                    }
                                }
                                else
                                {
                                    Compare(previous, snapshot, result, baseChanges, finalChanges, strictChanges, csv, frame);
                                }
                                result.missingMaximum = Mathf.Max(result.missingMaximum, routing.Hybrid.Missing);
                                result.pendingMaximum = Mathf.Max(result.pendingMaximum, routing.Hybrid.Pending);
                                result.volumeObjectsMaximum = Mathf.Max(result.volumeObjectsMaximum, routing.Hybrid.VolumeObjects);
                                previous = snapshot;
                                result.frames++;
                                yield return null;
                            }
                            result.baseMean = Mean(baseChanges);
                            result.finalMean = Mean(finalChanges);
                            result.baseP95 = Percentile(baseChanges, 0.95f);
                            result.baseP99 = Percentile(baseChanges, 0.99f);
                            result.finalP95 = Percentile(finalChanges, 0.95f);
                            result.strictMatches = strictChanges.Count;
                            result.strictBaseMean = Mean(strictChanges);
                            result.strictBaseP95 = Percentile(strictChanges, 0.95f);
                            result.warpedMaskChangeFraction = result.warpedMaskChanges / (float)Mathf.Max(1, result.warpedMaskSamples);
                            result.measurementValid = result.matched >= frames * 100 && result.nonFinite == 0
                                && result.projectionErrorPixels < 1.5f && result.controlMean < 0.001f && result.positiveControlMean > 0.001f;
                            report.results.Add(result);
                            File.WriteAllText(Path.Combine(modeFolder, "Frames.csv"), csv.ToString());
                            File.WriteAllText(Path.Combine(folder, "Report.json"), JsonUtility.ToJson(report, true));
                        }
                    }
                }
                Status = "Completed: " + folder;
            }
            finally
            {
                Restore();
            }
        }

        /// <summary>절대 구름 중심을 고정하고 같은 120도 경로를 모든 표시 모드에서 재사용합니다.</summary>
        private void Pose(float progress)
        {
            Vector3 offset = Vector3.zero;
            if (origin != null)
            {
                offset = origin.SamplingOffset;
            }
            float angle = (-133f + progress * degrees) * Mathf.Deg2Rad;
            Vector3 center = absoluteCenter - offset;
            camera.transform.position = center + new Vector3(Mathf.Sin(angle) * radius, -50f, Mathf.Cos(angle) * radius);
            camera.transform.LookAt(center);
        }

        /// <summary>최종 디스플레이 화면을 연속 PNG로 저장합니다. 실제 GPU 계측과 동시에 실행하지 않습니다.</summary>
        private void SaveImage(string path)
        {
            CloudDisplayCapture.Save(target, path);
        }

        /// <summary>최종 L/T와 같은 표면 좌표를 읽고 rim·공기 원근만 뺀 두 번째 실제 렌더도 기록합니다.</summary>
        private Snapshot ReadSnapshot()
        {
            Snapshot snapshot = new Snapshot();
            RenderTexture world = routing.Hybrid.LastSurfaceWorld;
            snapshot.width = world.width;
            snapshot.height = world.height;
            snapshot.world = Read(world);
            snapshot.final = Read(routing.Hybrid.LastOutput);
            routing.Hybrid.baseLightingOnly = true;
            try
            {
                camera.Render();
                snapshot.lighting = Read(routing.Hybrid.LastOutput);
            }
            finally
            {
                routing.Hybrid.baseLightingOnly = false;
            }
            return snapshot;
        }

        /// <summary>ReadPixels는 명시적 오프라인 진단에서만 사용하고 정상 비행에는 실행하지 않습니다.</summary>
        private Color[] Read(RenderTexture texture)
        {
            if (reader == null || reader.width != texture.width || reader.height != texture.height)
            {
                if (reader != null)
                {
                    DestroyImmediate(reader);
                }
                reader = new Texture2D(texture.width, texture.height, TextureFormat.RGBAFloat, false, true);
            }
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = texture;
                reader.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0, false);
                reader.Apply();
                return reader.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        /// <summary>GPU 실제 광선과 CPU 투영의 Y 방향을 측정하고 오차를 남겨 잘못된 재투영을 통과시키지 않습니다.</summary>
        private void Calibrate(Snapshot snapshot, Result result)
        {
            double normal = 0, flipped = 0;
            int count = 0;
            for (int index = 0; index < snapshot.world.Length; index += 13)
            {
                Color point = snapshot.world[index];
                if (point.a <= 1f)
                {
                    continue;
                }
                Vector3 uv = Project(point);
                float x = (index % snapshot.width + 0.5f) / snapshot.width;
                float y = (index / snapshot.width + 0.5f) / snapshot.height;
                normal += Mathf.Abs(uv.x - x) * snapshot.width + Mathf.Abs(uv.y - y) * snapshot.height;
                flipped += Mathf.Abs(uv.x - x) * snapshot.width + Mathf.Abs(1f - uv.y - y) * snapshot.height;
                count++;
            }
            result.flipped = flipped < normal;
            result.projectionErrorPixels = float.MaxValue;
            if (count > 0)
            {
                result.projectionErrorPixels = (float)(Math.Min(normal, flipped) / count);
            }
        }

        /// <summary>전 프레임 표면을 현재 카메라에 투영합니다. 다른 표면이 차지한 픽셀은 명암 비교에서 제외하고 별도 집계합니다.</summary>
        private void Compare(Snapshot previous, Snapshot current, Result result, List<float> baseChanges,
            List<float> finalChanges, List<float> strictChanges, StringBuilder csv, int frame)
        {
            int matched = 0, rejected = 0, offscreen = 0, anchors = 0, silhouette = 0, cloudOpacity = 0, maskSamples = 0, maskChanges = 0;
            double baseSum = 0, finalSum = 0;
            for (int index = 0; index < current.world.Length; index++)
            {
                if (current.world[index].a > 1f)
                {
                    silhouette++;
                }
                if (current.final[index].a < 0.5f)
                {
                    cloudOpacity++;
                }
                Color point = previous.world[index];
                if (point.a <= 1f)
                {
                    continue;
                }
                anchors++;
                Vector3 uv = Project(point);
                if (result.flipped)
                {
                    uv.y = 1f - uv.y;
                }
                if (uv.z <= 0 || uv.x < 0 || uv.x >= 1 || uv.y < 0 || uv.y >= 1)
                {
                    offscreen++;
                    continue;
                }
                int pixel = Mathf.FloorToInt(uv.y * current.height) * current.width + Mathf.FloorToInt(uv.x * current.width);
                Color actual = current.world[pixel];
                float tolerance = Mathf.Max(8f, uv.z * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 4f / current.height);
                Vector3 difference = new Vector3(point.r - actual.r, point.g - actual.g, point.b - actual.b);
                if (actual.a <= 1f || difference.magnitude > tolerance)
                {
                    rejected++;
                    continue;
                }
                maskSamples++;
                if ((previous.final[index].a < 0.5f) != (current.final[pixel].a < 0.5f))
                {
                    maskChanges++;
                }
                if (previous.final[index].a > 0.05f || current.final[pixel].a > 0.05f)
                {
                    rejected++;
                    continue;
                }
                float baseChange = RelativeChange(previous.lighting[index], current.lighting[pixel]);
                float finalChange = RelativeChange(previous.final[index], current.final[pixel]);
                if (float.IsNaN(baseChange) || float.IsInfinity(baseChange) || float.IsNaN(finalChange) || float.IsInfinity(finalChange))
                {
                    result.nonFinite++;
                    continue;
                }
                matched++;
                baseSum += baseChange;
                finalSum += finalChange;
                baseChanges.Add(baseChange);
                finalChanges.Add(finalChange);
                if (difference.magnitude <= 2f)
                {
                    strictChanges.Add(baseChange);
                }
            }
            result.matched += matched;
            result.rejected += rejected;
            result.offscreen += offscreen;
            result.warpedMaskSamples += maskSamples;
            result.warpedMaskChanges += maskChanges;
            csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13}\n", frame,
                frame * degrees / Mathf.Max(1, frames - 1), anchors, matched, rejected, offscreen,
                baseSum / Math.Max(1, matched), finalSum / Math.Max(1, matched), silhouette, cloudOpacity, maskSamples, maskChanges,
                routing.Hybrid.Missing, routing.Hybrid.Pending);
        }

        /// <summary>GPU 절대 좌표를 원점 보정 후 현재 카메라로 투영합니다.</summary>
        private Vector3 Project(Color point)
        {
            Vector3 position = new Vector3(point.r, point.g, point.b);
            if (origin != null)
            {
                position -= origin.SamplingOffset;
            }
            return camera.WorldToViewportPoint(position);
        }

        /// <summary>완전히 같은 포즈의 재렌더 제어군으로 측정 바닥 잡음을 확인합니다.</summary>
        private static float SamePoseDifference(Snapshot first, Snapshot second)
        {
            double sum = 0;
            for (int index = 0; index < first.lighting.Length; index++)
            {
                sum += RelativeChange(first.lighting[index], second.lighting[index]);
            }
            return (float)(sum / first.lighting.Length);
        }

        /// <summary>어두운 픽셀의 오차 증폭을 막으면서 기본 명암의 상대 휘도 변화를 측정합니다.</summary>
        private static float RelativeChange(Color first, Color second)
        {
            float a = first.r * 0.2126f + first.g * 0.7152f + first.b * 0.0722f;
            float b = second.r * 0.2126f + second.g * 0.7152f + second.b * 0.0722f;
            return Mathf.Abs(a - b) / Mathf.Max(0.05f, Mathf.Max(a, b));
        }

        /// <summary>모든 유효 재투영 표본의 산술 평균입니다.</summary>
        private static float Mean(List<float> values)
        {
            double sum = 0;
            foreach (float value in values)
            {
                sum += value;
            }
            return (float)(sum / Math.Max(1, values.Count));
        }

        /// <summary>빈 표본을 합격으로 해석하지 않도록 빈 분포는 -1로 기록합니다.</summary>
        private static float Percentile(List<float> values, float percentile)
        {
            if (values.Count == 0)
            {
                return -1f;
            }
            values.Sort();
            return values[Mathf.Min(values.Count - 1, Mathf.CeilToInt(values.Count * percentile) - 1)];
        }

        /// <summary>성공·예외·중단 모두 원래 카메라, 품질, 시간 및 GPU 진단 자원을 복원합니다.</summary>
        private void Restore()
        {
            if (!Running)
            {
                return;
            }
            routing.Hybrid.captureDiagnostics = savedCapture;
            routing.Hybrid.baseLightingOnly = savedBase;
            routing.Hybrid.quality.centralDifferenceNormals = savedCentral;
            routing.Hybrid.quality.blendOverlapLighting = savedOverlap;
            if (!string.IsNullOrEmpty(savedQuality))
            {
                JsonUtility.FromJsonOverwrite(savedQuality, routing.Hybrid.quality);
            }
            routing.SetComparison(savedVariant, savedView);
            routing.SetHybrid(savedHybrid);
            clock.autoAdvance = savedAuto;
            routing.Reference.useSimulationTimeOverride = savedOverride;
            routing.Reference.simulationTimeOverride = savedSimulation;
            Time.timeScale = savedScale;
            camera.targetTexture = savedTarget;
            camera.enabled = savedCamera;
            camera.transform.SetPositionAndRotation(savedPosition, savedRotation);
            if (flight != null)
            {
                flight.enabled = savedFlight;
            }
            if (panel != null)
            {
                panel.enabled = savedPanel;
            }
            if (timeInput != null)
            {
                timeInput.enabled = savedTimeInput;
            }
            if (target != null)
            {
                target.Release();
                DestroyImmediate(target);
            }
            if (reader != null)
            {
                DestroyImmediate(reader);
            }
            target = null;
            reader = null;
            routine = null;
            Running = false;
        }

        /// <summary>Play 중단이나 컴포넌트 비활성화에서도 실행 중인 진단을 취소하고 상태를 복원합니다.</summary>
        private void OnDisable()
        {
            if (Running)
            {
                Cancel();
            }
        }
    }
}
