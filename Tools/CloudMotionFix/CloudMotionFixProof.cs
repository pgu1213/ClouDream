#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Profiling;
using CloudTransferStudy;
using CloudTransferStudy.Procedural;
using CloudTransferStudy.Sky;

// Editor-only verification in the normal Player loop; screenshot IO is excluded from the GPU benchmark.
public sealed class CloudMotionFixProof : MonoBehaviour
{
    [Serializable]
    public class Record
    {
        public string Label;
        public int Index;
        public int Frame;
        public int Samples;
        public int Generation;
        public bool Moving;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    [Serializable]
    public class Timing
    {
        public string Label;
        public string Pose;
        public float Scale;
        public int Steps;
        public int Frames;
        public List<double> TraceGpuMs = new List<double>();
        public List<double> CompositeGpuMs = new List<double>();
    }

    [Serializable]
    public class Result
    {
        public string GPU;
        public string API;
        public string Method = "Normal Play EndOfFrame. GPU cases use32 warmup+120 moving frames without screenshots; GPU markers include trace+resolve and camera density probe. Legacy adapter adds an otherwise empty resolve dispatch.";
        public List<Record> Captures = new List<Record>();
        public List<Timing> Timings = new List<Timing>();
        public bool Complete;
    }

    private CloudProceduralRenderer field;
    private CloudFieldFlightCamera flight;
    private CloudSkyCruise cruise;
    private ComputeShader corrected;
    private ComputeShader legacy;
    private Vector3 home;
    private Quaternion homeRotation;
    private bool flightEnabled;
    private bool cruiseEnabled;
    private bool canvasEnabled;
    private string folder;
    private Result result = new Result();
    public bool QuickNoHistory;
    private static readonly Vector3 BugPosition = new Vector3(468.971741f, 4967.896f, -8592.778f);
    private static readonly Quaternion BugRotation = Quaternion.Euler(55.17423f, 126.013756f, 0);

    /// <summary>Keep user navigation and shared generation intact while comparing original and corrected integrations.</summary>
    public void Begin(string output)
    {
        folder = output;
        Directory.CreateDirectory(folder + "/01_Captures");
        field = GetComponent<CloudProceduralRenderer>();
        flight = GetComponent<CloudFieldFlightCamera>();
        cruise = GetComponent<CloudSkyCruise>();
        home = transform.position;
        homeRotation = transform.rotation;
        flightEnabled = flight.enabled;
        cruiseEnabled = cruise.enabled;
        canvasEnabled = flight.HelpCanvas.enabled;
        flight.enabled = false;
        cruise.enabled = false;
        flight.HelpCanvas.enabled = false;
        corrected = field.Integrator;
        legacy = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudMotionFix/LegacyComparison.compute");
        field.SuspendStreaming = true;
        result.GPU = SystemInfo.graphicsDeviceName;
        result.API = SystemInfo.graphicsDeviceType.ToString();
        StartCoroutine(Run());
    }

    /// <summary>Apply exactly one quality/history/sampling configuration without modifying any saved profile.</summary>
    private void Configure(bool old, bool stable, float scale, int steps, bool history)
    {
        field.Integrator = corrected;
        if (old)
        {
            field.Integrator = legacy;
        }
        field.StableMotionSampling = stable;
        field.SourceStepFraction = .75f;
        field.ResolutionScale = scale;
        field.MovingSteps = steps;
        field.StillSteps = steps;
        field.TargetSamples = 32;
        field.EnableTemporalReprojection = history;
        field.SampleCount = 0;
        transform.SetPositionAndRotation(BugPosition, BugRotation);
    }

    /// <summary>Capture ordinary rendered frames and their physical pose instead of invoking Camera.Render.</summary>
    private void Capture(string label, int index)
    {
        string path = folder + "/02_Sequences/" + label;
        Directory.CreateDirectory(path);
        Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(path + "/" + index.ToString("00") + ".png", image.EncodeToPNG());
        Destroy(image);
        Record record = new Record();
        record.Label = label;
        record.Index = index;
        record.Frame = Time.frameCount;
        record.Samples = field.SampleCount;
        record.Generation = field.GenerationCount;
        record.Moving = field.CameraMoving;
        record.Position = transform.position;
        record.Rotation = transform.rotation;
        result.Captures.Add(record);
    }

    /// <summary>Match the same deterministic physical movement in every image and timing case.</summary>
    private void Move(Vector3 origin, Quaternion rotation, int frame)
    {
        transform.SetPositionAndRotation(origin + rotation * Vector3.right * (frame * .8f),
            Quaternion.AngleAxis(frame * .04f, Vector3.up) * rotation);
    }

