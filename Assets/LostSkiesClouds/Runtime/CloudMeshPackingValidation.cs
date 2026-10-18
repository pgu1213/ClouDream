using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>명시적 진단 호출에서만 raw GPU 계약을 검사합니다. 정상 프레임에는 readback이나 자원이 없습니다.</summary>
    public static class CloudMeshPackingValidation
    {
        [Serializable]
        public sealed class IntersectionReport
        {
            public int cells = 64;

            public int testedEdges = 32768;

            public int crossings;

            public int improved;

            public int worsened;

            public float meanLinearResidual;

            public float meanRefinedResidual;

            public float maximumSharedEdgeDifference;

            public bool finiteAndBracketed = true;

            public bool passed;
        }

        /// <summary>생산용 교차 보정을 실제 Concept V2 스칼라장에서 검사합니다. 잔차 감소는 최종 화면 품질 점수가 아닙니다.</summary>
        public static IntersectionReport RunIntersections(LostSkiesCloudPass source, Camera camera, ComputeShader shader)
        {
            CloudHybridFrame frame = new CloudHybridFrame();
            if (!frame.Update(source, camera))
            {
                throw new InvalidOperationException("Supported formation required.");
            }
            IntersectionReport report = new IntersectionReport();
            ComputeBuffer output = new ComputeBuffer(report.testedEdges, 16);
            CommandBuffer commands = new CommandBuffer();
            try
            {
                int kernel = shader.FindKernel("ValidateIntersections");
                if (!shader.IsSupported(kernel))
                {
                    throw new InvalidOperationException("Intersection validation GPU kernel is not supported or failed compilation.");
                }
                Texture noise = CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f);
                frame.BindGeneration(commands, shader, kernel, noise);
                commands.SetComputeIntParam(shader, "_HybridRootSteps", 2);
                commands.SetComputeBufferParam(shader, kernel, "_PackingResults", output);
                float spacing = frame.sky.placement.x;
                float bottom = frame.sky.bounds.x - frame.sky.bounds.w - 600f;
                float top = frame.sky.bounds.y + frame.sky.bounds.w + 600f;
                for (int cell = 0; cell < report.cells; cell++)
                {
                    int x = cell % 8 * 7 - 28;
                    int z = cell / 8 * 7 - 28;
                    commands.SetComputeVectorParam(shader, "_HybridObject", new Vector4(1f, x, z, 16f));
                    commands.SetComputeVectorParam(shader, "_HybridGridMin", new Vector4(x * spacing, bottom, z * spacing, 0f));
                    commands.SetComputeVectorParam(shader, "_HybridGridSize", new Vector4(spacing, top - bottom, spacing, 0f));
                    commands.SetComputeIntParam(shader, "_IntersectionOffset", cell * 512);
                    commands.DispatchCompute(shader, kernel, 8, 1, 1);
                }
                Graphics.ExecuteCommandBuffer(commands);
                Vector4[] values = new Vector4[report.testedEdges];
                output.GetData(values);
                foreach (Vector4 value in values)
                {
                    if (value.w < 0f)
                    {
                        report.finiteAndBracketed = false;
                    }
                    if (value.w <= 0f)
                    {
                        continue;
                    }
                    report.crossings++;
                    report.finiteAndBracketed &= !float.IsNaN(value.y) && !float.IsInfinity(value.y);
                    report.meanLinearResidual += value.x;
                    report.meanRefinedResidual += value.y;
                    report.maximumSharedEdgeDifference = Mathf.Max(report.maximumSharedEdgeDifference, value.z);
                    if (value.y < value.x - 0.01f)
                    {
                        report.improved++;
                    }
                    if (value.y > value.x + 0.05f)
                    {
                        report.worsened++;
                    }
                }
                report.meanLinearResidual /= Mathf.Max(1, report.crossings);
                report.meanRefinedResidual /= Mathf.Max(1, report.crossings);
                report.passed = report.finiteAndBracketed && report.crossings >= 128 && report.worsened == 0
                    && report.improved > report.crossings / 2 && report.maximumSharedEdgeDifference <= 0.001f;
                return report;
            }
            finally
            {
                commands.Dispose();
                output.Dispose();
            }
        }

        [Serializable]
        public sealed class Report
        {
            public int samples;

            public float maximumPositionError;

            public float positionErrorLimit;

            public float minimumNormalDot = 1f;

            public float maximumBoundaryError;

            public bool finite = true;

            public bool passed;
        }

        /// <summary>큰 절대 좌표에서 65,536개 실제 GPU raw 정점을 저장·복원해 양자화 상한과 경계 일치를 검사합니다.</summary>
        public static Report Run(ComputeShader shader)
        {
            const int count = 65536;
            Vector3 size = new Vector3(16384f, 15500f, 16384f);
            Report report = new Report();
            report.samples = count;
            // UNorm 반 텍셀 대각선과 500km 좌표의 float32 연산 여유를 각각 명시합니다.
            report.positionErrorLimit = size.magnitude / (65535f * 2f) + 0.125f;
            ComputeBuffer raw = new ComputeBuffer(count * 3, sizeof(uint), ComputeBufferType.Raw);
            ComputeBuffer output = new ComputeBuffer(count, 16);
            try
            {
                int kernel = shader.FindKernel("ValidatePacking");
                if (!shader.IsSupported(kernel))
                {
                    throw new InvalidOperationException("Packing validation GPU kernel is not supported or failed compilation.");
                }
                shader.SetVector("_HybridObject", new Vector4(1f, 0f, 0f, 32f));
                shader.SetVector("_HybridGridMin", new Vector4(500000f, -1600f, -500000f, 0f));
                shader.SetVector("_HybridGridSize", size);
                shader.SetInt("_HybridMeshEncoding", 1);
                shader.SetInt("_PackingCount", count);
                shader.SetBuffer(kernel, "_PackingData", raw);
                shader.SetBuffer(kernel, "_PackingResults", output);
                shader.Dispatch(kernel, count / 64, 1, 1);
                Vector4[] values = new Vector4[count];
                output.GetData(values);
                foreach (Vector4 value in values)
                {
                    report.finite &= value.w > 0.5f && !float.IsNaN(value.x) && !float.IsInfinity(value.x);
                    report.maximumPositionError = Mathf.Max(report.maximumPositionError, value.x);
                    report.minimumNormalDot = Mathf.Min(report.minimumNormalDot, value.y);
                    report.maximumBoundaryError = Mathf.Max(report.maximumBoundaryError, value.z);
                }
                report.passed = report.finite && report.maximumPositionError <= report.positionErrorLimit
                    && report.minimumNormalDot >= 0.99999f && report.maximumBoundaryError == 0f;
                return report;
            }
            finally
            {
                raw.Dispose();
                output.Dispose();
            }
        }
    }
}
