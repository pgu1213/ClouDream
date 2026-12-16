// Unity Pipeline run_script entry. Uses the real HDRP pass, no off-line cloud model.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClouDream.LayeredClouds;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

public static class Validate
{
    public static string Run()
    {
        var world = Object.FindAnyObjectByType<LayeredCloudWorld>();
        var cam = Camera.main;
        if (Application.isPlaying || !world || !cam || world.UseLegacyRenderer || !world.column)
            throw new InvalidOperationException("Open ClouDreamSky in Edit mode, with Cloud Column enabled.");
        var diagnostics = ShaderUtil.GetShaderMessages(Resources.Load<Shader>("CloudColumnView"))
            .Concat(ShaderUtil.GetComputeShaderMessages(Resources.Load<ComputeShader>("CloudColumn"))).ToArray();
        if (diagnostics.Length > 0)
            throw new InvalidOperationException(string.Join(", ", diagnostics.Select(x => x.message + " line " + x.line)));
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        var oldAA = hd.antialiasing;
        var oldDither = hd.dithering;
        var oldAspect = cam.aspect;
        var oldFov = cam.fieldOfView;
        var oldPos = cam.transform.position;
        var oldRot = cam.transform.rotation;
        var oldOrigin = world.OriginOffsetMetres;
        var oldClearings = world.clearings;
        var oldProfile = world.column;
        var oldTime = world.TimeOfDay;
        var profile = Object.Instantiate(oldProfile);
        var target = new RenderTexture(853, 479, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        var request = new RenderPipeline.StandardRequest { destination = target };
        const string directory = "Screenshots/Column/Validate";
        var report = new List<string>();
        bool failed = false;
        try
        {
            Directory.CreateDirectory(directory);
            target.Create();
            cam.aspect = target.width / (float)target.height;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            hd.dithering = false;
            world.column = profile;
            world.TimeOfDay = 1;
            world.OriginOffsetMetres = Vector3.zero;
            world.clearings = Array.Empty<LayeredCloudWorld.Clearing>();
            profile.quality = CloudQuality.Game;
            profile.technique = CloudTechnique.Sculpted;
            CloudColumnProfile.ApplyView(cam, 0);
            var start = cam.transform.position;
            RenderPipeline.SubmitRenderRequest(cam, request);
            byte[] initial = Capture(0);

            // Each sign combination changes several faces of both grids at once.
            // Compare incremental motion against forcing complete regeneration.
            float maxSlabError = 0, maxFlightError = 0;
            foreach (var offset in new[] {
                new Vector3(75.2f, -130.25f, -87.5f),
                new Vector3(725.1f, 1040, -1350),
                new Vector3(-4650, -4650, 3250),
                new Vector3(-12000.75f, -375.25f, -8000),
                new Vector3(75, 16000.5f, 14200),
                new Vector3(-31000, 36600, -22800),
                new Vector3(-94000, 104750, -98500),
                Vector3.zero })
            {
                // Compare both a moving pair and a settled pair. The directional
                // light filter depends on the previous pose even with TAA off.
                Vector3 previous = cam.transform.position;
                cam.transform.position = start + offset;
                var moving = Capture(inFlight: true);
                var settled = Capture(inFlight: true);
                cam.transform.position = previous;
                RenderPipeline.SubmitRenderRequest(cam, request);
                cam.transform.position = start + offset;
                profile.Refresh();
                maxFlightError = Mathf.Max(maxFlightError, Difference(moving, Capture(inFlight: true)));
                maxSlabError = Mathf.Max(maxSlabError, Difference(settled, Capture(inFlight: true)));
            }
            Check("moving slabs vs full", maxFlightError);
            Check("slabs vs full", maxSlabError);
            Check("return", Difference(initial, Capture()));

            var shift = new Vector3(65536, -32768, -65536);
            world.OriginOffsetMetres = shift;
            cam.transform.position = start - shift;
            Check("origin shift", Difference(initial, Capture()));
            world.OriginOffsetMetres = Vector3.zero;
            cam.transform.position = start;
            profile.seed ^= 0x3d4b5;
            Check("seed delta", Difference(initial, Capture()), true);
            profile.seed = oldProfile.seed;
            Check("restore seed", Difference(initial, Capture()));
            CloudColumnProfile.ApplyView(cam, 2);
            var connected = Capture();
            profile.connectedFronts = 0;
            Check("front delta", Difference(connected, Capture()), true);
            profile.connectedFronts = oldProfile.connectedFronts;
            Check("restore fronts", Difference(connected, Capture()));
            CloudColumnProfile.ApplyView(cam, 0);
            var keys = profile.biomes;
            profile.biomes = new[] { new CloudColumnProfile.Biome("Dry", 0, 0, 0, 0) };
            profile.Refresh();
            Check("biome delta", Difference(initial, Capture()), true);
            profile.biomes = keys.Reverse().ToArray();
            profile.Refresh();
            Check("sorted keys", Difference(initial, Capture()));
            profile.biomes = keys;
            profile.Refresh();
            var regions = profile.regions;
            profile.regions = new[]
            {
                new CloudColumnProfile.Region
                {
                    centreKm = start * .001f, radiiKm = new Vector3(8, 5, 5),
                    coverage = .94f, towers = 1, expansionKm = 2
                }
            };
            profile.Refresh();
            Check("regional storm", Difference(initial, Capture(9)), true);
            world.clearings = new[]
            {
                new LayeredCloudWorld.Clearing { centre = cam.transform, radiusMetres = 1500 }
            };
            var cleared = Capture(10);
            world.clearings = Array.Empty<LayeredCloudWorld.Clearing>();
            Check("island clearance", Difference(cleared, Capture()), true);
            profile.regions = regions;
            profile.Refresh();
            Check("region reset", Difference(initial, Capture()));
            var other = new GameObject("Cloud test camera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var second = other.AddComponent<Camera>();
                second.CopyFrom(cam);
                second.enabled = false;
                hd.CopyTo(other.AddComponent<HDAdditionalCameraData>());
                CloudColumnProfile.ApplyView(second, 7);
                second.aspect = cam.aspect;
                RenderPipeline.SubmitRenderRequest(second, request);
                var above = Capture(-1, second);
                Check("second camera delta", Difference(initial, above), true);
                Check("first camera return", Difference(initial, Capture()));
                Check("second camera return", Difference(above, Capture(-1, second)));
            }
            finally { Object.DestroyImmediate(other); }

            float error = 0;
            for (int index = 1; index < 9; index++)
            {
                CloudColumnProfile.ApplyView(cam, index);
                byte[] first = Capture(index);
                CloudColumnProfile.ApplyView(cam, 0);
                RenderPipeline.SubmitRenderRequest(cam, request);
                CloudColumnProfile.ApplyView(cam, index);
                error = Mathf.Max(error, Difference(first, Capture()));
            }
            Check("revisit presets", error);
            // Grow beyond the editor window, switch aspect and shrink again.
            // Check the whole perimeter, including pixels outside the old viewport.
            CloudColumnProfile.ApplyView(cam, 0);
            world.TimeOfDay = 0;
            foreach (var size in new[] { (1920,1080), (512,384), (720,1280), (3440,1440),
                                         (3840,2160), (1280,720), (853,479) })
            {
                var (width, height) = size;
                target.Release();
                target.width = width;
                target.height = height;
                target.Create();
                image.Reinitialize(width, height);
                cam.aspect = width/(float)height;
                byte[] bytes = Capture();
                int black = 0;
                for (int y = 0; y < height; y += 3)
                for (int x = 0; x < width; x += 3)
                {
                    int i = (y * width + x) * 3;
                    if (bytes[i] + bytes[i+1] + bytes[i+2] < 32) black++;
                }
                if (black > 0)
                {
                    report.Add($"{width}x{height} black pixels {black} FAILED");
                    failed = true;
                }
            }
            world.TimeOfDay = 1;
            Check("resize return", Difference(initial, Capture()));
            File.WriteAllLines(Path.Combine(directory, "report.txt"), report);
            if (failed) throw new InvalidOperationException(string.Join(", ", report));
            return string.Join(", ", report);
        }
        finally
        {
            world.OriginOffsetMetres = oldOrigin;
            world.clearings = oldClearings;
            world.column = oldProfile;
            world.TimeOfDay = oldTime;
            cam.transform.SetPositionAndRotation(oldPos, oldRot);
            cam.fieldOfView = oldFov;
            cam.ResetAspect();
            if (!Mathf.Approximately(cam.aspect, oldAspect)) cam.aspect = oldAspect;
            hd.antialiasing = oldAA;
            hd.dithering = oldDither;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(profile);
        }

        byte[] Capture(int save = -1, Camera source = null, bool inFlight = false)
        {
            // Give static comparisons the same incoming velocity at both visits.
            var view = source ? source : cam;
            if (!inFlight) RenderPipeline.SubmitRenderRequest(view, request);
            RenderPipeline.SubmitRenderRequest(view, request);
            var original = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                if (save >= 0) File.WriteAllBytes(Path.Combine(directory, save + ".png"), image.EncodeToPNG());
                return image.GetRawTextureData();
            }
            finally { RenderTexture.active = original; }
        }

        void Check(string name, float delta, bool different = false)
        {
            bool ok = different ? delta > 2 : delta < .1f;
            report.Add(name + $" {delta:F4}" + (ok ? "" : " FAILED"));
            if (!ok) failed = true;
        }
    }

    static float Difference(byte[] a, byte[] b)
    {
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (float)sum / a.Length;
    }
}
