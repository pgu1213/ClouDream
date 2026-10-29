using System.Collections.Generic;
using UnityEngine;

namespace ClouDream.LostSkies
{
    /// <summary>구름 생성식을 복제하지 않고 두 표현의 동일한 절대 셀 경계를 준비합니다.</summary>
    internal sealed class CloudCellView
    {
        private readonly CloudResidencyPrediction prediction = new CloudResidencyPrediction();

        private readonly Plane[] planes = new Plane[6];

        private readonly NearestFirst order = new NearestFirst();

        private Matrix4x4 viewProjection;

        private float pixelWidth, pixelHeight, nearPlane;

        public readonly List<CloudHybridMeshCache.Candidate> candidates = new List<CloudHybridMeshCache.Candidate>();

        /// <summary>같은 높이·수평 배치와 예측 영역에서 표시 후보를 고릅니다.</summary>
        public void Update(CloudHybridFrame frame, CloudHybridQualityProfile quality, Camera camera)
        {
            candidates.Clear();
            prediction.Update(frame.cameraPosition, camera.transform.forward);
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            // 수백 셀의 8개 꼭짓점마다 Camera native 호출을 반복하지 않습니다.
            viewProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
            pixelWidth = camera.pixelWidth;
            pixelHeight = camera.pixelHeight;
            nearPlane = camera.nearClipPlane;
            CollectKind(0, 8192f, frame.ocean.bounds.x, frame.ocean.bounds.x + frame.ocean.bounds.y * 0.48f
                + frame.style.shape.y + Mathf.Max(3200f, frame.style.shape.x * 0.22f) * 0.54f
                + frame.style.shape.z + frame.style.detail.y + 800f, frame, quality, camera, planes);
            CollectKind(1, frame.sky.placement.x, frame.sky.bounds.x - frame.sky.bounds.w - 600f,
                frame.sky.bounds.y + frame.sky.bounds.w + 600f, frame, quality, camera, planes);
            CollectKind(2, 14000f, 3200f, 11600f, frame, quality, camera, planes);
            candidates.Sort(order);
        }

        /// <summary>보수적 AABB와 비대칭 준비 범위를 만들고 실제 시야만 표시합니다.</summary>
        private void CollectKind(int kind, float spacing, float bottom, float top,
            CloudHybridFrame frame, CloudHybridQualityProfile quality, Camera camera, Plane[] planes)
        {
            float residencyDistance = quality.viewDistance + 16000f;
            int radius = Mathf.CeilToInt(residencyDistance / spacing);
            int centerX = Mathf.FloorToInt(frame.cameraPosition.x / spacing);
            int centerZ = Mathf.FloorToInt(frame.cameraPosition.z / spacing);
            for (int z = centerZ - radius; z <= centerZ + radius; z++)
            {
                for (int x = centerX - radius; x <= centerX + radius; x++)
                {
                    // 독립 연구 씬만 한 상층 셀을 준비합니다. 기본 운해와 상층 분포 식은 보존합니다.
                    if (quality.singleCloudStudy && (kind != 1 || x != quality.studyCell.x || z != quality.studyCell.y))
                    {
                        continue;
                    }

                    Bounds bounds = new Bounds(new Vector3((x + 0.5f) * spacing,
                        (bottom + top) * 0.5f, (z + 0.5f) * spacing), new Vector3(spacing, top - bottom, spacing));
                    float distance = Vector3.Distance(frame.cameraPosition, bounds.ClosestPoint(frame.cameraPosition));
                    Bounds sceneBounds = bounds;
                    sceneBounds.center -= frame.origin;
                    float margin = prediction.Margin(frame.cameraPosition, bounds.ClosestPoint(frame.cameraPosition), quality);
                    if (distance > quality.viewDistance + margin)
                    {
                        continue;
                    }

                    CloudHybridMeshCache.Candidate candidate = new CloudHybridMeshCache.Candidate();
                    candidate.key = new Vector3Int(x, z, kind);
                    candidate.bounds = bounds;
                    candidate.distance = distance;
                    candidate.grid = quality.GridForDistance(distance);
                    candidate.visible = distance <= quality.viewDistance
                        && GeometryUtility.TestPlanesAABB(planes, sceneBounds);
                    candidate.projectedPixels = ProjectedPixels(bounds, frame.origin);
                    candidates.Add(candidate);
                }
            }
        }

        /// <summary>AABB의 보수적 투영 면적입니다. 가려짐을 포함한 실제 점유 픽셀 수라고 취급하지 않습니다.</summary>
        public float ProjectedPixels(Bounds bounds, Vector3 origin)
        {
            Vector3 minimum = bounds.min - origin;
            Vector3 size = bounds.size;
            Vector2 low = Vector2.one;
            Vector2 high = Vector2.zero;
            int inFront = 0;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 position = minimum;
                if ((corner & 1) != 0)
                {
                    position.x += size.x;
                }
                if ((corner & 2) != 0)
                {
                    position.y += size.y;
                }
                if ((corner & 4) != 0)
                {
                    position.z += size.z;
                }
                Vector4 clip = viewProjection * new Vector4(position.x, position.y, position.z, 1f);
                if (clip.w <= nearPlane)
                {
                    continue;
                }
                Vector2 point = new Vector2(clip.x / clip.w * 0.5f + 0.5f, clip.y / clip.w * 0.5f + 0.5f);
                inFront++;
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
            if (inFront == 0)
            {
                return 0f;
            }
            if (inFront < 8)
            {
                return pixelWidth * pixelHeight;
            }
            float width = Mathf.Max(0f, Mathf.Min(1f, high.x) - Mathf.Max(0f, low.x));
            float height = Mathf.Max(0f, Mathf.Min(1f, high.y) - Mathf.Max(0f, low.y));
            return width * height * pixelWidth * pixelHeight;
        }

        /// <summary>가까운 표시 셀부터 생성합니다.</summary>
        private sealed class NearestFirst : IComparer<CloudHybridMeshCache.Candidate>
        {
            /// <summary>동일 거리에서도 셀 ID로 결정적인 순서를 유지합니다.</summary>
            public int Compare(CloudHybridMeshCache.Candidate first, CloudHybridMeshCache.Candidate second)
            {
                int order = first.distance.CompareTo(second.distance);
                if (order == 0)
                {
                    order = first.key.z.CompareTo(second.key.z);
                }

                if (order == 0)
                {
                    order = first.key.x.CompareTo(second.key.x);
                }

                if (order == 0)
                {
                    order = first.key.y.CompareTo(second.key.y);
                }

                return order;
            }
        }

    }
}
