using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>명시적 제어 도형을 같은 축·반경으로 표시하는 미리보기 메시를 만듭니다.</summary>
    public static class CloudOrganicPreviewTools
    {
        /// <summary>구체·테이퍼·평판을 각각 구성해 입력 보기에서 새로운 원시 도형을 확인할 수 있게 합니다.</summary>
        public static Mesh Build(CloudOrganicFormationProfile formation)
        {
            List<Mesh> temporary = new List<Mesh>();
            CombineInstance[] pieces = new CombineInstance[formation.guide.Length];
            Quaternion orientation = Quaternion.Euler(0, formation.volume.orientation, 0);
            for (int index = 0; index < pieces.Length; index++)
            {
                CloudGuidePrimitive guide = formation.guide[index];
                Mesh mesh;
                if (guide.kind == CloudGuidePrimitiveKind.RoundedBox)
                {
                    mesh = RoundedBox(guide.size, guide.rounding);
                }
                else
                {
                    mesh = Lathe(guide);
                }
                temporary.Add(mesh);
                pieces[index].mesh = mesh;
                pieces[index].transform = Matrix4x4.TRS(orientation * guide.center,
                    orientation * Quaternion.Euler(guide.euler), Vector3.one);
            }
            Mesh result = new Mesh();
            result.indexFormat = IndexFormat.UInt32;
            result.name = "Explicit cloud guide primitives";
            result.CombineMeshes(pieces, true, true);
            foreach (Mesh mesh in temporary)
            {
                Object.DestroyImmediate(mesh);
            }
            return result;
        }

        /// <summary>회전체 윤곽에서 평평한 원뿔 끝과 둥근 구면 끝을 구분해 구성합니다.</summary>
        private static Mesh Lathe(CloudGuidePrimitive guide)
        {
            List<Vector2> profile = new List<Vector2>();
            float bottom = guide.size.x;
            float top = guide.size.z;
            float half = guide.size.y;
            if (guide.kind == CloudGuidePrimitiveKind.Ellipsoid)
            {
                for (int ring = 0; ring <= 24; ring++)
                {
                    float angle = -Mathf.PI * 0.5f + ring / 24f * Mathf.PI;
                    profile.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                }
            }
            else if (guide.kind == CloudGuidePrimitiveKind.CappedCone)
            {
                profile.Add(new Vector2(0, -half));
                profile.Add(new Vector2(bottom, -half));
                profile.Add(new Vector2(top, half));
                profile.Add(new Vector2(0, half));
            }
            else
            {
                float span = half * 2;
                if (span <= Mathf.Abs(bottom - top) + 0.00001f)
                {
                    float center = -half;
                    float radius = bottom;
                    if (top > bottom)
                    {
                        center = half;
                        radius = top;
                    }
                    for (int ring = 0; ring <= 24; ring++)
                    {
                        float angle = -Mathf.PI * 0.5f + ring / 24f * Mathf.PI;
                        profile.Add(new Vector2(Mathf.Cos(angle) * radius, center + Mathf.Sin(angle) * radius));
                    }
                }
                else
                {
                    float tangent = Mathf.Asin((bottom - top) / span);
                    for (int ring = 0; ring <= 12; ring++)
                    {
                        float angle = Mathf.Lerp(-Mathf.PI * 0.5f, tangent, ring / 12f);
                        profile.Add(new Vector2(Mathf.Cos(angle) * bottom, -half + Mathf.Sin(angle) * bottom));
                    }
                    for (int ring = 0; ring <= 12; ring++)
                    {
                        float angle = Mathf.Lerp(tangent, Mathf.PI * 0.5f, ring / 12f);
                        profile.Add(new Vector2(Mathf.Cos(angle) * top, half + Mathf.Sin(angle) * top));
                    }
                }
            }
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            const int slices = 32;
            for (int ring = 0; ring < profile.Count; ring++)
            {
                for (int slice = 0; slice <= slices; slice++)
                {
                    float angle = slice / (float)slices * Mathf.PI * 2;
                    Vector3 point = new Vector3(Mathf.Cos(angle) * profile[ring].x, profile[ring].y,
                        Mathf.Sin(angle) * profile[ring].x);
                    if (guide.kind == CloudGuidePrimitiveKind.Ellipsoid)
                    {
                        point = Vector3.Scale(point, guide.size);
                    }
                    vertices.Add(point);
                    if (ring > 0 && slice > 0)
                    {
                        int a = ring * (slices + 1) + slice;
                        int b = a - slices - 1;
                        triangles.Add(a - 1);
                        triangles.Add(a);
                        triangles.Add(b);
                        triangles.Add(a - 1);
                        triangles.Add(b);
                        triangles.Add(b - 1);
                    }
                }
            }
            return MeshFrom(vertices, triangles);
        }

        /// <summary>둥근 슬래브의 실제 지지 치수를 보존해 단순 상자 대체 표시를 피합니다.</summary>
        private static Mesh RoundedBox(Vector3 half, float rounding)
        {
            rounding = Mathf.Clamp(rounding, 0, Mathf.Min(half.x, Mathf.Min(half.y, half.z)));
            Vector3 inner = half - Vector3.one * rounding;
            Vector3[] normals = new Vector3[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            const int steps = 10;
            foreach (Vector3 normal in normals)
            {
                Vector3 tangent = Vector3.Cross(normal, Vector3.up);
                if (tangent.sqrMagnitude < 0.01f)
                {
                    tangent = Vector3.Cross(normal, Vector3.forward);
                }
                tangent.Normalize();
                Vector3 bitangent = Vector3.Cross(normal, tangent);
                int start = vertices.Count;
                for (int y = 0; y <= steps; y++)
                {
                    for (int x = 0; x <= steps; x++)
                    {
                        Vector3 q = Vector3.Scale(normal + tangent * (x / (float)steps * 2 - 1)
                            + bitangent * (y / (float)steps * 2 - 1), half);
                        Vector3 closest = new Vector3(Mathf.Clamp(q.x, -inner.x, inner.x), Mathf.Clamp(q.y, -inner.y, inner.y),
                            Mathf.Clamp(q.z, -inner.z, inner.z));
                        vertices.Add(closest + (q - closest).normalized * rounding);
                        if (x > 0 && y > 0)
                        {
                            int a = start + y * (steps + 1) + x;
                            triangles.Add(a - steps - 2);
                            triangles.Add(a);
                            triangles.Add(a - 1);
                            triangles.Add(a - steps - 2);
                            triangles.Add(a - steps - 1);
                            triangles.Add(a);
                        }
                    }
                }
            }
            return MeshFrom(vertices, triangles);
        }

        /// <summary>정점 목록으로 임시 메시를 만들고 법선과 경계를 갱신합니다.</summary>
        private static Mesh MeshFrom(List<Vector3> vertices, List<int> triangles)
        {
            Mesh mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
