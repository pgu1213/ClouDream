using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace CloudTransferStudy
{
    [ExecuteAlways]
    public class CloudTransferRenderer : MonoBehaviour
    {
        public CloudTransferAsset Asset;
        public ComputeShader Integrator;
        public Shader DisplayShader;
        public Transform VolumeRoot;

        public int SunIndex;
        public int RaySteps = 640;
        public int TargetSamples = 128;
        public bool ConvertOutputToSrgb;

        public int SampleCount;
        public int RenderInvocationCount;
        public int UpdateFrameCount;
        public string CaptureRequest;

        private RenderTexture accumulation;
        private Matrix4x4 lastCameraMatrix;
        private Matrix4x4 lastRootMatrix;
        private float lastOrtho;
        private float lastFov;
        private bool lastOrthographic;
        private CloudTransferAsset lastAsset;
        private int lastSun = -1;
        private bool capturing;

        /// <summary>Release GPU resources when leaving or rebuilding the isolated test scene.</summary>
        private void OnDisable()
        {
            if (accumulation != null)
            {
                accumulation.Release();
                DestroyImmediate(accumulation);
                accumulation = null;
            }
        }

        /// <summary>Record real player-loop advancement and capture only settled ordinary game frames.</summary>
        private void Update()
        {
            UpdateFrameCount++;

            if (Application.isPlaying && !capturing && !string.IsNullOrEmpty(CaptureRequest) && SampleCount >= TargetSamples)
            {
                string path = CaptureRequest;
                CaptureRequest = string.Empty;
                StartCoroutine(CaptureFrame(path));
            }
        }

        /// <summary>Capture the composited game view after its normal rendering loop, not Camera.Render on demand.</summary>
        private IEnumerator CaptureFrame(string path)
        {
            capturing = true;
            yield return new WaitForEndOfFrame();

            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            Destroy(image);

            string evidence = "{\"frame\":" + Time.frameCount + ",\"samples\":" + SampleCount
                + ",\"renderInvocations\":" + RenderInvocationCount + ",\"updates\":" + UpdateFrameCount
                + ",\"width\":" + Screen.width + ",\"height\":" + Screen.height + "}";
            File.WriteAllText(Path.ChangeExtension(path, ".json"), evidence);
            capturing = false;
        }

        /// <summary>Use a deterministic low-discrepancy sequence for subpixel and depth-phase integration.</summary>
        private static float Halton(int index, int basis)
        {
            float value = 0;
            float fraction = 1;

            while (index > 0)
            {
                fraction /= basis;
                value += fraction * (index % basis);
                index /= basis;
            }

            return value;
        }

        /// <summary>Map Unity's left-handed Y-up frame to the stored Blender Z-up canonical axes.</summary>
        private static Vector3 ToCanonicalAxes(Vector3 value)
        {
            return new Vector3(value.x, value.z, value.y);
        }

        /// <summary>Trace independent fine/proxy volumes and accumulate raw moments before nonlinear tone mapping.</summary>
        public RenderTexture Render(CommandBuffer commands, Camera camera, int width, int height)
        {
            RenderInvocationCount++;

            if (Asset == null || Integrator == null || VolumeRoot == null)
            {
                return null;
            }

            bool reset = false;

            if (accumulation == null || accumulation.width != width || accumulation.height != height)
            {
                OnDisable();
                accumulation = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                accumulation.name = "Cloud raw optical moments";
                accumulation.enableRandomWrite = true;
                accumulation.filterMode = FilterMode.Point;
                accumulation.Create();
                reset = true;
            }

            if (lastCameraMatrix != camera.transform.localToWorldMatrix || lastRootMatrix != VolumeRoot.localToWorldMatrix
                || lastAsset != Asset || lastSun != SunIndex || lastOrtho != camera.orthographicSize
                || lastFov != camera.fieldOfView || lastOrthographic != camera.orthographic)
            {
                reset = true;
            }

            if (reset)
            {
                SampleCount = 0;
                lastCameraMatrix = camera.transform.localToWorldMatrix;
                lastRootMatrix = VolumeRoot.localToWorldMatrix;
                lastAsset = Asset;
                lastSun = SunIndex;
                lastOrtho = camera.orthographicSize;
                lastFov = camera.fieldOfView;
                lastOrthographic = camera.orthographic;
            }

            if (SampleCount >= TargetSamples)
            {
                return accumulation;
            }

            float scale = VolumeRoot.lossyScale.x;
            float verticalSpan = camera.orthographicSize * 2 / scale;
            Vector3 position = ToCanonicalAxes(VolumeRoot.InverseTransformPoint(camera.transform.position));
            Vector3 forward = ToCanonicalAxes(VolumeRoot.InverseTransformDirection(camera.transform.forward));
            Vector3 right = ToCanonicalAxes(VolumeRoot.InverseTransformDirection(camera.transform.right));
            Vector3 up = ToCanonicalAxes(VolumeRoot.InverseTransformDirection(camera.transform.up));
            int kernel = Integrator.FindKernel("RenderCloud");

            commands.SetComputeTextureParam(Integrator, kernel, "_FineDensity", Asset.FineDensity);
            commands.SetComputeTextureParam(Integrator, kernel, "_ProxyDensity", Asset.ProxyDensity);
            commands.SetComputeTextureParam(Integrator, kernel, "_BaseNormal", Asset.BaseNormal);
            commands.SetComputeTextureParam(Integrator, kernel, "_BaseVisibility", Asset.BaseVisibility);
            commands.SetComputeTextureParam(Integrator, kernel, "_PaintNormal", Asset.PaintNormal);
            commands.SetComputeTextureParam(Integrator, kernel, "_PaintVisibility", Asset.PaintVisibility);
            commands.SetComputeTextureParam(Integrator, kernel, "_Accumulation", accumulation);

            commands.SetComputeVectorParam(Integrator, "_Minimum", Asset.Minimum);
            commands.SetComputeVectorParam(Integrator, "_Maximum", Asset.Maximum);
            commands.SetComputeVectorParam(Integrator, "_CameraPosition", position);
            commands.SetComputeVectorParam(Integrator, "_CameraForward", forward);
            commands.SetComputeVectorParam(Integrator, "_CameraRight", right);
            commands.SetComputeVectorParam(Integrator, "_CameraUp", up);
            commands.SetComputeVectorParam(Integrator, "_SunDirection", Asset.Sunlight[SunIndex].normalized);
            commands.SetComputeVectorParam(Integrator, "_OrthoSpan", new Vector4(verticalSpan * width / height, verticalSpan, 0, 0));
            float tangent = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            commands.SetComputeVectorParam(Integrator, "_PerspectiveTan", new Vector4(tangent * width / height, tangent, 0, 0));
            commands.SetComputeIntParam(Integrator, "_Perspective", Convert.ToInt32(!camera.orthographic));
            commands.SetComputeIntParams(Integrator, "_Resolution", width, height);
            commands.SetComputeIntParam(Integrator, "_SunIndex", SunIndex);
            commands.SetComputeIntParam(Integrator, "_SampleIndex", SampleCount);
            commands.SetComputeIntParam(Integrator, "_RaySteps", RaySteps);
            commands.SetComputeVectorParam(Integrator, "_Jitter", new Vector4(Halton(SampleCount + 1, 2), Halton(SampleCount + 1, 3), Halton(SampleCount + 1, 5), 0));
            commands.DispatchCompute(Integrator, kernel, (width + 7) / 8, (height + 7) / 8, 1);

            SampleCount++;
            return accumulation;
        }
    }

    [Serializable]
    public class CloudTransferPass : CustomPass
    {
        public CloudTransferRenderer Renderer;

        private Material display;

        /// <summary>Render actual 3D fields into the ordinary HDRP game camera, using its current transform.</summary>
        protected override void Execute(CustomPassContext context)
        {
            if (Renderer == null || context.hdCamera.camera.cameraType != CameraType.Game)
            {
                return;
            }

            RenderTexture output = Renderer.Render(context.cmd, context.hdCamera.camera, context.hdCamera.actualWidth, context.hdCamera.actualHeight);

            if (output == null)
            {
                return;
            }

            if (display == null)
            {
                display = CoreUtils.CreateEngineMaterial(Renderer.DisplayShader);
            }

            display.SetTexture("_CloudOutput", output);
            display.SetInt("_OutputTransfer", Convert.ToInt32(Renderer.ConvertOutputToSrgb));
            CoreUtils.DrawFullScreen(context.cmd, display);
        }

        /// <summary>Dispose only this isolated pass's material when the test scene is closed.</summary>
        protected override void Cleanup()
        {
            CoreUtils.Destroy(display);
        }
    }
}
