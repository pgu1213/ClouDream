using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>오프라인 80바이트 형상 계약과 보수적 경계를 명시적으로 정의합니다.</summary>
    public static class CloudOrganicPrimitiveMath
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Primitive
        {
            public Vector4 center;

            public Vector4 right;

            public Vector4 up;

            public Vector4 forward;

            // X seed, Y box rounding, Z hierarchy layer (0 guide, 1 cap, 2 meso, 3 wrinkle), W reserved.
            public Vector4 metadata;
        }

        /// <summary>도형 종류와 난수 시드를 분리하고 정규 직교 축을 기록합니다.</summary>
        public static Primitive Create(CloudGuidePrimitive guide, Quaternion orientation, int layer, float seed)
        {
            Quaternion rotation = orientation * Quaternion.Euler(guide.euler);
            Vector3 center = orientation * guide.center;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 forward = rotation * Vector3.forward;
            Primitive result = new Primitive();
            result.center = new Vector4(center.x, center.y, center.z, (int)guide.kind);
            result.right = new Vector4(right.x, right.y, right.z, guide.size.x);
            result.up = new Vector4(up.x, up.y, up.z, guide.size.y);
            result.forward = new Vector4(forward.x, forward.y, forward.z, guide.size.z);
            result.metadata = new Vector4(seed, guide.rounding, layer, 0);
            return result;
        }

        /// <summary>볼록한 타원체 캡을 동일한 명시적 계약으로 만듭니다.</summary>
        public static Primitive Cap(Vector3 center, Quaternion rotation, Vector3 radii, int layer, float seed)
        {
            CloudGuidePrimitive definition = new CloudGuidePrimitive();
            definition.kind = CloudGuidePrimitiveKind.Ellipsoid;
            definition.center = center;
            definition.euler = rotation.eulerAngles;
            definition.size = radii;
            return Create(definition, Quaternion.identity, layer, seed);
        }

        /// <summary>타원체/박스와 유한 길이 원뿔을 구분해 공간 빈과 외부 거리 하한을 안전하게 만듭니다.</summary>
        public static Bounds Bounds(Primitive primitive)
        {
            Vector3 extent;
            int kind = Mathf.RoundToInt(primitive.center.w);
            if (kind == (int)CloudGuidePrimitiveKind.RoundedCone || kind == (int)CloudGuidePrimitiveKind.CappedCone)
            {
                float radius = Mathf.Max(primitive.right.w, primitive.forward.w);
                extent = Abs(primitive.up) * primitive.up.w + Vector3.one * radius;
            }
            else
            {
                extent = Abs(primitive.right) * primitive.right.w + Abs(primitive.up) * primitive.up.w
                    + Abs(primitive.forward) * primitive.forward.w;
            }
            return new Bounds(new Vector3(primitive.center.x, primitive.center.y, primitive.center.z), extent * 2f);
        }

        /// <summary>프리미티브의 좌표계에서 GPU와 같은 거리 함수를 검증용으로 평가합니다.</summary>
        public static float Distance(Vector3 position, Primitive primitive)
        {
            Vector3 delta = position - new Vector3(primitive.center.x, primitive.center.y, primitive.center.z);
            Vector3 q = new Vector3(Vector3.Dot(delta, Xyz(primitive.right)), Vector3.Dot(delta, Xyz(primitive.up)),
                Vector3.Dot(delta, Xyz(primitive.forward)));
            Vector3 size = new Vector3(primitive.right.w, primitive.up.w, primitive.forward.w);
            int kind = Mathf.RoundToInt(primitive.center.w);
            if (kind == (int)CloudGuidePrimitiveKind.RoundedCone)
            {
                return RoundedCone(q, size.x, size.z, size.y * 2f);
            }
            if (kind == (int)CloudGuidePrimitiveKind.CappedCone)
            {
                return CappedCone(q, size.x, size.z, size.y * 2f);
            }
            if (kind == (int)CloudGuidePrimitiveKind.RoundedBox)
            {
                float rounding = Mathf.Clamp(primitive.metadata.y, 0, Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
                Vector3 d = new Vector3(Mathf.Abs(q.x), Mathf.Abs(q.y), Mathf.Abs(q.z)) - size + Vector3.one * rounding;
                return Vector3.Max(d, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(d.x, Mathf.Max(d.y, d.z)), 0) - rounding;
            }
            Vector3 scaled = new Vector3(q.x / size.x, q.y / size.y, q.z / size.z);
            return (scaled.magnitude - 1) * Mathf.Min(size.x, Mathf.Min(size.y, size.z));
        }

        /// <summary>두 구의 볼록 껍질에 대한 정확한 거리입니다. 반경차가 축 길이보다 크면 큰 구로 퇴화합니다.</summary>
        public static float RoundedCone(Vector3 p, float bottom, float top, float length)
        {
            Vector2 q = new Vector2(new Vector2(p.x, p.z).magnitude, p.y + length * 0.5f);
            if (length <= Mathf.Abs(bottom - top) + 0.00001f)
            {
                if (bottom >= top)
                {
                    return q.magnitude - bottom;
                }
                return (q - new Vector2(0, length)).magnitude - top;
            }
            float slope = (bottom - top) / length;
            float side = Mathf.Sqrt(Mathf.Max(0, 1 - slope * slope));
            float projection = Vector2.Dot(q, new Vector2(-slope, side));
            if (projection < 0)
            {
                return q.magnitude - bottom;
            }
            if (projection > side * length)
            {
                return (q - new Vector2(0, length)).magnitude - top;
            }
            return Vector2.Dot(q, new Vector2(side, slope)) - bottom;
        }

        /// <summary>회전 대칭 자오면의 옆선과 두 끝 원판까지 거리를 구해 평평하게 닫힌 원통/원뿔대를 만듭니다.</summary>
        public static float CappedCone(Vector3 p, float bottom, float top, float length)
        {
            float radial = new Vector2(p.x, p.z).magnitude;
            Vector2 q = new Vector2(radial, p.y + length * 0.5f);
            Vector2 start = new Vector2(bottom, 0);
            Vector2 segment = new Vector2(top - bottom, length);
            float t = Mathf.Clamp01(Vector2.Dot(q - start, segment) / Mathf.Max(0.00001f, segment.sqrMagnitude));
            float distance = (q - start - segment * t).magnitude;
            distance = Mathf.Min(distance, (q - new Vector2(Mathf.Clamp(radial, 0, bottom), 0)).magnitude);
            distance = Mathf.Min(distance, (q - new Vector2(Mathf.Clamp(radial, 0, top), length)).magnitude);
            if (length > 0 && q.y >= 0 && q.y <= length && radial <= Mathf.Lerp(bottom, top, q.y / length))
            {
                return -distance;
            }
            return distance;
        }

        /// <summary>거리 원식의 종류별 파라미터를 확인해 영 길이와 음수 크기를 베이크 전에 차단합니다.</summary>
        public static void Validate(CloudGuidePrimitive guide)
        {
            if (!Finite(guide.center) || !Finite(guide.euler) || !float.IsFinite(guide.rounding)
                || guide.rounding < 0 || (int)guide.kind < 0 || (int)guide.kind > 3)
            {
                throw new InvalidOperationException("Invalid primitive transform, kind or rounding.");
            }
            if ((guide.kind == CloudGuidePrimitiveKind.RoundedCone || guide.kind == CloudGuidePrimitiveKind.CappedCone)
                && Mathf.Max(guide.size.x, guide.size.z) < 25)
            {
                throw new InvalidOperationException("A cone needs a nonzero radius.");
            }
            if (!float.IsFinite(guide.size.x) || !float.IsFinite(guide.size.y) || !float.IsFinite(guide.size.z))
            {
                throw new InvalidOperationException("Non-finite primitive size.");
            }
            if (guide.size.y < 25 || guide.size.x < 0 || guide.size.z < 0)
            {
                throw new InvalidOperationException("Invalid primitive radius or segment half length.");
            }
            if ((guide.kind == CloudGuidePrimitiveKind.Ellipsoid || guide.kind == CloudGuidePrimitiveKind.RoundedBox)
                && (guide.size.x < 25 || guide.size.z < 25))
            {
                throw new InvalidOperationException("Ellipsoid and box extents must be positive.");
            }
        }

        /// <summary>GPU로 보내기 전에 위치와 회전의 모든 성분을 확인합니다.</summary>
        private static bool Finite(Vector3 value)
        {
            return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        }

        /// <summary>float4의 방향 성분만 읽습니다.</summary>
        public static Vector3 Xyz(Vector4 value)
        {
            return new Vector3(value.x, value.y, value.z);
        }

        /// <summary>회전된 축의 보수적 지지 범위를 구합니다.</summary>
        private static Vector3 Abs(Vector4 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }
    }
}
