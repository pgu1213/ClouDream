using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CloudTransferStudy.Procedural
{
    public static class CloudProceduralValidation
    {
        [Serializable]
        public class FrameEvidence
        {
            public string Label;
            public int Seed;
            public int Count;
            public int Upper;
            public float Size;
            public float Coverage;
            public float MinWidth;
            public float MaxWidth;
            public string NodeHash;
            public Vector3 Camera;
            public Vector3 CameraEuler;
            public int Frame;
            public int RenderFrames;
            public int Samples;
            public int Pixels;
            public int NonFinite;
            public float OpacityCoverage005;
            public bool GPUError;
        }

        private static CloudProceduralRenderer field;
        private static CloudDistributionFormationProfile original;
        private static CloudDistributionFormationProfile working;
        private static CloudFieldFlightCamera flight;
        private static string output;
        private static int phase;
        private static int startFrame;
        private static bool requested;
        private static DateTime requestedAt;
        private static readonly string[] labels = { "Final_Seed1184_Overview", "Final_Seed1184_Side", "Final_Seed1184_Top",
            "Final_Seed1185_Overview", "Final_Seed1186_Overview", "Control_Size045", "Final_Near", "Empty_Distribution" };

        /// <summary>Hash the exact generated node bytes using the public GPU data layout, independent of JSON float formatting.</summary>
        private static string HashNodes(CloudFormationData formation)
        {
            using (MemoryStream stream = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    foreach (CloudWorldNode node in formation.Nodes)
                    {
                        for (int axis = 0; axis < 4; axis++) { writer.Write(node.OriginScale[axis]); }
                        for (int axis = 0; axis < 4; axis++) { writer.Write(node.KindSeedDensityLayer[axis]); }
                    }
                    using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
                    {
                        return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-", "").ToLowerInvariant();
                    }
                }
            }
        }

        /// <summary>Release only an independently generated validation map.</summary>
        private static void Release(CloudFormationData data)
        {
            if (data.OwnsMap) { UnityEngine.Object.DestroyImmediate(data.Map); }
        }

        /// <summary>Check deterministic maps/nodes, size-only centers, coverage influence and upper distribution before GPU work.</summary>
        public static string CheckGeneration(string folder)
        {
            CloudProceduralRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            CloudDistributionFormationProfile profile = UnityEngine.Object.Instantiate(renderer.Profile);
            CloudFormationData a = profile.Generate(renderer.Sources, renderer.Environment);
            CloudFormationData b = profile.Generate(renderer.Sources, renderer.Environment);
            bool deterministic = HashNodes(a) == HashNodes(b);
            bool sameMap = Convert.ToBase64String(a.Map.GetRawTextureData()) == Convert.ToBase64String(b.Map.GetRawTextureData());
            profile.SizeMultiplier = .45f;
            CloudFormationData small = profile.Generate(renderer.Sources, renderer.Environment);
            bool sameCenters = a.Nodes.Length == small.Nodes.Length;
            for (int index = 0; index < Mathf.Min(a.Nodes.Length, small.Nodes.Length); index++)
            {
                sameCenters &= (a.NodeBounds[index].center - small.NodeBounds[index].center).sqrMagnitude < .00001f;
                sameCenters &= a.Nodes[index].KindSeedDensityLayer == small.Nodes[index].KindSeedDensityLayer;
            }
            profile.SizeMultiplier = 1;
            profile.Coverage = .38f;
            CloudFormationData sparse = profile.Generate(renderer.Sources, renderer.Environment);
            string result = "{\"sameSeedByteIdentical\":" + deterministic.ToString().ToLowerInvariant()
                + ",\"sameMapByteIdentical\":" + sameMap.ToString().ToLowerInvariant()
                + ",\"sizeOnlyPreservesCentersKindsCount\":" + sameCenters.ToString().ToLowerInvariant()
                + ",\"defaultCount\":" + a.Nodes.Length + ",\"upperCount\":" + a.UpperCount
                + ",\"lowerCoverageCount\":" + sparse.Nodes.Length + ",\"defaultNodeHash\":\"" + HashNodes(a) + "\"}";
            Directory.CreateDirectory(folder + "/02_Validation");
            File.WriteAllText(folder + "/02_Validation/generation_checks.json", result);
            Release(a);
            Release(b);
            Release(small);
            Release(sparse);
            UnityEngine.Object.DestroyImmediate(profile);
            return result;
        }

        /// <summary>Begin a fixed, uncurated seed/scale/view sequence in ordinary Play frames without changing the saved profile.</summary>
        public static void BeginCaptures(string folder)
        {
            if (!EditorApplication.isPlaying) { throw new InvalidOperationException("Play required"); }
            output = folder;
            field = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            flight = field.GetComponent<CloudFieldFlightCamera>();
            original = field.Profile;
            working = UnityEngine.Object.Instantiate(original);
            field.Profile = working;
            phase = 0;
            Configure();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Apply only independent profile inputs; inspection poses never feed into generation.</summary>
        private static void Configure()
        {
            field.RuntimeSeed = 1184;
            working.SizeMultiplier = 1;
            working.UseExternalDistribution = false;
            if (phase == 3) { field.RuntimeSeed = 1185; }
            if (phase == 4) { field.RuntimeSeed = 1186; }
            if (phase == 5) { working.SizeMultiplier = .45f; }
            if (phase == 7)
            {
                Texture2D empty = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                empty.SetPixels(new Color[4]);
                empty.Apply();
                working.DistributionMap = empty;
                working.UseExternalDistribution = true;
            }
            field.Rebuild();
            field.SampleCount = 0;
            flight.ResetView();
            if (phase == 1) { flight.Visit(2); }
            if (phase == 2) { flight.Visit(3); }
            if (phase == 6) { flight.Visit(1); }
            requested = false;
            startFrame = Time.frameCount;
        }

        /// <summary>Read the actual raw optical moments and record all channels for NaN/Infinity, with exact node/map evidence.</summary>
        public static FrameEvidence ReadGPU(string label, string folder)
        {
            CloudProceduralRenderer renderer = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            RenderTexture texture = (RenderTexture)typeof(CloudProceduralRenderer).GetField("moments", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(renderer);
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            FrameEvidence record = new FrameEvidence();
            record.Label = label;
            record.Seed = renderer.Formation.Seed;
            record.Count = renderer.InstanceCount;
            record.Upper = renderer.Formation.UpperCount;
            record.Size = renderer.Profile.SizeMultiplier;
            record.Coverage = renderer.Profile.Coverage;
            record.MinWidth = renderer.Formation.MinimumWidth;
            record.MaxWidth = renderer.Formation.MaximumWidth;
            record.NodeHash = HashNodes(renderer.Formation);
            record.Camera = renderer.transform.position;
            record.CameraEuler = renderer.transform.eulerAngles;
            record.Frame = Time.frameCount;
            record.RenderFrames = renderer.RenderFrames;
            record.Samples = renderer.SampleCount;
            record.GPUError = request.hasError;
            int covered = 0;
            if (!request.hasError)
            {
                var data = request.GetData<Vector4>();
                record.Pixels = data.Length;
                for (int index = 0; index < data.Length; index++)
                {
                    for (int axis = 0; axis < 4; axis++)
                    {
                        if (float.IsNaN(data[index][axis]) || float.IsInfinity(data[index][axis])) { record.NonFinite++; }
                    }
                    if (data[index].y > .05f) { covered++; }
                }
                record.OpacityCoverage005 = (float)covered / data.Length;
            }
            Directory.CreateDirectory(folder + "/02_Validation");
            File.WriteAllText(folder + "/02_Validation/" + label + ".json", JsonUtility.ToJson(record, true));
            File.WriteAllBytes(folder + "/02_Validation/" + label + "_map.png", renderer.Formation.Map.EncodeToPNG());
            File.WriteAllText(folder + "/02_Validation/" + label + "_nodes.json", JsonUtility.ToJson(renderer.Formation, true));
            return record;
        }

        /// <summary>Wait for real frame accumulation and capture completion before moving to the next fixed input.</summary>
        private static void Tick()
        {
            if (!EditorApplication.isPlaying || field == null)
            {
                Finish();
                return;
            }
            string label = labels[phase];
            if (!requested)
            {
                if (Time.frameCount < startFrame + 40 || field.SampleCount < field.TargetSamples) { return; }
                ReadGPU(label, output);
                field.CaptureRequest = output + "/01_Captures/" + label + ".png";
                requestedAt = DateTime.UtcNow;
                requested = true;
                return;
            }
            if (!File.Exists(output + "/01_Captures/" + label + ".json")) { return; }
            if (File.GetLastWriteTimeUtc(output + "/01_Captures/" + label + ".json") < requestedAt) { return; }
            phase++;
            if (phase == labels.Length)
            {
                Finish();
                return;
            }
            Configure();
        }

        /// <summary>Restore the saved seed/profile and release only the validation-owned temporary assets.</summary>
        public static void Finish()
        {
            EditorApplication.update -= Tick;
            if (field != null && original != null)
            {
                field.Profile = original;
                field.RuntimeSeed = -1;
                field.Rebuild();
                flight.ResetView();
            }
            if (working != null)
            {
                if (working.UseExternalDistribution) { UnityEngine.Object.DestroyImmediate(working.DistributionMap); }
                UnityEngine.Object.DestroyImmediate(working);
            }
            working = null;
        }
    }
}
