using System;
using UnityEngine;

namespace CloudTransferStudy
{
    [Serializable]
    public class CloudTransferView
    {
        public string Name;

        public Vector3 CameraCanonical;
        public Vector3 TargetCanonical;
        public float OrthoWidthCanonical;
    }

    public class CloudTransferAsset : ScriptableObject
    {
        public string Identifier;
        public string StyleSha256;

        public Vector3 Minimum;
        public Vector3 Maximum;
        public float WorldScale;
        // Compact environment variants encode signed RGB normals into linear UNorm; original transfer assets remain false.
        public bool UnsignedNormals;

        // Texture axes are Blender xyz; RGB normals and visibility are linear data, never sRGB colors.
        public Texture3D FineDensity;
        public Texture3D ProxyDensity;
        // Optional exact squared distance to occupied brick centers in Blender source units.
        // Consumers subtract the occupied-brick radius and query-to-cell-center distance before skipping.
        public Texture3D EmptySpaceDistanceSquared;
        public Texture3D EmptyDistanceFineSource;
        public Texture3D EmptyDistanceProxySource;
        public Vector3 EmptyDistanceMinimum;
        public Vector3 EmptyDistanceMaximum;
        public Texture3D BaseNormal;
        public Texture3D BaseVisibility;
        public Texture3D PaintNormal;
        public Texture3D PaintVisibility;

        public Vector3[] Sunlight;
        public CloudTransferView[] Views;
    }
}
