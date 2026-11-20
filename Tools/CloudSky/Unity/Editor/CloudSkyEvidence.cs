using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public static class CloudSkyEvidence
    {
        [Serializable]
        public class CaptureEvidence
        {
            public string Label;
            public int Frame;
            public int RenderFrames;
            public Vector3 Position;
            public Vector3 Rotation;
            public Vector3 Region;
            public int Nodes;
            public int Upper;
            public int MaximumBinCount;
            public int Samples;
            public float RenderScale;
            public float TraceDistance;
            public float MinWidth;
            public float MaxWidth;
            public string Source;
            public bool GPUError;
            public int NonFinite;
            public int Pixels;
            public float AlphaCoverage005;
        }

        private static CloudProceduralRenderer field;
        private static CloudFieldFlightCamera flight;
        private static CloudConstantEnvironmentSource environment;
        private static Vector3 home;
        private static Quaternion rotation;
        private static Bounds nearestCloud;
        private static string output;
        private static int phase;
        private static int startedFrame;
        private static bool requested;
        private static DateTime requestedAt;
        private static readonly string[] names = { "Sky_Forward", "Sky_Reverse", "Sky_Left", "Sky_Right", "Sky_Above", "Sky_Inside",
            "Sky_FarRegion", "Compare_Full", "Compare_Half", "Compare_Quarter", "Seam_A", "Seam_B", "Sky_Empty", "Sky_Returned_Default" };

        /// <summary>Resolve only the explicitly selected source set; source assets remain independent and are never overwritten.</summary>
        public static CloudTransferAsset[] Sources(string label)
        {
            CloudTransferAsset[] assets = new CloudTransferAsset[3];
            int index = 0;
            foreach (string id in new string[] { "S02", "M01", "L02" })
            {
                string path = "Assets/CloudSkyEnvironment/Data/" + label + "/" + id + "/Cloud.asset";
                if (label == "Full") { path = "Assets/CloudVolumeTransfer/Data/" + id + "/Cloud.asset"; }
                assets[index] = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(path);
                index++;
            }
            return assets;
        }

        /// <summary>Begin a fixed360-degree/interior/distant-region/source-resolution/streaming-seam sequence in actual Play.</summary>
        public static void Begin(string folder)
        {
            output = folder;
            Directory.CreateDirectory(output + "/01_Captures");
            Directory.CreateDirectory(output + "/02_Validation");
            field = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            flight = field.GetComponent<CloudFieldFlightCamera>();
            environment = field.Environment as CloudConstantEnvironmentSource;
            field.GetComponent<CloudSkyCruise>().Cruise = false;
            flight.ResetView();
            home = field.transform.position;
            rotation = field.transform.rotation;
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < field.Formation.Nodes.Length; index++)
            {
                Vector4 recipe = field.Formation.Nodes[index].KindSeedDensityLayer;
                if (recipe.x != 1 || recipe.w != 1) { continue; }
                Bounds box = field.Formation.NodeBounds[index];
                float distance = box.center.x * box.center.x + box.center.z * box.center.z;
                if (distance < nearest)
                {
                    nearest = distance;
                    nearestCloud = box;
                }
            }
            phase = 0;
            Configure();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Change the camera or data budget only; no cloud is moved to improve any particular view.</summary>
        private static void Configure()
        {
            field.Sources = Sources("Compact");
            field.SetQuality(1);
            field.UseDistanceLod = true;
            field.SuspendStreaming = false;
            environment.CoverageMultiplier = 1;
            field.transform.position = home;
            field.transform.rotation = rotation;
            if (phase == 1) { field.transform.rotation = Quaternion.AngleAxis(180, Vector3.up) * rotation; }
            if (phase == 2) { field.transform.rotation = Quaternion.AngleAxis(-90, Vector3.up) * rotation; }
            if (phase == 3) { field.transform.rotation = Quaternion.AngleAxis(90, Vector3.up) * rotation; }
            if (phase == 4)
            {
                field.transform.position = home + Vector3.up * 3500;
                field.transform.rotation = Quaternion.Euler(35, 25, 0);
            }
            if (phase == 5) { field.transform.position = nearestCloud.center; }
            if (phase == 6) { field.transform.position = home + new Vector3(120000, 0, 80000); }
            if (phase >= 7 && phase <= 9)
            {
                if (phase == 7) { field.Sources = Sources("Full"); }
                if (phase == 9) { field.Sources = Sources("Quarter"); }
                field.ResolutionScale = .75f;
                field.StillSteps = 384;
                field.TargetSamples = 48;
                Vector3 target = nearestCloud.center + Vector3.up * nearestCloud.size.y * .1f;
                field.transform.position = target + new Vector3(-nearestCloud.size.x * .15f, nearestCloud.size.y * .1f, -nearestCloud.size.z * .85f);
                field.transform.LookAt(target);
            }
            if (phase == 10 || phase == 11)
            {
                field.SuspendStreaming = true;
                field.transform.position = new Vector3(4500, home.y, home.z);
                float quantum = field.Profile.StreamingQuantum;
                field.RegionCenter = new Vector3(0, 0, Mathf.Floor(home.z / quantum) * quantum);
                if (phase == 11) { field.RegionCenter += Vector3.right * quantum; }
            }
            if (phase == 12) { environment.CoverageMultiplier = 0; }
            field.Rebuild();
            startedFrame = Time.frameCount;
            requested = false;
        }

        /// <summary>Inspect the actual optical integration UAV, preserving the pose and finite-value evidence beside each screenshot.</summary>
        public static CaptureEvidence Read(string label, string folder)
        {
            CloudProceduralRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            RenderTexture target = (RenderTexture)typeof(CloudProceduralRenderer).GetField("moments", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(renderer);
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            CaptureEvidence evidence = new CaptureEvidence();
            evidence.Label = label;
            evidence.Frame = Time.frameCount;
            evidence.RenderFrames = renderer.RenderFrames;
            evidence.Position = renderer.transform.position;
            evidence.Rotation = renderer.transform.eulerAngles;
            evidence.Region = renderer.RegionCenter;
            evidence.Nodes = renderer.InstanceCount;
            evidence.Upper = renderer.Formation.UpperCount;
            evidence.MaximumBinCount = renderer.MaximumBinCount;
            evidence.Samples = renderer.SampleCount;
            evidence.RenderScale = renderer.ResolutionScale;
            evidence.TraceDistance = renderer.Profile.TraceDistance;
            evidence.MinWidth = renderer.Formation.MinimumWidth;
            evidence.MaxWidth = renderer.Formation.MaximumWidth;
            evidence.Source = renderer.Sources[1].Identifier;
            evidence.GPUError = request.hasError;
            int covered = 0;
            if (!request.hasError)
            {
                var data = request.GetData<Vector4>();
                evidence.Pixels = data.Length;
                foreach (Vector4 value in data)
                {
                    for (int axis = 0; axis < 4; axis++)
                    {
                        if (float.IsNaN(value[axis]) || float.IsInfinity(value[axis])) { evidence.NonFinite++; }
                    }
                    if (value.y > .05f) { covered++; }
                }
                evidence.AlphaCoverage005 = (float)covered / data.Length;
                if (label.StartsWith("Seam_"))
                {
                    float[] raw = request.GetData<float>().ToArray();
                    byte[] bytes = new byte[raw.Length * 4];
                    Buffer.BlockCopy(raw, 0, bytes, 0, bytes.Length);
                    File.WriteAllBytes(folder + "/02_Validation/" + label + ".rgba32f", bytes);
                }
            }
            Directory.CreateDirectory(folder + "/02_Validation");
            File.WriteAllText(folder + "/02_Validation/" + label + ".json", JsonUtility.ToJson(evidence, true));
            File.WriteAllBytes(folder + "/02_Validation/" + label + "_map.png", renderer.Formation.Map.EncodeToPNG());
            return evidence;
        }

        /// <summary>Wait for real rendered still accumulation, then for a fresh capture timestamp before changing the environment.</summary>
        private static void Tick()
        {
            if (!EditorApplication.isPlaying || field == null)
            {
                Finish();
                return;
            }
            string name = names[phase];
            if (!requested)
            {
                if (field.SampleCount < field.TargetSamples || Time.frameCount < startedFrame + 55) { return; }
                Read(name, output);
                field.CaptureRequest = output + "/01_Captures/" + name + ".png";
                requestedAt = DateTime.UtcNow;
                requested = true;
                return;
            }
            string evidencePath = output + "/01_Captures/" + name + ".json";
            if (!File.Exists(evidencePath) || File.GetLastWriteTimeUtc(evidencePath) < requestedAt) { return; }
            phase++;
            if (phase >= names.Length)
            {
                Finish();
                return;
            }
            Configure();
        }

        /// <summary>Restore the normal compact streaming environment after all test-only source and coverage overrides.</summary>
        public static void Finish()
        {
            EditorApplication.update -= Tick;
            if (field == null) { return; }
            field.Sources = Sources("Compact");
            field.SetQuality(1);
            field.SuspendStreaming = false;
            environment.CoverageMultiplier = 1;
            field.transform.position = home;
            field.transform.rotation = rotation;
            field.Rebuild();
        }
    }
}
