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

    // Look review of the world-fixed geography slice: launch (0), mid valley (1), arrival (2).
    // The islands are HideAndDontSave, the column profile is a copy, the far clip is restored.
    public static async Task<string> Voyage(string name, int width, int view, float timeOfDay)
    {
        if (view < 0 || view > 2) throw new ArgumentOutOfRangeException(nameof(view));
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        var cam = Camera.main;
        if (!world || !world.column || !cam || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        const string path = "Assets/ClouDream/LayeredClouds/Data/Voyage Geography.asset";
        var geo = UnityEditor.AssetDatabase.LoadAssetAtPath<CloudGeographyProfile>(path);
        if (!geo)
        {
            geo = ScriptableObject.CreateInstance<CloudGeographyProfile>();
            UnityEditor.AssetDatabase.CreateAsset(geo, path);
        }
        var original = world.column;
        var oldFar = cam.farClipPlane;
        var profile = Object.Instantiate(original);
        profile.geography = geo;
        GameObject village = null, overlook = null;
        try
        {
            Vector3 v = geo.villageKm * 1000 - world.OriginOffsetMetres, o = geo.overlookKm * 1000 - world.OriginOffsetMetres;
            var toward = Vector3.ProjectOnPlane(v - o, Vector3.up).normalized;
            village = Island("Voyage village", CloudVoyageIsland.Kind.Village, v, -toward, 1150, 1550, 30, 90, 6);
            overlook = Island("Voyage overlook", CloudVoyageIsland.Kind.Overlook, o, toward, 240, 330, 0, 8, 2.2f);
            var eye = overlook.GetComponent<CloudVoyageIsland>().Lookout(16);
            Vector3 position, target = v + Vector3.up * 120;
            float fov;
            Quaternion bias = Quaternion.identity;
            switch (view)
            {
                case 0: position = eye; fov = 42; bias = Quaternion.Euler(-3, 5, 0); break;
                case 1: position = Vector3.Lerp(eye, v, .5f) - Vector3.Cross(Vector3.up, toward) * 900 + Vector3.up * 350; fov = 50; break;
                default: position = v - Quaternion.Euler(0, 28, 0) * toward * 2700 + Vector3.up * 260; target = v + Vector3.up * 40; fov = 52; break;
            }
            var rotation = Quaternion.LookRotation(target - position) * bias;
            cam.farClipPlane = 80000;
            world.column = profile;
            return await Capture(name, width, 0, 2, 1, true, (int)CloudTechnique.Sculpted, (int)CloudQuality.Game, 0, 1,
                timeOfDay: timeOfDay, customPose: (camera, frame) =>
                {
                    camera.fieldOfView = fov;
                    camera.transform.SetPositionAndRotation(position, rotation);
                });
        }
        finally
        {
            world.column = original;
            cam.farClipPlane = oldFar;
            if (village) Object.DestroyImmediate(village);
            if (overlook) Object.DestroyImmediate(overlook);
            Object.DestroyImmediate(profile);
        }
    }

    // Free pose (km, degrees) over the slice, with or without the fixed geography.
    public static async Task<string> VoyageProbe(string name, int width, float x, float y, float z, float pitch, float yaw,
        float fov, bool geography, float timeOfDay)
    {
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        var cam = Camera.main;
        if (!world || !world.column || !cam || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var geo = UnityEditor.AssetDatabase.LoadAssetAtPath<CloudGeographyProfile>("Assets/ClouDream/LayeredClouds/Data/Voyage Geography.asset");
        var original = world.column;
        var oldFar = cam.farClipPlane;
        var profile = Object.Instantiate(original);
        profile.geography = geography ? geo : null;
        try
        {
            cam.farClipPlane = 80000;
            world.column = profile;
            var position = new Vector3(x, y, z) * 1000 - world.OriginOffsetMetres;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            return await Capture(name, width, 0, 2, 1, true, (int)CloudTechnique.Sculpted, (int)CloudQuality.Game, 0, 1,
                timeOfDay: timeOfDay, customPose: (camera, frame) =>
                {
                    camera.fieldOfView = fov;
                    camera.transform.SetPositionAndRotation(position, rotation);
                });
        }
        finally
        {
            world.column = original;
            cam.farClipPlane = oldFar;
            Object.DestroyImmediate(profile);
        }
    }

    private static GameObject Island(string name, CloudVoyageIsland.Kind kind, Vector3 position, Vector3 facing,
        float radius, float depth, int houses, int trees, float treeScale)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        go.SetActive(false);
        go.transform.position = position;
        var island = go.AddComponent<CloudVoyageIsland>();
        island.kind = kind;
        island.facing = facing;
        island.radiusMetres = radius;
        island.depthMetres = depth;
        island.houses = houses;
        island.trees = trees;
        island.treeScale = treeScale;
        go.SetActive(true);
        return go;
    }

    private static async Task<string> Capture(string name, int width, int route, int frames, int stride, bool taa, int method,
        int quality, int startFrame, float step, float? timeOfDay = null, float sideMetres = 0, bool reverse = false,
        Action<Camera, int> customPose = null)
    {
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name == "." || name == ".." || width < 64 || width > SystemInfo.maxTextureSize ||
            route < 0 || route >= CloudFlightPath.Count || frames < 2 || stride == 0 ||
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
        var markers = new[]{"ClouDream Vertical Clouds", "ClouDream Weather", "ClouDream Trace"};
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
            for (int i = -24; i < frames; i++)
            {
                if (i == -8 && stride < 0)
                    for (int j = 0; j < markers.Length; j++)
                        recorders[j] = ProfilerRecorder.StartNew(ProfilerCategory.Render, markers[j], frames + 32,
                            ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame);
                int frame = Mathf.Max(0, startFrame + i);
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
            for(int j = 0; j < markers.Length; j++)
            {
                var samples = new List<ProfilerRecorderSample>();
                if (recorders[j].Valid) recorders[j].CopyTo(samples);
                var ms = samples.Skip(8).Where(x=>x.Count==1 && x.Value>0).Select(x=>x.Value/1000000.0).ToArray();
                File.WriteAllLines(Path.Combine(directory, markers[j]+".csv"),ms.Select(x=>x.ToString("F6",CultureInfo.InvariantCulture)));
                Array.Sort(ms);
                int n = ms.Length;
                summary.Add(n < 1 ? markers[j]+$" unavailable {recorders[j].Valid} {samples.Count} {string.Join(",",samples.Take(12).Select(v=>v.Count+"="+v.Value))} frame:{Time.frameCount}" :
                    $"{markers[j]} n={n} p50={ms[n/2]:F3}, p95={ms[(int)(n*.95)]:F3}, max={ms[n-1]:F3} ms");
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
