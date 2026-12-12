using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// Lightweight zero-GC runtime registry linking HDRP CustomPass, Cumulus Renderer,
    /// Distribution Tower Provider, and Atmosphere Bridge across Edit Mode and Play Mode.
    /// </summary>
    public static class CloudSystemRegistry
    {
        public static CloudSystemConfig ActiveConfig { get; private set; }
        public static ICloudTowerProvider ActiveTowerProvider { get; private set; }
        public static ICloudRenderTelemetryProvider ActiveRenderTelemetry { get; private set; }
        public static ICloudAtmosphereBridge ActiveAtmosphereBridge { get; private set; }

        /// <summary>
        /// Optional hook invoked by the HDRP Cumulus CustomPass to execute GPU rendering.
        /// Set by CloudRendererManager on enable.
        /// </summary>
        public static object ActiveRendererHandle { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            ActiveConfig = null;
            ActiveTowerProvider = null;
            ActiveRenderTelemetry = null;
            ActiveAtmosphereBridge = null;
            ActiveRendererHandle = null;
        }

        public static void RegisterConfig(CloudSystemConfig config)
        {
            if (config != null)
            {
                ActiveConfig = config;
            }
        }

        public static void UnregisterConfig(CloudSystemConfig config)
        {
            if (ActiveConfig == config)
            {
                ActiveConfig = null;
            }
        }

        public static void RegisterTowerProvider(ICloudTowerProvider provider)
        {
            if (provider != null)
            {
                ActiveTowerProvider = provider;
            }
        }

        public static void UnregisterTowerProvider(ICloudTowerProvider provider)
        {
            if (ActiveTowerProvider == provider)
            {
                ActiveTowerProvider = null;
            }
        }

        public static void RegisterRenderer(object rendererHandle, ICloudRenderTelemetryProvider telemetryProvider)
        {
            ActiveRendererHandle = rendererHandle;
            ActiveRenderTelemetry = telemetryProvider;
        }

        public static void UnregisterRenderer(object rendererHandle)
        {
            if (ActiveRendererHandle == rendererHandle)
            {
                ActiveRendererHandle = null;
                ActiveRenderTelemetry = null;
            }
        }

        public static void RegisterAtmosphereBridge(ICloudAtmosphereBridge bridge)
        {
            if (bridge != null)
            {
                ActiveAtmosphereBridge = bridge;
            }
        }

        public static void UnregisterAtmosphereBridge(ICloudAtmosphereBridge bridge)
        {
            if (ActiveAtmosphereBridge == bridge)
            {
                ActiveAtmosphereBridge = null;
            }
        }
    }
}
