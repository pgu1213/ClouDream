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
    static void Pose(Camera c, int route, float u)
    {
        switch (route)
        {
            case 0: // 221 m/s along the bank, traversing its rim.
                c.transform.SetPositionAndRotation(new Vector3(-500 + 2200*u, 4300 + 350*Mathf.Sin(2.8f*u), 2400 + 300*u),
                    Quaternion.Euler(7 + 6*Mathf.Sin(1.8f*u),82 + 22*Mathf.Sin(1.6f*u),0));
                break;
            case 1: // 85 m/s ascent over a low deck.
                c.transform.SetPositionAndRotation(new Vector3(37,144 + 850*u,0), Quaternion.Euler(4 + u*16, 48*u,0));
                break;
            case 2: // Accelerated climb through both limits, turning continuously.
                c.transform.SetPositionAndRotation(new Vector3(1300,-5500 + 132000*u,-2450),
                    Quaternion.Euler(Mathf.Lerp(-38,52,u),u*720,0));
                break;
            case 3: // Fly out of a dense core while looking toward the light.
                c.transform.SetPositionAndRotation(new Vector3(1300 + 2600*u, 77000 - 1000*u,-2450),
                    Quaternion.Euler(-12 + 24*u, 72 + 45*u,0));
                break;
            case 4: // Slow orbit near the highest banks.
                c.transform.SetPositionAndRotation(new Vector3(1300 + 300*u,110000,-2450),
                    Quaternion.Euler(25,32 + 120*u,0));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(route));
        }
    }

    // u is normalized route time. A negative stride gives GPU timings only.
    public static async Task<string> Run(string name, int width, int route, int frames, int stride, bool taa, int method)
    {
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        if (!world || !world.column || world.UseLegacyRenderer || Application.isPlaying)
            throw new InvalidOperationException("Open ClouDreamSky with Cloud Column enabled in Edit mode.");
        var cam = Camera.main;
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        var volume = world.layeredPassVolume;
        var oldTarget = volume.targetCamera;
        var oldAA = hd.antialiasing;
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
            cam.fieldOfView = route == 1 ? 38.45f : 58;
            hd.antialiasing = taa ? HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing : HDAdditionalCameraData.AntialiasingMode.None;
            world.column = profile;
            profile.technique = (CloudTechnique)method;
            world.TimeOfDay = route == 0 || route == 3 ? 1 : route == 4 ? 2 : 0;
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
                float u = Mathf.Max(0,i)/(float)(frames-1);
                Pose(cam,route,u);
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
