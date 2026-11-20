using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using CloudTransferStudy;

public static class CloudContourMeshImporter
{
    [Serializable]
    private class MeshInfo
    {
        public int VertexCount;
        public int TriangleCount;
    }

    /// <summary>Import selected low-poly geometry in Unity Y-up coordinates, reversing winding for the reflected axis mapping.</summary>
    public static string Import()
    {
        string output = "Assets/CloudContourDetail/Meshes/Balanced";
        Directory.CreateDirectory(output);
        foreach (string id in new string[] { "S02", "M01", "L02" })
        {
            CloudContourSourceDefinition definition = ScriptableObject.CreateInstance<CloudContourSourceDefinition>();
            definition.Volume = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>("Assets/CloudContourDetail/Data/Balanced/" + id + "/Cloud.asset");
            definition.AuthoringLods = new Mesh[3];
            definition.TriangleCounts = new int[3];
            for (int lod = 0; lod < 3; lod++)
            {
                string name = id + "_LOD" + lod;
                string folder = "D:/AI/Codex/CloudContourDetail_2026-11-12/04_Blender/UnityMeshData/" + name;
                MeshInfo info = JsonUtility.FromJson<MeshInfo>(File.ReadAllText(folder + "/mesh.json"));
                byte[] positions = File.ReadAllBytes(folder + "/vertices.f32");
                byte[] topology = File.ReadAllBytes(folder + "/triangles.i32");
                float[] raw = new float[info.VertexCount * 3];
                int[] indices = new int[info.TriangleCount * 3];
                Buffer.BlockCopy(positions, 0, raw, 0, positions.Length);
                Buffer.BlockCopy(topology, 0, indices, 0, topology.Length);
                Vector3[] vertices = new Vector3[info.VertexCount];
                for (int vertex = 0; vertex < vertices.Length; vertex++)
                {
                    vertices[vertex] = new Vector3(raw[vertex * 3], raw[vertex * 3 + 2], raw[vertex * 3 + 1]);
                }
                for (int triangle = 0; triangle < indices.Length; triangle += 3)
                {
                    int swap = indices[triangle + 1];
                    indices[triangle + 1] = indices[triangle + 2];
                    indices[triangle + 2] = swap;
                }
                Mesh mesh = new Mesh();
                mesh.name = name;
                mesh.vertices = vertices;
                mesh.triangles = indices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, output + "/" + name + ".asset");
                definition.AuthoringLods[lod] = mesh;
                definition.TriangleCounts[lod] = mesh.triangles.Length / 3;
            }
            AssetDatabase.CreateAsset(definition, output + "/" + id + "_Definition.asset");
        }
        AssetDatabase.SaveAssets();
        return output;
    }
}
