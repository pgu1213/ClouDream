using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>메시를 배치 안내로만 사용하고 가변 크기 구름 입자들로 전체 부피를 다시 구성합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Cloudlet Reconstruction")]
    public sealed class CloudParticleFormationProfile : CloudFormationProfile
    {
        public CloudSurfaceFormationProfile surface;

        [Min(200f)] public float spacing = 700f;

        [Range(0.01f, 1f)] public float density = 0.85f;

        public Vector2 radiusRange = new Vector2(420f, 860f);

        [Range(0f, 300f)] public float exteriorBand = 80f;

        [Range(0, 8)] public int children = 4;

        public int seed = 2290;

        /// <summary>독립 재구성 부피가 준비된 경우 공통 렌더러에 참여합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return surface != null && surface.SupportsHybridRendering; }
        }

        /// <summary>기존 셀 배치는 유지하고 재구성한 부피의 보수적 거리 계약을 전달합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (!SupportsHybridRendering || !surface.TryGetHybridGeometry(out geometry))
            {
                return false;
            }
            // Particle fields include their own conservative positive-distance bound; only optical skin displacement needs a guard.
            geometry.sculptDetail.x = 0f;
            return true;
        }

        /// <summary>입자 분포나 부피 변경이 이전 이력과 혼합되지 않도록 합니다.</summary>
        public override int GetTemporalStateHash()
        {
            int surfaceState = 0;
            if (surface != null)
            {
                surfaceState = surface.GetTemporalStateHash();
            }
            return HashCode.Combine(surfaceState, density, spacing, radiusRange, seed, children, exteriorBand);
        }

        /// <summary>형태/환경의 공통 계약을 유지하고 표면 코팅 전용 거리 여유는 제거합니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            if (!SupportsHybridRendering)
            {
                return;
            }
            surface.Apply(commands, shader);
            commands.SetComputeVectorParam(shader, "_HybridSculptDetail", Vector4.zero);
        }
    }
}
