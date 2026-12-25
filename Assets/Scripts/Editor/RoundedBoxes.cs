using System.IO;
using UnityEditor;
using UnityEngine;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 상자의 겉모양을 모서리가 둥근 것으로 바꾼다. 콜라이더와 크기는 그대로다.
    /// 상자마다 가로세로 비율이 달라 그냥 늘리면 모서리가 찌그러지므로, 크기마다 메시를 따로 만든다.
    /// </summary>
    internal static class RoundedBoxes
    {
        private const string Folder = "Assets/Models/Rounded Boxes";

        /// <summary>모서리 반지름(m). 얇은 상자는 두께에 맞춰 줄인다.</summary>
        private const float MaximumRadius = 0.1f;
        private const float RadiusPerThickness = 0.45f;

        /// <summary>러그처럼 얇은 판은 둥글려도 보이지 않으므로 그대로 둔다.</summary>
        private const float MinimumThickness = 0.03f;

        /// <summary>모서리 하나를 나누는 수.</summary>
        private const int CornerSegments = 4;

        /// <summary>root 아래의 상자를 모두 둥글린다. 이미 둥근 것은 건너뛴다.</summary>
        public static void RoundAll(Transform root)
        {
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Vector3 size = meshFilter.transform.lossyScale;
                if (meshFilter.sharedMesh == cube && Mathf.Min(size.x, size.y, size.z) >= MinimumThickness)
                    meshFilter.sharedMesh = GetMesh(size);
            }
        }

        private static Mesh GetMesh(Vector3 size)
        {
            string path = $"{Folder}/{size.x:0.00}x{size.y:0.00}x{size.z:0.00}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
                return mesh;

            Directory.CreateDirectory(Folder);
            mesh = Build(size);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>여섯 면을 격자로 나누고, 모서리에 걸친 점을 안쪽 상자에서 반지름만큼 떨어진 곳으로 옮긴다.</summary>
        private static Mesh Build(Vector3 size)
        {
            float radius = Mathf.Min(MaximumRadius, Mathf.Min(size.x, size.y, size.z) * RadiusPerThickness);
            Vector3 inner = size * 0.5f - Vector3.one * radius;
            const int side = (CornerSegments + 1) * 2;
            var vertices = new Vector3[6 * side * side];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[6 * (side - 1) * (side - 1) * 6];
            int vertex = 0;
            int triangle = 0;

            for (int face = 0; face < 6; face++)
            {
                int axis = face % 3;
                float sign = face < 3 ? 1f : -1f;
                for (int row = 0; row < side; row++)
                {
                    for (int column = 0; column < side; column++)
                    {
                        (float center, float offset) across = GetGridPoint(column);
                        (float center, float offset) up = GetGridPoint(row);
                        Vector3 corner = Vector3.zero;
                        Vector3 direction = Vector3.zero;
                        corner[axis] = sign * inner[axis];
                        direction[axis] = sign;
                        corner[(axis + 1) % 3] = across.center * sign * inner[(axis + 1) % 3];
                        direction[(axis + 1) % 3] = across.offset * sign;
                        corner[(axis + 2) % 3] = up.center * inner[(axis + 2) % 3];
                        direction[(axis + 2) % 3] = up.offset;
                        direction.Normalize();

                        // 상자의 크기는 트랜스폼에 있으므로 나눠 두고, 법선은 그 반대로 곱해 둔다.
                        Vector3 point = corner + direction * radius;
                        vertices[vertex] = new Vector3(point.x / size.x, point.y / size.y, point.z / size.z);
                        normals[vertex] = Vector3.Scale(direction, size).normalized;

                        if (row < side - 1 && column < side - 1)
                        {
                            triangles[triangle++] = vertex;
                            triangles[triangle++] = vertex + 1;
                            triangles[triangle++] = vertex + side;
                            triangles[triangle++] = vertex + 1;
                            triangles[triangle++] = vertex + side + 1;
                            triangles[triangle++] = vertex + side;
                        }
                        vertex++;
                    }
                }
            }

            var mesh = new Mesh { vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>격자의 앞 절반은 한쪽 모서리, 뒤 절반은 반대쪽 모서리에 몰려 있다. offset은 면 밖으로 기운 정도다.</summary>
        private static (float center, float offset) GetGridPoint(int index)
        {
            bool isFirstHalf = index <= CornerSegments;
            int step = isFirstHalf ? CornerSegments - index : index - CornerSegments - 1;
            float offset = Mathf.Tan(step * Mathf.PI / 4f / CornerSegments);
            return isFirstHalf ? (-1f, -offset) : (1f, offset);
        }
    }
}
