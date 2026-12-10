using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 물건을 놓을 자리 표시. 바닥에 빛나는 사각 테두리를 긋고, 네 변에서 빛이 위로
    /// 솟아올라 흐려지는 벽을 세운다. 솟는 모양과 흐름은 셰이더(PlacementGlow)가 그린다.
    /// 메시는 시작할 때 크기에 맞춰 만든다. 처음에는 숨어 있다.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class PlacementMarker : MonoBehaviour
    {
        [Tooltip("사각형의 가로(x)와 세로(z) 크기(m).")]
        [SerializeField] private Vector2 _size = new Vector2(1f, 1f);
        [Tooltip("빛이 솟아오르는 높이(m).")]
        [Min(0.1f)] [SerializeField] private float _height = 1.2f;
        [Tooltip("바닥 테두리의 두께(m).")]
        [Min(0.01f)] [SerializeField] private float _borderWidth = 0.08f;

        /// <summary>
        /// 변(남, 동, 북, 서)마다 벽을 그리는 순서. 카메라가 남쪽에서 보므로 앞 벽의 흐린 윗부분과
        /// 뒷 벽의 밝은 아랫부분이 화면에서 겹친다. 뒷 벽을 먼저 그려 밝은 쪽이 차지하게 한다.
        /// </summary>
        private static readonly int[] WallDrawOrder = { 3, 1, 0, 2 };

        private MeshRenderer _renderer;
        private Mesh _mesh;

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _mesh = BuildMesh();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
        }

        public void SetVisible(bool visible)
        {
            if (_renderer != null)
                _renderer.enabled = visible;
        }

        /// <summary>
        /// 네 변마다 세운 벽 하나와 바닥 테두리 띠 하나. 벽은 uv.y가 바닥 0에서 꼭대기 1로
        /// 올라가고, 바닥 띠는 0이라 가장 밝게 빛난다.
        /// </summary>
        private Mesh BuildMesh()
        {
            float halfX = _size.x * 0.5f;
            float halfZ = _size.y * 0.5f;
            Vector3[] corners =
            {
                new Vector3(-halfX, 0f, -halfZ),
                new Vector3(halfX, 0f, -halfZ),
                new Vector3(halfX, 0f, halfZ),
                new Vector3(-halfX, 0f, halfZ),
            };

            // 앞 16개는 벽, 뒤 16개는 바닥 띠의 꼭짓점이다. 삼각형은 바닥 띠를 먼저 그린다.
            // 셰이더가 한 픽셀에 한 번만 그리므로, 겹치는 곳에서는 가장 밝은 띠가 차지한다.
            var vertices = new Vector3[32];
            var uvs = new Vector2[32];
            var triangles = new int[48];
            // 바닥에 겹쳐 깜빡이지 않게 살짝 띄운다.
            Vector3 lift = Vector3.up * 0.01f;
            for (int side = 0; side < 4; side++)
            {
                Vector3 start = corners[side] + lift;
                Vector3 end = corners[(side + 1) % 4] + lift;
                // 사각형 가운데 쪽. 바닥 띠를 안으로 그린다.
                Vector3 inward = -(start + end);
                inward.y = 0f;
                inward = inward.normalized * _borderWidth;

                int wall = side * 4;
                vertices[wall] = start;
                vertices[wall + 1] = end;
                vertices[wall + 2] = end + Vector3.up * _height;
                vertices[wall + 3] = start + Vector3.up * _height;
                uvs[wall] = new Vector2(0f, 0f);
                uvs[wall + 1] = new Vector2(1f, 0f);
                uvs[wall + 2] = new Vector2(1f, 1f);
                uvs[wall + 3] = new Vector2(0f, 1f);
                SetQuad(triangles, 24 + WallDrawOrder[side] * 6, wall);

                int border = 16 + side * 4;
                vertices[border] = start;
                vertices[border + 1] = end;
                vertices[border + 2] = end + inward;
                vertices[border + 3] = start + inward;
                SetQuad(triangles, side * 6, border);
            }

            var mesh = new Mesh { name = "Placement Marker" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SetQuad(int[] triangles, int start, int vertex)
        {
            triangles[start] = vertex;
            triangles[start + 1] = vertex + 2;
            triangles[start + 2] = vertex + 1;
            triangles[start + 3] = vertex;
            triangles[start + 4] = vertex + 3;
            triangles[start + 5] = vertex + 2;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * _height * 0.5f, new Vector3(_size.x, _height, _size.y));
        }
    }
}
