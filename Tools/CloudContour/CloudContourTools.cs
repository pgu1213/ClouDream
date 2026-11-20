using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CloudTransferStudy;
using CloudTransferStudy.Procedural;

// Offline authoring only: source assets remain immutable until an independently baked contour set is selected.
public static class CloudContourTools
{
    [Serializable]
    public class SourceInfo
    {
        public string Identifier;
        public Vector3 Minimum;
        public Vector3 Maximum;
        public int Width;
        public int Height;
        public int Depth;
    }

    /// <summary>Read all source slices in canonical XYZ order, preserving the entire source volume rather than just its first layer.</summary>
    public static float[] ReadDensity(Texture3D source)
    {
        AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(source, 0, TextureFormat.RFloat);
        request.WaitForCompletion();
        if (request.hasError || request.layerCount != source.depth)
        {
            throw new IOException("Incomplete contour source readback.");
        }
        float[] values = new float[source.width * source.height * source.depth];
        for (int layer = 0; layer < source.depth; layer++)
        {
            float[] slice = request.GetData<float>(layer).ToArray();
            Array.Copy(slice, 0, values, layer * source.width * source.height, slice.Length);
        }
        return values;
    }

    /// <summary>Export only source density and metadata for deterministic feature placement and independent silhouette meshes.</summary>
    public static string Export(string output)
    {
        CloudProceduralRenderer field = UnityEngine.Object.FindAnyObjectByType<CloudProceduralRenderer>();
        foreach (CloudTransferAsset source in field.Sources)
        {
            string id = source.Identifier.Split('_')[0];
            string path = output + "/02_Source/" + id;
            Directory.CreateDirectory(path);
            SourceInfo info = new SourceInfo();
            info.Identifier = source.Identifier;
            info.Minimum = source.Minimum;
            info.Maximum = source.Maximum;
            info.Width = source.FineDensity.width;
            info.Height = source.FineDensity.height;
            info.Depth = source.FineDensity.depth;
            File.WriteAllText(path + "/source.json", JsonUtility.ToJson(info, true));
            foreach (string name in new string[] { "Fine", "Proxy" })
            {
                Texture3D texture = source.FineDensity;
                if (name == "Proxy")
                {
                    texture = source.ProxyDensity;
                }
                float[] values = ReadDensity(texture);
                byte[] bytes = new byte[values.Length * 4];
                Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(path + "/" + name + ".f32", bytes);
            }
        }
        return output + "/02_Source";
    }
}
