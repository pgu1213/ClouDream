using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>입력 메시를 공간 안내자로 삼아 외부까지 성장한 구름의 오프라인 거리장을 공급합니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Mesh Guided Formation")]
    public sealed class CloudMeshGuidedFormationProfile : CloudFormationProfile
    {
        public CloudSkyProfile placement;

        // 메시 좌표는 셀 중심 기준 미터입니다. 베이크와 렌더러가 같은 정규화 도메인을 사용합니다.
        public Mesh guideMesh;

        public Texture3D volume;

        public Vector2 radii = new Vector2(3700f, 4200f);

        [Min(100f)] public float largeSpacing = 1000f;

        [Min(80f)] public float mediumSpacing = 380f;

        [Min(40f)] public float smallSpacing = 150f;

        [Range(0f, 1f)] public float exteriorGrowth = 0.36f;

        public Vector3 levelCoverage = new Vector3(0.82f, 0.44f, 0.25f);

        public Vector3 levelRadius = new Vector3(0.82f, 0.76f, 0.70f);

        [Range(0.1f, 0.8f)] public float fusion = 0.42f;

        public int seed = 731;

        /// <summary>실제 메시에서 생성한 필드가 준비된 프로필만 하이브리드 경로에 참여합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return placement != null && volume != null; }
        }

        /// <summary>원래 셀 배치·난수를 보존하고 해당 셀 내부의 형태 필드만 교체합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (!SupportsHybridRendering || !placement.TryGetHybridGeometry(out geometry))
            {
                return false;
            }

            float radius = Mathf.Min(radii.x, geometry.placement.x * 0.37f);
            geometry.shape.x = radius;
            geometry.shape.y = radius;
            geometry.bounds.z = radii.y;
            geometry.bounds.w = radii.y;
            geometry.sculpt = new Vector4(2f, 1f, 1f, 0.12f);
            geometry.sculptDetail = new Vector4(1f, 0f, 0f, 0f);
            geometry.sculptNoise = Vector4.zero;
            geometry.sculptVolume = volume;
            return true;
        }

        /// <summary>다른 베이크 결과로 전환할 때 이전 메시나 시간 이력을 재사용하지 않게 합니다.</summary>
        public override int GetTemporalStateHash()
        {
            return HashCode.Combine(volume, guideMesh, radii, seed);
        }

        /// <summary>공통 프레임에서 텍스처를 연결하고 여기서는 형상의 수치 계약을 공급합니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            CloudHybridGeometry geometry;
            if (!TryGetHybridGeometry(out geometry))
            {
                return;
            }

            commands.SetComputeVectorParam(shader, "_SkyPlacement", geometry.placement);
            commands.SetComputeVectorParam(shader, "_SkyAltitude", geometry.bounds);
            commands.SetComputeVectorParam(shader, "_SkyShape", geometry.shape);
            commands.SetComputeVectorParam(shader, "_HybridSculpt", geometry.sculpt);
            commands.SetComputeVectorParam(shader, "_HybridSculptDetail", geometry.sculptDetail);
            commands.SetComputeVectorParam(shader, "_HybridSculptNoise", geometry.sculptNoise);
        }
    }
}
