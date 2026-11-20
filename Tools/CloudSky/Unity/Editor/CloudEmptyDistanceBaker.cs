using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CloudTransferStudy;

// Offline preprocessing only. Runtime rendering consumes immutable shared distance textures.
public static class CloudEmptyDistanceBaker
{
    private const int Size = 64;

    /// <summary>Allocate temporary squared-distance ping-pong storage in canonical source units.</summary>
    private static RenderTexture Target()
    {
        RenderTexture texture = new RenderTexture(Size, Size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
        texture.name = "CloudEmptyDistanceBakeTemporary";
        texture.dimension = TextureDimension.Tex3D;
        texture.volumeDepth = Size;
        texture.enableRandomWrite = true;
        texture.filterMode = FilterMode.Point;
        texture.Create();
        return texture;
    }

    /// <summary>Build the exact distance transform of occupied fine/proxy bricks without changing either source density.</summary>
    public static string Bake(CloudTransferAsset asset)
    {
        ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/CloudSkyEnvironment/Shaders/CloudEmptyDistance.compute");
        foreach (var message in ShaderUtil.GetComputeShaderMessages(shader))
        {
            if (message.severity.ToString() == "Error")
            {
                throw new IOException(message.message);
            }
        }
        RenderTexture first = Target();
        RenderTexture second = Target();
        CommandBuffer commands = new CommandBuffer();
        Vector3 pitch = (asset.Maximum - asset.Minimum) / Size;
        commands.SetComputeIntParam(shader, "_Size", Size);
        commands.SetComputeVectorParam(shader, "_Pitch", pitch);
        int occupancy = shader.FindKernel("Occupancy");
        commands.SetComputeTextureParam(shader, occupancy, "_Fine", asset.FineDensity);
        commands.SetComputeTextureParam(shader, occupancy, "_Proxy", asset.ProxyDensity);
        commands.SetComputeIntParams(shader, "_FineDimensions", asset.FineDensity.width, asset.FineDensity.height, asset.FineDensity.depth);
        commands.SetComputeIntParams(shader, "_ProxyDimensions", asset.ProxyDensity.width, asset.ProxyDensity.height, asset.ProxyDensity.depth);
        commands.SetComputeTextureParam(shader, occupancy, "_Output", first);
        commands.DispatchCompute(shader, occupancy, Size / 8, Size / 8, Size / 8);
        int distance = shader.FindKernel("DistanceAxis");
        for (int axis = 0; axis < 3; axis++)
        {
            commands.SetComputeIntParam(shader, "_Axis", axis);
            commands.SetComputeTextureParam(shader, distance, "_Input", first);
            commands.SetComputeTextureParam(shader, distance, "_Output", second);
            commands.DispatchCompute(shader, distance, Size / 8, Size / 8, Size / 8);
            RenderTexture swap = first;
            first = second;
            second = swap;
        }
        Graphics.ExecuteCommandBuffer(commands);
        AsyncGPUReadbackRequest read = AsyncGPUReadback.Request(first, 0, TextureFormat.RFloat);
        read.WaitForCompletion();
        if (read.hasError)
        {
            throw new IOException("Source empty-distance GPU readback failed.");
        }
        Texture3D target = new Texture3D(Size, Size, Size, TextureFormat.RFloat, false, true);
        target.name = asset.Identifier + " conservative occupied-brick squared distance";
        target.filterMode = FilterMode.Point;
        target.wrapMode = TextureWrapMode.Clamp;
        if (read.layerCount != Size)
        {
            throw new IOException("Source empty-distance volume readback is incomplete.");
        }
        float[] packed = new float[Size * Size * Size];
        for (int layer = 0; layer < Size; layer++)
        {
            float[] slice = read.GetData<float>(layer).ToArray();
            System.Array.Copy(slice, 0, packed, layer * Size * Size, slice.Length);
        }
        target.SetPixelData(packed, 0);
        target.Apply(false, true);
        string path = Path.GetDirectoryName(AssetDatabase.GetAssetPath(asset)).Replace('\\', '/') + "/EmptyDistanceSquared.asset";
        Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
        if (existing != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
        AssetDatabase.CreateAsset(target, path);
        asset.EmptySpaceDistanceSquared = target;
        asset.EmptyDistanceFineSource = asset.FineDensity;
        asset.EmptyDistanceProxySource = asset.ProxyDensity;
        asset.EmptyDistanceMinimum = asset.Minimum;
        asset.EmptyDistanceMaximum = asset.Maximum;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        commands.Release();
        first.Release();
        second.Release();
        Object.DestroyImmediate(first);
        Object.DestroyImmediate(second);
        return path;
    }
}
