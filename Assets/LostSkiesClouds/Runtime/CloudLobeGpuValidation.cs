using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>생산용 B 밀도 함수를 명시적 진단 호출에서만 GPU readback으로 검사합니다.</summary>
    public static class CloudLobeGpuValidation
    {
        private struct ObjectData
        {
            public Vector4 cell;

            public Vector4 minimum;

            public Vector4 size;
        }

        [Serializable]
        public sealed class Report
        {
            public int samples;
            public int testedCells;
            public string normalMethod = "A analytic displaced field: candidate 6-tap/4m, legacy tetrahedral/8m, independent references central/2m and central/1m. Convergent means reference dot >= .995; this is not a mesh-cache raster-normal acceptance test.";
            public int occupiedCells;
            public int occupiedSamples;
            public bool finite = true;
            public bool boundariesClear = true;
            public float repeatDifference;
            public float preparedDensityDifference;
            public bool preparedMatches;
            public int normalSamplesA;
            public int normalSamplesB;
            public float minimumNormalDotA = 1f;
            public float minimumNormalDotB = 1f;
            public float baseLightingUnitViewDifference;
            public float legacyViewDifference;
            public bool lightingStable;
            public int convergentNormalSamplesA;
            public int nonconvergentNormalSamplesA;
            public float convergentMinimumNormalDotA = 1f;
            public float convergentMinimumTetrahedralDotA = 1f;
            public float nonconvergentMinimumNormalDotA = 1f;
            public Vector3 worstConvergentPosition;
            public bool normalAccuracy;
            public float overlapUnitOrderDifference;
            public float overlapUnitMaximumStep;
            public bool overlapUnitStable;
            public bool passed;
        }

        /// <summary>256개 절대 셀을 분산 표집하여 유한값·점유·경계·반복 입력과 법선 수렴을 검사합니다.</summary>
        public static Report Run(LostSkiesCloudPass source, CloudFormationProfile lobes, ComputeShader validationShader, Camera camera, ComputeShader preparingShader)
        {
            CloudHybridFrame frame = new CloudHybridFrame();
            if (!frame.Update(source, camera))
            {
                throw new InvalidOperationException("No supported shared formation.");
            }
            Report report = new Report();
            const int axis = 8;
            const int cellCount = 256;
            const int cellSamples = axis * axis * axis;
            const int count = cellCount * cellSamples;
            Vector4[] positions = new Vector4[count];
            float spacing = frame.sky.placement.x;
            int cursor = 0;
            ObjectData[] cells = new ObjectData[cellCount];
            for (int cellIndex = 0; cellIndex < cellCount; cellIndex++)
            {
                int cellX = cellIndex % 16 * 7 - 56;
                int cellZ = cellIndex / 16 * 7 - 56;
                cells[cellIndex].cell = new Vector4(1, cellX, cellZ, 0);
                for (int y = 0; y < axis; y++)
                {
                    for (int z = 0; z < axis; z++)
                    {
                        for (int x = 0; x < axis; x++)
                        {
                            positions[cursor++] = new Vector4((cellX + x / (float)(axis - 1)) * spacing,
                                Mathf.Lerp(2500f, 14500f, y / (float)(axis - 1)),
                                (cellZ + z / (float)(axis - 1)) * spacing, cellIndex);
                        }
                    }
                }
            }
            ComputeShader shader = UnityEngine.Object.Instantiate(validationShader);
            ComputeShader prepare = UnityEngine.Object.Instantiate(preparingShader);
            ComputeBuffer objects = new ComputeBuffer(cellCount, 48);
            ComputeBuffer prepared = new ComputeBuffer(cellCount * 18, 16);
            ComputeBuffer input = new ComputeBuffer(count, 16);
            ComputeBuffer output = new ComputeBuffer(count, 16);
            CommandBuffer commands = new CommandBuffer();
            try
            {
                input.SetData(positions);
                Texture noise = CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f);
                frame.BindGeneration(commands, shader, 0, noise);
                lobes.Apply(commands, shader);
                commands.SetComputeVectorParam(shader, "_HybridEnvironment", new Vector4(1f, 1f, 0f, frame.style.edge.w));
                commands.SetComputeVectorParam(shader, "_HybridWind", Vector4.zero);
                commands.SetComputeBufferParam(shader, 0, "_ValidationPositions", input);
                commands.SetComputeBufferParam(shader, 0, "_ValidationResults", output);
                commands.SetComputeIntParam(shader, "_ValidationCount", count);
                commands.DispatchCompute(shader, 0, (count + 63) / 64, 1, 1);
                Graphics.ExecuteCommandBuffer(commands);
                Vector4[] first = new Vector4[count];
                output.GetData(first);
                Graphics.ExecuteCommandBuffer(commands);
                Vector4[] second = new Vector4[count];
                output.GetData(second);
                bool occupied = false;
                for (int index = 0; index < count; index++)
                {
                    Vector4 value = first[index];
                    for (int component = 0; component < 4; component++)
                    {
                        report.finite &= !float.IsNaN(value[component]) && !float.IsInfinity(value[component]);
                        report.repeatDifference = Mathf.Max(report.repeatDifference, Mathf.Abs(value[component] - second[index][component]));
                    }
                    if (value.x > 0.001f)
                    {
                        report.occupiedSamples++;
                        occupied = true;
                    }
                    int x = index % axis;
                    int z = index / axis % axis;
                    if (x == 0 || x == axis - 1 || z == 0 || z == axis - 1)
                    {
                        report.boundariesClear &= value.x <= 0.001f;
                    }
                    if ((index + 1) % cellSamples == 0)
                    {
                        if (occupied)
                        {
                            report.occupiedCells++;
                        }
                        occupied = false;
                    }
                }
                commands.Clear();
                objects.SetData(cells);
                frame.BindGeneration(commands, prepare, 1, noise);
                lobes.Apply(commands, prepare);
                commands.SetComputeVectorParam(prepare, "_HybridCamera", frame.cameraPosition);
                commands.SetComputeVectorParam(prepare, "_HybridQuality", new Vector4(1000, 2000, 48, 0));
                commands.SetComputeBufferParam(prepare, 1, "_LobeObjects", objects);
                commands.SetComputeBufferParam(prepare, 1, "_LobePrepared", prepared);
                commands.SetComputeIntParam(prepare, "_LobeObjectCount", cellCount);
                commands.DispatchCompute(prepare, 1, (cellCount + 63) / 64, 1, 1);
                frame.BindGeneration(commands, shader, 1, noise);
                lobes.Apply(commands, shader);
                commands.SetComputeVectorParam(shader, "_HybridEnvironment", new Vector4(1, 1, 0, frame.style.edge.w));
                commands.SetComputeVectorParam(shader, "_HybridWind", Vector4.zero);
                commands.SetComputeBufferParam(shader, 1, "_LobeObjects", objects);
                commands.SetComputeBufferParam(shader, 1, "_LobePrepared", prepared);
                commands.SetComputeBufferParam(shader, 1, "_ValidationPositions", input);
                commands.SetComputeBufferParam(shader, 1, "_ValidationResults", output);
                commands.SetComputeIntParam(shader, "_ValidationCount", count);
                commands.DispatchCompute(shader, 1, (count + 63) / 64, 1, 1);
                Graphics.ExecuteCommandBuffer(commands);
                output.GetData(second);
                foreach (Vector4 value in second)
                {
                    report.finite &= !float.IsNaN(value.x) && !float.IsInfinity(value.x);
                    report.preparedDensityDifference = Mathf.Max(report.preparedDensityDifference, value.z);
                }
                report.preparedMatches = report.preparedDensityDifference < 0.001f;
                ValidateLighting(frame, camera, shader, noise, lobes, input, output, objects, prepared, commands, second, report, cells, cellSamples);
                report.samples = count;
                report.testedCells = cellCount;
                report.passed = report.finite && report.boundariesClear && report.repeatDifference == 0f
                    && report.occupiedCells >= 64 && report.occupiedSamples > 0 && report.preparedMatches && report.lightingStable
                    && report.normalAccuracy && report.overlapUnitStable;
            }
            finally
            {
                commands.Dispose();
                input.Dispose();
                output.Dispose();
                objects.Dispose();
                prepared.Dispose();
                CoreUtils.Destroy(shader);
                CoreUtils.Destroy(prepare);
            }
            return report;
        }

        /// <summary>실제 볼륨 법선을 시선 반전으로 검사하고 표면 근처에서 독립 중앙차분과 비교합니다.</summary>
        private static void ValidateLighting(CloudHybridFrame frame, Camera camera, ComputeShader shader, Texture noise,
            CloudFormationProfile lobes, ComputeBuffer input, ComputeBuffer output, ComputeBuffer objects,
            ComputeBuffer prepared, CommandBuffer commands, Vector4[] values, Report report, ObjectData[] cells, int cellSamples)
        {
            CloudHybridQualityProfile quality = ScriptableObject.CreateInstance<CloudHybridQualityProfile>();
            quality.centralDifferenceNormals = true;
            try
            {
                MaterialPropertyBlock properties = new MaterialPropertyBlock();
                frame.BindRendering(properties, camera, quality, noise, 960, 540);
                commands.Clear();
                frame.BindGeneration(commands, shader, 2, noise);
                lobes.Apply(commands, shader);
                string[] names = { "_HybridCamera", "_HybridQuality", "_HybridStability", "_HybridStability2", "_HybridEnvironment", "_HybridWind",
                    "_HybridLightDirection", "_HybridLightSettings", "_HybridShadow", "_HybridMid", "_HybridHighlight",
                    "_HybridAmbientSky", "_HybridAmbientHorizon", "_HybridSunColor", "_ConceptLighting" };
                foreach (string name in names)
                {
                    commands.SetComputeVectorParam(shader, name, properties.GetVector(name));
                }
                commands.SetComputeVectorParam(shader, "_HybridObject", new Vector4(1, 0, 0, 16));
                commands.SetComputeFloatParam(shader, "_HybridAnalytic", 1f);
                commands.SetComputeTextureParam(shader, 2, "_HybridField", noise);
                // 공통 필드의 전환 분기가 꺼져 있어도 커널이 참조하는 텍스처는 유효하게 바인딩합니다.
                commands.SetComputeVectorParam(shader, "_HybridOceanTransition", Vector4.zero);
                commands.SetComputeTextureParam(shader, 2, "_HybridOceanParentField", noise);
                commands.SetComputeBufferParam(shader, 2, "_LobeObjects", objects);
                commands.SetComputeBufferParam(shader, 2, "_LobePrepared", prepared);
                commands.SetComputeBufferParam(shader, 2, "_ValidationPositions", input);
                commands.SetComputeBufferParam(shader, 2, "_ValidationResults", output);
                commands.SetComputeIntParam(shader, "_ValidationCount", values.Length);
                // 비어 있는 한 셀의 결과로 합격하지 않게 분산된 모든 셀의 A 형태를 각각 바인딩합니다.
                for (int cell = 0; cell < cells.Length; cell++)
                {
                    commands.SetComputeVectorParam(shader, "_HybridObject", cells[cell].cell);
                    commands.SetComputeIntParam(shader, "_ValidationOffset", cell * cellSamples);
                    commands.DispatchCompute(shader, 2, cellSamples / 64, 1, 1);
                }
                Graphics.ExecuteCommandBuffer(commands);
                output.GetData(values);
                foreach (Vector4 value in values)
                {
                    for (int component = 0; component < 4; component++)
                    {
                        report.finite &= !float.IsNaN(value[component]) && !float.IsInfinity(value[component]);
                    }
                    report.baseLightingUnitViewDifference = Mathf.Max(report.baseLightingUnitViewDifference, value.x);
                    report.legacyViewDifference = Mathf.Max(report.legacyViewDifference, value.y);
                    if (value.z <= 1f)
                    {
                        report.normalSamplesB++;
                        report.minimumNormalDotB = Mathf.Min(report.minimumNormalDotB, value.z);
                    }
                    if (value.w <= 1f)
                    {
                        report.normalSamplesA++;
                        report.minimumNormalDotA = Mathf.Min(report.minimumNormalDotA, value.w);
                    }
                }
                report.lightingStable = report.baseLightingUnitViewDifference < 0.00001f && report.legacyViewDifference > 0.001f
                    && report.normalSamplesA >= 8 && report.normalSamplesB >= 32
                    && report.minimumNormalDotB > 0.97f;
                commands.Clear();
                int convergenceKernel = shader.FindKernel("SampleConvergence");
                commands.SetComputeTextureParam(shader, convergenceKernel, "_HybridField", noise);
                commands.SetComputeTextureParam(shader, convergenceKernel, "_HybridOceanParentField", noise);
                commands.SetComputeTextureParam(shader, convergenceKernel, "_SculptNoise", noise);
                commands.SetComputeBufferParam(shader, convergenceKernel, "_ValidationPositions", input);
                commands.SetComputeBufferParam(shader, convergenceKernel, "_ValidationResults", output);
                for (int cell = 0; cell < cells.Length; cell++)
                {
                    commands.SetComputeVectorParam(shader, "_HybridObject", cells[cell].cell);
                    commands.SetComputeIntParam(shader, "_ValidationOffset", cell * cellSamples);
                    commands.DispatchCompute(shader, convergenceKernel, cellSamples / 64, 1, 1);
                }
                Graphics.ExecuteCommandBuffer(commands);
                output.GetData(values);
                for (int index = 0; index < values.Length; index++)
                {
                    Vector4 value = values[index];
                    for (int component = 0; component < 4; component++)
                    {
                        report.finite &= !float.IsNaN(value[component]) && !float.IsInfinity(value[component]);
                    }
                    if (value.w < 0.5f)
                    {
                        continue;
                    }
                    report.finite &= !float.IsNaN(value.x) && !float.IsInfinity(value.x);
                    if (value.y >= 0.995f)
                    {
                        report.convergentNormalSamplesA++;
                        report.convergentMinimumTetrahedralDotA = Mathf.Min(report.convergentMinimumTetrahedralDotA, value.z);
                        if (value.x < report.convergentMinimumNormalDotA)
                        {
                            // 표본 좌표는 입력 버퍼의 같은 인덱스에서 복원합니다. CPU에서 형태 수식을 재구현하지 않습니다.
                            Vector4[] position = new Vector4[1];
                            input.GetData(position, 0, index, 1);
                            report.worstConvergentPosition = position[0];
                        }
                        report.convergentMinimumNormalDotA = Mathf.Min(report.convergentMinimumNormalDotA, value.x);
                    }
                    else
                    {
                        report.nonconvergentNormalSamplesA++;
                        report.nonconvergentMinimumNormalDotA = Mathf.Min(report.nonconvergentMinimumNormalDotA, value.x);
                    }
                }
                report.normalAccuracy = report.convergentNormalSamplesA >= 64 && report.convergentMinimumNormalDotA >= 0.97f;
                commands.Clear();
                int overlapKernel = shader.FindKernel("SampleOverlap");
                commands.SetComputeTextureParam(shader, overlapKernel, "_SculptNoise", noise);
                commands.SetComputeTextureParam(shader, overlapKernel, "_HybridField", noise);
                commands.SetComputeBufferParam(shader, overlapKernel, "_LobeObjects", objects);
                commands.SetComputeBufferParam(shader, overlapKernel, "_LobePrepared", prepared);
                commands.SetComputeBufferParam(shader, overlapKernel, "_ValidationResults", output);
                commands.DispatchCompute(shader, overlapKernel, 16, 1, 1);
                Graphics.ExecuteCommandBuffer(commands);
                Vector4[] overlap = new Vector4[1024];
                output.GetData(overlap, 0, 0, overlap.Length);
                foreach (Vector4 value in overlap)
                {
                    report.finite &= !float.IsNaN(value.x) && !float.IsInfinity(value.x)
                        && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
                    report.overlapUnitOrderDifference = Mathf.Max(report.overlapUnitOrderDifference, value.x);
                    report.overlapUnitMaximumStep = Mathf.Max(report.overlapUnitMaximumStep, value.y);
                }
                report.overlapUnitStable = report.overlapUnitOrderDifference < 0.00001f
                    && report.overlapUnitMaximumStep < 0.001f;
            }
            finally
            {
                CoreUtils.Destroy(quality);
            }
        }
    }
}
