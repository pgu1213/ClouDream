// Run with Unity Pipeline run_script in ClouDreamSky, outside Play mode.
// Capture and timing are separate. No GPU readback occurs during timings.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClouDream.LayeredClouds;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

public static class Flight
{
    // Cross the middle cumulus at a fixed number of metres per rendered frame.
    // Use the same positions for capture and timing (negative stride). At 30 Hz
    // the default test of 50 m/frame corresponds to 1.5 km/s.
    public static Task<string> Crossing(string name, int width, int frames, int stride,
        float metresPerFrame, float timeOfDay, bool reverse, bool taa, int quality)
    {
        if (!(metresPerFrame > 0 && metresPerFrame < 1000) || !(timeOfDay >= 0 && timeOfDay <= 2))
            throw new ArgumentOutOfRangeException("Invalid speed or time of day.");
        return Capture(name, width, CloudFlightPath.Core, frames, stride, taa,
            (int)CloudTechnique.Sculpted, quality, 0, 1, timeOfDay, customPose: (camera, frame) =>
            {
                float x = reverse ? -4100 - frame * metresPerFrame : -11100 + frame * metresPerFrame;
                camera.fieldOfView = 58;
                camera.transform.SetPositionAndRotation(new Vector3(x, 12125, -3800),
                    Quaternion.Euler(0, reverse ? -90 : 90, 0));
            });
    }

    // u is normalized route time. A negative stride gives GPU timings only.
    public static Task<string> Run(string name, int width, int route, int frames, int stride, bool taa, int method, int quality)
        => Capture(name, width, route, frames, stride, taa, method, quality, 0, 1f / (frames - 1));

    // Sample consecutive frames at a known speed, including motion in the warm-up.
    public static Task<string> Segment(string name, int width, int route, int frames, int startFrame, int fps, bool taa, int quality)
    {
        if (route < 0 || route >= CloudFlightPath.Count || startFrame < 0 || fps < 1 ||
            (long)startFrame + frames - 1 > CloudFlightPath.Duration(route) * fps)
            throw new ArgumentException("Segment lies outside the flight.");
        return Capture(name, width, route, frames, 1, taa, (int)CloudTechnique.Sculpted, quality,
            startFrame, 1f / (CloudFlightPath.Duration(route) * fps));
    }

    // Same transect, seen from both ends and under different lighting.
    public static Task<string> Interior(string name, int width, int frames, float timeOfDay,
        float sideMetres, bool reverse)
    {
        if (float.IsNaN(timeOfDay) || timeOfDay < 0 || timeOfDay > 2)
            throw new ArgumentOutOfRangeException(nameof(timeOfDay));
        if (float.IsNaN(sideMetres) || float.IsInfinity(sideMetres))
            throw new ArgumentOutOfRangeException(nameof(sideMetres));
        return Capture(name, width, CloudFlightPath.Core, frames, 1, true, (int)CloudTechnique.Sculpted,
            (int)CloudQuality.Game, 0, 1f / (frames - 1), timeOfDay, sideMetres, reverse);
    }

    // Approach the steep sunset bank that showed moving stripes at seed 723.
    // Use the same 54 m per frame with and without temporal filtering.
    public static Task<string> Bank(string name, int width, bool taa, int quality)
    {
        var start = new Vector3(2226.878f, 8126.493f, 28996.51f);
        var rotation = Quaternion.Euler(-7.72f, 345.36f, 0);
        return Capture(name, width, 0, 47, 1, taa, (int)CloudTechnique.Sculpted, quality,
            0, 1, timeOfDay: 1, customPose: (camera, frame) =>
            {
                camera.fieldOfView = 58;
                camera.transform.SetPositionAndRotation(start + rotation * Vector3.forward * (54 * frame), rotation);
            });
    }

    // Voyage views on the production spawn: launch (0), valley (1), bell village (2).
    // The islands are HideAndDontSave, the column profile is a copy, the far clip is restored.
    public static Task<string> Voyage(string name, int width, int view, float timeOfDay)
    {
        if (view < 0 || view > 2) throw new ArgumentOutOfRangeException(nameof(view));
        return Place(name, width, view, 2, 1, timeOfDay);
    }

