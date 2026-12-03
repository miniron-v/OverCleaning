using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 머리 위에 플레이어 이름을 띄운다. 누가 누구인지 가릴 수 있게 모든 기기에서
    /// 모든 캐릭터에 그린다. 내 이름은 색을 달리해 내 캐릭터를 한눈에 찾게 한다.
    /// 이름은 결과 화면용으로 이미 동기화되는 PlayerScore의 것을 그대로 읽는다.
    /// </summary>
    public sealed class PlayerNameTag : MonoBehaviour
    {
        private static readonly Color MineColor = new Color(1f, 0.88f, 0.4f);
        private static readonly Color OthersColor = Color.white;
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.7f);

        [Tooltip("이름이 떠 있는 높이. 기절 별보다 위에 둔다.")]
        [SerializeField] private float _height = 2.6f;
        [Tooltip("이름 글자 크기(px, 기준 1080p). 기본 라벨(13)보다 크게 둔다. 화면 해상도에 맞춰 커진다.")]
        [Min(8)] [SerializeField] private int _fontSize = 20;
        [Tooltip("이름표가 한 줄로 넘지 않을 최대 너비(px, 기준 1080p). 이보다 길면 글자를 줄여 한 줄에 맞춘다.")]
        [Min(40)] [SerializeField] private float _maxWidth = 220f;
        [Tooltip("아무리 길어도 이보다 작게는 줄이지 않는 글자 크기(px).")]
        [Min(6)] [SerializeField] private int _minFontSize = 11;

        private PlayerScore _score;
        private Camera _statusCamera;
        private GUIStyle _style;

        private void Awake()
        {
            _score = GetComponent<PlayerScore>();
        }

        private void OnGUI()
        {
            // 캐릭터 선택·단계 선택 화면이 덮는 동안에는 이름이 그 위로 떠 보이지 않게 숨기고, 소파에 앉아 쉬는 동안에도 숨긴다.
            if (_score == null || !_score.IsSpawned ||
                OverCleaning.Lobby.Chair.LocalCharacterSelect != null ||
                OverCleaning.Lobby.Chair.LocalResting != null ||
                OverCleaning.Lobby.StageSelectPanel.IsModalCovering)
                return;
            // 호텔의 다른 층에 있어 캐릭터를 그리지 않으면 이름도 띄우지 않는다.
            if (OverCleaning.Lobby.HotelFloorCulling.IsHidden(transform.position))
                return;
            if (_statusCamera == null)
                _statusCamera = Camera.main;
            if (_statusCamera == null)
                return;

            Vector3 screenPosition =
                _statusCamera.WorldToScreenPoint(transform.position + Vector3.up * _height);
            if (screenPosition.z <= 0f)
                return;

            _style ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                clipping = TextClipping.Overflow,
            };

            string nickname = _score.Nickname;

            // 긴 이름도 한 줄에 담기도록 글자를 줄인다. 기준 크기로 너비를 재어 최대 너비를
            // 넘으면 그만큼 비례로 낮추되, 최소 크기 밑으로는 내리지 않는다.
            _style.fontSize = _fontSize;
            float textWidth = _style.CalcSize(new GUIContent(nickname)).x;
            _style.fontSize = textWidth > _maxWidth
                ? Mathf.Max(_minFontSize, Mathf.FloorToInt(_fontSize * _maxWidth / textWidth))
                : _fontSize;

            // 해상도에 맞춰 그린다. 기준 1080p에서 정한 크기가 QHD에서도 같은 비율로 보인다.
            // 가상 화면 좌표(실제 픽셀 ÷ 배율)로 바꿔 머리 위 자리를 그대로 맞춘다.
            float uiScale = HudStyle.UiScale;
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();

            float centerX = screenPosition.x / uiScale;
            float centerY = (Screen.height - screenPosition.y) / uiScale;
            float boxWidth = _maxWidth + 24f;
            float boxHeight = _style.fontSize * 1.6f;
            Rect rect = new Rect(centerX - boxWidth * 0.5f, centerY - boxHeight * 0.5f, boxWidth, boxHeight);

            // 밝은 바닥 위에서도 읽히도록 그림자를 깔고 쓴다.
            Color previousColor = GUI.color;
            GUI.color = ShadowColor;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), nickname, _style);
            GUI.color = _score.IsOwner ? MineColor : OthersColor;
            GUI.Label(rect, nickname, _style);
            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }
    }
}
