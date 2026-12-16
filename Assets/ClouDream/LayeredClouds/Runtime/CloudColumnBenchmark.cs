#if UNITY_EDITOR || DEBUG || UNITY_INCLUDE_INSTRUMENTATION
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using ClouDream.Runtime.Navigation;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace ClouDream.LayeredClouds
{
    // Explicitly opt in on a development player with -cloudColumnTest.
    // Serial elapsed time includes HDRP and GPU completion. Use Flight.cs for separate GPU timings.
    [AddComponentMenu("")]
    public sealed class CloudColumnBenchmark : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !Environment.GetCommandLineArgs().Contains("-cloudColumnTest")) return;
            var world = FindAnyObjectByType<LayeredCloudWorld>();
            if (!world || !world.column || world.UseLegacyRenderer || !Camera.main)
            {
                Debug.LogError("Missing vertical cloud scene");
                Application.Quit(2);
                return;
            }
            world.gameObject.AddComponent<CloudColumnBenchmark>();
        }

        private static string Number(double n) => n.ToString("F4", CultureInfo.InvariantCulture);

        private IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            bool baseline = args.Contains("-cloudBaseline");
            int rateArg = Array.IndexOf(args, "-cloudHz");
            int rate = 0;
            if (rateArg >= 0 && (rateArg + 1 == args.Length || !int.TryParse(args[rateArg + 1], out rate) ||
                rate < 1 || rate > 240))
            {
                Debug.LogError("Supply a -cloudHz simulation rate between 1 and 240.");
                Application.Quit(7);
                yield break;
            }
            int routeArg = Array.IndexOf(args, "-cloudRoute");
            int onlyRoute = -1;
            if (routeArg >= 0 && (routeArg + 1 == args.Length || !int.TryParse(args[routeArg + 1], out onlyRoute) ||
                onlyRoute < 0 || onlyRoute >= CloudFlightPath.Count))
            {
                Debug.LogError("Invalid -cloudRoute number");
                Application.Quit(3);
                yield break;
            }
            var world = GetComponent<LayeredCloudWorld>();
            if (world.includeBakedFallback != (world.field != null) ||
                (world.field != null && world.field.TextureBytes <= 0))
            {
                Debug.LogError("CloudTest baked fallback differs from the scene settings");
                Application.Quit(6);
                yield break;
            }
            Debug.Log($"CloudTest baked field bytes {(world.field ? world.field.TextureBytes : 0)}");
            var camera = Camera.main;
            if (camera.TryGetComponent(out EditorStyleCameraController controller)) controller.enabled = false;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "CloudTests",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            bool capture = args.Contains("-cloudCapture");
            if (capture && (onlyRoute < 0 || baseline))
            {
                Debug.LogError("Use -cloudCapture with a single -cloudRoute and the clouds enabled.");
                Application.Quit(8);
                yield break;
            }
            string kind = capture ? "capture" : baseline ? "baseline" : "offscreen";
            if (baseline)
                foreach (var pass in world.layeredPassVolume.customPasses)
                    if (pass is LayeredCloudPass) pass.enabled = false;
            // Windows may skip every backbuffer render in a hidden player. Make
            // the HDRP request explicit and verify its pixels before recording.
            var rt = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            camera.enabled = false;
            camera.aspect = rt.width / (float)rt.height;
            rt.Create();
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var frame = capture ? new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false) : null;
            yield return null;
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
            {
                Debug.LogError("CloudTest needs HDRP rendering.");
                Application.Quit(4);
                yield break;
            }
            for (int i = 0; i < 60; i++)
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
                yield return null;
            }
            Debug.Log($"CloudTest {kind} {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} " +
                $"{SystemInfo.graphicsDeviceType} {Application.unityVersion} {folder}");
            var profile = world.column;
            var choices = capture || baseline || args.Contains("-cloudGameOnly") ? new[] { CloudQuality.Game } :
                new[] { CloudQuality.Game, CloudQuality.Reference, CloudQuality.High, CloudQuality.Economy };
            foreach (var quality in choices)
            {
                profile.quality = quality;
                for (int route = 0; route < CloudFlightPath.Count; route++)
                {
                    if (onlyRoute != -1 && onlyRoute != route) continue;
                    world.TimeOfDay = CloudFlightPath.TimeOfDay(route);
                    // Same wind displacement and flight distance for each preset.
                    // With -cloudHz, replay exactly the same poses in each quality
                    // mode. The rate controls simulation time, not presentation.
                    float duration = CloudFlightPath.Duration(route);
                    int frames = rate > 0 ? Mathf.RoundToInt(rate * duration) + 1 :
                        (quality == CloudQuality.Game ? 360 : 180);
                    Time.captureDeltaTime = duration / (frames - 1);
                    Time.maximumDeltaTime = Mathf.Max(Time.maximumDeltaTime, Time.captureDeltaTime);
                    Vector3 start = world.WindOffset;
                    var data = new double[frames];
                    for (int i = -32; i < frames; i++)
                    {
                        if (i < 1) start = world.WindOffset;
                        long tick = Stopwatch.GetTimestamp();
                        CloudFlightPath.Pose(camera, route, Mathf.Max(0, i) / (float)(frames - 1));
                        bool preview = route == CloudFlightPath.Surf || route == CloudFlightPath.Ascent;
                        camera.transform.position += (preview ? world.WindOffset : start) - world.OriginOffsetMetres;
                        RenderPipeline.SubmitRenderRequest(camera, request);
                        if (i == -24 && quality == CloudQuality.Game)
                        {
                            var check = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                            Read(check);
                            File.WriteAllBytes(Path.Combine(folder, $"route-{route}.png"), check.EncodeToPNG());
                            bool blank = check.GetPixel(rt.width / 2, rt.height / 2).maxColorComponent < .03f;
                            Destroy(check);
                            if (blank && !baseline)
                            {
                                Debug.LogError("CloudTest blank render");
                                Application.Quit(5);
                                yield break;
                            }
                        }
                        if (capture && i >= 0)
                        {
                            Read(frame);
                            File.WriteAllBytes(Path.Combine(folder, $"{i:D5}.png"), frame.EncodeToPNG());
                        }
                        else Read(pixel);
                        yield return null;
                        if (i >= 0) data[i] = (Stopwatch.GetTimestamp() - tick) * (1000.0 / Stopwatch.Frequency);
                    }
                    if (capture) continue; // Disk I/O invalidates timing samples.
                    File.WriteAllLines(Path.Combine(folder, $"{quality}-{route}-{kind}.csv"), data.Select(Number));
                    Array.Sort(data);
                    Debug.Log($"CloudTest {quality} {route} {kind} n={data.Length} p50={Number(data[data.Length / 2])} " +
                        $"p95={Number(data[(int)(data.Length * .95)])} max={Number(data[data.Length - 1])} ms");
                }
            }
            Debug.Log("CloudTest complete");
            if (frame) Destroy(frame);
            Destroy(pixel);
            Destroy(rt);
            Application.Quit();

            void Read(Texture2D destination)
            {
                var old = RenderTexture.active;
                try
                {
                    RenderTexture.active = rt;
                    destination.ReadPixels(new Rect(0, 0, destination.width, destination.height), 0, 0, false);
                }
                finally { RenderTexture.active = old; }
            }
        }
    }
}
#endif
