using System.Collections;
using System.IO;
using UnityEngine;

namespace CloudTransferStudy
{
    // Both independent-asset and unified procedural studies share flight, quality and real-frame capture behavior.
    public abstract class CloudViewRenderer : MonoBehaviour
    {
        [Range(.35f, 1f)] public float ResolutionScale = .75f;
        public int MovingSteps = 128;
        public int StillSteps = 256;
        public int TargetSamples = 32;
        [Range(0, 3)] public int SunIndex;

        public int VisibleCount;
        public int SampleCount;
        public int RenderFrames;
        public int UpdateFrames;
        public bool CameraMoving;
        public string CaptureRequest;
        public string QualityName = "Balanced";

        private bool captureRunning;

        /// <summary>Expose the real formation count without making the camera depend on one rendering implementation.</summary>
        public abstract int InstanceCount { get; }

        /// <summary>Describe the current study in the shared flight overlay.</summary>
        public virtual string StatusLabel
        {
            get { return "CLOUD FIELD / " + InstanceCount + " clouds / " + VisibleCount + " visible"; }
        }

        /// <summary>Allow environment-specific controls without coupling flight input to a concrete renderer.</summary>
        public virtual string ExtraControlHint
        {
            get { return string.Empty; }
        }

        /// <summary>Allow procedural views to derive inspection points from generated geometry.</summary>
        public virtual bool TryGetViewPose(int view, out Vector3 position, out Vector3 target)
        {
            position = Vector3.zero;
            target = Vector3.zero;
            return false;
        }

        /// <summary>Track ordinary Play updates and request captures after the actual rendered frame.</summary>
        protected virtual void Update()
        {
            UpdateFrames++;
            if (Application.isPlaying && !captureRunning && !string.IsNullOrEmpty(CaptureRequest))
            {
                string path = CaptureRequest;
                CaptureRequest = string.Empty;
                StartCoroutine(CaptureFrame(path));
            }
        }

        /// <summary>Capture the normal GameView with timing evidence rather than manually invoking camera rendering.</summary>
        private IEnumerator CaptureFrame(string path)
        {
            captureRunning = true;
            yield return new WaitForEndOfFrame();
            Texture2D screenshot = ScreenCapture.CaptureScreenshotAsTexture();
            if (screenshot != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, screenshot.EncodeToPNG());
                Destroy(screenshot);
                string evidence = "{\"frame\":" + Time.frameCount + ",\"renderFrames\":" + RenderFrames
                    + ",\"updates\":" + UpdateFrames + ",\"samples\":" + SampleCount + ",\"visible\":" + VisibleCount
                    + ",\"cameraMoving\":" + CameraMoving.ToString().ToLowerInvariant() + "}";
                File.WriteAllText(Path.ChangeExtension(path, ".json"), evidence);
            }
            captureRunning = false;
        }

        /// <summary>Change integration cost without changing the formation or its shared art data.</summary>
        public virtual void SetQuality(int quality)
        {
            if (quality == 0)
            {
                QualityName = "Fast";
                ResolutionScale = .55f;
                MovingSteps = 96;
                StillSteps = 192;
                TargetSamples = 24;
            }
            else if (quality == 2)
            {
                QualityName = "Quality";
                ResolutionScale = 1;
                MovingSteps = 320;
                StillSteps = 640;
                TargetSamples = 64;
            }
            else
            {
                QualityName = "Balanced";
                ResolutionScale = .75f;
                MovingSteps = 192;
                StillSteps = 384;
                TargetSamples = 32;
            }
            SampleCount = 0;
        }
    }
}
