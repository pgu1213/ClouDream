#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using CloudTransferStudy;
using CloudTransferStudy.Procedural;
using CloudTransferStudy.Sky;

// Temporary ordinary-Play experiment. It never edits or saves formation/profile assets.
public sealed class CloudMotionProbe : MonoBehaviour
{
    [Serializable]
    public class FrameEvidence
    {
        public string Case;
        public int Frame;
        public int RenderFrame;
        public int Generation;
        public int Samples;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Moving;
    }

    [Serializable]
    public class Evidence
    {
        public List<FrameEvidence> Frames = new List<FrameEvidence>();
        public bool Restored;
    }

    private CloudProceduralRenderer field;
    private CloudFieldFlightCamera flight;
    private CloudSkyCruise cruise;
    private ComputeShader original;
    private Vector3 position;
    private Quaternion rotation;
    private bool flightEnabled;
    private bool cruiseEnabled;
    private bool helpEnabled;
    private Evidence evidence = new Evidence();
    private string folder;

    /// <summary>Freeze navigation and record actual rendered frames at matched, deterministic poses.</summary>
    public void Begin(string output, ComputeShader baseline)
    {
        folder = output;
        field = GetComponent<CloudProceduralRenderer>();
        flight = GetComponent<CloudFieldFlightCamera>();
        cruise = GetComponent<CloudSkyCruise>();
        original = baseline;
        position = transform.position;
        rotation = transform.rotation;
        flightEnabled = flight.enabled;
        cruiseEnabled = cruise.enabled;
        helpEnabled = flight.HelpCanvas.enabled;
        flight.enabled = false;
        cruise.enabled = false;
        flight.HelpCanvas.enabled = false;
        field.SuspendStreaming = true;
        StartCoroutine(Run());
    }

    /// <summary>Separate spatial skip defects, sample jitter, and history with one-variable controls.</summary>
    private IEnumerator Run()
    {
        string[] names = { "Static_Base_Jitter", "Static_NoGuide_Jitter", "Static_NoGuide_Fixed",
            "Motion_Base_History", "Motion_NoGuide_History", "Motion_NoGuide_NoHistory",
            "Motion_NoGuide_Fixed", "Motion_NoGuide_FullResolution" };
        for (int test = 0; test < names.Length; test++)
        {
            bool noGuide = test != 0 && test != 3;
            bool fixedJitter = test == 2 || test == 6;
            field.Integrator = original;
            if (noGuide)
            {
                field.Integrator = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudMotionDiagnosis/Shaders/NoGuide.compute");
            }
            if (fixedJitter)
            {
                field.Integrator = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudMotionDiagnosis/Shaders/NoGuideFixedJitter.compute");
            }
            field.ResolutionScale = .55f;
            if (test == 7)
            {
                field.ResolutionScale = 1;
            }
            field.EnableTemporalReprojection = test == 3 || test == 4 || test == 7;
            field.MovingSteps = 128;
            field.StillSteps = 128;
            field.UseDistanceLod = true;
            field.SampleCount = 0;
            transform.SetPositionAndRotation(position, rotation);
            for (int settle = 0; settle < 40; settle++)
            {
                yield return null;
            }
            string path = folder + "/02_Sequences/" + names[test];
            Directory.CreateDirectory(path);
            for (int frame = 0; frame < 16; frame++)
            {
                yield return null;
                if (test < 3)
                {
                    // Use the moving-frame jitter/reset path at a fixed physical camera pose.
                    typeof(CloudProceduralRenderer).GetField("previousCamera", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .SetValue(field, Matrix4x4.zero);
                    field.SampleCount = 0;
                }
                else
                {
                    transform.SetPositionAndRotation(position + rotation * Vector3.right * (frame * .8f),
                        Quaternion.AngleAxis(frame * .04f, Vector3.up) * rotation);
                }
                yield return new WaitForEndOfFrame();
                Texture2D capture = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(path + "/" + frame.ToString("00") + ".png", capture.EncodeToPNG());
                Destroy(capture);
                FrameEvidence record = new FrameEvidence();
                record.Case = names[test];
                record.Frame = Time.frameCount;
                record.RenderFrame = field.RenderFrames;
                record.Generation = field.GenerationCount;
                record.Samples = field.SampleCount;
                record.Position = transform.position;
                record.Rotation = transform.rotation;
                record.Moving = field.CameraMoving;
                evidence.Frames.Add(record);
            }
        }
        Restore();
        evidence.Restored = true;
        File.WriteAllText(folder + "/sequence_evidence.json", JsonUtility.ToJson(evidence, true));
        Destroy(this);
    }

    /// <summary>Return all tested runtime settings and navigation to the user's original state.</summary>
    private void Restore()
    {
        field.Integrator = original;
        field.ResolutionScale = .55f;
        field.MovingSteps = 128;
        field.StillSteps = 256;
        field.EnableTemporalReprojection = true;
        field.UseDistanceLod = true;
        field.SuspendStreaming = false;
        field.SampleCount = 0;
        transform.SetPositionAndRotation(position, rotation);
        flight.enabled = flightEnabled;
        cruise.enabled = cruiseEnabled;
        flight.HelpCanvas.enabled = helpEnabled;
    }
}
#endif
