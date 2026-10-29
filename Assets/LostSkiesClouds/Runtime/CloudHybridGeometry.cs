using System;
using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>공유 HLSL 생성기에 전달하는 형태 종류입니다. GPU 정수 값과 동일합니다.</summary>
    public enum CloudHybridGeometryKind
    {
        Ocean = 0,
        Sky = 1,
        Ribbon = 2,
        Style = 3
    }

    /// <summary>프로필이 제공하는 보정된 불변 형태 입력입니다. 날씨·바람·색은 포함하지 않습니다.</summary>
    [Serializable]
    public struct CloudHybridGeometry
    {
        public CloudHybridGeometryKind kind;

        public Vector4 placement;

        public Vector4 bounds;

        public Vector4 shape;

        public Vector4 detail;

        public Vector4 lighting;

        public Vector4 edge;

        // 선택적인 조형 계약입니다. 0이면 기존 Concept 형태와 GPU 경로를 그대로 사용합니다.
        public Vector4 sculpt;

        public Vector4 sculptDetail;

        public Vector4 sculptNoise;

        // 선택적인 오프라인 조형 필드입니다. 정규화된 미터 스칼라를 저장하며 카메라나 팔레트를 포함하지 않습니다.
        public Texture3D sculptVolume;

        // Optional child-free hull for art lighting; not consumed by shared geometry generation.
        public Texture3D sculptHull;

        /// <summary>실제 메시 생성에 쓰는 큰 형태 입력만 캐시 키에 포함합니다.</summary>
        public int GetShapeHash()
        {
            return HashCode.Combine(kind, placement, bounds, shape, detail, edge,
                HashCode.Combine(sculpt, sculptDetail, sculptNoise));
        }
    }
}
