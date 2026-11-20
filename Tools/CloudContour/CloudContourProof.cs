#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using CloudTransferStudy;
using CloudTransferStudy.Procedural;
using CloudTransferStudy.Sky;

public sealed class CloudContourProof : MonoBehaviour
{
    [Serializable]
    public class ImageRecord
    {
        public string Name;
        public int Frame;
        public int Samples;
        public int NonFinite;
        public int Nodes;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    [Serializable]
    public class Cost
    {
        public string Set;
        public string Pose;
        public int Nodes;
        public List<double> TraceGpuMs = new List<double>();
    }

    [Serializable]
    public class Result
    {
        public List<ImageRecord> Images = new List<ImageRecord>();
        public List<Cost> Costs = new List<Cost>();
        public bool Complete;
    }

    private CloudProceduralRenderer field;
    private CloudFieldFlightCamera flight;
    private CloudSkyCruise cruise;
    private CloudDistributionFormationProfile world;
    private CloudContourStudyProfile study;
    private Vector3 home;
    private Quaternion rotation;
    private float fov;
    private Result result = new Result();
    private string folder;
    private bool canvas;
    public bool SoftOnly;

    /// <summary>Resolve independent source sets without altering the original compact assets.</summary>
    public static CloudTransferAsset[] Sources(string set)
    {
        string directory = "Assets/CloudContourDetail/Data/" + set;
        if (set == "Before")
        {
            directory = "Assets/CloudSkyEnvironment/Data/Compact";
        }
        CloudTransferAsset[] sources = new CloudTransferAsset[3];
        int index = 0;
        foreach (string id in new string[] { "S02", "M01", "L02" })
        {
            sources[index] = UnityEditor.AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(directory + "/" + id + "/Cloud.asset");
            if (sources[index] == null)
            {
                throw new IOException("Missing contour set " + set + "/" + id);
            }
            index++;
        }
        return sources;
    }

    /// <summary>Compare source silhouettes and actual sky rendering through the unchanged production renderer.</summary>
    public void Begin(string output)
    {
        folder = output;
        Directory.CreateDirectory(folder + "/01_Captures");
        field = GetComponent<CloudProceduralRenderer>();
        flight = GetComponent<CloudFieldFlightCamera>();
        cruise = GetComponent<CloudSkyCruise>();
        home = transform.position;
        rotation = transform.rotation;
        fov = GetComponent<Camera>().fieldOfView;
        world = field.Profile;
        canvas = flight.HelpCanvas.enabled;
        flight.enabled = false;
        cruise.enabled = false;
        flight.HelpCanvas.enabled = false;
        study = ScriptableObject.CreateInstance<CloudContourStudyProfile>();
        study.ShapeVariation = 0;
        study.CellSpacing = 500;
        field.SuspendStreaming = true;
        StartCoroutine(Run());
    }

