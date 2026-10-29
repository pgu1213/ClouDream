using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>기존 절대 셀 배치를 유지하며 넓은 밑단과 연결된 봉우리·중간 굴곡을 만드는 연구용 형태입니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Sculpted Painterly Formation")]
    public sealed class CloudSculptedFormationProfile : CloudFormationProfile
    {
        public CloudSkyProfile placement;

        [Range(1800f, 4300f)] public float horizontalRadius = 4100f;

        [Range(1800f, 4600f)] public float verticalRadius = 3400f;

        [Range(0.7f, 1.3f)] public float shoulderWidth = 1.05f;

        [Range(0.7f, 1.3f)] public float topGrowth = 1f;

        [Range(0.06f, 0.4f)] public float fusion = 0.20f;

        [Range(0.5f, 1.4f)] public float mesoAmount = 1f;

        [Range(0f, 1f)] public float asymmetry = 0.65f;

        [Range(0f, 1f)] public float baseFlattening = 0.65f;

        [Range(-180f, 180f)] public float orientation = -25f;

        [Range(0f, 0.8f)] public float billowRelief = 0.32f;

        [Range(0f, 0.3f)] public float tissueRelief = 0.07f;

        [Min(1000f)] public float billowPeriod = 2400f;

        [Min(500f)] public float tissuePeriod = 1100f;

        /// <summary>GPU 메시와 국소 볼륨이 같은 필드를 평가할 수 있는 형태입니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return placement != null; }
        }

        /// <summary>배치/시드는 기존 프로필에서 받고, 조형 매개변수만 별도 GPU 벡터로 전달합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (placement == null || !placement.TryGetHybridGeometry(out geometry))
            {
                return false;
            }
            float height = Mathf.Clamp(verticalRadius, 1800f, 4600f);
            geometry.bounds.z = height;
            geometry.bounds.w = height;
            float radius = Mathf.Min(Mathf.Clamp(horizontalRadius, 1800f, 4300f), geometry.placement.x * 0.37f);
            geometry.shape.x = radius;
            geometry.shape.y = radius;
            geometry.sculpt = new Vector4(1f, Mathf.Clamp(shoulderWidth, 0.7f, 1.3f),
                Mathf.Clamp(topGrowth, 0.7f, 1.3f), Mathf.Clamp(fusion, 0.06f, 0.4f));
            geometry.sculptDetail = new Vector4(Mathf.Clamp(mesoAmount, 0.5f, 1.4f),
                Mathf.Clamp01(asymmetry), Mathf.Clamp01(baseFlattening), orientation * Mathf.Deg2Rad);
            geometry.sculptNoise = new Vector4(Mathf.Clamp(billowRelief, 0f, 0.8f),
                Mathf.Clamp(tissueRelief, 0f, 0.3f), Mathf.Max(1000f, billowPeriod), Mathf.Max(500f, tissuePeriod));
            return true;
        }

        /// <summary>동일한 원본 배치와 조형 입력이 실제 생성 캐시의 무효화 기준입니다.</summary>
        public override int GetTemporalStateHash()
        {
            CloudHybridGeometry geometry;
            if (!TryGetHybridGeometry(out geometry))
            {
                return 0;
            }
            return geometry.GetShapeHash();
        }

        /// <summary>공통 GPU 형태 계약의 구현이며 별도 CPU 메시나 빌보드를 생성하지 않습니다.</summary>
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