    // Any authored place, held still for the given frames. A negative stride returns GPU timings.
    public static Task<string> Place(string name, int width, int place, int frames, int stride, float timeOfDay) =>
        Journey(name, width, frames, stride, timeOfDay, 0, (voyage, frame) =>
        {
            if (!voyage.TryPose(place, out var position, out var rotation, out float fov))
                throw new ArgumentOutOfRangeException(nameof(place), $"The geography has {voyage.PlaceCount} places.");
            return (position, rotation, fov);
        });

    // The guided flight of the geography, sampled at fps from a start second, with
    // motion through the warm-up frames. A negative stride returns GPU timings.
    public static Task<string> Tour(string name, int width, float startSecond, int frames, int fps, int stride, float timeOfDay)
    {
        if (fps < 1 || startSecond < 0) throw new ArgumentOutOfRangeException(nameof(fps));
        return Journey(name, width, frames, stride, timeOfDay, 24, (voyage, frame) =>
        {
            float seconds = Mathf.Max(0, startSecond + (frame - 24f) / fps);
            if (!voyage.TourPose(Mathf.Min(seconds, voyage.TourSeconds - .01f), out var position, out var rotation, out float fov))
                throw new InvalidOperationException("The geography has no guided flight.");
            return (position, rotation, fov);
        });
    }

