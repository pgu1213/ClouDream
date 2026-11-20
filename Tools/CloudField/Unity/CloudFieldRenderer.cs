using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace CloudTransferStudy
{
    [ExecuteAlways]
    public class CloudFieldRenderer : CloudViewRenderer
    {
        public ComputeShader Integrator;
        public Shader CompositeShader;
        public CloudFieldInstance[] Instances;

        /// <summary>Preserve the old field presets while sharing the camera/capture contract.</summary>
        public override void SetQuality(int quality)
        {
            base.SetQuality(quality);
            if (quality == 0)
            {
                MovingSteps = 80;
                StillSteps = 160;
            }
            else if (quality == 2)
            {
                MovingSteps = 256;
                StillSteps = 480;
            }
            else
            {
                MovingSteps = 128;
                StillSteps = 256;
            }
        }

        /// <summary>Report the original independent-volume count through the shared view contract.</summary>
        public override int InstanceCount
        {
            get
            {
                if (Instances == null) { return 0; }
                return Instances.Length;
            }
        }

        // Per-instance history stores raw moments, never a view-aligned replacement cloud image.
        private sealed class Cache
        {
            public CloudFieldInstance Instance;
            public RenderTexture Moments;
            public RectInt Rectangle;
            public float Depth;
            public bool WasVisible;
        }

        private readonly Dictionary<CloudFieldInstance, Cache> caches = new Dictionary<CloudFieldInstance, Cache>();
        private readonly List<Cache> visible = new List<Cache>();
        private readonly Plane[] planes = new Plane[6];
        private MaterialPropertyBlock properties;
        private RenderTexture fieldColor;
        private Material composite;
        private Matrix4x4 previousCamera;
        private int previousSun = -1;
        private int previousMovingSteps;
        private int previousStillSteps;
        private bool wasMoving;

        /// <summary>Release only the field renderer's transient resources when scenes or quality change.</summary>
        private void OnDisable()
        {
            foreach (Cache cache in caches.Values)
            {
                Release(cache.Moments);
            }
            caches.Clear();
            Release(fieldColor);
            fieldColor = null;
            CoreUtils.Destroy(composite);
            composite = null;
        }

        /// <summary>Destroy an owned render target without deleting imported shared field assets.</summary>
        private static void Release(RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                DestroyImmediate(texture);
            }
        }

        /// <summary>Allocate a linear GPU target for optical moments or composed field color.</summary>
        private static RenderTexture MakeTarget(int width, int height, RenderTextureFormat format, bool compute)
        {
            RenderTexture texture = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            texture.name = "Cloud field transient";
            texture.enableRandomWrite = compute;
            texture.filterMode = FilterMode.Bilinear;
            texture.Create();
            return texture;
        }

        /// <summary>Generate stable low-discrepancy subpixel/depth sampling for both moving and still views.</summary>
        private static float Halton(int index, int basis)
        {
            float result = 0;
            float fraction = 1;
            while (index > 0)
            {
                fraction /= basis;
                result += fraction * (index % basis);
                index /= basis;
            }
            return result;
        }

        /// <summary>Map Unity Y-up coordinates into the exported Blender Z-up field.</summary>
        private static Vector3 Canonical(Vector3 value)
        {
            return new Vector3(value.x, value.z, value.y);
        }

        /// <summary>Order disjoint cloud boxes from back to front without per-frame delegate allocations.</summary>
        private static int CompareDepth(Cache first, Cache second)
        {
            return second.Depth.CompareTo(first.Depth);
        }

        /// <summary>Restrict each dispatch to its projected volume box; near-plane intersections use the full view.</summary>
        private static RectInt ScreenRectangle(Camera camera, Bounds bounds, int width, int height)
        {
            Vector2 minimum = Vector2.one;
            Vector2 maximum = Vector2.zero;
            for (int index = 0; index < 8; index++)
            {
                Vector3 sign = Vector3.one;
                if ((index & 1) == 0) { sign.x = -1; }
                if ((index & 2) == 0) { sign.y = -1; }
                if ((index & 4) == 0) { sign.z = -1; }
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, sign);
                Vector3 projected = camera.WorldToViewportPoint(corner);
                if (projected.z <= camera.nearClipPlane)
                {
                    return new RectInt(0, 0, width, height);
                }
                minimum = Vector2.Min(minimum, projected);
                maximum = Vector2.Max(maximum, projected);
            }
            int left = Mathf.Clamp(Mathf.FloorToInt(minimum.x * width) - 2, 0, width);
            int bottom = Mathf.Clamp(Mathf.FloorToInt(minimum.y * height) - 2, 0, height);
            int right = Mathf.Clamp(Mathf.CeilToInt(maximum.x * width) + 2, 0, width);
            int top = Mathf.Clamp(Mathf.CeilToInt(maximum.y * height) + 2, 0, height);
            return new RectInt(left, bottom, right - left, top - bottom);
        }

        /// <summary>Bind one shared data asset and dispatch its clipped camera-ray integration.</summary>
        private void Integrate(CommandBuffer commands, Camera camera, Cache cache, int width, int height, bool reset)
        {
            CloudTransferAsset asset = cache.Instance.Asset;
            Transform root = cache.Instance.transform;
            if (cache.Moments == null)
            {
                cache.Moments = MakeTarget(width, height, RenderTextureFormat.ARGBFloat, true);
                reset = true;
            }
            int sample = SampleCount;
            if (reset || !cache.WasVisible) { sample = 0; }
            int steps = StillSteps;
            if (CameraMoving) { steps = MovingSteps; }
            int kernel = Integrator.FindKernel("RenderCloud");
            commands.SetComputeTextureParam(Integrator, kernel, "_FineDensity", asset.FineDensity);
            commands.SetComputeTextureParam(Integrator, kernel, "_ProxyDensity", asset.ProxyDensity);
            commands.SetComputeTextureParam(Integrator, kernel, "_BaseNormal", asset.BaseNormal);
            commands.SetComputeTextureParam(Integrator, kernel, "_BaseVisibility", asset.BaseVisibility);
            commands.SetComputeTextureParam(Integrator, kernel, "_PaintNormal", asset.PaintNormal);
            commands.SetComputeTextureParam(Integrator, kernel, "_PaintVisibility", asset.PaintVisibility);
            commands.SetComputeTextureParam(Integrator, kernel, "_Accumulation", cache.Moments);
            commands.SetComputeVectorParam(Integrator, "_Minimum", asset.Minimum);
            commands.SetComputeVectorParam(Integrator, "_Maximum", asset.Maximum);
            commands.SetComputeVectorParam(Integrator, "_CameraPosition", Canonical(root.InverseTransformPoint(camera.transform.position)));
            commands.SetComputeVectorParam(Integrator, "_CameraForward", Canonical(root.InverseTransformDirection(camera.transform.forward)));
            commands.SetComputeVectorParam(Integrator, "_CameraRight", Canonical(root.InverseTransformDirection(camera.transform.right)));
            commands.SetComputeVectorParam(Integrator, "_CameraUp", Canonical(root.InverseTransformDirection(camera.transform.up)));
            commands.SetComputeVectorParam(Integrator, "_SunDirection", asset.Sunlight[SunIndex].normalized);
            float tangent = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            commands.SetComputeVectorParam(Integrator, "_PerspectiveTan", new Vector4(tangent * width / height, tangent, 0, 0));
            commands.SetComputeIntParams(Integrator, "_Resolution", width, height);
            commands.SetComputeIntParams(Integrator, "_DispatchOffset", cache.Rectangle.x, cache.Rectangle.y);
            commands.SetComputeIntParams(Integrator, "_DispatchExtent", cache.Rectangle.width, cache.Rectangle.height);
            commands.SetComputeIntParam(Integrator, "_SunIndex", SunIndex);
            commands.SetComputeIntParam(Integrator, "_SampleIndex", sample);
            commands.SetComputeIntParam(Integrator, "_RaySteps", steps);
            int jitterIndex = RenderFrames % 1024 + 1;
            commands.SetComputeVectorParam(Integrator, "_Jitter", new Vector4(Halton(jitterIndex, 2), Halton(jitterIndex, 3), Halton(jitterIndex, 5), 0));
            commands.DispatchCompute(Integrator, kernel, (cache.Rectangle.width + 7) / 8, (cache.Rectangle.height + 7) / 8, 1);
        }

        /// <summary>Render real independent cloud instances with frustum culling and back-to-front alpha composition.</summary>
        public void Render(CustomPassContext context)
        {
            Camera camera = context.hdCamera.camera;
            if (camera != GetComponent<Camera>() || camera.cameraType != CameraType.Game || Integrator == null || Instances == null)
            {
                return;
            }
            RenderFrames++;
            int width = Mathf.Max(32, Mathf.RoundToInt(context.hdCamera.actualWidth * ResolutionScale));
            int height = Mathf.Max(32, Mathf.RoundToInt(context.hdCamera.actualHeight * ResolutionScale));
            bool resolutionChanged = fieldColor == null || fieldColor.width != width || fieldColor.height != height;
            if (resolutionChanged)
            {
                OnDisable();
                fieldColor = MakeTarget(width, height, RenderTextureFormat.ARGBHalf, false);
            }
            if (composite == null) { composite = CoreUtils.CreateEngineMaterial(CompositeShader); }
            if (properties == null) { properties = new MaterialPropertyBlock(); }
            Matrix4x4 currentCamera = camera.projectionMatrix * camera.worldToCameraMatrix;
            CameraMoving = currentCamera != previousCamera;
            bool reset = CameraMoving || wasMoving || resolutionChanged || previousSun != SunIndex
                || previousMovingSteps != MovingSteps || previousStillSteps != StillSteps;
            if (reset) { SampleCount = 0; }
            wasMoving = CameraMoving;
            previousCamera = currentCamera;
            previousSun = SunIndex;
            previousMovingSteps = MovingSteps;
            previousStillSteps = StillSteps;

            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            visible.Clear();
            foreach (CloudFieldInstance instance in Instances)
            {
                if (instance == null || instance.Asset == null || !instance.isActiveAndEnabled) { continue; }
                Cache cache;
                if (!caches.TryGetValue(instance, out cache))
                {
                    cache = new Cache();
                    cache.Instance = instance;
                    caches.Add(instance, cache);
                }
                Bounds bounds = instance.WorldBounds();
                if (!GeometryUtility.TestPlanesAABB(planes, bounds))
                {
                    cache.WasVisible = false;
                    continue;
                }
                cache.Rectangle = ScreenRectangle(camera, bounds, width, height);
                if (cache.Rectangle.width == 0 || cache.Rectangle.height == 0) { continue; }
                cache.Depth = Vector3.Dot(bounds.center - camera.transform.position, camera.transform.forward);
                visible.Add(cache);
            }
            visible.Sort(CompareDepth);
            VisibleCount = visible.Count;
            CommandBuffer commands = context.cmd;
            commands.SetRenderTarget(fieldColor);
            commands.SetViewport(new Rect(0, 0, width, height));
            commands.ClearRenderTarget(false, true, new Color(.092f, .196f, .32f, 1));

            foreach (Cache cache in visible)
            {
                if (SampleCount < TargetSamples || !cache.WasVisible)
                {
                    Integrate(commands, camera, cache, width, height, reset);
                }
                cache.WasVisible = true;
                properties.Clear();
                properties.SetTexture("_Moments", cache.Moments);
                properties.SetVector("_Rectangle", new Vector4(cache.Rectangle.xMin, cache.Rectangle.yMin, cache.Rectangle.xMax, cache.Rectangle.yMax));
                CoreUtils.DrawFullScreen(commands, composite, properties, 0);
            }
            SampleCount = Mathf.Min(SampleCount + 1, TargetSamples);
            commands.SetRenderTarget(context.cameraColorBuffer);
            commands.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            properties.Clear();
            properties.SetTexture("_FieldColor", fieldColor);
            properties.SetVector("_OutputSize", new Vector4(context.hdCamera.actualWidth, context.hdCamera.actualHeight, 0, 0));
            CoreUtils.DrawFullScreen(commands, composite, properties, 1);
        }


    }

    [Serializable]
    public class CloudFieldPass : CustomPass
    {
        public CloudFieldRenderer Renderer;

        /// <summary>Draw the cloud field into its designated Game camera during the ordinary HDRP frame.</summary>
        protected override void Execute(CustomPassContext context)
        {
            if (Renderer != null) { Renderer.Render(context); }
        }
    }
}
