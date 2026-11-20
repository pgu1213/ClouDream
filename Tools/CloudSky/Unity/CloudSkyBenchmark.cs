using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public sealed class CloudSkyBenchmark : MonoBehaviour
    {
        [Serializable]
        public class CaseResult
        {
            public string Label;
            public string Pose;
            public int Frames;
            public int MovingFrames;
            public int GpuSamples;
            public float Scale;
            public int Steps;
            public int Nodes;
            public int MaxBin;
            public double TraceGpuMeanMs;
            public double TraceGpuP95Ms;
            public double CompositeGpuMeanMs;
            public double ColdCacheGpuMaxMs;
            public double WallFrameMeanMs;
            public double WallFrameP95Ms;
            public double WholeGpuMeanMs;
            public int WholeGpuSamples;
            public Vector3 StartPosition;
            public Vector3 EndPosition;
        }

        [Serializable]
        public class Results
        {
            public string GPU;
            public string API;
            public string Unity;
            public string Method = "Ordinary Play frames; identical camera positions per render-frame in each case.32 warmup frames then120 measured moving frames, no screenshot IO. GPU custom samplers have three-frame latency. Editor benchmark, not standalone-player certification.";
            public bool Complete;
            public List<CaseResult> Cases = new List<CaseResult>();
        }

        public CloudTransferAsset[] Full;
        public CloudTransferAsset[] Half;
        public CloudTransferAsset[] FloatHalf;
        public CloudTransferAsset[] Quarter;
        public bool Complete;
        public bool FinalEnvelopeOnly;

        private CloudProceduralRenderer field;
        private Vector3 home;
        private Quaternion rotation;
        private Vector3 inside;
        private string output;
        private int caseIndex;
        private int age;
        private bool active;
        private CaseResult current;
        private Results results;
        private Recorder trace;
        private Recorder composite;
        private Recorder cache;
        private readonly List<double> gpu = new List<double>();
        private readonly List<double> wall = new List<double>();
        private double compositeSum;
        private double wholeGpu;
        private ulong lastTiming;
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private static readonly string[] labels = { "Full_reference", "Half_float_same_budget", "Compact_same_budget", "Compact_Balanced", "Quarter_Balanced", "Compact_Fast", "Compact_Quality" };
        private static readonly string[] poses = { "Approach", "Inside", "Above" };

        /// <summary>Start a fixed-cost comparison, preserving the home pose and selecting the nearest generated upper cloud for the interior case.</summary>
        public void Begin(string folder)
        {
            output = folder;
            Directory.CreateDirectory(output + "/02_Validation");
            field = GetComponent<CloudProceduralRenderer>();
            GetComponent<CloudSkyCruise>().Cruise = false;
            home = transform.position;
            rotation = transform.rotation;
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < field.Formation.Nodes.Length; index++)
            {
                Vector4 recipe = field.Formation.Nodes[index].KindSeedDensityLayer;
                if (recipe.x != 1 || recipe.w != 1) { continue; }
                Bounds bounds = field.Formation.NodeBounds[index];
                float distance = (new Vector2(bounds.center.x, bounds.center.z)).sqrMagnitude;
                if (bounds.center.y > field.Profile.SeaAltitude + 800 && distance < nearest)
                {
                    nearest = distance;
                    inside = bounds.center;
                }
            }
            trace = Recorder.Get("CloudSky.TraceGpu");
            composite = Recorder.Get("CloudSky.CompositeGpu");
            cache = Recorder.Get("CloudSky.CacheGpu");
            trace.enabled = true;
            composite.enabled = true;
            cache.enabled = true;
            results = new Results();
            results.GPU = SystemInfo.graphicsDeviceName;
            results.API = SystemInfo.graphicsDeviceType.ToString();
            results.Unity = Application.unityVersion;
            caseIndex = 0;
            if (FinalEnvelopeOnly) { caseIndex = 9; }
            active = true;
            Configure();
        }

        /// <summary>Configure a quality/source variant and keep the resident region fixed while comparing identical local rays.</summary>
        private void Configure()
        {
            int qualityCase = caseIndex / 3;
            int pose = caseIndex % 3;
            field.Sources = Half;
            if (qualityCase == 0) { field.Sources = Full; }
            if (qualityCase == 1) { field.Sources = FloatHalf; }
            if (qualityCase == 4) { field.Sources = Quarter; }
            field.SetQuality(1);
            if (qualityCase <= 2)
            {
                field.ResolutionScale = .75f;
                field.MovingSteps = 192;
                field.StillSteps = 384;
                field.UseDistanceLod = false;
                field.EnableTemporalReprojection = false;
            }
            else
            {
                field.UseDistanceLod = true;
                field.EnableTemporalReprojection = true;
            }
            if (qualityCase == 5) { field.SetQuality(0); }
            if (qualityCase == 6) { field.SetQuality(2); }
            transform.position = home;
            if (pose == 1) { transform.position = inside; }
            if (pose == 2) { transform.position = home + Vector3.up * 3000; }
            transform.rotation = rotation;
            float quantum = field.Profile.StreamingQuantum;
            field.RegionCenter = new Vector3(Mathf.Floor(transform.position.x / quantum) * quantum, 0,
                Mathf.Floor(transform.position.z / quantum) * quantum);
            field.SuspendStreaming = true;
            field.Rebuild();
            current = new CaseResult();
            current.Label = labels[qualityCase];
            current.Pose = poses[pose];
            current.Scale = field.ResolutionScale;
            current.Steps = field.MovingSteps;
            current.Nodes = field.InstanceCount;
            current.MaxBin = field.MaximumBinCount;
            current.StartPosition = transform.position;
            age = 0;
            gpu.Clear();
            wall.Clear();
            compositeSum = 0;
            wholeGpu = 0;
            lastTiming = 0;
        }

        /// <summary>Move the actual Game camera by a fixed displacement per frame, preventing different GPU speeds from changing the compared views.</summary>
        private void Update()
        {
            if (!active) { return; }
            transform.position = current.StartPosition + transform.forward * (age * 3);
        }

        /// <summary>Collect delayed GPU samples only after cache warmup; screen captures and editor tool calls are excluded from the benchmark itself.</summary>
        private void LateUpdate()
        {
            if (!active) { return; }
            age++;
            if (cache.gpuSampleBlockCount > 0)
            {
                current.ColdCacheGpuMaxMs = Math.Max(current.ColdCacheGpuMaxMs, cache.gpuElapsedNanoseconds / 1000000.0);
            }
            if (age <= 32) { return; }
            current.Frames++;
            if (field.CameraMoving) { current.MovingFrames++; }
            wall.Add(Time.unscaledDeltaTime * 1000.0);
            if (trace.isValid && trace.gpuSampleBlockCount > 0 && trace.gpuElapsedNanoseconds > 0)
            {
                gpu.Add(trace.gpuElapsedNanoseconds / 1000000.0);
                compositeSum += composite.gpuElapsedNanoseconds / 1000000.0;
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp != lastTiming && timing[0].gpuFrameTime > 0)
            {
                lastTiming = timing[0].frameStartTimestamp;
                wholeGpu += timing[0].gpuFrameTime;
                current.WholeGpuSamples++;
            }
            if (current.Frames < 120) { return; }
            current.GpuSamples = gpu.Count;
            current.TraceGpuMeanMs = Mean(gpu);
            current.TraceGpuP95Ms = Percentile(gpu);
            if (gpu.Count > 0) { current.CompositeGpuMeanMs = compositeSum / gpu.Count; }
            if (current.WholeGpuSamples > 0) { current.WholeGpuMeanMs = wholeGpu / current.WholeGpuSamples; }
            current.WallFrameMeanMs = Mean(wall);
            current.WallFrameP95Ms = Percentile(wall);
            current.EndPosition = transform.position;
            results.Cases.Add(current);
            File.WriteAllText(output + "/02_Validation/benchmark_progress.json", JsonUtility.ToJson(results, true));
            caseIndex++;
            if (caseIndex >= labels.Length * 3 || (FinalEnvelopeOnly && caseIndex >= 12))
            {
                Finish();
                return;
            }
            Configure();
        }

        /// <summary>Return the ordinary arithmetic mean without hiding spikes through percentile filtering.</summary>
        private static double Mean(List<double> values)
        {
            if (values.Count == 0) { return 0; }
            double total = 0;
            foreach (double value in values) { total += value; }
            return total / values.Count;
        }

        /// <summary>Expose the95th percentile alongside the mean for frame-cost comparisons.</summary>
        private static double Percentile(List<double> values)
        {
            if (values.Count == 0) { return 0; }
            values.Sort();
            return values[Mathf.Min(values.Count - 1, Mathf.CeilToInt(values.Count * .95f) - 1)];
        }

        /// <summary>Restore the normal environment and disable only this probe's profiling recorders.</summary>
        private void Finish()
        {
            active = false;
            Complete = true;
            results.Complete = true;
            field.Sources = Half;
            field.SuspendStreaming = false;
            field.SetQuality(1);
            field.UseDistanceLod = true;
            transform.position = home;
            transform.rotation = rotation;
            field.Rebuild();
            trace.enabled = false;
            composite.enabled = false;
            cache.enabled = false;
            string file = "benchmark";
            if (FinalEnvelopeOnly) { file = "final_environment_budget"; }
            File.WriteAllText(output + "/02_Validation/" + file + ".json", JsonUtility.ToJson(results, true));
        }
    }
}
