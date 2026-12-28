using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning
{
    /// <summary>
    /// 펜으로 쓰듯 획순대로 글자를 드러내며 서명한다. 칸 가운데에 쓰고, 길면 칸에 맞게 줄인다.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SignatureWriter : Graphic
    {
        [SerializeField] private Font _font;
        [Tooltip("칸 높이에 대한 글자 크기.")]
        [SerializeField] private float _fontScale = 1.3f;
        [Tooltip("1초에 긋는 길이. 글자 하나의 높이가 100이다.")]
        [SerializeField] private float _speed = 1500f;
        [Tooltip("긴 이름은 더 빨리 써서 이 시간(초) 안에 끝낸다.")]
        [SerializeField] private float _maximumDuration = 1.8f;
        [Tooltip("획 사이에 펜을 들어 옮기는 시간을 긋는 길이로 나타낸 값.")]
        [SerializeField] private float _penLiftLength = 40f;
        [SerializeField] private string _previewText = "김민철 Kim 123";

        private SignatureInk _ink;
        private Texture2D _paper;
        private RectInt _bounds;
        private int _writtenPixels;

        public override Texture mainTexture => _paper != null ? _paper : base.mainTexture;

        /// <summary>다 쓸 때까지 기다릴 수 있다.</summary>
        public async Awaitable WriteAsync(string text)
        {
            Prepare(text);
            Texture2D paper = _paper;
            float speed = Mathf.Max(_speed, _ink.Length / _maximumDuration);
            for (float length = 0f; length < _ink.Length;)
            {
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                // 쓰는 도중에 지웠거나 새로 쓰기 시작했으면 그만둔다.
                if (paper == null)
                    return;
                // 글자를 준비하느라 길어진 첫 프레임에 여러 획이 한꺼번에 나타나지 않게 한다.
                length += speed * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                WriteUntil(length);
            }
        }

        public void Clear()
        {
            DestroyImmediate(_paper);
            SetAllDirty();
        }

        protected override void OnDestroy()
        {
            DestroyImmediate(_paper);
            base.OnDestroy();
        }

        /// <summary>플레이 중에는 쓰는 과정을, 편집 중에는 다 쓴 모습을 보여준다.</summary>
        [ContextMenu("서명 미리보기")]
        private void Preview()
        {
            if (Application.isPlaying)
            {
                _ = WriteAsync(_previewText);
                return;
            }

            Prepare(_previewText);
            WriteUntil(_ink.Length);
        }

        /// <summary>글자가 모두 들어가는 투명한 종이를 만든다.</summary>
        private void Prepare(string text)
        {
            _ink = new SignatureInk(text, _font, _penLiftLength);
            _writtenPixels = 0;
            Vector2Int minimum = Vector2Int.zero;
            Vector2Int maximum = Vector2Int.one;
            foreach (SignatureInk.Pixel pixel in _ink.Pixels)
            {
                Vector2Int position = new Vector2Int(pixel.X, pixel.Y);
                minimum = Vector2Int.Min(minimum, position);
                maximum = Vector2Int.Max(maximum, position);
            }

            // 가장자리가 잘려 보이지 않게 한 칸씩 비운다.
            _bounds = new RectInt(minimum - Vector2Int.one, maximum - minimum + Vector2Int.one * 3);
            DestroyImmediate(_paper);
            // 긴 이름은 많이 줄여 그리므로 밉맵이 있어야 획이 거칠어지지 않는다.
            _paper = new Texture2D(_bounds.width, _bounds.height, TextureFormat.RGBA32, true)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            _paper.SetPixels32(CreateBlankPixels(_bounds.width * _bounds.height));
            _paper.Apply();
            SetAllDirty();
        }

        private static Color32[] CreateBlankPixels(int count)
        {
            Color32[] pixels = new Color32[count];
            System.Array.Fill(pixels, new Color32(255, 255, 255, 0));
            return pixels;
        }

        private void WriteUntil(float length)
        {
            Unity.Collections.NativeArray<Color32> pixels = _paper.GetPixelData<Color32>(0);
            for (; _writtenPixels < _ink.Pixels.Count && _ink.Pixels[_writtenPixels].Time <= length; _writtenPixels++)
            {
                SignatureInk.Pixel pixel = _ink.Pixels[_writtenPixels];
                int index = (pixel.Y - _bounds.y) * _bounds.width + pixel.X - _bounds.x;
                // 이웃한 글자와 겹치는 곳은 더 진한 쪽을 남긴다.
                pixels[index] = new Color32(255, 255, 255, System.Math.Max(pixels[index].a, pixel.Alpha));
            }

            _paper.Apply();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            if (_paper == null)
                return;

            Rect area = rectTransform.rect;
            float scale = Mathf.Min(area.height * _fontScale / SignatureInk.PointSize, area.width / _bounds.width);
            // 받침 아래로 길게 뻗는 글자가 있어도 줄의 높이가 흔들리지 않게 글자 몸통을 칸 가운데에 둔다.
            float baseline = area.center.y - SignatureInk.PointSize * 0.35f * scale;
            float left = area.center.x - _bounds.width * 0.5f * scale;
            Rect paper = new Rect(left, baseline + _bounds.y * scale, _bounds.width * scale, _bounds.height * scale);
            vertexHelper.AddVert(new Vector3(paper.xMin, paper.yMin), color, new Vector2(0f, 0f));
            vertexHelper.AddVert(new Vector3(paper.xMin, paper.yMax), color, new Vector2(0f, 1f));
            vertexHelper.AddVert(new Vector3(paper.xMax, paper.yMax), color, new Vector2(1f, 1f));
            vertexHelper.AddVert(new Vector3(paper.xMax, paper.yMin), color, new Vector2(1f, 0f));
            vertexHelper.AddTriangle(0, 1, 2);
            vertexHelper.AddTriangle(2, 3, 0);
        }
    }
}
