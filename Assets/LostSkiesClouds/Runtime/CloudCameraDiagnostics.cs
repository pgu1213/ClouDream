using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>명시적인 Orbit 기록에서만 실제 표면 좌표를 보관합니다. 정상 비행에는 할당·readback이 없습니다.</summary>
    internal sealed class CloudCameraDiagnostics : IDisposable
    {
        public readonly RenderTexture world;

        public readonly RenderTexture depth;

        public long Bytes { get; private set; }

        /// <summary>현재 카메라의 진단 스위치와 수명을 맞춥니다. 출력 크기는 소유 Targets가 관리합니다.</summary>
        public static void Configure(ref CloudCameraDiagnostics diagnostics, bool enabled, int width, int height, bool depth)
        {
            if (enabled && diagnostics == null)
            {
                diagnostics = new CloudCameraDiagnostics(width, height, depth);
            }
            else if (!enabled && diagnostics != null)
            {
                diagnostics.Dispose();
                diagnostics = null;
            }
        }

        /// <summary>선택적 진단 자원도 기존 예산에 포함합니다.</summary>
        public static long CountBytes(CloudCameraDiagnostics diagnostics)
        {
            if (diagnostics == null)
            {
                return 0;
            }
            return diagnostics.Bytes;
        }

        /// <summary>A는 셀별 깊이를 min 누적하고 B는 기존 공용 깊이를 사용합니다.</summary>
        public CloudCameraDiagnostics(int width, int height, bool accumulateDepth)
        {
            world = Create(width, height, RenderTextureFormat.ARGBFloat, "Orbit actual surface world position");
            Bytes = (long)width * height * 16;
            if (accumulateDepth)
            {
                depth = Create(width, height, RenderTextureFormat.RFloat, "Orbit nearest surface distance");
                Bytes += (long)width * height * 4;
            }
        }

        /// <summary>좌표 정밀도를 유지하는 선형 float 타깃을 만듭니다.</summary>
        private static RenderTexture Create(int width, int height, RenderTextureFormat format, string name)
        {
            RenderTexture result = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            result.name = name;
            result.filterMode = FilterMode.Point;
            result.Create();
            return result;
        }

        /// <summary>생산용 표면 깊이와 같은 GPU 광선으로 절대 월드 좌표를 복원합니다.</summary>
        public void Capture(CommandBuffer commands, Material material, int pass,
            MaterialPropertyBlock properties, RenderTexture sourceDepth)
        {
            properties.SetTexture("_HybridDiagnosticDepth", sourceDepth);
            commands.SetRenderTarget(world);
            commands.SetViewport(new Rect(0, 0, world.width, world.height));
            CoreUtils.DrawFullScreen(commands, material, properties, pass);
        }

        /// <summary>진단 중단·resize·카메라 퇴출에서 같은 자원을 해제합니다.</summary>
        public void Dispose()
        {
            CloudRenderTargets.Release(world);
            CloudRenderTargets.Release(depth);
        }
    }
}
