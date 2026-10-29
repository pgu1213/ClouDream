using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies
{
    /// <summary>큰 형태 위에 두 크기의 구름 덩어리를 입체적으로 합성한 조형 필드입니다.</summary>
    [CreateAssetMenu(menuName = "ClouDream/Clouds/Puff Coated Formation")]
    public sealed class CloudPuffFormationProfile : CloudFormationProfile
    {
        public CloudSculptedFormationProfile scaffold;

        public Texture3D volume;

        [Min(100f)] public float coarseSpacing = 390f;

        [Min(50f)] public float fineSpacing = 170f;

        [Range(0.4f, 1.2f)] public float puffRadius = 0.73f;

        /// <summary>필드 생성 전에도 같은 큰 골격을 표시하고 생성 후에는 공유 3D 필드를 사용합니다.</summary>
        public override bool SupportsHybridRendering
        {
            get { return scaffold != null && scaffold.SupportsHybridRendering; }
        }

        /// <summary>큰 형태·배치 계약을 재사용하고 표면/볼륨이 같은 코팅 필드를 읽도록 연결합니다.</summary>
        public override bool TryGetHybridGeometry(out CloudHybridGeometry geometry)
        {
            geometry = default;
            if (scaffold == null || !scaffold.TryGetHybridGeometry(out geometry))
            {
                return false;
            }
            geometry.sculpt.x = 3f;
            if (volume != null)
            {
                geometry.sculpt.x = 2f;
                geometry.sculptVolume = volume;
            }
            return true;
        }

        /// <summary>공유 형상 식을 지원하는 GPU 바인딩 구현입니다.</summary>
        public override void Apply(CommandBuffer commands, ComputeShader shader)
        {
            scaffold.Apply(commands, shader);
            CloudHybridGeometry geometry;
            TryGetHybridGeometry(out geometry);
            commands.SetComputeVectorParam(shader, "_HybridSculpt", geometry.sculpt);
            // 텍스처는 커널을 아는 공통 프레임 바인딩이 연결합니다.
        }
    }
}