    // Hold the guided flight at one pose. Use 84 frames for two 7x6 cycles.
    // The reference run keeps HDRP TAA and turns off only cloud history.
    public static Task<string> Stability(string name, int width, int frames, int mode, bool temporal)
    {
        if (!Enum.IsDefined(typeof(CloudSampling), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (frames < 72) throw new ArgumentOutOfRangeException(nameof(frames));
        return Journey(name, width, frames, 1, .913f, 0, (voyage, _) =>
        {
            if (!voyage.TourPose(36f, out var p, out var rotation, out float fov))
                throw new InvalidOperationException("The geography has no guided flight.");
            return (p, rotation, fov);
        }, (CloudSampling)mode, temporal);
    }

    // The same camera path for sparse reconstruction and the full-trace control.
    public static async Task<string> Turn(string name, int width, int frames, int mode, bool temporal, bool roll)
    {
        if (!Enum.IsDefined(typeof(CloudSampling), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || world.UseLegacyRenderer || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var original = world.column;
        var copy = Object.Instantiate(original);
        try
        {
            copy.sampling = (CloudSampling)mode;
            copy.temporalReconstruction = temporal;
            world.column = copy;
            return await Capture(name, width, CloudFlightPath.Surf, frames, 1, true,
                (int)CloudTechnique.Sculpted, (int)CloudQuality.Game, 0, 1, timeOfDay: .913f,
                customPose: (camera, i) =>
                {
                    float u = roll ? .53f + i / 140f : .13f + i / 150f;
                    CloudFlightPath.Pose(camera, CloudFlightPath.Surf, u);
                    camera.fieldOfView = 58;
                });
        }
        finally
        {
            world.column = original;
            Object.DestroyImmediate(copy);
        }
    }

    // Run the measured workload on one sampling mode, without changing the user's profile.
    private enum Workload { Suite, FourK, Tour, Surf }
    public static Task<string> SamplingSuite(string name, int mode) => Measure(name, mode, Workload.Suite);
    public static Task<string> FourK(string name, int mode) => Measure(name, mode, Workload.FourK);
    public static Task<string> FourKTour(string name, int mode) => Measure(name, mode, Workload.Tour);
    public static Task<string> FourKSurf(string name, int mode) => Measure(name, mode, Workload.Surf);

    private static async Task<string> Measure(string name, int mode, Workload workload)
    {
        if (!Enum.IsDefined(typeof(CloudSampling), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || world.UseLegacyRenderer || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var original = world.column;
        var copy = Object.Instantiate(original);
        var report = new List<string>();
        try
        {
            copy.temporalReconstruction = true;
            copy.sampling = (CloudSampling)mode;
            world.column = copy;
            const int frames = 156, batch = -12, game = (int)CloudQuality.Game;
            const float evening = .913f;
            async Task Record(Task<string> test)
            {
                string summary = await test;
                report.Add(summary.Split(new[] { " / " }, StringSplitOptions.None)
                    .FirstOrDefault(s => s.StartsWith("ClouDream Vertical Clouds", StringComparison.Ordinal)) ?? summary);
            }

            if (workload == Workload.Surf)
            {
                await Record(Run(name+"4KSurf",3840,CloudFlightPath.Surf,frames,batch,true,(int)CloudTechnique.Sculpted,game));
                return string.Join("\n", report);
            }
            if (workload == Workload.Suite)
            {
                await Record(Crossing(name+"Cross",1920,frames,batch,50,evening,false,true,game));
                foreach (int route in new[] { CloudFlightPath.Surf, CloudFlightPath.Core, CloudFlightPath.Ascent })
                    await Record(Run(name+"Route"+route,1920,route,frames,batch,true,(int)CloudTechnique.Sculpted,game));
                foreach (int start in new[] { 32, 131 })
                    await Record(Tour(name+start,1920,start,frames,30,batch,evening));
            }
            if (workload != Workload.Tour)
                await Record(Crossing(name+"4K",3840,frames,batch,50,evening,false,true,game));
            await Record(Tour(name+"4K32",3840,32,96,30,batch,evening));
            return string.Join("\n", report);
        }
        finally
        {
            world.column = original;
            Object.DestroyImmediate(copy);
        }
    }

    // Compare the same camera and weather twice. Positive sections are tour
    // seconds, negative sections are flight route IDs (-5 Surf, -6 Core, -7 Ascent).
    public static async Task<string> ProfilePair(string name, int width, int section, int frames, bool temporalFirst)
    {
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || world.UseLegacyRenderer || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var original = world.column;
        var copy = Object.Instantiate(original);
        var result = new List<string>();
        try
        {
            world.column = copy;
            for (int i = 0; i < 2; ++i)
            {
                bool temporal = (i == 0) == temporalFirst;
                copy.temporalReconstruction = temporal;
                string folder = name + (temporal ? "-temporal" : "-full");
                string timing = section >= 0
                    ? await Tour(folder, width, section, frames, 30, -1, .913f)
                    : await Run(folder, width, -section, frames, -1, true,
                        (int)CloudTechnique.Sculpted, (int)CloudQuality.Game);
                result.Add(folder + " " + timing);
            }
            return string.Join("\n", result);
        }
        finally
        {
            world.column = original;
            Object.DestroyImmediate(copy);
        }
    }

    // Samples the guided flight at 20 Hz without rendering: island clearance (grass and
    // rock, overlook eyes stand 16 m above their grass by design), pitch, turn rate and speed.
    public static string TourCheck()
    {
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var geo = world.column.geography
            ? world.column.geography
            : UnityEditor.AssetDatabase.LoadAssetAtPath<CloudGeographyProfile>("Assets/ClouDream/LayeredClouds/Data/Voyage Geography.asset");
        if (!geo) throw new InvalidOperationException("Assign a Cloud geography to the column profile.");
        var voyage = CloudVoyage.Spawn(world, geo, HideFlags.HideAndDontSave);
        try
        {
            var islands = voyage.GetComponentsInChildren<CloudVoyageIsland>();
            float length = voyage.TourSeconds, dt = .05f;
            var report = new System.Text.StringBuilder();
            report.AppendLine(F($"tour {length:0.0} s, {islands.Length} islands"));
            report.AppendLine("arrivals " + string.Join(", ", voyage.TourArrivals().Select(a => F($"{a.place}@{a.seconds:0.0}"))));
            var worst = new (float clearance, float t)[islands.Length];
            for (int i = 0; i < worst.Length; i++) worst[i] = (float.MaxValue, 0);
            float maxPitch = 0, pitchAt = 0, maxYaw = 0, yawAt = 0, maxSpeed = 0, speedAt = 0, maxPitchRate = 0, pitchRateAt = 0;
            Vector3 lastPosition = default;
            Vector2 lastAngles = default;
            for (int k = 0; k * dt <= length; k++)
            {
                float t = k * dt;
                if (!voyage.TourPose(t, out var position, out var rotation, out _)) continue;
                for (int i = 0; i < islands.Length; i++)
                {
                    float c = Clearance(islands[i], position);
                    if (c < worst[i].clearance) worst[i] = (c, t);
                }
                Vector3 forward = rotation * Vector3.forward;
                var angles = new Vector2(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(forward.y, -1, 1)) * Mathf.Rad2Deg);
                if (Mathf.Abs(angles.y) > maxPitch) (maxPitch, pitchAt) = (Mathf.Abs(angles.y), t);
                if (k > 0)
                {
                    float yawRate = Mathf.Abs(Mathf.DeltaAngle(lastAngles.x, angles.x)) / dt;
                    float pitchRate = Mathf.Abs(angles.y - lastAngles.y) / dt;
                    float speed = Vector3.Distance(position, lastPosition) / dt * .001f;
                    if (yawRate > maxYaw) (maxYaw, yawAt) = (yawRate, t);
                    if (pitchRate > maxPitchRate) (maxPitchRate, pitchRateAt) = (pitchRate, t);
                    if (speed > maxSpeed) (maxSpeed, speedAt) = (speed, t);
                }
                lastPosition = position;
                lastAngles = angles;
            }
            report.AppendLine(F($"max |pitch| {maxPitch:0.0} deg at {pitchAt:0.0} s, max turn {maxYaw:0.0} deg/s at {yawAt:0.0} s"));
            report.AppendLine(F($"max pitch rate {maxPitchRate:0.0} deg/s at {pitchRateAt:0.0} s, max speed {maxSpeed:0.00} km/s at {speedAt:0.0} s"));
            for (int i = 0; i < islands.Length; i++)
                report.AppendLine(F($"{islands[i].name}: min clearance {worst[i].clearance:0} m at {worst[i].t:0.0} s (place {voyage.TourPlace(worst[i].t)})"));
            return report.ToString();
        }
        finally
        {
            voyage.Release();
        }
    }

    // Metres from a point to an island: above the grass, beside the rim or below the rock.
    private static float Clearance(CloudVoyageIsland island, Vector3 point)
    {
        Vector3 o = island.transform.position;
        var local = new Vector2(point.x - o.x, point.z - o.z);
        float r = local.magnitude, rim = island.radiusMetres;
        float top = r < rim ? island.Ground(local).y : o.y;
        float bottom = o.y - island.depthMetres;
        float vertical = point.y >= top ? point.y - top : point.y <= bottom ? bottom - point.y : -Mathf.Min(top - point.y, point.y - bottom);
        if (r < rim) return vertical;
        return vertical < 0 ? r - rim : Mathf.Sqrt((r - rim) * (r - rim) + vertical * vertical);
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static async Task<string> Journey(string name, int width, int frames, int stride, float timeOfDay, int startFrame,
        Func<CloudVoyage, int, (Vector3 position, Quaternion rotation, float fov)> pose,
        CloudSampling? sampling = null, bool temporal = true)
    {
        if (float.IsNaN(timeOfDay) || timeOfDay < 0 || timeOfDay > 2) throw new ArgumentOutOfRangeException(nameof(timeOfDay));
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        var cam = Camera.main;
        if (!world || !world.column || !cam || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        // The shipped column profile carries the geography. Fall back to the asset if it was switched off.
        var geo = world.column.geography
            ? world.column.geography
            : UnityEditor.AssetDatabase.LoadAssetAtPath<CloudGeographyProfile>("Assets/ClouDream/LayeredClouds/Data/Voyage Geography.asset");
        if (!geo) throw new InvalidOperationException("Assign a Cloud geography to the column profile.");
        var original = world.column;
        var profile = Object.Instantiate(original);
        profile.geography = geo;
        if (sampling.HasValue)
        {
            profile.sampling = sampling.Value;
            profile.temporalReconstruction = temporal;
        }
        CloudVoyage voyage = null;
        try
        {
            world.column = profile;
            voyage = CloudVoyage.Spawn(world, geo, HideFlags.HideAndDontSave);
            voyage.Attach(cam);
            return await Capture(name, width, 0, frames, stride, true, (int)CloudTechnique.Sculpted, (int)CloudQuality.Game,
                startFrame, 1, timeOfDay: timeOfDay, customPose: (camera, frame) =>
                {
                    var p = pose(voyage, frame);
                    camera.fieldOfView = p.fov;
                    camera.transform.SetPositionAndRotation(p.position, p.rotation);
                });
        }
        finally
        {
            world.column = original;
            if (voyage) voyage.Release();
            Object.DestroyImmediate(profile);
        }
    }

    private static async Task<string> Capture(string name, int width, int route, int frames, int stride, bool taa, int method,
        int quality, int startFrame, float step, float? timeOfDay = null, float sideMetres = 0, bool reverse = false,
        Action<Camera, int> customPose = null)
    {
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name == "." || name == ".." || width < 64 || width > SystemInfo.maxTextureSize ||
            route < 0 || route >= CloudFlightPath.Count || frames < 2 || stride == 0 ||
            (stride == -12 && frames % 12 != 0) ||
            !Enum.IsDefined(typeof(CloudTechnique), method) || !Enum.IsDefined(typeof(CloudQuality), quality))
            throw new ArgumentException("Supply a safe output folder, valid dimensions, stride and rendering options.");
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || world.UseLegacyRenderer || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var cam = Camera.main;
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        var volume = world.layeredPassVolume;
        var oldTarget = volume.targetCamera;
        var oldAA = hd.antialiasing;
        var oldDither = hd.dithering;
        var oldPos = cam.transform.position;
        var oldRot = cam.transform.rotation;
        var oldFov = cam.fieldOfView;
        var oldAspect = cam.aspect;
        var oldTime = world.TimeOfDay;
        var oldProfile = world.column;
        var oldEnabled = cam.enabled;
        var oldProfiler = Profiler.enabled;
        var oldGpu = Profiler.GetAreaEnabled(ProfilerArea.GPU);
        var profile = Object.Instantiate(oldProfile);
        var rt = new RenderTexture(width, width*9/16, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var image = stride > 0 ? new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false) : null;
        var request = new RenderPipeline.StandardRequest { destination = rt };
        var directory = Path.Combine("Screenshots", "Column",name);
        var markers = taa && method == (int)CloudTechnique.Sculpted && quality == (int)CloudQuality.Game &&
                      profile.temporalReconstruction
            ? new[]{"ClouDream Vertical Clouds", "ClouDream Weather", "ClouDream Trace", "ClouDream Temporal Resolve"}
            : new[]{"ClouDream Vertical Clouds", "ClouDream Weather", "ClouDream Trace"};
        var recorders = new ProfilerRecorder[markers.Length];
        try
        {
            Directory.CreateDirectory(directory);
            cam.enabled = false;
            volume.targetCamera = cam;
            cam.aspect = rt.width/(float)rt.height;
            hd.antialiasing = taa ? HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing : HDAdditionalCameraData.AntialiasingMode.None;
            if (!taa) hd.dithering = false;
            HDCamera.GetOrCreate(cam).Reset();
            world.column = profile;
            profile.technique = (CloudTechnique)method;
            profile.quality = (CloudQuality)quality;
            world.TimeOfDay = timeOfDay ?? CloudFlightPath.TimeOfDay(route);
            rt.Create();
            if (stride < 0)
            {
                Profiler.enabled = true;
                Profiler.SetAreaEnabled(ProfilerArea.GPU, true);
            }
            // -12 submits a continuous block to keep the GPU busy during Editor
            // timing. Report block averages only, never individual frame spikes.
            int batch = stride == -12 ? 12 : 1;
            int discard = batch == 1 ? 8 : 4;
            // GPU timestamps arrive several frames late. Keep submitting
            // complete batches at the last pose until the recorded window
            // has reached the CPU. Never include padding in the result.
            int padding = batch > 1 ? 4 * batch : 0;
            for (int i = batch == 1 ? -24 : -72; i < frames + padding; i++)
            {
                if (i == -discard * batch && stride < 0)
                    for (int j = 0; j < markers.Length; j++)
                        recorders[j] = ProfilerRecorder.StartNew(ProfilerCategory.Render, markers[j], frames + 32,
                            ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame);
                int frame = Mathf.Max(0, startFrame + Mathf.Min(i, frames-1));
                if (customPose != null) customPose(cam, frame);
                else
                {
                    float u = frame * step;
                    CloudFlightPath.Pose(cam,route,reverse ? 1-u : u);
                    if (reverse) cam.transform.rotation = Quaternion.LookRotation(-cam.transform.forward,Vector3.up);
                    cam.transform.position += Vector3.forward * sideMetres;
                }
                RenderPipeline.SubmitRenderRequest(cam,request);
                if (stride > 0 && i >= 0 && i % stride == 0)
                {
                    var old = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = rt;
                        image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                        File.WriteAllBytes(Path.Combine(directory,$"{i:D4}.png"), image.EncodeToPNG());
                    }
                    finally { RenderTexture.active = old; }
                }
                if ((i + 1) % batch != 0) continue;
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
                var next = new TaskCompletionSource<bool>();
                void Tick()
                {
                    UnityEditor.EditorApplication.update -= Tick;
                    next.SetResult(true);
                }
                UnityEditor.EditorApplication.update += Tick;
                await next.Task;
            }
            if (stride >= 0) return directory;
            var summary = new List<string>();
            if (batch > 1) summary.Add($"{batch}-pose block means");
            for(int j = 0; j < markers.Length; j++)
            {
                var samples = new List<ProfilerRecorderSample>();
                if (recorders[j].Valid) recorders[j].CopyTo(samples);
                var ms = samples.Skip(discard).Take(frames / batch).Where(x => x.Count == batch && x.Value > 0)
                    .Select(x => x.Value / (1000000.0 * batch)).ToArray();
                File.WriteAllLines(Path.Combine(directory, markers[j]+".csv"),ms.Select(x=>x.ToString("F6",CultureInfo.InvariantCulture)));
                Array.Sort(ms);
                int n = ms.Length;
                string warning = n == frames / batch ? "" : $" INCOMPLETE (expected {frames / batch})";
                summary.Add(n < 1 ? markers[j]+$" unavailable {recorders[j].Valid} {samples.Count} {string.Join(",",samples.Take(12).Select(v=>v.Count+"="+v.Value))} frame:{Time.frameCount}" :
                    $"{markers[j]} n={n} p50={ms[n/2]:F3}, p95={ms[(int)(n*.95)]:F3}, max={ms[n-1]:F3} ms{warning}");
            }
            return string.Join(" / ",summary);
        }
        finally
        {
            foreach (var recorder in recorders) if (recorder.Valid) recorder.Dispose();
            if (stride < 0)
            {
                Profiler.SetAreaEnabled(ProfilerArea.GPU,oldGpu);
                Profiler.enabled = oldProfiler;
            }
            cam.transform.SetPositionAndRotation(oldPos,oldRot);
            cam.fieldOfView = oldFov;
            cam.ResetAspect();
            if (!Mathf.Approximately(cam.aspect,oldAspect)) cam.aspect = oldAspect;
            hd.antialiasing = oldAA;
            hd.dithering = oldDither;
            HDCamera.GetOrCreate(cam).Reset();
            volume.targetCamera = oldTarget;
            world.TimeOfDay = oldTime;
            world.column = oldProfile;
            cam.enabled = oldEnabled;
            Object.DestroyImmediate(rt);
            if(image) Object.DestroyImmediate(image);
            Object.DestroyImmediate(profile);
        }
    }
}
