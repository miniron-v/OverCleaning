using OverCleaning.Lobby;
using TMPro;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 머리 위에 플레이어 이름을 띄운다. 누가 누구인지 가릴 수 있게 모든 기기에서
    /// 모든 캐릭터에 그린다. 내 이름은 색을 달리해 내 캐릭터를 한눈에 찾게 한다.
    /// 이름은 결과 화면용으로 이미 동기화되는 PlayerScore의 것을 그대로 읽는다.
    /// </summary>
    [DefaultExecutionOrder(100)] // 카메라와 호텔 층이 갱신된 뒤 이름표를 배치한다.
    public sealed class PlayerNameTag : MonoBehaviour
    {
        private static readonly Color MineColor = new Color(1f, 0.88f, 0.4f);
        private static Canvas _canvas;

        [Tooltip("이름이 떠 있는 높이. 기절 별보다 위에 둔다.")]
        [SerializeField] private float _height = 2.6f;
        [Tooltip("이름 글자 크기(px, 기준 1080p). 기본 라벨(13)보다 크게 둔다. 화면 해상도에 맞춰 커진다.")]
        [Min(8)] [SerializeField] private int _fontSize = 20;
        [Tooltip("이름표가 한 줄로 넘지 않을 최대 너비(px, 기준 1080p). 이보다 길면 글자를 줄여 한 줄에 맞춘다.")]
        [Min(40)] [SerializeField] private float _maxWidth = 220f;
        [Tooltip("아무리 길어도 이보다 작게는 줄이지 않는 글자 크기(px).")]
        [Min(6)] [SerializeField] private int _minFontSize = 11;

        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private Material _fontMaterial;

        private PlayerScore _score;
        private Camera _statusCamera;
        private TextMeshProUGUI _label;

        private void Awake() => _score = GetComponent<PlayerScore>();

        private void LateUpdate()
        {
            if (_statusCamera == null)
                _statusCamera = Camera.main;
            Vector3 screenPosition = _statusCamera != null
                ? _statusCamera.WorldToScreenPoint(transform.position + Vector3.up * _height)
                : Vector3.zero;
            bool visible = _score != null && _score.IsSpawned && screenPosition.z > 0f &&
                Chair.LocalCharacterSelect == null && Chair.LocalResting == null &&
                !StageSelectPanel.IsModalCovering && !HotelFloorCulling.IsHidden(transform.position);

            if (_label != null)
                _label.enabled = visible;
            if (!visible)
                return;
            if (_label == null)
                CreateLabel();

            _label.rectTransform.position = (Vector2)screenPosition;
            _label.rectTransform.localScale = Vector3.one * HudStyle.UiScale;
            _label.color = _score.IsOwner ? MineColor : Color.white;
            _label.text = _score.Nickname;
        }

        private void CreateLabel()
        {
            if (_canvas == null)
            {
                _canvas = new GameObject("Player Name Tags", typeof(Canvas)).GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = -1;
            }

            _label = new GameObject("Player Name", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _label.rectTransform.SetParent(_canvas.transform, false);
            _label.rectTransform.sizeDelta = new Vector2(_maxWidth, _fontSize * 1.6f);
            if (_font != null)
                _label.font = _font;
            if (_fontMaterial != null)
                _label.fontSharedMaterial = _fontMaterial;
            _label.fontStyle = FontStyles.Bold;
            _label.alignment = TextAlignmentOptions.Center;
            _label.enableAutoSizing = true;
            _label.fontSizeMin = _minFontSize;
            _label.fontSizeMax = _fontSize;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.overflowMode = TextOverflowModes.Ellipsis;
            _label.richText = false;
            _label.raycastTarget = false;
        }

        private void OnDisable()
        {
            if (_label != null)
                _label.enabled = false;
        }

        private void OnDestroy()
        {
            if (_label != null)
                Destroy(_label.gameObject);
        }
    }
}
