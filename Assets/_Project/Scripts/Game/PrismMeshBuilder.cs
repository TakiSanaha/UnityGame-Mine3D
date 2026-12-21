using System.Collections.Generic;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>
    /// 凸多角形を Z 方向に押し出した角柱メッシュを作る。
    /// 正方形なら直方体、正三角形なら三角柱、正六角形なら六角柱になる。
    /// サブメッシュ 0 が上下の面、サブメッシュ 1 が側面。側面だけ色を変えられるように分けている。
    /// </summary>
    public static class PrismMeshBuilder
    {
        /// <summary>
        /// 角柱メッシュを作る。厚みは 1（z = -0.5〜+0.5）。手前（-Z 側、カメラ側）が表面。
        /// </summary>
        /// <param name="polygon">セル中心を原点とした頂点（凸多角形、向きはどちらでもよい）。</param>
        public const int CapSubMesh = 0;
        public const int SideSubMesh = 1;

        public static Mesh Build(IReadOnlyList<Vector2> polygon, string name)
        {
            var points = new List<Vector2>(polygon);
            if (SignedArea(points) < 0f) points.Reverse(); // 反時計回りにそろえる

            var vertices = new List<Vector3>();
            var capTriangles = new List<int>();
            var sideTriangles = new List<int>();
            const float front = -0.5f;
            const float back = 0.5f;

            // 表面と裏面（扇形に三角形分割。凸多角形なのでこれで足りる）
            for (int i = 1; i < points.Count - 1; i++)
            {
                AddTriangle(vertices, capTriangles,
                    To3(points[0], front), To3(points[i], front), To3(points[i + 1], front), Vector3.back);
                AddTriangle(vertices, capTriangles,
                    To3(points[0], back), To3(points[i], back), To3(points[i + 1], back), Vector3.forward);
            }

            // 側面
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var edge = b - a;
                var outward = new Vector3(edge.y, -edge.x, 0f); // 反時計回りの多角形では辺の右側が外

                AddTriangle(vertices, sideTriangles, To3(a, front), To3(b, front), To3(b, back), outward);
                AddTriangle(vertices, sideTriangles, To3(a, front), To3(b, back), To3(a, back), outward);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(capTriangles, CapSubMesh);
            mesh.SetTriangles(sideTriangles, SideSubMesh);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 角柱の輪郭線（ワイヤーフレーム）のメッシュを作る。厚みは 1（z = -0.5〜+0.5）。
        /// 開けたマスの位置が分かるように、格子として薄く残すのに使う。
        /// 辺の途中にある頂点（一直線上の点）からは縦の線を引かない。
        /// </summary>
        public static Mesh BuildFrame(IReadOnlyList<Vector2> polygon, string name)
        {
            const float front = -0.5f;
            const float back = 0.5f;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            int count = polygon.Count;

            for (int i = 0; i < count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % count];
                AddLine(vertices, indices, To3(a, front), To3(b, front));
                AddLine(vertices, indices, To3(a, back), To3(b, back));

                var prev = polygon[(i + count - 1) % count];
                if (!IsCollinear(prev, a, b)) AddLine(vertices, indices, To3(a, front), To3(a, back));
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddLine(List<Vector3> vertices, List<int> indices, Vector3 a, Vector3 b)
        {
            indices.Add(vertices.Count);
            vertices.Add(a);
            indices.Add(vertices.Count);
            vertices.Add(b);
        }

        private static bool IsCollinear(Vector2 a, Vector2 b, Vector2 c)
        {
            float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            return Mathf.Abs(cross) < 1e-5f;
        }

        /// <summary>多角形の中心から各辺までの最短距離（内接円の半径。正多角形の場合）。</summary>
        public static float InnerRadius(IReadOnlyList<Vector2> polygon, Vector2 center)
        {
            float min = float.MaxValue;
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                var edge = b - a;
                float distance = Mathf.Abs(edge.x * (center.y - a.y) - edge.y * (center.x - a.x)) / edge.magnitude;
                min = Mathf.Min(min, distance);
            }
            return min;
        }

        private static Vector3 To3(Vector2 p, float z) => new Vector3(p.x, p.y, z);

        private static float SignedArea(IReadOnlyList<Vector2> points)
        {
            float area = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area * 0.5f;
        }

        // Unity では cross(b - a, c - a) の向きが面の表側になる。望む向きと逆なら頂点順を入れ替える。
        private static void AddTriangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 desiredNormal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), desiredNormal) < 0f)
            {
                var tmp = b;
                b = c;
                c = tmp;
            }
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }
    }
}
