using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CloudTransferStudy;

// Offline conversion from actual low-poly meshes into the existing shared volume contract.
public static class CloudContourBaker
{
    [Serializable]
    private class Recipe
    {
        public int[] dimensions;
        public float[] pitch;
    }

    /// <summary>Read every GPU texture slice and create a linear, immutable runtime asset.</summary>
    private static Texture3D Store(RenderTexture target, TextureFormat format, string path)
    {
        AsyncGPUReadbackRequest read = AsyncGPUReadback.Request(target, 0, format);
        read.WaitForCompletion();
        if (read.hasError || read.layerCount != target.volumeDepth)
        {
            throw new IOException("Incomplete contour field readback: " + path);
        }
        byte[] bytes = new byte[read.layerCount * read.layerDataSize];
        for (int layer = 0; layer < read.layerCount; layer++)
        {
            byte[] slice = read.GetData<byte>(layer).ToArray();
            Array.Copy(slice, 0, bytes, layer * read.layerDataSize, slice.Length);
        }
        Texture3D result = new Texture3D(target.width, target.height, target.volumeDepth, format, false, true);
        result.name = Path.GetFileNameWithoutExtension(path);
        result.filterMode = FilterMode.Bilinear;
        result.wrapMode = TextureWrapMode.Clamp;
        result.SetPixelData(bytes, 0);
        result.Apply(false, true);
        AssetDatabase.CreateAsset(result, path);
        return result;
    }

    /// <summary>Use the source's original dimensions so contour detail does not multiply runtime texture memory.</summary>
    private static Texture3D Field(ComputeShader shader, Texture3D reference, string kernelName, int paint, string path)
    {
        Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
        if (existing != null)
        {
            return existing;
        }
        bool scalar = kernelName == "Density";
        RenderTextureFormat renderFormat = RenderTextureFormat.ARGB32;
        TextureFormat storage = TextureFormat.RGBA32;
        if (scalar)
        {
            renderFormat = RenderTextureFormat.RHalf;
            storage = TextureFormat.RHalf;
        }
        RenderTexture target = new RenderTexture(reference.width, reference.height, 0, renderFormat, RenderTextureReadWrite.Linear);
        target.dimension = TextureDimension.Tex3D;
        target.volumeDepth = reference.depth;
        target.enableRandomWrite = true;
        target.Create();
        try
        {
            int kernel = shader.FindKernel(kernelName);
            shader.SetInts("_Size", target.width, target.height, target.volumeDepth);
            shader.SetInt("_Paint", paint);
            if (scalar)
            {
                shader.SetTexture(kernel, "_ScalarTarget", target);
            }
            else
            {
                shader.SetTexture(kernel, "_StyleTarget", target);
            }
            shader.Dispatch(kernel, (target.width + 7) / 8, (target.height + 7) / 8, (target.volumeDepth + 7) / 8);
            return Store(target, storage, path);
        }
        finally
        {
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
        }
    }

