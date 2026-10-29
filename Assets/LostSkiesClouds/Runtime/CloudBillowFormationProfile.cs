using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>대·중·소 조형 계층을 베이크하고 기존 배치 계약으로 공급하는 독립 형태입니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Hierarchical Billow Formation")]
    public sealed class CloudBillowFormationProfile : CloudFormationProfile
    {
        [Serializable]
        public struct Mass
        {
            public Vector3 center;

            public Vector3 radii;
        }

        public CloudSurfaceFormationProfile surface;

        public Mass[] primary;

        public float orientation = 155f;

        [Range(0, 24)] public int secondaryPerMass = 12;

        [Range(0, 8)] public int tertiaryPerSecondary = 5;

        public Vector2 secondaryRadius = new Vector2(280f, 520f);

        public Vector2 tertiaryRadius = new Vector2(90f, 220f);

        public float baseHeight = -1900f;

        public int seed = 3209;

        [HideInInspector] public int bakeRevision;

        [Header("Enveloped skin study")]
        public bool envelopedSkin;

        public Texture3D macroHull;

        [Range(0f, 0.22f)] public float skinDisplacement = 0.18f;

        [Range(0f, 200f)] public float baseRipple = 110f;

        [Range(0f, 200f)] public float baseSoftness = 100f;

        [HideInInspector] public float bakedStepBound;

        /// <summary>독립 부피가 준비된 형태만 공통 렌더러에 참여합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return surface != null && surface.SupportsHybridRendering; }
        }

        /// <summary>상층 배치를 유지하고 조형 필드의 거리·광학 계약만 교체합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (!SupportsHybridRendering || !surface.TryGetHybridGeometry(out geometry))
            {
                return false;
            }
            // For baked mode 2, Z is an unused shader slot and carries only a mesh-cache invalidation revision.
            geometry.sculptDetail = ArtMetadata();
            if (envelopedSkin)
            {
                geometry.sculptHull = macroHull;
            }
            return true;
        }

        /// <summary>저장된 광학 설정이 달라지면 이전 프레임을 재사용하지 않습니다.</summary>
        public override int GetTemporalStateHash()
        {
            int state = 0;
            if (surface != null)
            {
                state = surface.GetTemporalStateHash();
            }
            return HashCode.Combine(state, seed, orientation, baseHeight, secondaryPerMass, tertiaryPerSecondary, bakeRevision);
        }

        /// <summary>기존 셀 공급 경로를 사용하고 옛 표면 코팅용 거리 여유를 제거합니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            if (!SupportsHybridRendering)
            {
                return;
            }
            surface.Apply(commands, shader);
            commands.SetComputeVectorParam(shader, "_HybridSculptDetail", ArtMetadata());
        }

        /// <summary>새 피부 경로만 거리 배율·기저 높이·리비전·높이 범위를 사용합니다.</summary>
        private Vector4 ArtMetadata()
        {
            if (!envelopedSkin)
            {
                return new Vector4(0, 0, bakeRevision, 0);
            }
            float bound = 1f + Mathf.Sqrt(3f) * 128f * Mathf.Clamp(skinDisplacement, 0, 0.22f) / 8f;
            float planeBound = 1f + Mathf.Sqrt(3f) * 128f * baseRipple / (1800f * 8f);
            float safeBound = Mathf.Max(3f, Mathf.Max(bound, planeBound) + 0.15f);
            if (bakedStepBound > 0)
            {
                safeBound = Mathf.Max(1.4f, bakedStepBound);
            }
            return new Vector4(safeBound, baseHeight, bakeRevision, 6200f);
        }
    }
}
