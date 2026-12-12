using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using ClouDream.Core;

namespace ClouDream.Rendering
{
    /// <summary>
    /// HDRP 17.7.0 CustomPass executing the ClouDream Hybrid Multi-Lobe SDF Cumulus Renderer
    /// at AfterOpaqueAndSky (priority 0). Draws Far Impostors -> Mid LOD -> Hero LOD -> Interior Mist
    /// directly in pre-exposed linear HDR with zero GC allocations.
    /// </summary>
    [Serializable]
    public sealed class CloudRenderingCustomPass : CustomPass
    {
        [Tooltip("Optional direct reference to CloudRendererManager. Auto-resolved via CloudSystemRegistry if null.")]
        public CloudRendererManager rendererOverride;

        [Tooltip("Render clouds in Scene View as well as Game Camera.")]
        public bool renderInSceneView = true;

        private ProfilingSampler m_PassSampler;

        protected override bool executeInSceneView => renderInSceneView;

        protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
        {
            m_PassSampler = new ProfilingSampler("ClouDream Hybrid Cumulus Pass");
        }

        protected override void Execute(CustomPassContext ctx)
        {
            Camera cam = ctx.hdCamera.camera;
            if (cam == null)
                return;

            // Skip tiny asset preview / reflection probe cameras to keep Editor super fast
            if (cam.cameraType == CameraType.Preview)
                return;

            CloudRendererManager manager = rendererOverride;
            if (manager == null)
            {
                manager = CloudSystemRegistry.ActiveRendererHandle as CloudRendererManager;
            }

            if (manager == null || !manager.isActiveAndEnabled)
                return;

            using (new ProfilingScope(ctx.cmd, m_PassSampler))
            {
                manager.ExecuteCustomPass(ctx);
            }
        }

        protected override void Cleanup()
        {
            // GPU resources are owned and cleanly disposed by CloudRendererManager.
        }
    }
}
