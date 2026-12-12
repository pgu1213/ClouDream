using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace ClouDream.LayeredClouds.Editor
{
    public static class LayeredCloudCapture
    {
        public const string DefaultOutput = "Screenshots/LayeredClouds";
        // Set before a capture to keep a second field's images apart.
        public static string Output = DefaultOutput;
        public static string[] Themes, Views;
        public static bool DebugBuffers, SaveKey;
        private const int Width = 1920, Height = 1080;
        private const int MarchPhases = LayeredCloudPass.StationaryStride * LayeredCloudPass.StationaryStride;
        private const int WarmupFrames = 16 * MarchPhases;
        private const int QuickWarmupFrames = 96;
        private const double GpuWarmupSeconds = 2.0;
        private const long MinGpuSampleNanoseconds = 200_000;
        private const int TimingFrames = 48, MinGpuSamples = 30, MaxTimingFrames = 120, GpuSettleFrames = 8;
        private static CaptureRun active;
        private static Action<bool> completed;

        [MenuItem("ClouDream/Layered Clouds/Capture All")]
        public static void CaptureAll() => Start(false);

        [MenuItem("ClouDream/Layered Clouds/Capture Quick")]
        public static void CaptureQuick() => Start(true);

        public static void VerifyBatch()
        {
            EditorSceneManager.OpenScene(LayeredCloudSetup.ScenePath);
            LayeredCloudSetup.Install();
            LayeredCloudSetup.ApplyRound2Settings();
            completed = success => EditorApplication.Exit(success ? 0 : 1);
            CaptureAll();
        }

        private static void Start(bool quick)
        {
            if (active != null) throw new InvalidOperationException("A layered-cloud capture is already running.");
            var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
            Camera camera = Camera.main;
            if (world == null || camera == null || world.UseLegacyRenderer)
                throw new InvalidOperationException("Open ClouDreamSky with the layered renderer enabled.");
            if (world.shading == null || world.dayThemes == null || world.palettes?.Length != 3)
                throw new InvalidOperationException("Install Tree Style before capturing layered clouds.");
            if (world.field == null || world.capturePoses == null || world.capturePoses.views == null ||
                world.layeredPassVolume == null)
                throw new InvalidOperationException("Install the layered renderer in ClouDreamSky before capturing.");
            var pass = world.layeredPassVolume.customPasses.OfType<LayeredCloudPass>().Single();
            var themes = LayeredCloudSetup.ThemeCodes.Where(code => Includes(Themes, code)).ToArray();
            var views = world.capturePoses.views.Where(view => Includes(Views, view.name)).ToArray();
            if (themes.Length == 0 || views.Length == 0)
                throw new InvalidOperationException("The capture filters must select at least one theme and one view.");
            active = new CaptureRun(world, camera, pass, quick, themes, views);
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Finish;
        }

        private static bool Includes(string[] filter, string name) =>
            filter == null || filter.Contains(name, StringComparer.OrdinalIgnoreCase);

        private static (string code, int dayTheme, int time) FindTheme(LayeredCloudWorld world, string code)
        {
            int time = code == "D1" ? 1 : code == "D4" ? 2 : 0;
            int dayTheme = time == 0 ? Array.FindIndex(world.dayThemes, theme => theme != null && theme.code == code) : 0;
            var palette = time == 0 && dayTheme >= 0 ? world.dayThemes[dayTheme] : world.palettes[time];
            if (dayTheme < 0 || palette == null || palette.code != code || palette.lut == null)
                throw new InvalidOperationException($"Install Tree Style to capture theme {code}.");
            return (code, dayTheme, time);
        }

        private static void Update()
        {
            try
            {
                if (active.Tick()) Finish(true);
            }
            catch (Exception error)
            {
                Debug.LogError(error.ToString());
                Finish(false);
            }
        }

        private static void Finish() => Finish(false);

        private static void Finish(bool success)
        {
            EditorApplication.update -= Update;
            AssemblyReloadEvents.beforeAssemblyReload -= Finish;
            active?.Dispose();
            active = null;
            Action<bool> callback = completed;
            completed = null;
            callback?.Invoke(success);
        }

        [Serializable] private sealed class Timing
        {
            public string view;
            public float gpuMs;
            public float gpuMedianMs;
            public float gpuP25Ms;
            public float gpuMinMs;
            public float gpuMaxMs;
            public int gpuSamples;
            // Medians of the nested stages over the same frames. Composite
            // includes the temporal resolve and key denoise.
            public float marchMs;
            public float farSeaMs;
            public float compositeMs;
            public float refinementMs;
            public float refinedPixelFraction;
            public float freshRefinedPixelFraction;
            public float tracedPixelFraction;
            public float meanMarchSamplesPerRay;
            public float meanMarchSamplesPerOutputPixel;
        }

        [Serializable] private struct RefinementCounts
        {
            public float used, fresh;
        }

        [Serializable] private sealed class TimingFile
        {
            public int width = Width, height = Height;
            public string gpu = SystemInfo.graphicsDeviceName;
            public string device = SystemInfo.graphicsDeviceType.ToString();
            public string marker = LayeredCloudPass.GpuMarker;
            public int marchDownsample;
            public int marchPhases = MarchPhases;
            public float meanOccupiedCellInstances;
            public int maxOccupiedCellInstances;
            public long cloudTextureBytes;
            public string layoutCapacity;
            public List<Timing> views = new();
            public RefinementCounts motionARefinement, motionBRefinement;
        }

        private sealed class CaptureRun : IDisposable
        {
            private readonly LayeredCloudWorld world;
            private readonly Camera camera;
            private readonly LayeredCloudPass pass;
            private readonly bool quick, saveKey, motion, oldCaptureKey;
            private readonly (string code, int dayTheme, int time)[] themes;
            private readonly Vector3 oldPosition;
            private readonly Quaternion oldRotation;
            private readonly float oldFov, oldTime, oldAspect;
            private readonly int oldDayTheme;
            private readonly bool oldCameraEnabled, oldProfilerEnabled, oldGpuEnabled;
            private readonly HDAdditionalCameraData hdCamera;
            private readonly HDAdditionalCameraData.AntialiasingMode oldAntialiasing;
            private readonly Behaviour flight, editorStyleCamera;
            private readonly bool oldFlightEnabled, oldEditorStyleCameraEnabled;
            private readonly RenderTexture color, data, marchSamples, junction, refinementData;
            private readonly RenderPipeline.StandardRequest request;
            private readonly TimingFile timing;
            private readonly bool debugBuffers;
            private readonly CloudCapturePoses.Pose[] views;
            private readonly List<float> samples = new();
            private readonly List<ProfilerRecorderSample> recordings = new();
            private ProfilerRecorder gpuRecorder;
            private readonly ProfilerRecorder[] stageRecorders = new ProfilerRecorder[LayeredCloudPass.StageMarkers.Length];
            private readonly List<float>[] stageSamples =
                LayeredCloudPass.StageMarkers.Select(_ => new List<float>()).ToArray();
            private int job, frame;
            private int timingStartFrame;
            private double warmupStart;
            private bool posesPrepared;

            public CaptureRun(LayeredCloudWorld world, Camera camera, LayeredCloudPass pass, bool quick,
                string[] codes, CloudCapturePoses.Pose[] views)
            {
                this.world = world;
                this.camera = camera;
                this.pass = pass;
                this.quick = quick;
                this.views = views;
                themes = codes.Select(code => FindTheme(world, code)).ToArray();
                saveKey = quick && SaveKey;
                debugBuffers = !quick && DebugBuffers;
                motion = !quick && codes.Contains("D1") && views.Any(view => view.name == "among");
                oldPosition = camera.transform.position;
                oldRotation = camera.transform.rotation;
                oldFov = camera.fieldOfView;
                oldAspect = camera.aspect;
                oldTime = world.TimeOfDay;
                oldDayTheme = world.DayTheme;
                oldCaptureKey = pass.captureKey;
                oldCameraEnabled = camera.enabled;
                hdCamera = camera.GetComponent<HDAdditionalCameraData>();
                oldAntialiasing = hdCamera.antialiasing;
                flight = camera.GetComponent<ClouDream.Runtime.Navigation.CloudFlightController>();
                oldFlightEnabled = flight != null && flight.enabled;
                editorStyleCamera = camera.GetComponent<ClouDream.Runtime.Navigation.EditorStyleCameraController>();
                oldEditorStyleCameraEnabled = editorStyleCamera != null && editorStyleCamera.enabled;
                Directory.CreateDirectory(Output);
                if (!quick)
                {
                    timing = new TimingFile { cloudTextureBytes = world.field.TextureBytes,
                        marchDownsample = CloudFieldProfile.ReconstructionDownsample };
                    oldProfilerEnabled = Profiler.enabled;
                    oldGpuEnabled = Profiler.GetAreaEnabled(ProfilerArea.GPU);
                }
                color = new RenderTexture(Width, Height, 24, GraphicsFormat.R8G8B8A8_SRGB) { name = "Cloud capture color" };
                color.Create();
                if (!quick || saveKey)
                {
                    data = new RenderTexture(Width, Height, 0, GraphicsFormat.R16G16B16A16_SFloat) { name = "Cloud capture data" };
                    data.Create();
                }
                if (debugBuffers)
                {
                    junction = new RenderTexture(Width, Height, 0, GraphicsFormat.R16G16B16A16_SFloat)
                        { name = "Cloud capture tower and sea junction" };
                    junction.Create();
                }
                request = new RenderPipeline.StandardRequest { destination = color };
                if (!quick)
                {
                    const int reduction = CloudFieldProfile.ReconstructionDownsample;
                    marchSamples = new RenderTexture((Width + reduction - 1) / reduction,
                        (Height + reduction - 1) / reduction, 0, GraphicsFormat.R16_SFloat)
                    { name = "Cloud capture march samples" };
                    marchSamples.Create();
                    refinementData = new RenderTexture(Width, Height, 0, GraphicsFormat.R16G16B16A16_SFloat)
                        { name = "Cloud refinement capture" };
                    refinementData.Create();
                    Profiler.enabled = true;
                    Profiler.SetAreaEnabled(ProfilerArea.GPU, true);
                }
                camera.enabled = false;
                if (flight != null) flight.enabled = false;
                if (editorStyleCamera != null) editorStyleCamera.enabled = false;
                camera.aspect = Width / (float)Height;
                hdCamera.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
                pass.captureCamera = camera;
            }

            public bool Tick()
            {
                int viewCount = views.Length;
                if (job == themes.Length * viewCount)
                    return !motion || Motion();

                var theme = themes[job / viewCount];
                var view = views[job % viewCount];
                if (frame == 0)
                {
                    if (theme.time == 0) world.DayTheme = theme.dayTheme;
                    world.TimeOfDay = theme.time;
                    view.Apply(camera, world.field);
                    pass.ResetHistory(camera);
                    samples.Clear();
                    timingStartFrame = -1;
                    warmupStart = EditorApplication.timeSinceStartup;
                }

                if (!quick && timingStartFrame < 0 && frame >= WarmupFrames &&
                    EditorApplication.timeSinceStartup - warmupStart >= GpuWarmupSeconds)
                {
                    timingStartFrame = frame;
                    if (pass.Sampler != null)
                    {
                        // Start a fresh ring after continuous rendering at the pose.
                        gpuRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, LayeredCloudPass.GpuMarker,
                            MaxTimingFrames + GpuSettleFrames + 1,
                            ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame);
                        for (int i = 0; i < stageRecorders.Length; i++)
                            stageRecorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render,
                                LayeredCloudPass.StageMarkers[i], MaxTimingFrames + GpuSettleFrames + 1,
                                ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame);
                    }
                }
                bool last = quick ? frame >= QuickWarmupFrames : TimingReady();
                string name = theme.code.ToLowerInvariant() + "_" + view.name;
                bool saveJunction = last && debugBuffers && (name is "d1_among" or "d4_hor" or "a6_high" or "a6_deck");
                pass.captureTarget = last ? data : null;
                pass.captureMarchSamples = last ? marchSamples : null;
                pass.captureRefinement = last ? refinementData : null;
                pass.captureJunction = saveJunction ? junction : null;
                pass.captureKey = last && saveKey;
                RenderPipeline.SubmitRenderRequest(camera, request);
                if (!posesPrepared && PrepareReviewPoses()) return false;
                frame++;
                if (!last) return false;

                SaveColor(name);
                if (saveKey) SaveKeyImage(name);
                if (!quick)
                {
                    SaveMask(name);
                    if (saveJunction) SaveJunction(name);
                    if (debugBuffers && (name is "d1_hor" or "a6_high" or "a6_deck") &&
                        pass.TryGetDebugBuffers(camera, out var raw, out var resolved))
                    {
                        SaveDebugBuffer(raw, name + "_current");
                        SaveDebugBuffer(resolved, name + "_resolved", premultiplied: true);
                    }
                    Timing result = SummarizeTiming(name);
                    ReadMarchStatistics(result);
                    RefinementCounts counts = ReadRefinementCounts(name);
                    result.refinedPixelFraction = counts.used;
                    result.freshRefinedPixelFraction = counts.fresh;
                    result.tracedPixelFraction = pass.ReadTracedPixelFraction(camera);
                    timing.views.Add(result);
                    File.WriteAllText(Path.Combine(Output, "timing.json"), JsonUtility.ToJson(timing, true));
                    if (result.gpuSamples < MinGpuSamples)
                        Debug.LogWarning($"Layered clouds {name} timing unavailable ({result.gpuSamples} valid GPU samples).");
                    else
                        Debug.Log($"Layered clouds {name} GPU p25 {result.gpuP25Ms:F3} ms " +
                                  $"[march {result.marchMs:F3}, far sea {result.farSeaMs:F3}, " +
                                  $"composite {result.compositeMs:F3}, refinement {result.refinementMs:F3} ms] " +
                                  $"(native coverage {counts.used:P1}, scheduled cache {counts.fresh:P1}, traced {result.tracedPixelFraction:P2}) " +
                                  $"(median {result.gpuMedianMs:F3}, min {result.gpuMinMs:F3}, " +
                                  $"max {result.gpuMaxMs:F3} ms, {result.gpuSamples} samples).");
                }

                job++;
                frame = 0;
                pass.captureTarget = null;
                pass.captureMarchSamples = null;
                pass.captureJunction = null;
                pass.captureRefinement = null;
                pass.captureKey = false;
                return job == themes.Length * viewCount && !motion;
            }

            private bool PrepareReviewPoses()
            {
                posesPrepared = true;
                bool restart = false;
                for (int i = 0; i < views.Length; i++)
                {
                    if ((views[i].name is "canyon" or "deck" or "under") &&
                        pass.TryGetLayoutReviewPose(views[i].name, out var selected))
                    {
                        views[i] = selected;
                        restart |= i == 0;
                    }
                    if (!quick && (views[i].name is "canyon" or "deck" or "under"))
                        Debug.Log($"Cloud layout pose {views[i].name}: {views[i].fieldPosition.ToString("F2")} " +
                            $"yaw/pitch {views[i].yawPitch.ToString("F2")}");
                }
                if (!quick)
                {
                    timing.layoutCapacity = pass.LayoutCapacitySummary;
                    if (pass.CaptureLayoutMap(views) is byte[] map)
                        File.WriteAllBytes(Path.Combine(Output, "layout_map.png"), map);
                }
                return restart;
            }

            private RefinementCounts ReadRefinementCounts(string name)
            {
                using var pixels = new Readback(refinementData, TextureFormat.RGBAHalf, true);
                var channels = pixels.image.GetRawTextureData<ushort>();
                int used = 0, fresh = 0;
                for (int i = 0; i < channels.Length; i += 4)
                {
                    if (channels[i] == 0) continue;
                    used++;
                    if (channels[i + 1] != 0) fresh++;
                }
                if (debugBuffers)
                {
                    Color[] values = pixels.image.GetPixels();
                    for (int i = 0; i < values.Length; i++)
                    {
                        float weight = values[i].r;
                        values[i] = new Color(weight, weight, weight, 1);
                    }
                    var image = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                    try
                    {
                        image.SetPixels(values);
                        image.Apply(false);
                        File.WriteAllBytes(Path.Combine(Output, name + "_refined_mask.png"), image.EncodeToPNG());
                    }
                    finally
                    {
                        Object.DestroyImmediate(image);
                    }
                }
                float pixelsPerImage = refinementData.width * refinementData.height;
                return new RefinementCounts { used = used / pixelsPerImage, fresh = fresh / pixelsPerImage };
            }

            private void ReadMarchStatistics(Timing result)
            {
                using var pixels = new Readback(marchSamples, TextureFormat.RHalf, true);
                int total = 0;
                foreach (Color pixel in pixels.image.GetPixels()) total += (int)pixel.r;
                result.meanMarchSamplesPerRay = (float)total / (marchSamples.width * marchSamples.height);
                result.meanMarchSamplesPerOutputPixel = (float)total / (Width * Height * MarchPhases);
                timing.meanOccupiedCellInstances = pass.MeanOccupiedCellInstances;
                timing.maxOccupiedCellInstances = pass.MaxOccupiedCellInstances;
                Debug.Log($"Layered clouds {result.view} occupied cell instances mean {timing.meanOccupiedCellInstances:F2}, " +
                          $"max {timing.maxOccupiedCellInstances}. March {result.meanMarchSamplesPerRay:F2} samples/ray " +
                          $"({result.meanMarchSamplesPerOutputPixel:F2} per output pixel/frame).");
            }

            private bool TimingReady()
            {
                if (timingStartFrame < 0) return false;
                int timingFrames = frame - timingStartFrame;
                if (timingFrames < TimingFrames + GpuSettleFrames) return false;
                samples.Clear();
                if (gpuRecorder.Valid)
                {
                    recordings.Clear();
                    gpuRecorder.CopyTo(recordings);
                    for (int i = GpuSettleFrames; i < recordings.Count; i++)
                    {
                        ProfilerRecorderSample sample = recordings[i];
                        if (sample.Count == 1 && sample.Value >= MinGpuSampleNanoseconds)
                            samples.Add(sample.Value / 1000000f);
                    }
                }
                if (samples.Count < TimingFrames && gpuRecorder.Valid && timingFrames < MaxTimingFrames)
                    return false;
                for (int s = 0; s < stageRecorders.Length; s++)
                {
                    stageSamples[s].Clear();
                    if (!stageRecorders[s].Valid) continue;
                    recordings.Clear();
                    stageRecorders[s].CopyTo(recordings);
                    for (int i = GpuSettleFrames; i < recordings.Count; i++)
                        if (recordings[i].Count > 0 && recordings[i].Value > 0)
                            stageSamples[s].Add(recordings[i].Value / 1000000f);
                    stageRecorders[s].Dispose();
                    stageRecorders[s] = default;
                }
                if (gpuRecorder.Valid) gpuRecorder.Dispose();
                gpuRecorder = default;
                return true;
            }

            private Timing SummarizeTiming(string name)
            {
                samples.Sort();
                int count = samples.Count;
                float median = count < MinGpuSamples ? -1 : (samples[(count - 1) / 2] + samples[count / 2]) * .5f;
                return new Timing
                {
                    view = name,
                    gpuMs = median,
                    gpuMedianMs = median,
                    gpuP25Ms = count < MinGpuSamples ? -1 : Percentile(samples, .25f),
                    gpuMinMs = count < MinGpuSamples ? -1 : samples[0],
                    gpuMaxMs = count < MinGpuSamples ? -1 : samples[^1],
                    gpuSamples = count,
                    marchMs = StageMedian(0),
                    farSeaMs = StageMedian(1),
                    compositeMs = StageMedian(2),
                    refinementMs = StageMedian(LayeredCloudPass.RefinementStageIndex)
                };
            }

            private float StageMedian(int stage)
            {
                List<float> values = stageSamples[stage];
                if (values.Count == 0) return -1;
                values.Sort();
                return (values[(values.Count - 1) / 2] + values[values.Count / 2]) * .5f;
            }

            private static float Percentile(List<float> sorted, float fraction)
            {
                float index = (sorted.Count - 1) * fraction;
                int lo = Mathf.FloorToInt(index);
                return Mathf.Lerp(sorted[lo], sorted[Mathf.CeilToInt(index)], index - lo);
            }

            private bool Motion()
            {
                var pose = views.First(view => view.name == "among");
                if (frame == 0)
                {
                    world.TimeOfDay = 1;
                    pose.Apply(camera, world.field);
                    pass.ResetHistory(camera);
                    pass.captureTarget = null;
                }
                if (frame == WarmupFrames + 1)
                {
                    pose.fieldPosition += world.capturePoses.motionOffset;
                    pose.yawPitch.x += world.capturePoses.motionYaw;
                    pose.Apply(camera, world.field);
                }
                pass.captureRefinement = frame == WarmupFrames || frame == WarmupFrames + 1 ? refinementData : null;
                RenderPipeline.SubmitRenderRequest(camera, request);
                if (frame == WarmupFrames)
                {
                    SaveColor("d1_among_motion_a");
                    timing.motionARefinement = ReadRefinementCounts("d1_among_motion_a");
                }
                if (frame++ != WarmupFrames + 1) return false;
                SaveColor("d1_among_motion_b");
                timing.motionBRefinement = ReadRefinementCounts("d1_among_motion_b");
                File.WriteAllText(Path.Combine(Output, "timing.json"), JsonUtility.ToJson(timing, true));
                Debug.Log($"Layered cloud native-pixel coverage before move {timing.motionARefinement.used:P1} " +
                          $"and after move {timing.motionBRefinement.used:P1}.");
                Debug.Log("Layered cloud image capture finished.");
                return true;
            }

            private void SaveColor(string name)
            {
                using var pixel = new Readback(color, TextureFormat.RGBA32, false);
                var colors = pixel.image.GetRawTextureData<Color32>();
                bool hasColor = false;
                foreach (Color32 value in colors)
                {
                    if (value.r <= 2 && value.g <= 2 && value.b <= 2) continue;
                    hasColor = true;
                    break;
                }
                if (!hasColor)
                    throw new InvalidOperationException($"Layered cloud capture '{name}' was entirely near black " +
                        "(all RGB channels <= 2/255).");
                File.WriteAllBytes(Path.Combine(Output, name + ".png"), pixel.image.EncodeToPNG());
            }

            private void SaveKeyImage(string name)
            {
                using var readback = new Readback(data, TextureFormat.RGBAHalf, true);
                Color[] values = readback.image.GetPixels();
                var output = new Texture2D(Width, Height, TextureFormat.R8, false, true);
                try
                {
                    var gray = output.GetRawTextureData<byte>();
                    for (int i = 0; i < values.Length; i++)
                        gray[i] = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(values[i].r));
                    output.Apply(false);
                    File.WriteAllBytes(Path.Combine(Output, name + "_key.png"), output.EncodeToPNG());
                }
                finally
                {
                    Object.DestroyImmediate(output);
                }
            }

            private void SaveMask(string name)
            {
                using var pixels = new Readback(data, TextureFormat.RGBAHalf, true);
                Color[] opacity = pixels.image.GetPixels();
                var output = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                try
                {
                    output.SetPixels(opacity);
                    output.Apply(false);
                    File.WriteAllBytes(Path.Combine(Output, name + "_mask.png"), output.EncodeToPNG());
                }
                finally
                {
                    Object.DestroyImmediate(output);
                }
            }

            private void SaveDebugBuffer(RenderTexture source, string name, bool premultiplied = false)
            {
                using var readback = new Readback(source, TextureFormat.RGBAHalf, true);
                Color[] pixels = readback.image.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    float key = pixel.r;
                    float depth = pixel.b;
                    if (premultiplied)
                    {
                        key = pixel.g > .00005f ? key / pixel.g : 0;
                        depth = pixel.g > .00005f ? depth / pixel.g : world.field.farDistance;
                    }
                    pixels[i] = new Color(key, pixel.g, Mathf.Clamp01(depth / world.field.farDistance), 1);
                }
                var output = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, true);
                try
                {
                    output.SetPixels(pixels);
                    output.Apply(false);
                    File.WriteAllBytes(Path.Combine(Output, name + ".png"), output.EncodeToPNG());
                }
                finally
                {
                    Object.DestroyImmediate(output);
                }
            }

            private void SaveJunction(string name)
            {
                using var readback = new Readback(junction, TextureFormat.RGBAHalf, true);
                Color[] source = readback.image.GetPixels();
                var grayscale = new Color[source.Length];
                var output = new Texture2D(Width, Height, TextureFormat.RGB24, false, true);
                try
                {
                    WriteChannel(false, "_distant_sea_opacity");
                    WriteChannel(true, "_tower_removed_weight");
                }
                finally
                {
                    Object.DestroyImmediate(output);
                }

                void WriteChannel(bool tower, string suffix)
                {
                    for (int i = 0; i < source.Length; i++)
                    {
                        float value = tower ? source[i].g : source[i].r;
                        grayscale[i] = new Color(value, value, value, 1);
                    }
                    output.SetPixels(grayscale);
                    output.Apply(false);
                    File.WriteAllBytes(Path.Combine(Output, name + suffix + ".png"), output.EncodeToPNG());
                }
            }

            public void Dispose()
            {
                if (gpuRecorder.Valid) gpuRecorder.Dispose();
                foreach (ProfilerRecorder recorder in stageRecorders)
                    if (recorder.Valid) recorder.Dispose();
                pass.captureTarget = null;
                pass.captureMarchSamples = null;
                pass.captureJunction = null;
                pass.captureRefinement = null;
                pass.captureKey = oldCaptureKey;
                pass.captureCamera = null;
                pass.ResetHistory(camera);
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.fieldOfView = oldFov;
                camera.aspect = oldAspect;
                camera.enabled = oldCameraEnabled;
                hdCamera.antialiasing = oldAntialiasing;
                if (flight != null) flight.enabled = oldFlightEnabled;
                if (editorStyleCamera != null) editorStyleCamera.enabled = oldEditorStyleCameraEnabled;
                world.DayTheme = oldDayTheme;
                world.TimeOfDay = oldTime;
                if (!quick)
                {
                    Profiler.SetAreaEnabled(ProfilerArea.GPU, oldGpuEnabled);
                    Profiler.enabled = oldProfilerEnabled;
                }
                color.Release();
                if (data != null) data.Release();
                if (marchSamples != null) marchSamples.Release();
                if (junction != null) junction.Release();
                if (refinementData != null) refinementData.Release();
                Object.DestroyImmediate(color);
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(marchSamples);
                Object.DestroyImmediate(junction);
                Object.DestroyImmediate(refinementData);
            }
        }

        private sealed class Readback : IDisposable
        {
            public readonly Texture2D image;
            public Readback(RenderTexture source, TextureFormat format, bool linear)
            {
                image = new Texture2D(source.width, source.height, format, false, linear);
                RenderTexture previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = source;
                    image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                    image.Apply(false);
                }
                finally
                {
                    RenderTexture.active = previous;
                }
            }
            public void Dispose() => Object.DestroyImmediate(image);
        }
    }
}
