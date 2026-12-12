using System;
using ClouDream.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ClouDream.Runtime.Strata
{
    /// <summary>
    /// HDRP CustomPass rendering the Sky/Sun Corona, Upper High-Altitude Cirrus, and Lower Cloud-Floor Deck
    /// in strict depth-sorted priority relative to Cumulus Towers (priority = 0 at AfterOpaqueAndSky).
    /// - SkyAndCirrus: priority = 10 (always behind Lower Deck &amp; Cumulus)
    /// - LowerDeckAbove: priority = 5 (renders when camera &gt;= lowerDeckAltitude, before Cumulus)
    /// - LowerDeckBelow: priority = -5 (renders when camera &lt; lowerDeckAltitude, after Cumulus)
    /// </summary>
    [Serializable]
    public class CloudStrataCustomPass : CustomPass
    {
        public enum StrataRenderStage
        {
            SkyAndCirrus = 0,
            LowerDeckAbove = 1,
            LowerDeckBelow = 2,
            AllBehindCumulus = 3
        }

        public StrataRenderStage stage = StrataRenderStage.SkyAndCirrus;

        private StylizedAtmosphereController _atmosphere;
        private UpperCirrusLayer _cirrus;
        private LowerCloudDeckController _lowerDeck;

        public CloudStrataCustomPass()
        {
            name = "CloudStrataPass";
            targetColorBuffer = TargetBuffer.Camera;
            targetDepthBuffer = TargetBuffer.None;
            clearFlags = ClearFlag.None;
        }

        protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
        {
            targetColorBuffer = TargetBuffer.Camera;
            targetDepthBuffer = TargetBuffer.None;
            clearFlags = ClearFlag.None;
            ResolveControllers();
        }

        protected override void Execute(CustomPassContext ctx)
        {
            ResolveControllers();

            CloudSystemConfig cfg = _atmosphere != null && _atmosphere.SystemConfig != null
                ? _atmosphere.SystemConfig
                : CloudSystemRegistry.ActiveConfig;

            if (_atmosphere != null && _atmosphere.LightingProfile != null)
            {
                float aoRad = cfg != null ? cfg.ambientOcclusionRadius : 0.28f;
                float probeDist = cfg != null ? cfg.thicknessProbeDistance : 0.48f;
                _atmosphere.LightingProfile.ApplyToCommandBuffer(ctx.cmd, aoRad, probeDist);

                CloudStrataState st = _atmosphere.GetCurrentStrataState();
                float morphSpeed = cfg != null ? cfg.cloudMorphSpeed : 0.025f;
                ctx.cmd.SetGlobalVector(CloudShaderIDs.WindParams, new Vector4(
                    st.windDirection.x * st.windSpeed,
                    st.windDirection.y * st.windSpeed,
                    st.windDirection.z * st.windSpeed,
                    st.timeSeconds * (morphSpeed * 20f)));
                ctx.cmd.SetGlobalVector(CloudShaderIDs.StrataAltitudes, new Vector4(
                    st.lowerDeckAltitude,
                    st.cumulusBaseAltitude,
                    st.cumulusMaxAltitude,
                    st.cirrusAltitude));
            }

            float lowerDeckAlt = cfg != null ? cfg.lowerDeckAltitude : -150f;
            float camY = ctx.hdCamera.camera.transform.position.y;
            bool cameraAboveDeck = camY >= lowerDeckAlt;

            switch (stage)
            {
                case StrataRenderStage.SkyAndCirrus:
                    DrawSkyAndCorona(ctx);
                    DrawUpperCirrus(ctx);
                    break;

                case StrataRenderStage.LowerDeckAbove:
                    if (cameraAboveDeck)
                    {
                        DrawLowerDeck(ctx);
                    }
                    break;

                case StrataRenderStage.LowerDeckBelow:
                    if (!cameraAboveDeck)
                    {
                        DrawLowerDeck(ctx);
                    }
                    break;

                case StrataRenderStage.AllBehindCumulus:
                    DrawSkyAndCorona(ctx);
                    DrawUpperCirrus(ctx);
                    DrawLowerDeck(ctx);
                    break;
            }
        }

        private void DrawSkyAndCorona(CustomPassContext ctx)
        {
            if (_atmosphere == null || !_atmosphere.isActiveAndEnabled) return;
            Material mat = _atmosphere.GetOrCreateSunCoronaMaterial();
            if (mat != null)
            {
                CoreUtils.DrawFullScreen(ctx.cmd, mat, ctx.propertyBlock, 0);
            }
        }

        private void DrawUpperCirrus(CustomPassContext ctx)
        {
            if (_cirrus == null || !_cirrus.isActiveAndEnabled) return;
            Material mat = _cirrus.GetOrCreateMaterial();
            if (mat != null)
            {
                CoreUtils.DrawFullScreen(ctx.cmd, mat, ctx.propertyBlock, 0);
            }
        }

        private void DrawLowerDeck(CustomPassContext ctx)
        {
            if (_lowerDeck == null || !_lowerDeck.isActiveAndEnabled) return;
            Material mat = _lowerDeck.GetOrCreateMaterial();
            if (mat != null)
            {
                CoreUtils.DrawFullScreen(ctx.cmd, mat, ctx.propertyBlock, 0);
            }
        }

        private void ResolveControllers()
        {
            if (_atmosphere == null)
            {
                _atmosphere = UnityEngine.Object.FindAnyObjectByType<StylizedAtmosphereController>();
            }
            if (_cirrus == null)
            {
                _cirrus = UnityEngine.Object.FindAnyObjectByType<UpperCirrusLayer>();
            }
            if (_lowerDeck == null)
            {
                _lowerDeck = UnityEngine.Object.FindAnyObjectByType<LowerCloudDeckController>();
            }
        }
    }
}
