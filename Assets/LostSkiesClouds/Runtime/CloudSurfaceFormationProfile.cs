using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>기존 메시 유도 부피를 유지하면서 부모 덩어리에 붙은 표면 군집과 광학 굴곡을 공급합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Clustered Surface Formation")]
    public sealed class CloudSurfaceFormationProfile : CloudFormationProfile
    {
        public CloudMeshGuidedFormationProfile foundation;

        public Texture3D volume;

        [Min(150f)] public float clusterSpacing = 600f;

        public Vector2 parentRadius = new Vector2(190f, 330f);

        [Range(0f, 1f)] public float coverage = 0.72f;

        [Range(2, 8)] public int children = 5;

        [Range(0.1f, 0.8f)] public float fusion = 0.38f;

        [Range(0f, 1f)] public float surfaceAmount = 1f;

        [Range(0f, 180f)] public float reliefDepth = 65f;

        [Range(0f, 35f)] public float fibreDepth = 24f;

        [Min(100f)] public float reliefPeriod = 280f;

        public int seed = 149;

        /// <summary>원래 형태와 표면 베이크가 모두 준비된 경우에만 동일한 하이브리드 계약에 참여합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return foundation != null && foundation.SupportsHybridRendering && volume != null; }
        }

        /// <summary>절대 셀 배치는 유지하고 새 부피와 전용 셰이더의 표면 매개변수만 전달합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (!SupportsHybridRendering || !foundation.TryGetHybridGeometry(out geometry))
            {
                return false;
            }

            geometry.sculptVolume = volume;
            // GPU contract: amount, meso relief metres, fine relief metres, physical meso feature size metres.
            geometry.sculptNoise = new Vector4(surfaceAmount, reliefDepth, fibreDepth, reliefPeriod);
            // Binned cloudlets affect the guide only locally; this reach keeps ray skipping conservative outside their bins.
            geometry.sculptDetail.x = parentRadius.y * 2f;
            return true;
        }

        /// <summary>다른 형상이나 광학 경계로 바꾸면 시간 이력을 다시 시작합니다.</summary>
        public override int GetTemporalStateHash()
        {
            return HashCode.Combine(foundation, volume, surfaceAmount, reliefDepth, fibreDepth, reliefPeriod);
        }

        /// <summary>공통 프레임이 텍스처를 바인딩하며 프로필은 기존 셀 배치와 전용 표면 계약을 공급합니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            if (!SupportsHybridRendering)
            {
                return;
            }
            foundation.Apply(commands, shader);
            commands.SetComputeVectorParam(shader, "_HybridSculptNoise", new Vector4(surfaceAmount, reliefDepth, fibreDepth, reliefPeriod));
            commands.SetComputeVectorParam(shader, "_HybridSculptDetail", new Vector4(parentRadius.y * 2f, 0f, 0f, 0f));
        }
    }
}
