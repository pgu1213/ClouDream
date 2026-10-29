using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ClouDream.LostSkies.Editor
{
    /// <summary>단순한 폐곡면 예제와 GPU 거리 조회용 스택 없는 BVH를 생성합니다.</summary>
    public static class CloudMeshGuideGeometry
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Triangle
        {
            public Vector3 a;
            public Vector3 b;
            public Vector3 c;
        }

        // HLSL GuideNode와 같은 48바이트 계약입니다. escape는 다음 형제 또는 배열 끝입니다.
        [StructLayout(LayoutKind.Sequential)]
        public struct Node
        {
            public Vector3 minimum;
            public int first;
            public Vector3 maximum;
            public int count;
            public int escape;
            public Vector3 padding;
        }

        /// <summary>람다 없이 중심 좌표로 삼각형을 정렬해 작은 BVH 잎을 만듭니다.</summary>
        private sealed class TriangleComparer : IComparer<Triangle>
        {
            public int axis;

            /// <summary>선택 축의 중심을 비교합니다.</summary>
            public int Compare(Triangle first, Triangle second)
            {
                float a = first.a[axis] + first.b[axis] + first.c[axis];
                float b = second.a[axis] + second.b[axis] + second.c[axis];
                return a.CompareTo(b);
            }
        }

        /// <summary>각 메시 모서리가 두 면에 속하는지 검사하고 GPU 삼각형 배열을 준비합니다.</summary>
        public static void BuildBvh(Mesh mesh, out Triangle[] triangles, out Node[] nodes)
        {
            Vector3[] vertices = mesh.vertices;
            int[] indices = mesh.triangles;
            Dictionary<ulong, int> edges = new Dictionary<ulong, int>();
            triangles = new Triangle[indices.Length / 3];
            for (int i = 0; i < indices.Length; i += 3)
            {
                Triangle triangle = new Triangle();
                triangle.a = vertices[indices[i]];
                triangle.b = vertices[indices[i + 1]];
                triangle.c = vertices[indices[i + 2]];
                if (Vector3.Cross(triangle.b - triangle.a, triangle.c - triangle.a).sqrMagnitude < 0.001f)
                {
                    throw new InvalidOperationException("The guide contains a degenerate triangle.");
                }
                triangles[i / 3] = triangle;
                CountEdge(edges, indices[i], indices[i + 1]);
                CountEdge(edges, indices[i + 1], indices[i + 2]);
                CountEdge(edges, indices[i + 2], indices[i]);
            }
            foreach (KeyValuePair<ulong, int> edge in edges)
            {
                if (edge.Value != 2)
                {
                    throw new InvalidOperationException("Use a welded, closed guide mesh; boundary or non-manifold edge found.");
                }
            }
            List<Node> output = new List<Node>();
            BuildNode(triangles, 0, triangles.Length, output);
            nodes = output.ToArray();
        }

        /// <summary>공유 모서리의 사용 수를 기록합니다.</summary>
        private static void CountEdge(Dictionary<ulong, int> edges, int a, int b)
        {
            ulong key = EdgeKey(a, b);
            int count;
            edges.TryGetValue(key, out count);
            edges[key] = count + 1;
        }

        /// <summary>방향과 관계없이 같은 두 정점을 같은 키로 표현합니다.</summary>
        private static ulong EdgeKey(int a, int b)
        {
            uint low = (uint)Math.Min(a, b);
            uint high = (uint)Math.Max(a, b);
            return ((ulong)low << 32) | high;
        }

        /// <summary>깊이 우선 BVH의 하위 트리를 만든 뒤 탈출 인덱스를 확정합니다.</summary>
        private static void BuildNode(Triangle[] triangles, int first, int count, List<Node> nodes)
        {
            Node node = new Node();
            node.minimum = Vector3.one * float.MaxValue;
            node.maximum = Vector3.one * float.MinValue;
            for (int i = first; i < first + count; i++)
            {
                Triangle triangle = triangles[i];
                node.minimum = Vector3.Min(node.minimum, Vector3.Min(triangle.a, Vector3.Min(triangle.b, triangle.c)));
                node.maximum = Vector3.Max(node.maximum, Vector3.Max(triangle.a, Vector3.Max(triangle.b, triangle.c)));
            }
            int index = nodes.Count;
            nodes.Add(node);
            if (count <= 6)
            {
                node.first = first;
                node.count = count;
            }
            else
            {
                Vector3 size = node.maximum - node.minimum;
                TriangleComparer comparer = new TriangleComparer();
                comparer.axis = 0;
                if (size.y > size.x)
                {
                    comparer.axis = 1;
                }
                if (size.z > size[comparer.axis])
                {
                    comparer.axis = 2;
                }
                Array.Sort(triangles, first, count, comparer);
                int half = count / 2;
                BuildNode(triangles, first, half, nodes);
                BuildNode(triangles, first + half, count - half, nodes);
            }
            node.escape = nodes.Count;
            nodes[index] = node;
        }

        /// <summary>구 하나·연결된 두 덩어리·비대칭 기둥의 저해상도 폐곡면을 같은 알고리즘으로 생성합니다.</summary>
        public static Mesh CreateExample(int example, Vector2 radii)
        {
            const int cells = 14;
            const int side = cells + 1;
            Vector3[] positions = new Vector3[side * side * side];
            float[] values = new float[positions.Length];
            for (int z = 0; z < side; z++)
            {
                for (int y = 0; y < side; y++)
                {
                    for (int x = 0; x < side; x++)
                    {
                        int index = x + side * (y + side * z);
                        Vector3 p = Vector3.one * -1.12f + new Vector3(x, y, z) * (2.4f / cells);
                        positions[index] = p;
                        values[index] = ExampleField(p, example);
                    }
                }
            }
            List<Vector3> vertices = new List<Vector3>();
            List<int> indices = new List<int>();
            Dictionary<ulong, int> cache = new Dictionary<ulong, int>();
            int[,] tetrahedra = { { 0, 1, 2, 6 }, { 0, 2, 3, 6 }, { 0, 3, 7, 6 },
                { 0, 7, 4, 6 }, { 0, 4, 5, 6 }, { 0, 5, 1, 6 } };
            int[] corners = new int[8];
            for (int z = 0; z < cells; z++)
            {
                for (int y = 0; y < cells; y++)
                {
                    for (int x = 0; x < cells; x++)
                    {
                        int a = x + side * (y + side * z);
                        corners[0] = a;
                        corners[1] = a + 1;
                        corners[2] = a + side + 1;
                        corners[3] = a + side;
                        corners[4] = a + side * side;
                        corners[5] = corners[4] + 1;
                        corners[6] = corners[4] + side + 1;
                        corners[7] = corners[4] + side;
                        for (int t = 0; t < 6; t++)
                        {
                            Polygonise(corners, tetrahedra, t, positions, values, cache, vertices, indices, example);
                        }
                    }
                }
            }
            Quaternion rotation = Quaternion.Euler(0f, 155f, 0f);
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 p = vertices[i];
                vertices[i] = rotation * Vector3.Scale(p, new Vector3(radii.x, radii.y, radii.x));
            }
            Mesh mesh = new Mesh();
            mesh.name = "Closed low-poly cloud guide " + example;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>공유 모서리 정점을 한 번만 생성해 구멍 없는 사면체 등치면을 출력합니다.</summary>
        private static void Polygonise(int[] corners, int[,] tetrahedra, int t, Vector3[] positions,
            float[] values, Dictionary<ulong, int> cache, List<Vector3> vertices, List<int> indices, int example)
        {
            List<int> inside = new List<int>(4);
            List<int> outside = new List<int>(4);
            for (int i = 0; i < 4; i++)
            {
                int id = corners[tetrahedra[t, i]];
                if (values[id] < 0f)
                {
                    inside.Add(id);
                }
                else
                {
                    outside.Add(id);
                }
            }
            if (inside.Count == 0 || inside.Count == 4)
            {
                return;
            }
            if (inside.Count == 1 || inside.Count == 3)
            {
                List<int> single = inside;
                List<int> other = outside;
                if (inside.Count == 3)
                {
                    single = outside;
                    other = inside;
                }
                int a = Crossing(single[0], other[0], positions, values, cache, vertices);
                int b = Crossing(single[0], other[1], positions, values, cache, vertices);
                int c = Crossing(single[0], other[2], positions, values, cache, vertices);
                AddTriangle(a, b, c, vertices, indices, example);
                return;
            }
            int ac = Crossing(inside[0], outside[0], positions, values, cache, vertices);
            int ad = Crossing(inside[0], outside[1], positions, values, cache, vertices);
            int bc = Crossing(inside[1], outside[0], positions, values, cache, vertices);
            int bd = Crossing(inside[1], outside[1], positions, values, cache, vertices);
            AddTriangle(ac, bc, ad, vertices, indices, example);
            AddTriangle(ad, bc, bd, vertices, indices, example);
        }

        /// <summary>공유 격자 모서리 위의 등치점 정점을 캐시합니다.</summary>
        private static int Crossing(int a, int b, Vector3[] positions, float[] values,
            Dictionary<ulong, int> cache, List<Vector3> vertices)
        {
            ulong key = EdgeKey(a, b);
            int index;
            if (cache.TryGetValue(key, out index))
            {
                return index;
            }
            float u = values[a] / (values[a] - values[b]);
            index = vertices.Count;
            vertices.Add(Vector3.Lerp(positions[a], positions[b], u));
            cache.Add(key, index);
            return index;
        }

        /// <summary>거리장 기울기를 이용해 입력 메시의 면 방향을 바깥으로 통일합니다.</summary>
        private static void AddTriangle(int a, int b, int c, List<Vector3> vertices, List<int> indices, int example)
        {
            Vector3 center = (vertices[a] + vertices[b] + vertices[c]) / 3f;
            Vector3 gradient = new Vector3(ExampleField(center + Vector3.right * 0.001f, example) - ExampleField(center - Vector3.right * 0.001f, example),
                ExampleField(center + Vector3.up * 0.001f, example) - ExampleField(center - Vector3.up * 0.001f, example),
                ExampleField(center + Vector3.forward * 0.001f, example) - ExampleField(center - Vector3.forward * 0.001f, example));
            if (Vector3.Dot(Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]), gradient) < 0f)
            {
                int swap = b;
                b = c;
                c = swap;
            }
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        /// <summary>테스트 입력 메시만 설계합니다. 최종 구름은 이 식이 아니라 메시 삼각형에서 베이크됩니다.</summary>
        private static float ExampleField(Vector3 p, int example)
        {
            if (example == 0)
            {
                return p.magnitude - 0.46f;
            }
            if (example == 1)
            {
                return Union(Ellipsoid(p, new Vector3(-0.34f, 0f, 0f), new Vector3(0.42f, 0.48f, 0.42f)),
                    Ellipsoid(p, new Vector3(0.34f, 0.14f, 0f), new Vector3(0.38f, 0.42f, 0.36f)), 0.15f);
            }
            float field = Ellipsoid(p, new Vector3(-0.50f, -0.48f, 0f), new Vector3(0.39f, 0.24f, 0.35f));
            field = Union(field, Ellipsoid(p, new Vector3(0f, -0.47f, 0.04f), new Vector3(0.55f, 0.25f, 0.40f)), 0.15f);
            field = Union(field, Ellipsoid(p, new Vector3(0.59f, -0.47f, 0f), new Vector3(0.33f, 0.24f, 0.34f)), 0.10f);
            field = Union(field, Ellipsoid(p, new Vector3(-0.40f, 0.11f, 0f), new Vector3(0.31f, 0.55f, 0.30f)), 0.15f);
            field = Union(field, Ellipsoid(p, new Vector3(-0.38f, 0.60f, 0f), new Vector3(0.29f, 0.28f, 0.29f)), 0.12f);
            field = Union(field, Ellipsoid(p, new Vector3(0.35f, -0.01f, 0.03f), new Vector3(0.30f, 0.39f, 0.31f)), 0.10f);
            return Union(field, Ellipsoid(p, new Vector3(-0.05f, -0.23f, 0.12f), new Vector3(0.36f, 0.30f, 0.36f)), 0.12f);
        }

        /// <summary>입력 덩어리의 보수적인 타원체 거리 근사입니다.</summary>
        private static float Ellipsoid(Vector3 p, Vector3 center, Vector3 radii)
        {
            Vector3 q = p - center;
            q = new Vector3(q.x / radii.x, q.y / radii.y, q.z / radii.z);
            return (q.magnitude - 1f) * Mathf.Min(radii.x, Mathf.Min(radii.y, radii.z));
        }

        /// <summary>단순 입력 메시의 연결부만 매끄럽게 합칩니다.</summary>
        private static float Union(float a, float b, float width)
        {
            float blend = Mathf.Clamp01(0.5f + 0.5f * (b - a) / width);
            return Mathf.Lerp(b, a, blend) - width * blend * (1f - blend);
        }
    }
}
