using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>작고 주기적인 셀 ID 필드를 한 번 베이크해 런타임 붓터치 조회 비용을 고정합니다.</summary>
    public static class CloudCellularPatchTools
    {
        /// <summary>64³ 패치 필드와 필터링용 mip를 저장하고 기존 결과가 있으면 재사용합니다.</summary>
        public static Texture3D Bake(string folder)
        {
            string path = folder + "/CellularPatches.asset";
            Texture3D previous = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
            if (previous != null)
            {
                return previous;
            }
            ComputeShader shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/LostSkiesClouds/Runtime/CloudCellularPatchBaker.compute"));
            RenderTexture output = new RenderTexture(64, 64, 0, RenderTextureFormat.RFloat);
            output.dimension = TextureDimension.Tex3D;
            output.volumeDepth = 64;
            output.enableRandomWrite = true;
            output.Create();
            try
            {
                int kernel = shader.FindKernel("BakePatches");
                shader.SetTexture(kernel, "_PatchOutput", output);
                shader.Dispatch(kernel, 16, 16, 16);
                AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(output, 0, TextureFormat.RHalf);
                request.WaitForCompletion();
                if (request.hasError)
                {
                    throw new InvalidOperationException("Cellular patch GPU readback failed.");
                }
                ushort[] pixels = new ushort[64 * 64 * 64];
                for (int z = 0; z < 64; z++)
                {
                    var layer = request.GetData<ushort>(z);
                    for (int index = 0; index < layer.Length; index++)
                    {
                        pixels[z * 4096 + index] = layer[index];
                    }
                }
                Texture3D texture = new Texture3D(64, 64, 64, TextureFormat.RHalf, true);
                texture.name = "Large stable cellular paint patches";
                texture.wrapMode = TextureWrapMode.Repeat;
                texture.filterMode = FilterMode.Trilinear;
                texture.SetPixelData(pixels, 0);
                texture.Apply(true, false);
                AssetDatabase.CreateAsset(texture, path);
                return texture;
            }
            finally
            {
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }
    }
}
