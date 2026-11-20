using UnityEngine;

namespace CloudTransferStudy.Procedural
{
    public sealed class CloudConstantEnvironmentSource : CloudEnvironmentSource
    {
        [Range(0, 2)] public float CoverageMultiplier = 1;
        [Range(.1f, 3)] public float DensityMultiplier = 1;

        /// <summary>Provide a fixed study environment without changing ClouDream's existing weather system.</summary>
        public override CloudEnvironmentState Evaluate(Vector3 worldPosition)
        {
            return new CloudEnvironmentState
            {
                CoverageMultiplier = CoverageMultiplier,
                DensityMultiplier = DensityMultiplier
            };
        }
    }
}
