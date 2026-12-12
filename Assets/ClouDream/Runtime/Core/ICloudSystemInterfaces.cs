using System.Collections.Generic;
using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// Implemented by the Automatic Cloud-Layer Distribution manager (@strata-world).
    /// Supplies active cumulus tower instances, optional custom lobes, and distribution metrics.
    /// </summary>
    public interface ICloudTowerProvider
    {
        /// <summary>Updates chunk/toroidal streaming around the current camera world position.</summary>
        void UpdateStreamingCenter(Vector3 cameraWorldPosition);

        /// <summary>Active cumulus towers currently in the sky volume.</summary>
        IReadOnlyList<CloudTowerDescriptor> ActiveTowers { get; }

        /// <summary>Optional custom lobe list referenced by CloudTowerDescriptor.customLobeStart/Count. May be null or empty.</summary>
        IReadOnlyList<CloudLobeDescriptor> CustomLobes { get; }

        /// <summary>Monotonically incremented whenever towers or custom lobes change so the renderer only re-uploads on dirty.</summary>
        int DataVersion { get; }

        /// <summary>Exports Priority #2 automatic distribution metrics (Clark-Evans R, corridor clearance, strata bounds).</summary>
        CloudDistributionTelemetry GetDistributionTelemetry();
    }

    /// <summary>
    /// Implemented by the Cloud Renderer (@architect) so Flight Tools & Benchmark Capture can query real-time telemetry.
    /// </summary>
    public interface ICloudRenderTelemetryProvider
    {
        CloudRenderTelemetry GetRenderTelemetry();
        void ForceRefreshBuffers();
        void ResetTelemetryAccumulators();
    }

    /// <summary>
    /// Implemented by the Stylized Atmosphere/Sky controller (@strata-world) to keep sun/sky/wind in sync with clouds.
    /// </summary>
    public interface ICloudAtmosphereBridge
    {
        CloudStrataState GetCurrentStrataState();
        void SyncFromLightingProfile(CloudLightingProfile profile, CloudSystemConfig config);
    }
}
