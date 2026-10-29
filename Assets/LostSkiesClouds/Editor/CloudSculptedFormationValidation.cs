using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>실제 BuildField GPU 커널로 새 형태의 상층 분포·셀 경계·고정 입력 재현을 검사합니다.</summary>
    public static class CloudSculptedFormationValidation
    {
        [Serializable]
        public sealed class Report
        {
            public bool passed;
            public bool finite;
            public bool placementPreserved;
            public bool occupancyMatchesSeed;
            public bool boundariesClear;
            public int sampledPoints;
            public int occupiedCells;
            public int occupiedSamples;
            public float occupiedFraction;
            public float minimumBoundaryField;
            public float repeatDifference;
            public string error;
        }

        private const int Grid = 32;

        private const string ReportPath = "Docs/Validation/PainterlyStudy/Sculpted-Formation-GPU.json";

        /// <summary>기존 배치를 유지하는 16개 셀을 실제 GPU 필드로 검사하고 소유 리소스만 해제합니다.</summary>
        public static Report Run()
        {
            CloudSculptedFormationProfile formation = AssetDatabase.LoadAssetAtPath<CloudSculptedFormationProfile>(
                "Assets/LostSkiesClouds/Presets/PainterlyStudy/SculptedFormation.asset");
            CloudSkyProfile placement = null;
            if (formation != null)
            {
                placement = formation.placement;
            }
            return Run(formation, placement, ReportPath);
        }

        /// <summary>같은 상층 배치 계약을 쓰는 새 형태도 실제 공통 GPU 커널로 검사합니다.</summary>
        public static Report Run(CloudFormationProfile formation, CloudSkyProfile originalPlacement, string reportPath)
        {
            Report report = new Report();
            ComputeShader shader = null;
            RenderTexture field = null;
            try
            {
                CloudHybridGeometry geometry;
                CloudHybridGeometry placement;
                Require(formation != null && formation.TryGetHybridGeometry(out geometry), "Missing sculpted formation");
                Require(originalPlacement != null, "Missing original sky placement");
                originalPlacement.TryGetHybridGeometry(out placement);
                formation.TryGetHybridGeometry(out geometry);
                report.placementPreserved = geometry.placement == placement.placement;
                shader = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/LostSkiesClouds/Runtime/CloudHybridMesh.compute"));
                Texture3D noise = CloudNoiseLibrary.Load("WORLEY3D", 128, 4f, 1, 0.5f);
                int side = Grid + 1;
                field = new RenderTexture(side, side, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                field.dimension = TextureDimension.Tex3D;
                field.volumeDepth = side;
                field.enableRandomWrite = true;
                field.Create();
                report.finite = true;
                report.boundariesClear = true;
                report.occupancyMatchesSeed = true;
                report.minimumBoundaryField = float.MaxValue;
                int kernel = shader.FindKernel("BuildField");
                for (int z = -2; z < 2; z++)
                {
                    for (int x = -2; x < 2; x++)
                    {
                        Color[] values = Draw(shader, kernel, field, noise, formation, geometry, x, z);
                        bool occupied = false;
                        for (int i = 0; i < values.Length; i++)
                        {
                            Color value = values[i];
                            for (int channel = 0; channel < 4; channel++)
                            {
                                report.finite &= !float.IsNaN(value[channel]) && !float.IsInfinity(value[channel]);
                            }
                            if (value.r < 0f && value.a > 0f)
                            {
                                occupied = true;
                                report.occupiedSamples++;
                            }
                            int ix = i % side;
                            int iy = (i / side) % side;
                            int iz = i / (side * side);
                            if (ix == 0 || ix == Grid || iy == 0 || iy == Grid || iz == 0 || iz == Grid)
                            {
                                report.minimumBoundaryField = Mathf.Min(report.minimumBoundaryField, value.r);
                                report.boundariesClear &= value.r > 0f;
                            }
                        }
                        report.sampledPoints += values.Length;
                        if (occupied)
                        {
                            report.occupiedCells++;
                        }
                        bool expected = CellRandom(x, z, Mathf.RoundToInt(geometry.placement.z)) < geometry.placement.y;
                        report.occupancyMatchesSeed &= expected == occupied;
                        if (x == 0 && z == -1)
                        {
                            Color[] repeated = Draw(shader, kernel, field, noise, formation, geometry, x, z);
                            for (int i = 0; i < values.Length; i++)
                            {
                                for (int channel = 0; channel < 4; channel++)
                                {
                                    report.repeatDifference = Mathf.Max(report.repeatDifference,
                                        Mathf.Abs(values[i][channel] - repeated[i][channel]));
                                }
                            }
                        }
                    }
                }
                report.occupiedFraction = report.occupiedSamples / (float)report.sampledPoints;
                Require(report.finite && report.placementPreserved && report.occupancyMatchesSeed,
                    "Invalid GPU field or changed cloud placement");
                Require(report.boundariesClear && report.repeatDifference == 0f, "Cell boundary or fixed-input regression");
                Require(report.occupiedCells > 0 && report.occupiedCells < 16, "Expected filled and empty cells");
                report.passed = true;
            }
            catch (Exception exception)
            {
                report.error = exception.ToString();
                Debug.LogException(exception);
            }
            finally
            {
                if (field != null)
                {
                    field.Release();
                    UnityEngine.Object.DestroyImmediate(field);
                }
                if (shader != null)
                {
                    UnityEngine.Object.DestroyImmediate(shader);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            }
            return report;
        }

        /// <summary>생산 커널에 같은 절대 셀과 프로필 입력을 전달합니다. CPU로 형태 식을 재구현하지 않습니다.</summary>
        private static Color[] Draw(ComputeShader shader, int kernel, RenderTexture field, Texture3D noise,
            CloudFormationProfile formation, CloudHybridGeometry geometry, int x, int z)
        {
            using (CommandBuffer commands = new CommandBuffer())
            {
                formation.Apply(commands, shader);
                float bottom = geometry.bounds.x - geometry.bounds.w - 600f;
                float top = geometry.bounds.y + geometry.bounds.w + 600f;
                commands.SetComputeVectorParam(shader, "_HybridObject", new Vector4(1f, x, z, Grid));
                commands.SetComputeVectorParam(shader, "_HybridGridMin", new Vector4(x * geometry.placement.x, bottom,
                    z * geometry.placement.x, 0f));
                commands.SetComputeVectorParam(shader, "_HybridGridSize", new Vector4(geometry.placement.x, top - bottom,
                    geometry.placement.x, 0f));
                commands.SetComputeIntParam(shader, "_HybridSliceStart", 0);
                commands.SetComputeIntParam(shader, "_HybridSliceCount", Grid + 1);
                commands.SetComputeFloatParam(shader, "_SkyDensityMultiplier", 1f);
                commands.SetComputeTextureParam(shader, kernel, "_SculptNoise", noise);
                Texture volume = noise;
                if (geometry.sculptVolume != null)
                {
                    volume = geometry.sculptVolume;
                }
                commands.SetComputeTextureParam(shader, kernel, "_HybridSculptVolume", volume);
                commands.SetComputeTextureParam(shader, kernel, "_HybridFieldWrite", field);
                commands.DispatchCompute(shader, kernel, (Grid + 4) / 4, (Grid + 4) / 4, (Grid + 4) / 4);
                Graphics.ExecuteCommandBuffer(commands);
            }
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(field, 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            Require(!request.hasError, "Sculpted GPU readback failed");
            // Unity의 Texture3D readback은 깊이 슬라이스를 layer로 구분합니다. layer 0만 읽으면 바닥만 검사합니다.
            int pixelsPerLayer = request.width * request.height;
            Color[] pixels = new Color[pixelsPerLayer * request.layerCount];
            for (int layer = 0; layer < request.layerCount; layer++)
            {
                Color[] slice = request.GetData<Color>(layer).ToArray();
                Array.Copy(slice, 0, pixels, layer * pixelsPerLayer, slice.Length);
            }
            return pixels;
        }

        /// <summary>GPU와 독립적인 32비트 정수 기준으로 기존 셀의 점유 난수만 검증합니다.</summary>
        private static float CellRandom(int x, int z, int seed)
        {
            unchecked
            {
                uint value = (uint)x * 747796405u + (uint)z * 2891336453u + (uint)seed * 277803737u;
                value = (value ^ (value >> 16)) * 2246822519u;
                value = (value ^ (value >> 13)) * 3266489917u;
                value ^= value >> 16;
                return (value & 0x00ffffffu) / 16777216f;
            }
        }

        /// <summary>실패를 숨기지 않고 JSON에 원인과 함께 남깁니다.</summary>
        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