    /// <summary>Wait for ordinary Play accumulation, then save both the actual display frame and optical-value validation.</summary>
    private IEnumerator Capture(string name)
    {
        field.SampleCount = 0;
        for (int age = 0; age < 40; age++)
        {
            yield return null;
        }
        yield return new WaitForEndOfFrame();
        Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(folder + "/01_Captures/" + name + ".png", image.EncodeToPNG());
        Destroy(image);
        RenderTexture moments = (RenderTexture)typeof(CloudProceduralRenderer)
            .GetField("moments", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(field);
        AsyncGPUReadbackRequest read = AsyncGPUReadback.Request(moments, 0, TextureFormat.RGBAFloat);
        read.WaitForCompletion();
        int nonFinite = 0;
        if (read.hasError)
        {
            throw new IOException("Contour optical-moment readback failed.");
        }
        foreach (Vector4 value in read.GetData<Vector4>())
        {
            for (int axis = 0; axis < 4; axis++)
            {
                if (float.IsNaN(value[axis]) || float.IsInfinity(value[axis]))
                {
                    nonFinite++;
                }
            }
        }
        ImageRecord record = new ImageRecord();
        record.Name = name;
        record.Frame = Time.frameCount;
        record.Samples = field.SampleCount;
        record.NonFinite = nonFinite;
        record.Nodes = field.InstanceCount;
        record.Position = transform.position;
        record.Rotation = transform.rotation;
        result.Images.Add(record);
        File.WriteAllText(folder + "/progress.json", JsonUtility.ToJson(result, true));
    }

    /// <summary>Capture two consistent angles for S/M/L and three matched sky views for every candidate.</summary>
    private IEnumerator Run()
    {
        string[] sets = new string[] { "Before", "Balanced", "Dense" };
        if (SoftOnly)
        {
            sets = new string[] { "SoftBalanced" };
        }
        foreach (string set in sets)
        {
            field.Profile = study;
            field.Sources = Sources(set);
            field.ResolutionScale = .75f;
            field.StillSteps = 384;
            field.TargetSamples = 32;
            GetComponent<Camera>().fieldOfView = 50;
            for (int source = 0; source < 3; source++)
            {
                study.SourceIndex = source;
                field.Rebuild();
                for (int view = 0; view < 2; view++)
                {
                    transform.position = new Vector3(-850, 450, -2650);
                    if (view == 1)
                    {
                        transform.position = new Vector3(2450, 550, -900);
                    }
                    transform.LookAt(Vector3.zero);
                    yield return Capture(set + "_Source" + source + "_View" + view);
                }
            }
            field.Profile = world;
            field.SetQuality(1);
            field.RegionCenter = new Vector3(-4500, 0, -13500);
            GetComponent<Camera>().fieldOfView = fov;
            field.Rebuild();
            transform.SetPositionAndRotation(home, rotation);
            yield return Capture(set + "_Environment");
            transform.SetPositionAndRotation(new Vector3(468.971741f, 4967.896f, -8592.778f), Quaternion.Euler(55.17423f,126.013756f,0));
            yield return Capture(set + "_Surface");
            transform.SetPositionAndRotation(home + Vector3.up * 9500, Quaternion.Euler(65,35,0));
            yield return Capture(set + "_Above");
            yield return Benchmark(set);
        }
        field.Profile = world;
        field.Sources = Sources("Before");
        field.SetQuality(1);
        field.SuspendStreaming = false;
        transform.SetPositionAndRotation(home, rotation);
        GetComponent<Camera>().fieldOfView = fov;
        field.Rebuild();
        flight.enabled = true;
        cruise.enabled = true;
        flight.HelpCanvas.enabled = canvas;
        Destroy(study);
        result.Complete = true;
        File.WriteAllText(folder + "/proof.json", JsonUtility.ToJson(result, true));
        Destroy(this);
    }

    /// <summary>Measure GPU trace cost on advancing frames, separately from image IO and across matching environment poses.</summary>
    private IEnumerator Benchmark(string set)
    {
        Recorder recorder = Recorder.Get("CloudSky.TraceGpu");
        bool wasEnabled = recorder.enabled;
        recorder.enabled = true;
        Vector3[] origins = { home, new Vector3(468.971741f,4967.896f,-8592.778f), home + Vector3.up * 9500 };
        Quaternion[] rotations = { rotation, Quaternion.Euler(55.17423f,126.013756f,0), Quaternion.Euler(65,35,0) };
        string[] poses = { "Environment", "Surface", "Above" };
        for (int pose = 0; pose < origins.Length; pose++)
        {
            Cost cost = new Cost();
            cost.Set = set;
            cost.Pose = poses[pose];
            cost.Nodes = field.InstanceCount;
            for (int frame = 0; frame < 152; frame++)
            {
                yield return null;
                transform.SetPositionAndRotation(origins[pose] + rotations[pose] * Vector3.right * (frame * .5f), rotations[pose]);
                yield return new WaitForEndOfFrame();
                if (frame >= 32 && recorder.gpuSampleBlockCount > 0)
                {
                    cost.TraceGpuMs.Add(recorder.gpuElapsedNanoseconds / 1000000.0);
                }
            }
            result.Costs.Add(cost);
        }
        recorder.enabled = wasEnabled;
    }
}
#endif
