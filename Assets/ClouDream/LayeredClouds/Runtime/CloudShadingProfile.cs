using UnityEngine;

namespace ClouDream.LayeredClouds
{
    [CreateAssetMenu(menuName = "ClouDream/Cloud Shading Profile")]
    public sealed class CloudShadingProfile : ScriptableObject
    {
        [Range(0, 2), Tooltip("원본 노멀의 비중")] public float rawNormal = .15f;
        [Range(0, 2), Tooltip("뭉치 노멀의 비중")] public float puffNormal = 1.35f;
        [Range(0, 2), Tooltip("덩어리 노멀의 비중")] public float massNormal = .50f;
        [Range(0, 2), Tooltip("위쪽 방향의 비중")] public float upNormal = .50f;
        [Range(0, 1), Tooltip("빛이 옆면을 감싸는 정도")] public float wrap = .55f;
        [Range(0, 1), Tooltip("빛과 그늘을 가르는 문턱")] public float threshold = .38f;
        [Range(0, 1), Tooltip("뭉치마다 달라지는 문턱의 폭")] public float puffJitter = .16f;
        [Range(0, 1), Tooltip("빛과 그늘 경계의 부드러운 폭")] public float borderSoft = .045f;
        [Range(0, 1), Tooltip("움푹한 곳에서 줄어드는 하늘빛")] public float skyOcclusion = .42f;
        [Range(0, 1), Tooltip("뭉치 사이 틈의 강도")] public float puffGap = .20f;
        [Range(0, 1), Tooltip("드리운 그림자의 강도")] public float castShadow = .86f;
        [Range(0, 1), Tooltip("드리운 그림자 경계의 폭")] public float shadowSoft = .16f;
        [Range(0, 1), Tooltip("햇빛 면의 최소 팔레트 위치")] public float litLow = .58f;
        [Range(0, 1), Tooltip("햇빛 면의 최대 팔레트 위치")] public float litHigh = .97f;
        [Range(0, 1), Tooltip("깊은 그늘의 팔레트 위치")] public float shadeLow = .05f;
        [Range(0, 1), Tooltip("열린 그늘의 팔레트 위치")] public float shadeHigh = .36f;
        [Range(0, 1), Tooltip("그늘을 두 단계로 나누는 정도")] public float shadeTwoTone = .5f;
        [Range(0, 1), Tooltip("해 쪽 그늘을 밝히는 정도")] public float fillTowardsSun = .10f;
        [Range(0, 1), Tooltip("역광에서 윤곽을 밝히는 정도")] public float rimTowardsSun = .30f;
        [Range(.1f, 10), Tooltip("붓자국의 빈도")] public float brushFrequency = 1.7f;
        [Range(0, 1), Tooltip("굵은 붓자국의 강도")] public float brushCoarse = .30f;
        [Range(0, 1), Tooltip("가는 붓자국의 강도")] public float brushFine = .16f;
        [Range(0, 1), Tooltip("그늘에 적용하는 붓자국의 비중")] public float brushOnShadow = .9f;
        [Range(0, 1), Tooltip("빛 쪽 윤곽의 폭")] public float edgeLit = .035f;
        [Range(0, 1), Tooltip("그늘 쪽 윤곽의 폭")] public float edgeShade = .20f;
        [Range(0, 1), Tooltip("아래쪽 윤곽이 사라지는 폭")] public float edgeFoot = .55f;
        [Range(0, 2000), Tooltip("거리 효과가 시작되는 지점")] public float distanceStart = 60;
        [Range(0, 2000), Tooltip("거리 효과가 최대가 되는 지점")] public float distanceEnd = 260;
        [Range(1, 4000), Tooltip("안개가 짙어지는 거리")] public float fogDistance = 700;
        [Range(0, 1), Tooltip("안개가 하늘색을 섞는 정도")] public float fogAmount = .80f;

        internal void Bind(MaterialPropertyBlock p)
        {
            p.SetVector("_StyleNormals", new Vector4(rawNormal, puffNormal, massNormal, upNormal));
            p.SetVector("_StyleEdge", new Vector4(wrap, threshold, puffJitter, borderSoft));
            p.SetVector("_StyleHide", new Vector4(skyOcclusion, puffGap, castShadow, shadowSoft));
            p.SetVector("_StyleLit", new Vector4(litLow, litHigh, shadeTwoTone, 0));
            p.SetVector("_StyleShade", new Vector4(shadeLow, shadeHigh, fillTowardsSun, rimTowardsSun));
            p.SetVector("_StyleBrush", new Vector4(brushFrequency, brushCoarse, brushFine, brushOnShadow));
            p.SetVector("_StyleOutline", new Vector4(edgeLit, edgeShade, edgeFoot, 0));
            p.SetVector("_StyleDistance", new Vector4(distanceStart, distanceEnd, fogDistance, fogAmount));
        }
    }
}
