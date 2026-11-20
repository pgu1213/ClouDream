using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public static class CloudSkyFlightProof
    {
        [Serializable]
        public class Frame
        {
            public int Number;
            public float Milliseconds;
            public Vector3 Position;
            public Vector3 Region;
            public int Nodes;
            public int Generation;
            public double CacheGpuMs;
        }

        [Serializable]
        public class Result
        {
            public string Method = "Actual queued P + Shift input drives CloudSkyCruise in ordinary Play Update. Screenshot run is separate from timing-only run.";
            public bool Captures;
            public bool Complete;
            public bool RestoredInput;
            public bool ConsumedKeyUp;
            public float Distance;
            public float WallSeconds;
            public int Generations;
            public int CaptureCount;
            public List<Frame> Frames = new List<Frame>();
        }

        private static CloudProceduralRenderer field;
        private static CloudSkyCruise cruise;
        private static InputSettings.BackgroundBehavior background;
        private static InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private static string output;
        private static Result result;
        private static int lastFrame;
        private static int startGeneration;
        private static int releaseFrame;
        private static double started;
        private static double nextCapture;
        private static bool releasedP;
        private static Recorder cache;

        /// <summary>Exercise the actual player cruise controls and retain timing evidence across multiple streamed regions.</summary>
        public static void Begin(string folder, bool captures)
        {
            output = folder;
            field = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
            field.GetComponent<CloudFieldFlightCamera>().ResetView();
            cruise = field.GetComponent<CloudSkyCruise>();
            cruise.Cruise = false;
            cruise.DistanceFlown = 0;
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.EnableDevice(Keyboard.current);
            InputSystem.EnableDevice(Mouse.current);
            result = new Result();
            result.Captures = captures;
            started = Time.realtimeSinceStartupAsDouble;
            nextCapture = 0;
            lastFrame = Time.frameCount;
            startGeneration = field.GenerationCount;
            releasedP = false;
            cache = Recorder.Get("CloudSky.CacheGpu");
            cache.enabled = true;
            Directory.CreateDirectory(output + "/04_Flight");
            Directory.CreateDirectory(output + "/02_Validation");
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.P, Key.LeftShift));
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Collect only advancing Game frames, optionally recording the real flight without treating PNG IO as a performance test.</summary>
        private static void Tick()
        {
            if (!EditorApplication.isPlaying || field == null)
            {
                Finish();
                return;
            }
            if (Time.frameCount == lastFrame) { return; }
            lastFrame = Time.frameCount;
            if (!releasedP && cruise.Cruise)
            {
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.LeftShift));
                releasedP = true;
            }
            double elapsed = Time.realtimeSinceStartupAsDouble - started;
            Frame frame = new Frame();
            frame.Number = Time.frameCount;
            frame.Milliseconds = Time.unscaledDeltaTime * 1000;
            frame.Position = field.transform.position;
            frame.Region = field.RegionCenter;
            frame.Nodes = field.InstanceCount;
            frame.Generation = field.GenerationCount;
            if (cache.gpuSampleBlockCount > 0) { frame.CacheGpuMs = cache.gpuElapsedNanoseconds / 1000000.0; }
            result.Frames.Add(frame);
            if (result.Captures && elapsed >= nextCapture && string.IsNullOrEmpty(field.CaptureRequest))
            {
                field.CaptureRequest = output + "/04_Flight/frame_" + result.CaptureCount.ToString("0000") + ".png";
                result.CaptureCount++;
                nextCapture = elapsed + .20;
            }
            if (cruise.DistanceFlown < 18000 && elapsed < 50) { return; }
            result.Distance = cruise.DistanceFlown;
            result.WallSeconds = (float)elapsed;
            result.Generations = field.GenerationCount - startGeneration;
            result.Complete = cruise.DistanceFlown >= 18000;
            Finish();
        }

        /// <summary>Release the synthetic keys before restoring the editor's separate input buffer policy.</summary>
        private static void Finish()
        {
            EditorApplication.update -= Tick;
            cruise.Cruise = false;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            InputSystem.QueueStateEvent(Mouse.current, new MouseState());
            releaseFrame = Time.frameCount;
            EditorApplication.update -= Restore;
            EditorApplication.update += Restore;
        }

        /// <summary>Wait for three ordinary Game updates to consume key-up, then return the environment to its saved navigation start.</summary>
        private static void Restore()
        {
            if (EditorApplication.isPlaying && Time.frameCount < releaseFrame + 3) { return; }
            EditorApplication.update -= Restore;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            cache.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            field.GetComponent<CloudFieldFlightCamera>().ResetView();
            result.RestoredInput = InputSystem.settings.backgroundBehavior == background
                && InputSystem.settings.editorInputBehaviorInPlayMode == editorInput;
            result.ConsumedKeyUp = Time.frameCount >= releaseFrame + 3;
            string name = "traversal_profile";
            if (result.Captures) { name = "traversal_captures"; }
            File.WriteAllText(output + "/02_Validation/" + name + ".json", JsonUtility.ToJson(result, true));
        }
    }
}
