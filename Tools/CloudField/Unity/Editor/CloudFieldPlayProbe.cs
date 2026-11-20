using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CloudTransferStudy
{
    public static class CloudFieldPlayProbe
    {
        [Serializable]
        public class PhaseEvidence
        {
            public string Name;
            public int StartFrame;
            public int EndFrame;
            public float Duration;
            public float Distance;
            public float WorldDisplacement;
            public float AppliedInputSeconds;
            public float ExpectedSpeed;
            public float YawChange;
            public int MoveFrames;
            public int RenderFrames;
            public float MeanCpuMs;
            public float MeanGpuMs;
            public float MaxGpuMs;
            public int TimingSamples;
        }

        [Serializable]
        public class Result
        {
            public List<PhaseEvidence> Phases = new List<PhaseEvidence>();
            public string Method = "InputSystem queued device events consumed by ordinary Update and HDRP Play rendering. No manual Camera.Render or direct movement integration.";
            public string OriginalBackgroundInput;
            public string OriginalEditorInput;
            public bool InputSettingsRestored;
            public bool ReleasedThroughGameFrames;
            public bool Complete;
        }

        private static CloudFieldFlightCamera flight;
        private static CloudViewRenderer field;
        private static float originalSpeed;
        private static InputSettings.BackgroundBehavior previousBackground;
        private static InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
        private static Result result;
        private static string output;
        private static int phase;
        private static double started;
        private static int startFrame;
        private static int startMoveFrames;
        private static int startRenderFrames;
        private static float startDistance;
        private static float startYaw;
        private static bool captured;
        private static float cpuSum;
        private static float gpuSum;
        private static float maxGpu;
        private static int timingSamples;
        private static ulong lastTimingTimestamp;
        private static Vector3 startPosition;
        private static float startInputSeconds;
        private static int releaseFrame;
        private static readonly FrameTiming[] timings = new FrameTiming[1];
        private static readonly string[] names = { "W_default35", "W_Shift140", "E_up35", "Q_down35", "RMB_look", "Wheel_speed", "R_reset", "Near_F2", "Side_F3", "Overview_F1", "Fast_1", "Quality_3", "Balanced_2", "W_Ctrl7" };

        /// <summary>Begin explicit input testing in the existing live Play scene and preserve the input focus policy.</summary>
        public static void Begin(string folder)
        {
            if (!EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Normal Play mode is required.");
            }
            output = folder;
            Directory.CreateDirectory(output + "/01_Captures");
            Directory.CreateDirectory(output + "/02_Validation");
            flight = UnityEngine.Object.FindAnyObjectByType<CloudFieldFlightCamera>();
            field = flight.Field;
            originalSpeed = flight.BaseSpeed;
            names[0] = "W_default" + originalSpeed.ToString("0");
            names[1] = "W_Shift" + (originalSpeed * 4).ToString("0");
            names[2] = "E_up" + originalSpeed.ToString("0");
            names[3] = "Q_down" + originalSpeed.ToString("0");
            names[13] = "W_Ctrl" + (originalSpeed * .2f).ToString("0");
            previousBackground = InputSystem.settings.backgroundBehavior;
            previousEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            result = new Result();
            result.OriginalBackgroundInput = previousBackground.ToString();
            result.OriginalEditorInput = previousEditorInput.ToString();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.EnableDevice(Keyboard.current);
            InputSystem.EnableDevice(Mouse.current);
            flight.ResetView();
            flight.BaseSpeed = originalSpeed;
            // Let the invocation frame finish before timing movement, so tool latency is not flight time.
            phase = -1;
            StartPhase();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Queue a real device state for the next normal Input System update.</summary>
        private static void Keys(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
        }

        /// <summary>Record a phase baseline and select its physical control state rather than calling movement code.</summary>
        private static void StartPhase()
        {
            started = Time.realtimeSinceStartupAsDouble;
            startFrame = Time.frameCount;
            startMoveFrames = flight.InputMoveFrames;
            startRenderFrames = field.RenderFrames;
            startDistance = flight.TravelDistance;
            startPosition = flight.transform.position;
            startInputSeconds = flight.AppliedMovementSeconds;
            startYaw = flight.transform.eulerAngles.y;
            captured = false;
            cpuSum = 0;
            gpuSum = 0;
            maxGpu = 0;
            timingSamples = 0;
            lastTimingTimestamp = 0;
            Keys();
            if (phase == 0) { Keys(Key.W); }
            if (phase == 1) { Keys(Key.W, Key.LeftShift); }
            if (phase == 2) { Keys(Key.E); }
            if (phase == 3) { Keys(Key.Q); }
            if (phase == 6) { Keys(Key.R); }
            if (phase == 7) { Keys(Key.F2); }
            if (phase == 8) { Keys(Key.F3); }
            if (phase == 9) { Keys(Key.F1); }
            if (phase == 10) { Keys(Key.Digit1); }
            if (phase == 11) { Keys(Key.Digit3); }
            if (phase == 12) { Keys(Key.Digit2); }
            if (phase == 13)
            {
                flight.BaseSpeed = originalSpeed;
                Keys(Key.W, Key.LeftCtrl);
            }
            if (phase == 4)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Right));
            }
            if (phase == 5)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { scroll = new Vector2(0, 120) });
            }
        }

        /// <summary>Advance only after real Play frames and collect matching live frame timings/captures.</summary>
        private static void Tick()
        {
            if (!EditorApplication.isPlaying || flight == null)
            {
                Finish();
                return;
            }
            if (phase < 0)
            {
                if (Time.realtimeSinceStartupAsDouble - started > .5 && Time.frameCount > startFrame + 20)
                {
                    phase = 0;
                    StartPhase();
                }
                return;
            }
            if (phase == 4 && Time.frameCount > startFrame + 2)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { delta = new Vector2(2, 0) }.WithButton(MouseButton.Right));
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0
                && timings[0].frameStartTimestamp != lastTimingTimestamp)
            {
                lastTimingTimestamp = timings[0].frameStartTimestamp;
                cpuSum += (float)timings[0].cpuFrameTime;
                gpuSum += (float)timings[0].gpuFrameTime;
                maxGpu = Mathf.Max(maxGpu, (float)timings[0].gpuFrameTime);
                timingSamples++;
            }
            double duration = Time.realtimeSinceStartupAsDouble - started;
            if (!captured && duration > .7 && Time.frameCount > startFrame + 5)
            {
                field.CaptureRequest = output + "/01_Captures/" + names[phase] + ".png";
                captured = true;
            }
            float required = 1.35f;
            if (phase >= 7) { required = 2.8f; }
            if (duration < required || Time.frameCount < startFrame + 12)
            {
                return;
            }
            PhaseEvidence item = new PhaseEvidence();
            item.Name = names[phase];
            item.StartFrame = startFrame;
            item.EndFrame = Time.frameCount;
            item.Duration = (float)duration;
            item.Distance = flight.TravelDistance - startDistance;
            item.WorldDisplacement = Vector3.Distance(flight.transform.position, startPosition);
            item.AppliedInputSeconds = flight.AppliedMovementSeconds - startInputSeconds;
            item.ExpectedSpeed = flight.ActualSpeed;
            item.YawChange = Mathf.DeltaAngle(startYaw, flight.transform.eulerAngles.y);
            item.MoveFrames = flight.InputMoveFrames - startMoveFrames;
            item.RenderFrames = field.RenderFrames - startRenderFrames;
            item.TimingSamples = timingSamples;
            item.MaxGpuMs = maxGpu;
            if (timingSamples > 0)
            {
                item.MeanCpuMs = cpuSum / timingSamples;
                item.MeanGpuMs = gpuSum / timingSamples;
            }
            result.Phases.Add(item);
            File.WriteAllText(output + "/02_Validation/input_probe_progress.json", JsonUtility.ToJson(result, true));
            phase++;
            if (phase >= names.Length)
            {
                result.Complete = true;
                Finish();
                return;
            }
            StartPhase();
        }

        /// <summary>Release every injected key/button and restore the original account-independent input focus setting.</summary>
        public static void Finish()
        {
            EditorApplication.update -= Tick;
            Keys();
            InputSystem.QueueStateEvent(Mouse.current, new MouseState());
            releaseFrame = Time.frameCount;
            EditorApplication.update -= CompleteRelease;
            EditorApplication.update += CompleteRelease;
        }

        /// <summary>Consume key-up in the Game input buffer before restoring the editor's separate focus routing.</summary>
        private static void CompleteRelease()
        {
            if (EditorApplication.isPlaying && Time.frameCount < releaseFrame + 3)
            {
                return;
            }
            EditorApplication.update -= CompleteRelease;
            InputSystem.settings.backgroundBehavior = previousBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInput;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (flight != null)
            {
                flight.BaseSpeed = originalSpeed;
                flight.ResetView();
            }
            if (result != null)
            {
                result.InputSettingsRestored = InputSystem.settings.backgroundBehavior == previousBackground
                    && InputSystem.settings.editorInputBehaviorInPlayMode == previousEditorInput;
                result.ReleasedThroughGameFrames = Time.frameCount >= releaseFrame + 3;
                File.WriteAllText(output + "/02_Validation/input_probe.json", JsonUtility.ToJson(result, true));
            }
        }
    }
}
