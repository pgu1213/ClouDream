using System;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using CloudTransferStudy.Procedural;

namespace CloudTransferStudy.Sky
{
    public sealed class CloudSkyEnvironmentController : MonoBehaviour
    {
        public CloudProceduralRenderer Template;
        public Camera TargetCamera;

        /// <summary>Bind the saved environment to its selected camera without owning the player's movement or camera lens.</summary>
        private void OnEnable()
        {
            if (Template != null && TargetCamera != null) { AttachTo(TargetCamera); }
        }

        /// <summary>Attach the reusable sky to an existing game camera while preserving its transform, FOV and player controller.</summary>
        public void AttachTo(Camera camera)
        {
            if (camera == null || Template == null) { throw new ArgumentException("A camera and environment template are required."); }
            Camera oldCamera = TargetCamera;
            if (oldCamera != null && oldCamera != camera)
            {
                oldCamera.enabled = false;
                CloudProceduralRenderer oldRenderer = oldCamera.GetComponent<CloudProceduralRenderer>();
                if (oldRenderer != null) { oldRenderer.enabled = false; }
            }
            TargetCamera = camera;
            Camera explorer = Template.GetComponent<Camera>();
            bool useExplorer = camera == explorer;
            explorer.enabled = useExplorer;
            Template.enabled = useExplorer;
            CloudFieldFlightCamera flight = explorer.GetComponent<CloudFieldFlightCamera>();
            if (flight != null)
            {
                flight.enabled = useExplorer;
                if (flight.HelpCanvas != null) { flight.HelpCanvas.enabled = useExplorer; }
            }
            CloudSkyCruise cruise = explorer.GetComponent<CloudSkyCruise>();
            if (cruise != null)
            {
                cruise.Cruise = false;
                cruise.enabled = useExplorer;
            }
            CloudProceduralRenderer renderer = camera.GetComponent<CloudProceduralRenderer>();
            if (renderer == null) { renderer = camera.gameObject.AddComponent<CloudProceduralRenderer>(); }
            if (renderer != Template)
            {
                renderer.Profile = Template.Profile;
                renderer.Environment = Template.Environment;
                renderer.Sources = Template.Sources;
                renderer.RuntimeSeed = Template.RuntimeSeed;
                renderer.DensityMultiplier = Template.DensityMultiplier;
                renderer.Integrator = Template.Integrator;
                renderer.DisplayShader = Template.DisplayShader;
                renderer.Brush = Template.Brush;
                renderer.BrushWorldSize = Template.BrushWorldSize;
                renderer.MicroNormalStrength = Template.MicroNormalStrength;
                renderer.WorldDetailStrength = Template.WorldDetailStrength;
                renderer.AerialDensity = Template.AerialDensity;
                renderer.VisibilityStep = Template.VisibilityStep;
                renderer.CacheVerticalResolution = Template.CacheVerticalResolution;
                renderer.SkyEnvironmentBlend = Template.SkyEnvironmentBlend;
                renderer.LodStart = Template.LodStart;
                renderer.StableMotionSampling = Template.StableMotionSampling;
                renderer.SourceStepFraction = Template.SourceStepFraction;
                renderer.SunIndex = Template.SunIndex;
                renderer.UseDistanceLod = true;
                renderer.SetQuality(1);
            }
            renderer.enabled = true;
            camera.enabled = true;
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, renderer.Profile.TraceDistance + 2000);
            HDAdditionalCameraData additional = camera.GetComponent<HDAdditionalCameraData>();
            if (additional == null) { additional = camera.gameObject.AddComponent<HDAdditionalCameraData>(); }
            additional.customRenderingSettings = true;
            additional.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, true);
            additional.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = true;
            CustomPassVolume volume = GetComponentInChildren<CustomPassVolume>(true);
            foreach (CustomPass pass in volume.customPasses)
            {
                CloudProceduralPass skyPass = pass as CloudProceduralPass;
                if (skyPass != null) { skyPass.Renderer = renderer; }
            }
            float quantum = renderer.Profile.StreamingQuantum;
            renderer.RegionCenter = new Vector3(Mathf.Floor(camera.transform.position.x / quantum) * quantum, 0,
                Mathf.Floor(camera.transform.position.z / quantum) * quantum);
            renderer.Rebuild();
        }
    }
}