    /// <summary>Measure stationary moving-path noise, matched motion, and a converged per-pose reference.</summary>
    private IEnumerator Run()
    {
        if (QuickNoHistory)
        {
            Configure(false, true, .55f, 128, false);
            for (int settle = 0; settle < 40; settle++)
            {
                yield return null;
            }
            for (int frame = 0; frame < 16; frame++)
            {
                yield return null;
                Move(BugPosition, BugRotation, frame);
                yield return new WaitForEndOfFrame();
                Capture("Motion_Fix_55_NoHistory", frame);
            }
            yield return Benchmark();
            Restore();
            result.Complete = true;
            File.WriteAllText(folder + "/proof.json", JsonUtility.ToJson(result, true));
            Destroy(this);
            yield break;
        }
        string[] labels = { "Static_Legacy_Jitter", "Static_Fix_Jitter", "Static_Fix_Stable",
            "Motion_Legacy_55", "Motion_Fix_55", "Motion_Fix_75", "Motion_Fix_100", "Motion_Fix_75_NoHistory" };
        for (int test = 0; test < labels.Length; test++)
        {
            bool old = test == 0 || test == 3;
            bool stable = test != 0 && test != 1 && test != 3;
            float scale = .55f;
            int steps = 128;
            if (test >= 5)
            {
                scale = .75f;
                steps = 192;
            }
            if (test == 6)
            {
                scale = 1;
            }
            bool history = test >= 3 && test != 7;
            Configure(old, stable, scale, steps, history);
            for (int settle = 0; settle < 40; settle++)
            {
                yield return null;
            }
            for (int frame = 0; frame < 16; frame++)
            {
                yield return null;
                if (test < 3)
                {
                    typeof(CloudProceduralRenderer).GetField("previousCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(field, Matrix4x4.zero);
                    field.SampleCount = 0;
                }
                else
                {
                    Move(BugPosition, BugRotation, frame);
                }
                yield return new WaitForEndOfFrame();
                Capture(labels[test], frame);
            }
        }
        Configure(false, true, 1, 1024, false);
        field.SourceStepFraction = .25f;
        for (int frame = 0; frame < 16; frame++)
        {
            Move(BugPosition, BugRotation, frame);
            field.SampleCount = 0;
            for (int settle = 0; settle < 36; settle++)
            {
                yield return null;
            }
            yield return new WaitForEndOfFrame();
            Capture("Reference_Fix_Converged", frame);
        }
        yield return Benchmark();
        Restore();
        result.Complete = true;
        File.WriteAllText(folder + "/proof.json", JsonUtility.ToJson(result, true));
        Destroy(this);
    }

    /// <summary>Compare actual GPU markers at the user surface view, high overview, and deep medium with screenshot IO disabled.</summary>
    private IEnumerator Benchmark()
    {
        Recorder trace = Recorder.Get("CloudSky.TraceGpu");
        Recorder composite = Recorder.Get("CloudSky.CompositeGpu");
        bool traceEnabled = trace.enabled;
        bool compositeEnabled = composite.enabled;
        trace.enabled = true;
        composite.enabled = true;
        Vector3 inside = field.Formation.NodeBounds[0].center;
        float nearest = float.PositiveInfinity;
        for (int node = 0; node < field.InstanceCount; node++)
        {
            Bounds bounds = field.Formation.NodeBounds[node];
            if (field.Formation.Nodes[node].KindSeedDensityLayer.x != 1)
            {
                continue;
            }
            float distance = (bounds.center - BugPosition).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                inside = bounds.center;
            }
        }
        Vector3[] positions = { BugPosition, new Vector3(BugPosition.x, 16900, BugPosition.z), inside };
        Quaternion[] rotations = { BugRotation, Quaternion.Euler(90, 0, 0), Quaternion.Euler(0, 0, 0) };
        string[] poses = { "Surface", "Above", "Inside" };
        string[] qualities = { "Legacy_55", "Fix_55", "Fix_75", "Fix_100" };
        if (QuickNoHistory)
        {
            qualities = new string[] { "Fix_55_NoHistory" };
        }
        for (int quality = 0; quality < qualities.Length; quality++)
        {
            for (int pose = 0; pose < positions.Length; pose++)
            {
                float scale = .55f;
                int steps = 128;
                if (quality >= 2)
                {
                    scale = .75f;
                    steps = 192;
                }
                if (quality == 3)
                {
                    scale = 1;
                }
                bool old = quality == 0 && !QuickNoHistory;
                Configure(old, !old, scale, steps, !QuickNoHistory);
                Timing timing = new Timing();
                timing.Label = qualities[quality];
                timing.Pose = poses[pose];
                timing.Scale = scale;
                timing.Steps = steps;
                for (int frame = 0; frame < 152; frame++)
                {
                    yield return null;
                    Move(positions[pose], rotations[pose], frame);
                    yield return new WaitForEndOfFrame();
                    if (frame < 32)
                    {
                        continue;
                    }
                    timing.Frames++;
                    if (trace.gpuSampleBlockCount > 0)
                    {
                        timing.TraceGpuMs.Add(trace.gpuElapsedNanoseconds / 1000000.0);
                    }
                    if (composite.gpuSampleBlockCount > 0)
                    {
                        timing.CompositeGpuMs.Add(composite.gpuElapsedNanoseconds / 1000000.0);
                    }
                }
                result.Timings.Add(timing);
                File.WriteAllText(folder + "/progress.json", JsonUtility.ToJson(result, true));
            }
        }
        trace.enabled = traceEnabled;
        composite.enabled = compositeEnabled;
    }

    /// <summary>Keep the corrected production shader active and restore ordinary player controls after testing.</summary>
    private void Restore()
    {
        field.Integrator = corrected;
        field.StableMotionSampling = true;
        field.SourceStepFraction = .75f;
        field.SetQuality(1);
        field.SuspendStreaming = false;
        field.SampleCount = 0;
        transform.SetPositionAndRotation(home, homeRotation);
        flight.enabled = flightEnabled;
        cruise.enabled = cruiseEnabled;
        flight.HelpCanvas.enabled = canvasEnabled;
    }
}
#endif
