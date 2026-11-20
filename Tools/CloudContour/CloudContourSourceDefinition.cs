using UnityEngine;
using CloudTransferStudy;

// The existing sky consumes Volume only. Meshes are editable authoring/export LODs, not additional draw objects.
public sealed class CloudContourSourceDefinition : ScriptableObject
{
    public CloudTransferAsset Volume;
    public Mesh[] AuthoringLods;
    public int[] TriangleCounts;
}
