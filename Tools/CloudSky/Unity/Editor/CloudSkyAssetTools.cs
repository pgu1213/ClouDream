using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CloudTransferStudy.Sky
{
    public static class CloudSkyAssetTools
    {
        public const string Root = "Assets/CloudSkyEnvironment";

        /// <summary>Create independent runtime data, preserving original sources and removing the derived textures' CPU copies.</summary>
        public static string CreateSet(string label, int divisor)
        {
            ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CloudSkyResample.compute");
            bool compact = label == "Compact";
            foreach (string id in new string[] { "S02", "M01", "L02" })
            {
                string directory = Root + "/Data/" + label + "/" + id;
                Directory.CreateDirectory(directory);
                string path = directory + "/Cloud.asset";
                if (AssetDatabase.LoadAssetAtPath<CloudTransferAsset>(path) != null) { continue; }
                CloudTransferAsset source = AssetDatabase.LoadAssetAtPath<CloudTransferAsset>("Assets/CloudVolumeTransfer/Data/" + id + "/Cloud.asset");
                CloudTransferAsset target = ScriptableObject.CreateInstance<CloudTransferAsset>();
                target.Identifier = source.Identifier + "_" + label;
                target.StyleSha256 = source.StyleSha256;
                target.Minimum = source.Minimum;
                target.Maximum = source.Maximum;
                target.WorldScale = source.WorldScale;
                target.UnsignedNormals = compact;
                target.Sunlight = (Vector3[])source.Sunlight.Clone();
                target.Views = source.Views;
                target.FineDensity = Resample(source.FineDensity, divisor, shader, directory + "/Fine.asset", false, false);
                target.ProxyDensity = Resample(source.ProxyDensity, divisor, shader, directory + "/Proxy.asset", false, false);
                target.BaseNormal = Resample(source.BaseNormal, divisor, shader, directory + "/BaseNormal.asset", compact, compact);
                target.PaintNormal = Resample(source.PaintNormal, divisor, shader, directory + "/PaintNormal.asset", compact, compact);
                target.BaseVisibility = Resample(source.BaseVisibility, divisor, shader, directory + "/BaseVisibility.asset", compact, false);
                target.PaintVisibility = Resample(source.PaintVisibility, divisor, shader, directory + "/PaintVisibility.asset", compact, false);
                AssetDatabase.CreateAsset(target, path);
                AssetDatabase.SaveAssets();
            }
            return Root + "/Data/" + label;
        }

        /// <summary>GPU-filter a scalar or style texture and serialize the exact readback without keeping an extra readable CPU allocation.</summary>
        private static Texture3D Resample(Texture3D source, int divisor, ComputeShader shader, string path, bool compact, bool normal)
        {
            Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
            if (existing != null) { return existing; }
            int width = Mathf.Max(2, Mathf.CeilToInt(source.width / (float)divisor));
            int height = Mathf.Max(2, Mathf.CeilToInt(source.height / (float)divisor));
            int depth = Mathf.Max(2, Mathf.CeilToInt(source.depth / (float)divisor));
            bool scalar = source.format == TextureFormat.RHalf;
            RenderTextureFormat format = RenderTextureFormat.ARGBHalf;
            string kernelName = "Style";
            string propertyName = "_StyleTarget";
            if (scalar)
            {
                format = RenderTextureFormat.RHalf;
                kernelName = "Density";
                propertyName = "_DensityTarget";
            }
            else if (compact)
            {
                format = RenderTextureFormat.ARGB32;
            }
            RenderTexture filtered = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            filtered.name = "SkyResampleTemporary";
            filtered.dimension = TextureDimension.Tex3D;
            filtered.volumeDepth = depth;
            filtered.enableRandomWrite = true;
            filtered.Create();
            int kernel = shader.FindKernel(kernelName);
            shader.SetInts("_Size", width, height, depth);
            shader.SetInt("_PackNormal", Convert.ToInt32(normal));
            shader.SetTexture(kernel, "_Source", source);
            shader.SetTexture(kernel, propertyName, filtered);
            shader.Dispatch(kernel, (width + 7) / 8, (height + 7) / 8, (depth + 7) / 8);
            TextureFormat storage = source.format;
            if (compact) { storage = TextureFormat.RGBA32; }
            AsyncGPUReadbackRequest readback = AsyncGPUReadback.Request(filtered, 0, storage);
            readback.WaitForCompletion();
            if (readback.hasError) { throw new InvalidOperationException("Cannot read filtered texture " + path); }
            Texture3D texture = new Texture3D(width, height, depth, storage, false);
            texture.name = Path.GetFileNameWithoutExtension(path);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            if (readback.layerCount != depth) { throw new InvalidOperationException("Incomplete volume readback " + path); }
            byte[] packed = new byte[readback.layerCount * readback.layerDataSize];
            for (int layer = 0; layer < readback.layerCount; layer++)
            {
                byte[] slice = readback.GetData<byte>(layer).ToArray();
                Array.Copy(slice, 0, packed, layer * readback.layerDataSize, slice.Length);
            }
            texture.SetPixelData(packed, 0);
            texture.Apply(false, true);
            AssetDatabase.CreateAsset(texture, path);
            filtered.Release();
            UnityEngine.Object.DestroyImmediate(filtered);
            return texture;
        }
    }
}
