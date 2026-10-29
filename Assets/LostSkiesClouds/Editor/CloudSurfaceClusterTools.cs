using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>이전 구름의 표면에 부모와 자식 덩어리를 연결하고 별도의 고해상도 필드로 저장합니다.</summary>
    public static class CloudSurfaceClusterTools
    {
        public const string Folder = "Assets/LostSkiesClouds/Presets/SurfaceRefinementStudy";

        [StructLayout(LayoutKind.Sequential)]
        internal struct Lobe
        {
            public Vector4 center;

            public Vector4 right;

            public Vector4 up;

            public Vector4 forward;
        }

        [Serializable]
        public sealed class Report
        {
            public int roots;

            public int lobes;

            public int resolution;

            public int bins;

            public int maximumBinPopulation;

            public bool finite = true;

            public bool domainClear = true;

            public int occupiedVoxels;

            public float minimumBoundary;

            public bool reconstructedFromCloudlets;
        }

        /// <summary>GPU와 같은 복셀 중심 보간으로 기존 RHalf 필드를 읽습니다. 빌린 NativeArray를 해제하지 않습니다.</summary>
        internal sealed class FieldReader
        {
            private readonly NativeArray<ushort> data;

            private readonly int size;

            private readonly Vector3 radii;

            /// <summary>원본 텍스처의 읽기 전용 픽셀과 미터 정규화 계약을 보관합니다.</summary>
            public FieldReader(Texture3D texture, Vector2 radius)
            {
                data = texture.GetPixelData<ushort>(0);
                size = texture.width;
                radii = new Vector3(radius.x, radius.y, radius.x);
            }

            /// <summary>GPU 텍스처 조회와 동일한 반 복셀 오프셋의 삼선형 보간을 계산합니다.</summary>
            public float Sample(Vector3 position)
            {
                Vector3 uvw = new Vector3((position.x / radii.x + 1.35f) / 2.7f,
                    (position.y / radii.y + 1.15f) / 2.5f, (position.z / radii.z + 1.35f) / 2.7f);
                if (uvw.x < 0f || uvw.y < 0f || uvw.z < 0f || uvw.x > 1f || uvw.y > 1f || uvw.z > 1f)
                {
                    return 60000f;
                }
                Vector3 p = uvw * size - Vector3.one * 0.5f;
                int x = Mathf.FloorToInt(p.x);
                int y = Mathf.FloorToInt(p.y);
                int z = Mathf.FloorToInt(p.z);
                float a = Mathf.Lerp(Value(x, y, z), Value(x + 1, y, z), p.x - x);
                float b = Mathf.Lerp(Value(x, y + 1, z), Value(x + 1, y + 1, z), p.x - x);
                float c = Mathf.Lerp(Value(x, y, z + 1), Value(x + 1, y, z + 1), p.x - x);
                float d = Mathf.Lerp(Value(x, y + 1, z + 1), Value(x + 1, y + 1, z + 1), p.x - x);
                return Mathf.Lerp(Mathf.Lerp(a, b, p.y - y), Mathf.Lerp(c, d, p.y - y), p.z - z)
                    * Mathf.Min(radii.x, radii.y);
            }

            /// <summary>한 복셀의 정규화된 거리를 범위 안에서 읽습니다.</summary>
            private float Value(int x, int y, int z)
            {
                x = Mathf.Clamp(x, 0, size - 1);
                y = Mathf.Clamp(y, 0, size - 1);
                z = Mathf.Clamp(z, 0, size - 1);
                return Mathf.HalfToFloat(data[x + size * (y + size * z)]);
            }

            /// <summary>중간 크기 법선으로 표면의 방향을 얻어 구슬이 아닌 표면 부착형 군집을 만듭니다.</summary>
            public Vector3 Normal(Vector3 p)
            {
                const float step = 70f;
                Vector3 normal = new Vector3(Sample(p + Vector3.right * step) - Sample(p - Vector3.right * step),
                    Sample(p + Vector3.up * step) - Sample(p - Vector3.up * step),
                    Sample(p + Vector3.forward * step) - Sample(p - Vector3.forward * step));
                if (normal.sqrMagnitude < 0.00001f)
                {
                    return Vector3.up;
                }
                return normal.normalized;
            }
        }

        /// <summary>부모/자식의 국소 관계를 먼저 만들고 용량 제한이 없는 공간 빈으로 GPU 평가를 줄입니다.</summary>
        public static Report Bake(CloudSurfaceFormationProfile profile, int size = 384)
        {
            if (EditorApplication.isPlaying || profile.foundation == null || profile.foundation.volume == null)
            {
                throw new InvalidOperationException("Stop Play and provide a baked foundation before refining the surface.");
            }
            FieldReader field = new FieldReader(profile.foundation.volume, profile.foundation.radii);
            Report report = new Report();
            report.resolution = size;
            List<Lobe> lobes = BuildLobes(profile, field, report);
            return BakeLobes(profile, lobes, report, Folder, false, size, "Docs/Validation/SurfaceRefinementStudy");
        }

        /// <summary>동일한 타원체 GPU 계약을 표면 코팅과 독립 입자 재구성에서 함께 사용합니다.</summary>
        internal static Report BakeLobes(CloudSurfaceFormationProfile profile, List<Lobe> lobes, Report report,
            string folder, bool reconstruct, int size, string reportFolder, CloudBillowFormationProfile billow = null,
            bool hullOnly = false, string fieldName = "SurfaceField.asset",
            string bakerPath = "Assets/LostSkiesClouds/Runtime/CloudSurfaceClusterBaker.compute")
        {
            report.resolution = size;
            report.reconstructedFromCloudlets = reconstruct;
            Vector3 radius = new Vector3(profile.foundation.radii.x, profile.foundation.radii.y, profile.foundation.radii.x);
            Vector3 minimum = Vector3.Scale(new Vector3(-1.35f, -1.15f, -1.35f), radius);
            Vector3 extent = Vector3.Scale(new Vector3(2.7f, 2.5f, 2.7f), radius);
            const float binSize = 500f;
            Vector3Int count = new Vector3Int(Mathf.CeilToInt(extent.x / binSize),
                Mathf.CeilToInt(extent.y / binSize), Mathf.CeilToInt(extent.z / binSize));
            Vector2Int[] ranges;
            int[] indices;
            float margin = 450f;
            if (billow != null && billow.envelopedSkin)
            {
                margin = 750f;
            }
            BuildBins(lobes, minimum, count, binSize, out ranges, out indices, report, margin);
            if (billow != null && report.maximumBinPopulation > 512)
            {
                throw new InvalidOperationException("Billow bake exceeds the 512-lobe local bin budget. Reduce overlap or hierarchy counts.");
            }
            ComputeBuffer lobeBuffer = new ComputeBuffer(lobes.Count, 64);
            ComputeBuffer cellBuffer = new ComputeBuffer(ranges.Length, 8);
            ComputeBuffer indexBuffer = new ComputeBuffer(indices.Length, 4);
            ComputeShader shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                bakerPath));
            RenderTexture output = new RenderTexture(size, size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            output.dimension = TextureDimension.Tex3D;
            output.volumeDepth = size;
            output.enableRandomWrite = true;
            output.Create();
            try
            {
                lobeBuffer.SetData(lobes);
                cellBuffer.SetData(ranges);
                indexBuffer.SetData(indices);
                int kernel = shader.FindKernel("RefineSurface");
                shader.SetBuffer(kernel, "_SurfaceLobes", lobeBuffer);
                shader.SetBuffer(kernel, "_SurfaceCells", cellBuffer);
                shader.SetBuffer(kernel, "_SurfaceIndices", indexBuffer);
                shader.SetTexture(kernel, "_SurfaceFoundation", profile.foundation.volume);
                shader.SetTexture(kernel, "_SurfaceNoise", CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f));
                shader.SetTexture(kernel, "_SurfaceOutput", output);
                shader.SetVector("_SurfaceRadius", new Vector4(radius.x, radius.y, radius.z, Mathf.Min(radius.x, radius.y)));
                shader.SetVector("_SurfaceBins", new Vector4(binSize, count.x, count.y, count.z));
                shader.SetFloat("_SurfaceFusion", profile.fusion);
                Vector4 art = Vector4.zero;
                if (billow != null)
                {
                    art = new Vector4(1f, 0.04f, billow.baseHeight, 2.2f);
                    if (billow.envelopedSkin)
                    {
                        float displacement = Mathf.Clamp(billow.skinDisplacement, 0f, 0.22f);
                        float bound = 1f + Mathf.Sqrt(3f) * 128f * displacement / 8f;
                        float planeBound = 1f + Mathf.Sqrt(3f) * 128f * billow.baseRipple / (1800f * 8f);
                        bound = Mathf.Max(bound, planeBound);
                        art = new Vector4(2f, displacement, billow.baseHeight, Mathf.Max(3f, bound + 0.15f));
                    }
                    if (hullOnly)
                    {
                        art = new Vector4(1f, 0f, billow.baseHeight, 1f);
                    }
                }
                shader.SetVector("_SurfaceArt", art);
                Vector4 sculpt = Vector4.zero;
                if (billow != null && billow.envelopedSkin && !hullOnly)
                {
                    sculpt = new Vector4(billow.baseRipple, billow.baseSoftness, 0.55f, 1800f);
                }
                shader.SetVector("_SurfaceArtShape", sculpt);
                shader.SetInt("_SurfaceReconstruct", Convert.ToInt32(reconstruct));
                shader.SetInt("_SurfaceHullOnly", Convert.ToInt32(hullOnly));
                shader.SetInt("_SurfaceLobeCount", lobes.Count);
                Bounds envelope = LobeEnvelope(lobes, profile.fusion);
                shader.SetVector("_SurfaceEnvelopeMin", envelope.min);
                shader.SetVector("_SurfaceEnvelopeMax", envelope.max);
                shader.SetInt("_SurfaceSize", size);
                for (int z = 0; z < size; z += 8)
                {
                    shader.SetInt("_SurfaceSlice", z);
                    shader.Dispatch(kernel, size / 4, size / 4, 2);
                }
                ushort[] data = Readback(output, size, report);
                if (!report.finite || !report.domainClear || report.occupiedVoxels == 0)
                {
                    throw new InvalidOperationException("Invalid refined surface GPU field: " + JsonUtility.ToJson(report));
                }
                Texture3D texture = new Texture3D(size, size, size, TextureFormat.RHalf, false);
                texture.name = "Connected parent and child cloudlets";
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.SetPixelData(data, 0);
                texture.Apply(false, false);
                string path = folder + "/" + fieldName;
                Texture3D previous = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
                if (previous == null)
                {
                    AssetDatabase.CreateAsset(texture, path);
                    profile.volume = texture;
                }
                else
                {
                    EditorUtility.CopySerialized(texture, previous);
                    UnityEngine.Object.DestroyImmediate(texture);
                    profile.volume = previous;
                    EditorUtility.SetDirty(previous);
                }
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory(reportFolder);
                File.WriteAllText(reportFolder + "/Bake.json", JsonUtility.ToJson(report, true));
                return report;
            }
            finally
            {
                lobeBuffer.Dispose();
                cellBuffer.Dispose();
                indexBuffer.Dispose();
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }

        /// <summary>각 부모가 기존 표면을 감싸고 자식들이 같은 접선 공간에 겹쳐 붙도록 배치합니다.</summary>
        internal static List<Lobe> BuildLobes(CloudSurfaceFormationProfile profile, FieldReader field, Report report)
        {
            List<Lobe> output = new List<Lobe>();
            float spacing = profile.clusterSpacing;
            int side = Mathf.CeilToInt(profile.foundation.radii.y * 1.3f / spacing);
            for (int z = -side; z <= side; z++)
            {
                for (int y = -side; y <= side; y++)
                {
                    for (int x = -side; x <= side; x++)
                    {
                        uint key = unchecked((uint)x * 747796405u + (uint)y * 2891336453u + (uint)z * 277803737u + (uint)profile.seed);
                        if (Random(key, 0) > profile.coverage)
                        {
                            continue;
                        }
                        Vector3 p = new Vector3(x + 0.18f + Random(key, 1) * 0.64f,
                            y + 0.18f + Random(key, 2) * 0.64f, z + 0.18f + Random(key, 3) * 0.64f) * spacing;
                        float distance = field.Sample(p);
                        if (Mathf.Abs(distance) > spacing * 0.50f)
                        {
                            continue;
                        }
                        Vector3 normal = field.Normal(p);
                        p -= normal * distance;
                        p -= field.Normal(p) * Mathf.Clamp(field.Sample(p), -spacing * 0.3f, spacing * 0.3f);
                        normal = field.Normal(p);
                        if (normal.y < -0.65f && Random(key, 4) > 0.25f)
                        {
                            continue;
                        }
                        Vector3 tangent = Vector3.Cross(normal, Vector3.up);
                        if (tangent.sqrMagnitude < 0.01f)
                        {
                            tangent = Vector3.Cross(normal, Vector3.right);
                        }
                        tangent = Quaternion.AngleAxis(Random(key, 5) * 360f, normal) * tangent.normalized;
                        Vector3 up = Vector3.Cross(normal, tangent).normalized;
                        float radius = Mathf.Lerp(profile.parentRadius.x, profile.parentRadius.y, Random(key, 6));
                        Vector3 center = p - normal * radius * 0.48f;
                        AddLobe(output, center, tangent, up, normal, radius, 0.82f, Random(key, 7));
                        report.roots++;
                        for (int child = 0; child < profile.children; child++)
                        {
                            uint salt = (uint)(20 + child * 7);
                            float angle = (child + Random(key, salt) * 0.55f) * Mathf.PI * 2f / profile.children;
                            Vector3 radial = tangent * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                            Vector3 childCenter = center + normal * radius * 0.48f + radial * radius * 0.58f;
                            float childRadius = radius * Mathf.Lerp(0.28f, 0.46f, Random(key, salt + 1));
                            Vector3 childNormal = (normal + radial * 0.28f).normalized;
                            Vector3 childTangent = Vector3.Cross(up, childNormal).normalized;
                            Vector3 childUp = Vector3.Cross(childNormal, childTangent).normalized;
                            AddLobe(output, childCenter, childTangent, childUp, childNormal,
                                childRadius, 0.92f, Random(key, salt + 2));
                        }
                    }
                }
            }
            report.lobes = output.Count;
            if (output.Count == 0)
            {
                throw new InvalidOperationException("No attached cloudlet clusters were generated.");
            }
            return output;
        }

        /// <summary>방향 벡터와 각 축 반경을 명시적으로 기록해 CPU/GPU 행렬 전치 차이를 피합니다.</summary>
        internal static void AddLobe(List<Lobe> output, Vector3 center, Vector3 right, Vector3 up,
            Vector3 forward, float radius, float depth, float random)
        {
            Lobe lobe = new Lobe();
            lobe.center = new Vector4(center.x, center.y, center.z, random);
            lobe.right = new Vector4(right.x, right.y, right.z, radius * Mathf.Lerp(0.88f, 1.12f, random));
            lobe.up = new Vector4(up.x, up.y, up.z, radius * Mathf.Lerp(1.09f, 0.91f, random));
            lobe.forward = new Vector4(forward.x, forward.y, forward.z, radius * depth);
            output.Add(lobe);
        }

        /// <summary>시간·카메라·프로세스 해시와 무관한 정수 난수를 사용합니다.</summary>
        internal static float Random(uint key, uint salt)
        {
            unchecked
            {
                uint value = key + salt * 1597334677u;
                value = (value ^ (value >> 16)) * 2246822519u;
                value = (value ^ (value >> 13)) * 3266489917u;
                value ^= value >> 16;
                return (value & 0x00ffffffu) / 16777216f;
            }
        }

        /// <summary>모든 입자와 결합 폭을 포함하는 외부 거리 하한으로 빠른 빈 공간 이동을 안전하게 만듭니다.</summary>
        private static Bounds LobeEnvelope(List<Lobe> lobes, float fusion)
        {
            Bounds result = new Bounds(new Vector3(lobes[0].center.x, lobes[0].center.y, lobes[0].center.z), Vector3.zero);
            foreach (Lobe lobe in lobes)
            {
                Vector3 center = new Vector3(lobe.center.x, lobe.center.y, lobe.center.z);
                float padding = Mathf.Max(lobe.right.w, Mathf.Max(lobe.up.w, lobe.forward.w)) * (fusion + 0.16f);
                Vector3 extent = Abs(lobe.right) * lobe.right.w + Abs(lobe.up) * lobe.up.w
                    + Abs(lobe.forward) * lobe.forward.w + Vector3.one * padding;
                result.Encapsulate(center - extent);
                result.Encapsulate(center + extent);
            }
            return result;
        }

        /// <summary>겹치는 모든 덩어리의 인덱스를 빈에 넣으며 표면·그림자 조회를 위한 여유 영역을 포함합니다.</summary>
        private static void BuildBins(List<Lobe> lobes, Vector3 minimum, Vector3Int count, float size,
            out Vector2Int[] ranges, out int[] indices, Report report, float margin = 450f)
        {
            List<int>[] bins = new List<int>[count.x * count.y * count.z];
            for (int i = 0; i < lobes.Count; i++)
            {
                Lobe lobe = lobes[i];
                Vector3 extent = Abs(lobe.right) * lobe.right.w + Abs(lobe.up) * lobe.up.w
                    + Abs(lobe.forward) * lobe.forward.w + Vector3.one * margin;
                Vector3 center = new Vector3(lobe.center.x, lobe.center.y, lobe.center.z);
                Vector3Int a = Bin(center - extent, minimum, size, count);
                Vector3Int b = Bin(center + extent, minimum, size, count);
                for (int z = a.z; z <= b.z; z++)
                {
                    for (int y = a.y; y <= b.y; y++)
                    {
                        for (int x = a.x; x <= b.x; x++)
                        {
                            int index = x + count.x * (y + count.y * z);
                            if (bins[index] == null)
                            {
                                bins[index] = new List<int>();
                            }
                            bins[index].Add(i);
                        }
                    }
                }
            }
            List<int> flattened = new List<int>();
            ranges = new Vector2Int[bins.Length];
            for (int i = 0; i < bins.Length; i++)
            {
                ranges[i] = new Vector2Int(flattened.Count, 0);
                if (bins[i] != null)
                {
                    ranges[i].y = bins[i].Count;
                    report.maximumBinPopulation = Mathf.Max(report.maximumBinPopulation, bins[i].Count);
                    flattened.AddRange(bins[i]);
                }
            }
            indices = flattened.ToArray();
            report.bins = bins.Length;
        }

        /// <summary>축 벡터의 절댓값으로 회전된 타원체의 보수적인 AABB를 얻습니다.</summary>
        private static Vector3 Abs(Vector4 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        /// <summary>월드 위치를 고정 크기의 유효 빈으로 변환합니다.</summary>
        private static Vector3Int Bin(Vector3 position, Vector3 minimum, float size, Vector3Int count)
        {
            Vector3 p = (position - minimum) / size;
            return new Vector3Int(Mathf.Clamp(Mathf.FloorToInt(p.x), 0, count.x - 1),
                Mathf.Clamp(Mathf.FloorToInt(p.y), 0, count.y - 1), Mathf.Clamp(Mathf.FloorToInt(p.z), 0, count.z - 1));
        }

        /// <summary>전체 GPU 필드의 유한 값과 빈 경계를 확인하며 저장할 반정밀도 배열을 읽습니다.</summary>
        private static ushort[] Readback(RenderTexture texture, int size, Report report)
        {
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RHalf);
            request.WaitForCompletion();
            if (request.hasError)
            {
                throw new InvalidOperationException("Surface cluster GPU readback failed.");
            }
            ushort[] data = new ushort[size * size * size];
            report.minimumBoundary = float.MaxValue;
            for (int z = 0; z < request.layerCount; z++)
            {
                NativeArray<ushort> layer = request.GetData<ushort>(z);
                for (int i = 0; i < layer.Length; i++)
                {
                    ushort bits = layer[i];
                    data[z * size * size + i] = bits;
                    float value = Mathf.HalfToFloat(bits);
                    report.finite &= !float.IsNaN(value) && !float.IsInfinity(value);
                    if (value < 0f)
                    {
                        report.occupiedVoxels++;
                    }
                    int x = i % size;
                    int y = i / size;
                    if (x == 0 || y == 0 || z == 0 || x == size - 1 || y == size - 1 || z == size - 1)
                    {
                        report.domainClear &= value > 0f;
                        report.minimumBoundary = Mathf.Min(report.minimumBoundary, value);
                    }
                }
            }
            return data;
        }
    }
}
