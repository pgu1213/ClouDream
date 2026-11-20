using UnityEngine;
using CloudTransferStudy;
using CloudTransferStudy.Procedural;

// Only the authoring comparison uses one isolated source; the production sky keeps its procedural distribution.
public sealed class CloudContourStudyProfile : CloudDistributionFormationProfile
{
    public int SourceIndex;
    public float SourceWidth = 2000;

    /// <summary>Use a long trace contract without invoking the older finite-field distance sampling branch.</summary>
    public override float TraceDistance
    {
        get { return 12000; }
    }

    /// <summary>Place a single normalized source at the origin for same-camera silhouette comparisons.</summary>
    public override CloudFormationData GenerateRegion(CloudTransferAsset[] assets, CloudEnvironmentSource environment, Vector3 center)
    {
        CloudTransferAsset asset = assets[SourceIndex];
        float scale = SourceWidth / (asset.Maximum.x - asset.Minimum.x);
        Vector3 localCenter = (asset.Minimum + asset.Maximum) * .5f;
        Vector3 origin = -new Vector3(localCenter.x, localCenter.z, localCenter.y) * scale;
        Vector3 sourceSize = asset.Maximum - asset.Minimum;
        Bounds bounds = new Bounds(Vector3.zero, new Vector3(sourceSize.x, sourceSize.z, sourceSize.y) * scale + Vector3.one * 44);
        Texture2D map = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
        map.SetPixel(0, 0, Color.white);
        map.Apply();
        return new CloudFormationData
        {
            Nodes = new CloudWorldNode[]
            {
                new CloudWorldNode
                {
                    OriginScale = new Vector4(origin.x, origin.y, origin.z, scale),
                    KindSeedDensityLayer = new Vector4(SourceIndex, .31f, 1, 1)
                }
            },
            NodeBounds = new Bounds[] { bounds },
            Bounds = bounds,
            Map = map,
            OwnsMap = true,
            Seed = Seed,
            UpperCount = 1,
            MinimumWidth = bounds.size.x,
            MaximumWidth = bounds.size.x
        };
    }
}
