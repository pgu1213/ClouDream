using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>생산 정점 경로의 전환 끝점을 실제 부모 삼각형과 비교합니다. 정상 비행에는 호출하지 않습니다.</summary>
    [Serializable]
    public sealed class CloudOceanMorphProbe
    {
        public Vector3Int cell;
        public int samples;
        public int nonFinite;
        public int unmatched;
        public float maximumParentErrorMetres;
        public float maximumFineErrorMetres;
        public float maximumBoundaryErrorMetres;
        public bool passed;

        /// <summary>두 쌍의 임시 격자를 만들고 소유 자원은 성공과 예외에서 동일하게 반환합니다.</summary>
        internal static CloudOceanMorphProbe Run(CloudHybridMeshCache.Entry source, CloudHybridFrame frame,
            ComputeShader shader, Texture noise)
        {
            CloudOceanMorphProbe report = new CloudOceanMorphProbe();
            report.cell = source.key;
            for (int grid = 16; grid <= 32; grid *= 2)
            {
                using (CloudHybridMeshCache.Entry coarse = Build(source, grid, frame, shader, noise))
                using (CloudHybridMeshCache.Entry fine = Build(source, grid * 2, frame, shader, noise))
                {
                    Vector4[] parent = Read(coarse, null, 1f, frame, shader, noise);
                    Vector4[] original = Read(fine, null, 1f, frame, shader, noise);
                    Vector4[] start = Read(fine, coarse, 0f, frame, shader, noise);
                    Vector4[] end = Read(fine, coarse, 1f, frame, shader, noise);
                    Compare(report, coarse, parent, original, start, end);
                }
            }
            report.passed = report.samples > 0 && report.nonFinite == 0 && report.unmatched == 0
                && report.maximumParentErrorMetres < 0.05f && report.maximumFineErrorMetres < 0.01f
                && report.maximumBoundaryErrorMetres < 0.05f;
            return report;
        }

        /// <summary>검증용 생성은 전체 슬랩을 명시적으로 제출합니다. 이 동기 경로를 런타임 스트리밍에서 사용하지 않습니다.</summary>
        private static CloudHybridMeshCache.Entry Build(CloudHybridMeshCache.Entry source, int grid,
            CloudHybridFrame frame, ComputeShader shader, Texture noise)
        {
            CloudHybridMeshCache.Entry entry = new CloudHybridMeshCache.Entry(source.key, source.bounds, grid,
                false, source.packed, false, true);
            entry.buildWind = frame.wind;
            using (CommandBuffer commands = new CommandBuffer())
            {
                string[] names = { "BuildField", "BuildOceanVertices", "EmitOceanSurface", "FinishMesh" };
                for (int stage = 0; stage < names.Length; stage++)
                {
                    int kernel = shader.FindKernel(names[stage]);
                    frame.BindGeneration(commands, shader, kernel, noise);
                    entry.Bind(commands, shader, kernel);
                    commands.SetComputeIntParam(shader, "_HybridSliceStart", 0);
                    commands.SetComputeIntParam(shader, "_HybridSliceCount", grid + 1);
                    int groups = (grid + 4) / 4;
                    if (stage == 0)
                    {
                        commands.DispatchCompute(shader, kernel, groups, groups, groups);
                    }
                    else if (stage == 3)
                    {
                        commands.DispatchCompute(shader, kernel, 1, 1, 1);
                    }
                    else
                    {
                        commands.DispatchCompute(shader, kernel, groups, 1, groups);
                    }
                }
                Graphics.ExecuteCommandBuffer(commands);
            }
            return entry;
        }

        /// <summary>실제 생성된 정점의 월드 높이를 읽습니다. 부모가 없을 때 기존 surface 정점 연산을 그대로 사용합니다.</summary>
        private static Vector4[] Read(CloudHybridMeshCache.Entry entry, CloudHybridMeshCache.Entry parent,
            float weight, CloudHybridFrame frame, ComputeShader shader, Texture noise)
        {
            int count = entry.grid * entry.grid * 12;
            Vector4[] values = new Vector4[count];
            using (ComputeBuffer results = new ComputeBuffer(count, 16))
            using (CommandBuffer commands = new CommandBuffer())
            {
                int kernel = shader.FindKernel("ProbeOceanVertices");
                frame.BindGeneration(commands, shader, kernel, noise);
                entry.Bind(commands, shader, kernel);
                commands.SetComputeVectorParam(shader, "_HybridWind", frame.wind);
                if (parent != null)
                {
                    commands.SetComputeVectorParam(shader, "_HybridOceanTransition", new Vector4(1f, parent.grid, weight, 0f));
                    commands.SetComputeTextureParam(shader, kernel, "_HybridOceanParentField", parent.field);
                    commands.SetComputeTextureParam(shader, kernel, "_HybridOceanParentHeights", parent.oceanHeights);
                }
                else
                {
                    commands.SetComputeTextureParam(shader, kernel, "_HybridOceanParentHeights", entry.oceanHeights);
                }
                commands.SetComputeIntParam(shader, "_GeometryProbeCount", count);
                commands.SetComputeBufferParam(shader, kernel, "_GeometryProbeResults", results);
                commands.DispatchCompute(shader, kernel, (count + 63) / 64, 1, 1);
                Graphics.ExecuteCommandBuffer(commands);
                results.GetData(values);
            }
            return values;
        }

        /// <summary>부모 GPU 삼각형을 XZ 구역으로 색인하고 CPU barycentric 높이로 전환 시작점을 독립 검산합니다.</summary>
        private static void Compare(CloudOceanMorphProbe report, CloudHybridMeshCache.Entry coarse, Vector4[] parent,
            Vector4[] original, Vector4[] start, Vector4[] end)
        {
            List<int>[] cells = new List<int>[coarse.grid * coarse.grid];
            for (int triangle = 0; triangle < parent.Length; triangle += 3)
            {
                if (parent[triangle].w < 0.5f)
                {
                    continue;
                }
                Vector3 center = ((Vector3)parent[triangle] + (Vector3)parent[triangle + 1] + (Vector3)parent[triangle + 2]) / 3f;
                int bucket = Bucket(coarse, center);
                if (cells[bucket] == null)
                {
                    cells[bucket] = new List<int>();
                }
                cells[bucket].Add(triangle);
            }
            for (int index = 0; index < original.Length; index++)
            {
                Vector4 value = start[index];
                if (float.IsNaN(value.y) || float.IsInfinity(value.y) || float.IsNaN(end[index].y) || float.IsInfinity(end[index].y))
                {
                    report.nonFinite++;
                    continue;
                }
                if (value.w < 0.5f)
                {
                    continue;
                }
                report.samples++;
                report.maximumFineErrorMetres = Mathf.Max(report.maximumFineErrorMetres, Mathf.Abs(end[index].y - original[index].y));
                Vector3 relative = (Vector3)value - coarse.bounds.min;
                if (relative.x < 0.1f || relative.z < 0.1f || relative.x > coarse.bounds.size.x - 0.1f || relative.z > coarse.bounds.size.z - 0.1f)
                {
                    report.maximumBoundaryErrorMetres = Mathf.Max(report.maximumBoundaryErrorMetres, Mathf.Abs(value.y - original[index].y));
                }
                bool matched = false;
                List<int> triangles = cells[Bucket(coarse, value)];
                if (triangles != null)
                {
                    foreach (int triangle in triangles)
                    {
                        Vector4 a = parent[triangle];
                        Vector4 b = parent[triangle + 1];
                        Vector4 c = parent[triangle + 2];
                        float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                        float first = ((b.z - c.z) * (value.x - c.x) + (c.x - b.x) * (value.z - c.z)) / denominator;
                        float second = ((c.z - a.z) * (value.x - c.x) + (a.x - c.x) * (value.z - c.z)) / denominator;
                        float third = 1f - first - second;
                        if (Mathf.Min(first, Mathf.Min(second, third)) >= -0.00001f)
                        {
                            float expected = first * a.y + second * b.y + third * c.y;
                            report.maximumParentErrorMetres = Mathf.Max(report.maximumParentErrorMetres, Mathf.Abs(value.y - expected));
                            matched = true;
                            break;
                        }
                    }
                }
                if (!matched)
                {
                    report.unmatched++;
                }
            }
        }

        /// <summary>압축 격자의 공통 정점도 오른쪽 또는 위쪽 구역으로 결정적으로 배정합니다.</summary>
        private static int Bucket(CloudHybridMeshCache.Entry entry, Vector3 position)
        {
            Vector3 relative = position - entry.bounds.min;
            int x = Mathf.Clamp(Mathf.FloorToInt(relative.x / entry.bounds.size.x * entry.grid + 0.001f), 0, entry.grid - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(relative.z / entry.bounds.size.z * entry.grid + 0.001f), 0, entry.grid - 1);
            return z * entry.grid + x;
        }
    }
}
