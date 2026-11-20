using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using P = ClouDream.LostSkies.Editor.CloudOrganicPrimitiveMath.Primitive;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>형상 종류별 AABB를 사용하는 독립 사전 베이커입니다. 이전 64바이트 베이커는 수정하지 않습니다.</summary>
    public static class CloudOrganicFieldTools
    {
        [Serializable]
        public sealed class Report
        {
            public int stride;
            public int primitives;
            public int resolution;
            public int maximumBinPopulation;
            public bool finite = true;
            public bool domainClear = true;
            public int occupiedVoxels;
            public float minimumBoundary = float.MaxValue;
        }

        /// <summary>유한한 공간 빈과 Z 슬라이스로 실제 GPU 형상을 평가하고 독립 RHalf 에셋을 저장합니다.</summary>
        public static Texture3D Bake(CloudOrganicFormationProfile formation, List<P> primitives, string folder,
            string name, int size, bool global, bool roll, string reportFolder)
        {
            if (EditorApplication.isPlaying || primitives.Count < 1 || primitives.Count > 4000 || size % 4 != 0)
            {
                throw new InvalidOperationException("Stop Play and provide 1..4000 primitives and a four-aligned grid.");
            }
            int stride = Marshal.SizeOf<P>();
            if (stride != 80)
            {
                throw new InvalidOperationException("Organic primitive CPU/GPU stride mismatch.");
            }
            Vector2 r = formation.volume.surface.foundation.radii;
            Vector3 radius = new Vector3(r.x, r.y, r.x);
            Vector3 minimum = Vector3.Scale(new Vector3(-1.35f, -1.15f, -1.35f), radius);
            Vector3 extent = Vector3.Scale(new Vector3(2.7f, 2.5f, 2.7f), radius);
            const float binSize = 500;
            Vector3Int counts = new Vector3Int(Mathf.CeilToInt(extent.x / binSize), Mathf.CeilToInt(extent.y / binSize),
                Mathf.CeilToInt(extent.z / binSize));
            Report report = new Report();
            report.stride = stride;
            report.primitives = primitives.Count;
            report.resolution = size;
            Vector2Int[] ranges;
            int[] indices;
            Bounds envelope;
            BuildBins(primitives, minimum, counts, binSize, out ranges, out indices, out envelope, report);
            if (report.maximumBinPopulation > 512)
            {
                throw new InvalidOperationException("Organic bake exceeds the 512-primitive local bin budget.");
            }
            ComputeBuffer primitiveBuffer = new ComputeBuffer(primitives.Count, stride);
            ComputeBuffer cells = new ComputeBuffer(ranges.Length, 8);
            ComputeBuffer entries = new ComputeBuffer(Mathf.Max(1, indices.Length), 4);
            ComputeShader shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/LostSkiesClouds/Runtime/CloudOrganicFieldBaker.compute"));
            RenderTexture output = new RenderTexture(size, size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            output.dimension = TextureDimension.Tex3D;
            output.volumeDepth = size;
            output.enableRandomWrite = true;
            output.Create();
            try
            {
                primitiveBuffer.SetData(primitives);
                cells.SetData(ranges);
                if (indices.Length > 0)
                {
                    entries.SetData(indices);
                }
                int kernel = shader.FindKernel("BakeOrganicField");
                shader.SetBuffer(kernel, "_OrganicPrimitives", primitiveBuffer);
                shader.SetBuffer(kernel, "_OrganicCells", cells);
                shader.SetBuffer(kernel, "_OrganicIndices", entries);
                shader.SetTexture(kernel, "_OrganicOutput", output);
                shader.SetTexture(kernel, "_OrganicNoise", CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f));
                shader.SetVector("_OrganicRadius", new Vector4(radius.x, radius.y, radius.z, Mathf.Min(r.x, r.y)));
                shader.SetVector("_OrganicBins", new Vector4(binSize, counts.x, counts.y, counts.z));
                shader.SetVector("_OrganicBase", new Vector4(formation.volume.baseHeight, formation.volume.baseRipple,
                    formation.volume.baseSoftness, 450));
                shader.SetVector("_OrganicEnvelopeMin", envelope.min);
                shader.SetVector("_OrganicEnvelopeMax", envelope.max);
                shader.SetInt("_OrganicCount", primitives.Count);
                shader.SetInt("_OrganicSize", size);
                shader.SetInt("_OrganicGlobal", Convert.ToInt32(global));
                shader.SetInt("_OrganicRoll", Convert.ToInt32(roll));
                for (int slice = 0; slice < size; slice += 8)
                {
                    shader.SetInt("_OrganicSlice", slice);
                    shader.Dispatch(kernel, size / 4, size / 4, 2);
                }
                ushort[] data = Readback(output, size, report);
                Directory.CreateDirectory(reportFolder);
                File.WriteAllText(reportFolder + "/" + name + ".json", JsonUtility.ToJson(report, true));
                if (!report.finite || !report.domainClear || report.occupiedVoxels == 0)
                {
                    throw new InvalidOperationException("Invalid organic GPU field: " + JsonUtility.ToJson(report));
                }
                Texture3D texture = new Texture3D(size, size, size, TextureFormat.RHalf, false);
                texture.name = name;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.SetPixelData(data, 0);
                texture.Apply(false, false);
                string path = folder + "/" + name + ".asset";
                Texture3D previous = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
                if (previous == null)
                {
                    AssetDatabase.CreateAsset(texture, path);
                    previous = texture;
                }
                else
                {
                    EditorUtility.CopySerialized(texture, previous);
                    UnityEngine.Object.DestroyImmediate(texture);
                    EditorUtility.SetDirty(previous);
                }
                AssetDatabase.SaveAssets();
                return previous;
            }
            finally
            {
                primitiveBuffer.Dispose();
                cells.Dispose();
                entries.Dispose();
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }

        /// <summary>형상마다 계산한 지지 범위에 여유를 넣고 고정 용량 잘림 없이 모든 겹침 인덱스를 보관합니다.</summary>
        private static void BuildBins(List<P> primitives, Vector3 minimum, Vector3Int counts, float binSize,
            out Vector2Int[] ranges, out int[] indices, out Bounds envelope, Report report)
        {
            List<int>[] bins = new List<int>[counts.x * counts.y * counts.z];
            envelope = CloudOrganicPrimitiveMath.Bounds(primitives[0]);
            for (int index = 0; index < primitives.Count; index++)
            {
                Bounds support = CloudOrganicPrimitiveMath.Bounds(primitives[index]);
                Bounds padded = support;
                padded.Expand(1500f);
                envelope.Encapsulate(support.min - Vector3.one * 40);
                envelope.Encapsulate(support.max + Vector3.one * 40);
                Vector3Int a = Bin(padded.min, minimum, counts, binSize);
                Vector3Int b = Bin(padded.max, minimum, counts, binSize);
                for (int z = a.z; z <= b.z; z++)
                {
                    for (int y = a.y; y <= b.y; y++)
                    {
                        for (int x = a.x; x <= b.x; x++)
                        {
                            int cell = x + counts.x * (y + counts.y * z);
                            if (bins[cell] == null)
                            {
                                bins[cell] = new List<int>();
                            }
                            bins[cell].Add(index);
                        }
                    }
                }
            }
            List<int> flat = new List<int>();
            ranges = new Vector2Int[bins.Length];
            for (int cell = 0; cell < bins.Length; cell++)
            {
                ranges[cell] = new Vector2Int(flat.Count, 0);
                if (bins[cell] != null)
                {
                    ranges[cell].y = bins[cell].Count;
                    report.maximumBinPopulation = Mathf.Max(report.maximumBinPopulation, bins[cell].Count);
                    flat.AddRange(bins[cell]);
                }
            }
            indices = flat.ToArray();
        }

        /// <summary>위치를 유효한 고정 크기 공간 셀로 변환합니다.</summary>
        private static Vector3Int Bin(Vector3 position, Vector3 minimum, Vector3Int counts, float size)
        {
            Vector3 p = (position - minimum) / size;
            return new Vector3Int(Mathf.Clamp(Mathf.FloorToInt(p.x), 0, counts.x - 1),
                Mathf.Clamp(Mathf.FloorToInt(p.y), 0, counts.y - 1), Mathf.Clamp(Mathf.FloorToInt(p.z), 0, counts.z - 1));
        }

        /// <summary>전체 GPU 필드의 유한 값·비어 있는 경계·실제 점유를 검사하며 반정밀도 결과를 복사합니다.</summary>
        private static ushort[] Readback(RenderTexture texture, int size, Report report)
        {
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RHalf);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Organic GPU readback failed.");
            }
            ushort[] output = new ushort[size * size * size];
            for (int z = 0; z < request.layerCount; z++)
            {
                NativeArray<ushort> layer = request.GetData<ushort>(z);
                for (int index = 0; index < layer.Length; index++)
                {
                    output[z * size * size + index] = layer[index];
                    float value = Mathf.HalfToFloat(layer[index]);
                    report.finite &= !float.IsNaN(value) && !float.IsInfinity(value);
                    if (value < 0)
                    {
                        report.occupiedVoxels++;
                    }
                    int x = index % size;
                    int y = index / size;
                    if (x == 0 || y == 0 || z == 0 || x == size - 1 || y == size - 1 || z == size - 1)
                    {
                        report.domainClear &= value > 0;
                        report.minimumBoundary = Mathf.Min(report.minimumBoundary, value);
                    }
                }
            }
            return output;
        }
    }
}
