using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CloudTransferStudy.Procedural
{
    [StructLayout(LayoutKind.Sequential)]
    [Serializable]
    public struct CloudWorldNode
    {
        // GPU32-byte contract: xyz world origin, w uniform scale; kind/seed/density/layer in the second float4.
        public Vector4 OriginScale;
        public Vector4 KindSeedDensityLayer;
    }

    public struct CloudEnvironmentState
    {
        public float CoverageMultiplier;
        public float DensityMultiplier;
    }

    public abstract class CloudEnvironmentSource : MonoBehaviour
    {
        /// <summary>Supply formation coverage and optical density at a stable world position.</summary>
        public abstract CloudEnvironmentState Evaluate(Vector3 worldPosition);
    }

    public abstract class CloudFormationProfile : ScriptableObject
    {
        /// <summary>Generate reproducible geometry/data from distribution inputs, independently of camera placement.</summary>
        public abstract CloudFormationData Generate(CloudTransferAsset[] assets, CloudEnvironmentSource environment);

        /// <summary>Generate a stable world-coordinate work set; finite profiles retain their original behavior.</summary>
        public virtual CloudFormationData GenerateRegion(CloudTransferAsset[] assets, CloudEnvironmentSource environment, Vector3 center)
        {
            return Generate(assets, environment);
        }

        /// <summary>Return zero for finite studies, or an aligned world work-set quantum for streaming environments.</summary>
        public virtual float StreamingQuantum
        {
            get { return 0; }
        }

        /// <summary>Limit ray work independently of the camera's far plane.</summary>
        public virtual float TraceDistance
        {
            get { return 8000; }
        }
    }

    public sealed class CloudFormationData
    {
        public CloudWorldNode[] Nodes;
        public Bounds[] NodeBounds;
        public Bounds Bounds;
        public Texture2D Map;
        public bool OwnsMap;
        public int UpperCount;
        public int Seed;
        public float MinimumWidth;
        public float MaximumWidth;
    }
}