    /// <summary>Convert one independently authored mesh into fine/proxy density, normals, and four-sun self-occlusion.</summary>
    public static string Bake(string variant, string id)
    {
        string sourcePath = "Assets/CloudSkyEnvironment/Data/Compact/" + id + "/Cloud.asset";
        CloudTransferAsset source = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(sourcePath);
        string directory = "Assets/CloudContourDetail/Data/" + variant + "/" + id;
        string output = directory + "/Cloud.asset";
        CloudTransferAsset existing = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(output);
        if (existing != null)
        {
            return output;
        }
        ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudContourDetail/Shaders/CloudContourBake.compute");
        foreach (var message in ShaderUtil.GetComputeShaderMessages(shader))
        {
            if (message.severity.ToString() == "Error")
            {
                throw new IOException(message.message);
            }
        }
        string geometry = variant;
        if (variant == "SoftBalanced")
        {
            geometry = "Balanced";
        }
        string authoring = "D:/AI/Codex/CloudContourDetail_2026-11-12/03_Authoring/" + geometry + "/" + id;
        Recipe recipe = JsonUtility.FromJson<Recipe>(File.ReadAllText(authoring + "/recipe.json"));
        byte[] bytes = File.ReadAllBytes(authoring + "/mesh_sdf.f32");
        if (bytes.Length != recipe.dimensions[0] * recipe.dimensions[1] * recipe.dimensions[2] * 4)
        {
            throw new IOException("Contour mesh field has incomplete dimensions.");
        }
        Texture3D distance = new Texture3D(recipe.dimensions[0], recipe.dimensions[1], recipe.dimensions[2], TextureFormat.RFloat, false, true);
        distance.filterMode = FilterMode.Bilinear;
        distance.wrapMode = TextureWrapMode.Clamp;
        distance.SetPixelData(bytes, 0);
        distance.Apply(false, true);
        string lightingPath = authoring + "/lighting_sdf.f32";
        byte[] lightingBytes = bytes;
        if (File.Exists(lightingPath))
        {
            lightingBytes = File.ReadAllBytes(lightingPath);
        }
        Texture3D lighting = new Texture3D(recipe.dimensions[0], recipe.dimensions[1], recipe.dimensions[2], TextureFormat.RFloat, false, true);
        lighting.filterMode = FilterMode.Bilinear;
        lighting.wrapMode = TextureWrapMode.Clamp;
        lighting.SetPixelData(lightingBytes, 0);
        lighting.Apply(false, true);
        Directory.CreateDirectory(directory);
        CloudTransferAsset target = ScriptableObject.CreateInstance<CloudTransferAsset>();
        EditorUtility.CopySerialized(source, target);
        target.Identifier = id + "_Contour_" + variant;
        target.UnsignedNormals = true;
        using (SHA256 hash = SHA256.Create())
        {
            string key = BitConverter.ToString(hash.ComputeHash(bytes)) + BitConverter.ToString(hash.ComputeHash(lightingBytes))
                + source.StyleSha256 + variant + File.ReadAllText(AssetDatabase.GetAssetPath(shader));
            target.StyleSha256 = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key))).Replace("-", "").ToLowerInvariant();
        }
        try
        {
            shader.SetVector("_Minimum", source.Minimum);
            shader.SetVector("_Maximum", source.Maximum);
            shader.SetVector("_DistancePitch", new Vector3(recipe.pitch[0], recipe.pitch[1], recipe.pitch[2]));
            shader.SetInt("_UnsignedOriginal", Convert.ToInt32(source.UnsignedNormals));
            foreach (string kernelName in new string[] { "Density", "Normal", "Visibility" })
            {
                shader.SetTexture(shader.FindKernel(kernelName), "_MeshDistance", distance);
                shader.SetTexture(shader.FindKernel(kernelName), "_LightingDistance", lighting);
            }
            target.FineDensity = Field(shader, source.FineDensity, "Density", 0, directory + "/Fine.asset");
            target.ProxyDensity = Field(shader, source.ProxyDensity, "Density", 1, directory + "/Proxy.asset");
            int normal = shader.FindKernel("Normal");
            shader.SetTexture(normal, "_OriginalFine", source.FineDensity);
            shader.SetTexture(normal, "_ReferenceBase", source.BaseNormal);
            shader.SetTexture(normal, "_ReferencePaint", source.PaintNormal);
            shader.SetTexture(normal, "_OriginalNormal", source.BaseNormal);
            target.BaseNormal = Field(shader, source.BaseNormal, "Normal", 0, directory + "/BaseNormal.asset");
            shader.SetTexture(normal, "_OriginalNormal", source.PaintNormal);
            target.PaintNormal = Field(shader, source.PaintNormal, "Normal", 1, directory + "/PaintNormal.asset");
            int visibility = shader.FindKernel("Visibility");
            shader.SetTexture(visibility, "_NewFine", target.FineDensity);
            shader.SetTexture(visibility, "_NewProxy", target.ProxyDensity);
            for (int index = 0; index < 4; index++)
            {
                shader.SetVector("_Sun" + index, source.Sunlight[index]);
            }
            target.BaseVisibility = Field(shader, source.BaseVisibility, "Visibility", 0, directory + "/BaseVisibility.asset");
            target.PaintVisibility = Field(shader, source.PaintVisibility, "Visibility", 1, directory + "/PaintVisibility.asset");
            target.EmptySpaceDistanceSquared = null;
            target.EmptyDistanceFineSource = null;
            target.EmptyDistanceProxySource = null;
            AssetDatabase.CreateAsset(target, output);
            CloudEmptyDistanceBaker.Bake(target);
            AssetDatabase.SaveAssets();
            return output;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(distance);
            UnityEngine.Object.DestroyImmediate(lighting);
        }
    }
}
