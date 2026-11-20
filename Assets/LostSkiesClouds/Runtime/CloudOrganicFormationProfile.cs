using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    public enum CloudGuidePrimitiveKind
    {
        Ellipsoid,
        RoundedCone,
        CappedCone,
        RoundedBox
    }

    [Serializable]
    public struct CloudGuidePrimitive
    {
        public CloudGuidePrimitiveKind kind;

        public Vector3 center;

        public Vector3 euler;

        // Ellipsoid/box: radii/outer half extents. Cones: bottom radius, half segment length, top radius; axis is local Y.
        public Vector3 size;

        public float rounding;
    }

    /// <summary>명시적 원시 도형과 다층 볼록 외피를 베이크하며 기존 텍스처 렌더 계약을 재사용합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Organic Primitive Formation")]
    public sealed class CloudOrganicFormationProfile : CloudFormationProfile
    {
        public CloudBillowFormationProfile volume;

        public CloudGuidePrimitive[] guide;

        [Range(450f, 1100f)] public float capSpacing = 700f;

        public Vector2 mesoRadius = new Vector2(210f, 340f);

        public Vector2 wrinkleRadius = new Vector2(105f, 160f);

        public Vector2 wrinkleHeight = new Vector2(24f, 46f);

        [Range(0, 3)] public int mesoPerCap = 2;

        [Range(0, 32)] public int wrinklesPerCap = 24;

        /// <summary>독립 피부 필드가 완성된 경우에만 기존 하이브리드 렌더러에 참여합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return volume != null && volume.SupportsHybridRendering; }
        }

        /// <summary>원시 도형은 사전 베이크에만 쓰고 런타임에는 동일한 RHalf 필드를 공급합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (!SupportsHybridRendering)
            {
                return false;
            }
            return volume.TryGetHybridGeometry(out geometry);
        }

        /// <summary>베이크 리비전과 실제 부피가 바뀔 때 기존 시간 이력을 무효화합니다.</summary>
        public override int GetTemporalStateHash()
        {
            if (volume == null)
            {
                return 0;
            }
            return volume.GetTemporalStateHash();
        }

        /// <summary>기존 배치·환경 공급 경로를 유지하고 베이크된 형태 설정만 전달합니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            if (SupportsHybridRendering)
            {
                volume.Apply(commands, shader);
            }
        }
    }
}
