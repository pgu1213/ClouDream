using UnityEngine;

namespace CloudTransferStudy
{
    public class CloudFieldInstance : MonoBehaviour
    {
        // Instances share immutable 3D fields; translating them does not duplicate texture memory.
        public CloudTransferAsset Asset;

        /// <summary>Return a conservative world-space box for a uniformly scaled, unrotated field.</summary>
        public Bounds WorldBounds()
        {
            Vector3 center = (Asset.Minimum + Asset.Maximum) * .5f;
            Vector3 size = Asset.Maximum - Asset.Minimum;
            center = new Vector3(center.x, center.z, center.y);
            size = new Vector3(size.x, size.z, size.y);
            return new Bounds(transform.TransformPoint(center), size * transform.lossyScale.x);
        }
    }
}
