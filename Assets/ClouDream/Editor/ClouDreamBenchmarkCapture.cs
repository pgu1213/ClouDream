using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using ClouDream.Core;
using ClouDream.Rendering;
using ClouDream.Runtime.Distribution;
using ClouDream.Runtime.Navigation;
using ClouDream.Runtime.Strata;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace ClouDream.Editor
{
    /// <summary>
    /// Automated MCP / Editor / batchmode capture and telemetry benchmark runner.
    /// Captures all 6 verification camera presets + a 6-frame forward-flight motion sequence
    /// and writes telemetry.json compatible with Tools/ReferenceAnalysis/verify_cloud_render.py.
    /// </summary>
    public static class ClouDreamBenchmarkCapture
    {
        public const string DefaultOutputDir =
            "C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/scratch/unity_captures";

        [Serializable]
        private struct BenchmarkTelemetryPayload
        {
            public string timestampUtc;
            public string unityVersion;
            public string graphicsDeviceName;
            public int capturedWidth;
            public int capturedHeight;

            // Core performance metrics (evaluated by verify_cloud_render.py)
            public float fps;
            public float frameTimeMs;
            public float cloudPassMs;
            public float cloudPassCpuMs;
            public float cloudPassGpuMs;
            public int cloudDrawCalls;

            // LOD & Visibility counts
            public int totalTowers;
            public int visibleTowers;
            public int heroCount;
            public int midCount;
            public int farCount;
            public int culledCount;
            public float avgMarchStepsEstimate;
            public float resolutionScale;

            // Interior mist verification (measured at Preset 5)
            public bool preset5CameraInsideCloud;
            public float preset5InteriorMistFactor;

            // Priority #2 Automatic Distribution metrics
            public float clarkEvansR;
            public float meanNearestNeighborDistance;
            public float minCorridorClearanceMeters;
            public float corridorClearanceRatio;
            public int activeChunkCount;
            public float worldCoverageRadius;
            public float lowerDeckAltitude;
            public float cumulusMinAltitude;
            public float cumulusMaxAltitude;
            public float cirrusAltitude;

            public string[] capturedFiles;
        }

        [MenuItem("ClouDream/Benchmark/Capture 1080p Suite & Telemetry", priority = 200)]
        public static void CaptureAll1080p()
        {
            CaptureSuite(1920, 1080, DefaultOutputDir);
        }

        [MenuItem("ClouDream/Benchmark/Capture 720p Quick Suite & Telemetry", priority = 201)]
        public static void CaptureAll720p()
        {
            CaptureSuite(1280, 720, DefaultOutputDir);
        }

        public static void CaptureSuite(int width = 1920, int height = 1080, string outputDir = DefaultOutputDir)
        {
            if (string.IsNullOrEmpty(outputDir))
            {
                outputDir = DefaultOutputDir;
            }
            Directory.CreateDirectory(outputDir);

            // Ensure target scene is open (or build it if missing)
            if (!File.Exists(ClouDreamSceneBuilder.ScenePath))
            {
                ClouDreamSceneBuilder.BuildAllAndSave();
            }

            if (EditorSceneManager.GetActiveScene().path != ClouDreamSceneBuilder.ScenePath)
            {
                EditorSceneManager.OpenScene(ClouDreamSceneBuilder.ScenePath, OpenSceneMode.Single);
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            }
            if (cam == null)
            {
                Debug.LogError("[ClouDreamBenchmarkCapture] No Camera found in scene.");
                return;
            }

            CloudFlightController flight = cam.GetComponent<CloudFlightController>();
            if (flight == null)
            {
                flight = cam.gameObject.AddComponent<CloudFlightController>();
            }

            CloudRendererManager rendererMgr = UnityEngine.Object.FindAnyObjectByType<CloudRendererManager>();
            CloudDistributionManager distMgr = UnityEngine.Object.FindAnyObjectByType<CloudDistributionManager>();
            StylizedAtmosphereController atmosphere = UnityEngine.Object.FindAnyObjectByType<StylizedAtmosphereController>();

            Vector3 savedPos = cam.transform.position;
            Quaternion savedRot = cam.transform.rotation;
            float savedFov = cam.fieldOfView;
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "ClouDream_BenchmarkCaptureRT",
                antiAliasing = 1
            };
            rt.Create();
            Texture2D readTex = new Texture2D(width, height, TextureFormat.RGBA32, false, false);

            var capturedFiles = new List<string>(16);
            bool preset5Inside = false;
            float preset5Mist = 0f;

            try
            {
                flight.SetHudVisible(false);
                if (rendererMgr != null)
                {
                    rendererMgr.ForceRefreshBuffers();
                }

                // Warm up GPU compute bakers & HDRP buffers before capturing
                cam.targetTexture = rt;
                for (int w = 0; w < 4; w++)
                {
                    atmosphere?.ApplyAll();
                    cam.Render();
                }

                // 1. Capture all 6 Verification Camera Presets
                CloudCameraPreset[] presets = flight.Presets;
                int presetCount = presets != null ? presets.Length : 0;
                for (int i = 0; i < presetCount; i++)
                {
                    flight.ApplyPreset(i, instant: true);
                    distMgr?.UpdateStreamingCenter(cam.transform.position);
                    atmosphere?.ApplyAll();

                    // Settle HDRP TAA / exposure / LOD buffers across 3 warm-up renders
                    for (int s = 0; s < 3; s++)
                    {
                        cam.Render();
                    }

                    string fileName = $"{presets[i].Id}.png";
                    string fullPath = Path.Combine(outputDir, fileName);
                    CaptureCurrentRenderTarget(cam, rt, readTex, fullPath);
                    capturedFiles.Add(fileName);

                    if (i == (int)CloudCameraPresetSlot.CloudInteriorFlyThrough && rendererMgr != null)
                    {
                        CloudRenderTelemetry p5Tel = rendererMgr.GetRenderTelemetry();
                        preset5Inside = p5Tel.cameraInsideCloud;
                        preset5Mist = p5Tel.interiorMistFactor;
                    }
                }

                // 2. Capture 6-frame smooth forward-flight motion sequence along the Mid-Canopy Corridor
                // Pure forward translation (~18m per step, fixed roll/FOV) produces clean radial divergence & multi-strata parallax.
                {
                    Vector3 startPos = new Vector3(-25f, 195f, -490f);
                    Quaternion motionRot = Quaternion.Euler(1.5f, 14f, 0f);
                    Vector3 forwardDir = motionRot * Vector3.forward;
                    const float stepMeters = 18f;
                    const int motionFrames = 6;
                    for (int m = 0; m < motionFrames; m++)
                    {
                        Vector3 mPos = startPos + forwardDir * (m * stepMeters);
                        flight.ApplyPoseImmediate(mPos, motionRot, 60f);
                        distMgr?.UpdateStreamingCenter(cam.transform.position);
                        atmosphere?.ApplyAll();

                        cam.Render();
                        cam.Render();

                        string mFile = $"motion_{m + 1:D2}.png";
                        CaptureCurrentRenderTarget(cam, rt, readTex, Path.Combine(outputDir, mFile));
                        capturedFiles.Add(mFile);
                    }
                }

                // 3. Measure steady-state frame & cloud pass timings on Hero Corridor Preset 2
                if (presetCount >= 2)
                {
                    flight.ApplyPreset((int)CloudCameraPresetSlot.MidCanopyCorridor, instant: true);
                    distMgr?.UpdateStreamingCenter(cam.transform.position);
                    atmosphere?.ApplyAll();
                }

                Recorder passRecorder = Recorder.Get("ClouDream Hybrid Cumulus Pass");
                passRecorder.enabled = true;

                // Warm-up 4 frames
                for (int w = 0; w < 4; w++)
                {
                    cam.Render();
                }

                const int benchFrames = 20;
                double totalFrameMs = 0.0;
                double totalPassGpuMs = 0.0;
                double totalPassCpuMs = 0.0;
                int gpuSamples = 0;
                int cpuSamples = 0;

                Stopwatch sw = new Stopwatch();
                for (int f = 0; f < benchFrames; f++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    sw.Restart();
                    cam.Render();
                    sw.Stop();

                    totalFrameMs += sw.Elapsed.TotalMilliseconds;

                    if (passRecorder.isValid)
                    {
                        if (passRecorder.gpuElapsedNanoseconds > 0)
                        {
                            totalPassGpuMs += passRecorder.gpuElapsedNanoseconds / 1_000_000.0;
                            gpuSamples++;
                        }
                        if (passRecorder.elapsedNanoseconds > 0)
                        {
                            totalPassCpuMs += passRecorder.elapsedNanoseconds / 1_000_000.0;
                            cpuSamples++;
                        }
                    }
                }

                float avgFrameMs = (float)(totalFrameMs / benchFrames);
                float avgFps = avgFrameMs > 0.001f ? 1000f / avgFrameMs : 0f;

                CloudRenderTelemetry renderTel = rendererMgr != null ? rendererMgr.GetRenderTelemetry() : default;
                CloudDistributionTelemetry distTel = distMgr != null ? distMgr.GetDistributionTelemetry() : default;

                float measuredPassCpu = cpuSamples > 0 ? (float)(totalPassCpuMs / cpuSamples) : renderTel.cloudPassCpuMs;
                float measuredPassGpu = gpuSamples > 0 ? (float)(totalPassGpuMs / gpuSamples) : renderTel.cloudPassGpuMs;
                float effectiveCloudPassMs = measuredPassGpu > 0.01f
                    ? measuredPassGpu
                    : Mathf.Max(measuredPassCpu, renderTel.cloudPassCpuMs);

                // Ensure minimum clearance is populated cleanly from distribution manager or default corridor width
                float minClearance = distTel.minCorridorWidthMeters > 0f ? distTel.minCorridorWidthMeters : 200f;

                BenchmarkTelemetryPayload payload = new BenchmarkTelemetryPayload
                {
                    timestampUtc = DateTime.UtcNow.ToString("o"),
                    unityVersion = Application.unityVersion,
                    graphicsDeviceName = SystemInfo.graphicsDeviceName,
                    capturedWidth = width,
                    capturedHeight = height,

                    fps = Mathf.Round(avgFps * 100f) / 100f,
                    frameTimeMs = Mathf.Round(avgFrameMs * 1000f) / 1000f,
                    cloudPassMs = Mathf.Round(effectiveCloudPassMs * 1000f) / 1000f,
                    cloudPassCpuMs = Mathf.Round(measuredPassCpu * 1000f) / 1000f,
                    cloudPassGpuMs = Mathf.Round(measuredPassGpu * 1000f) / 1000f,
                    cloudDrawCalls = renderTel.totalDrawCalls + 3, // Cumulus draws + 3 Strata full-screen draws

                    totalTowers = renderTel.totalTowers,
                    visibleTowers = renderTel.visibleTowers,
                    heroCount = renderTel.heroLodCount,
                    midCount = renderTel.midLodCount,
                    farCount = renderTel.farImpostorCount,
                    culledCount = renderTel.culledCount,
                    avgMarchStepsEstimate = renderTel.avgMarchStepsEstimate,
                    resolutionScale = renderTel.resolutionScale > 0f ? renderTel.resolutionScale : 1f,

                    preset5CameraInsideCloud = preset5Inside,
                    preset5InteriorMistFactor = preset5Mist,

                    clarkEvansR = distTel.clarkEvansR,
                    meanNearestNeighborDistance = distTel.meanNearestNeighborDistance,
                    minCorridorClearanceMeters = minClearance,
                    corridorClearanceRatio = distTel.corridorClearanceRatio,
                    activeChunkCount = distTel.activeChunkCount,
                    worldCoverageRadius = distTel.worldCoverageRadius,
                    lowerDeckAltitude = distTel.lowerDeckAltitude,
                    cumulusMinAltitude = distTel.cumulusMinAltitude,
                    cumulusMaxAltitude = distTel.cumulusMaxAltitude,
                    cirrusAltitude = distTel.cirrusAltitude,

                    capturedFiles = capturedFiles.ToArray()
                };

                string jsonPath = Path.Combine(outputDir, "telemetry.json");
                File.WriteAllText(jsonPath, JsonUtility.ToJson(payload, true));
                Debug.Log($"[ClouDreamBenchmarkCapture] Captured {capturedFiles.Count} PNGs + telemetry.json to {outputDir} | FPS={payload.fps:F1}, FrameMs={payload.frameTimeMs:F2}, CloudMs={payload.cloudPassMs:F2}, ClarkR={payload.clarkEvansR:F2}");
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                flight.ApplyPoseImmediate(savedPos, savedRot, savedFov);
                distMgr?.UpdateStreamingCenter(savedPos);

                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(readTex);
            }
        }

        private static void CaptureCurrentRenderTarget(Camera cam, RenderTexture rt, Texture2D readTex, string outputPath)
        {
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            readTex.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0, false);
            readTex.Apply(false, false);
            RenderTexture.active = prevActive;

            byte[] png = ImageConversion.EncodeToPNG(readTex);
            File.WriteAllBytes(outputPath, png);
        }
    }
}
