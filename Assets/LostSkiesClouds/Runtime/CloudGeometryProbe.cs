using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>픽셀 오차 계획식과 실제 원식 투영 보정을 구분하는 명시적 GPU 진단입니다.</summary>
    [Serializable]
    public sealed class CloudGeometryProbe
    {
        public string meaning = "Front-facing in-viewport edge samples, not depth-tested silhouette Hausdorff error. One subdivision level does not guarantee the requested pixel threshold.";

        public Vector3Int cell;

        public int grid;

        public bool adaptive;

        public int triangles;

        public int samples;

        public int nonFinite;

        public float meanCorrectionPixels;

        public float p95CorrectionPixels;

        public float maximumCorrectionPixels;

        public float meanScalarResidual;

        public float maximumSharedEdgeDifference;

        public bool finiteAndDeterministic;

        /// <summary>생산 셰이더와 같은 원식/codec/모서리 함수를 GPU에서 실행합니다. 정상 비행에서는 호출하지 않습니다.</summary>
        internal static CloudGeometryProbe Run(CloudHybridMeshCache.Entry entry, CloudHybridFrame frame,
            Camera camera, ComputeShader shader, Texture noise)
        {
            if (!entry.countsReceived || entry.isProxy)
            {
                throw new InvalidOperationException("Settled GPU counts are required for an explicit geometry probe.");
            }
            CloudGeometryProbe report = new CloudGeometryProbe();
            report.cell = entry.key;
            report.grid = entry.grid;
            report.adaptive = entry.adaptive && !entry.refinementOverflow;
            report.triangles = (int)entry.triangleCount;
            if (report.adaptive)
            {
                report.triangles = (int)entry.refinedTriangleCount;
            }
            int count = Mathf.Min(4096, report.triangles);
            if (count == 0)
            {
                return report;
            }
            ComputeBuffer results = new ComputeBuffer(count, 16);
            CommandBuffer commands = new CommandBuffer();
            try
            {
                int kernel = shader.FindKernel("ProbeGeometry");
                if (!shader.IsSupported(kernel))
                {
                    throw new InvalidOperationException("Geometry probe kernel is not supported.");
                }
                frame.BindGeneration(commands, shader, kernel, noise);
                entry.Bind(commands, shader, kernel);
                if (report.adaptive)
                {
                    commands.SetComputeBufferParam(shader, kernel, "_HybridTriangles", entry.adaptiveTriangles);
                }
                commands.SetComputeVectorParam(shader, "_AdaptiveCamera", frame.cameraPosition);
                float focal = camera.pixelHeight / (2f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f));
                Vector3 forward = camera.transform.forward;
                commands.SetComputeVectorParam(shader, "_AdaptiveForward", new Vector4(forward.x, forward.y, forward.z, focal));
                commands.SetComputeVectorParam(shader, "_GeometryRight", camera.transform.right);
                commands.SetComputeVectorParam(shader, "_GeometryUp", camera.transform.up);
                commands.SetComputeVectorParam(shader, "_GeometryViewport", new Vector4(camera.pixelWidth, camera.pixelHeight, 0f, 0f));
                commands.SetComputeIntParam(shader, "_GeometryProbeCount", count);
                commands.SetComputeIntParam(shader, "_GeometryProbeStride", Mathf.Max(1, report.triangles / count));
                commands.SetComputeIntParam(shader, "_GeometrySourceTriangles", report.triangles);
                commands.SetComputeBufferParam(shader, kernel, "_GeometryProbeResults", results);
                commands.DispatchCompute(shader, kernel, (count + 63) / 64, 1, 1);
                Graphics.ExecuteCommandBuffer(commands);
                Vector4[] values = new Vector4[count];
                results.GetData(values);
                List<float> errors = new List<float>();
                foreach (Vector4 value in values)
                {
                    if (value.w < 0f || float.IsNaN(value.x) || float.IsInfinity(value.x))
                    {
                        report.nonFinite++;
                    }
                    if (value.w <= 0f)
                    {
                        continue;
                    }
                    errors.Add(value.x);
                    report.meanCorrectionPixels += value.x;
                    report.meanScalarResidual += value.y;
                    report.maximumSharedEdgeDifference = Mathf.Max(report.maximumSharedEdgeDifference, value.z);
                }
                errors.Sort();
                report.samples = errors.Count;
                if (report.samples > 0)
                {
                    report.meanCorrectionPixels /= report.samples;
                    report.meanScalarResidual /= report.samples;
                    report.p95CorrectionPixels = errors[Mathf.Clamp(Mathf.CeilToInt(report.samples * 0.95f) - 1, 0, report.samples - 1)];
                    report.maximumCorrectionPixels = errors[report.samples - 1];
                }
                report.finiteAndDeterministic = report.samples > 0 && report.nonFinite == 0 && report.maximumSharedEdgeDifference < 0.001f;
                return report;
            }
            finally
            {
                commands.Dispose();
                results.Dispose();
            }
        }
    }
}
