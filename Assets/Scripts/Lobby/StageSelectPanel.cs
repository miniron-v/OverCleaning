using OverCleaning.Stages;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 단계 선택 화면. StageSelection의 상태를 그대로 그리기만 하고, 버튼은 요청으로 넘긴다.
    /// 주도권이 없는 사람도 같은 화면을 보지만 시작 버튼 말고는 버튼이 보이지 않는다.
    ///
    /// 최소화는 보는 사람마다 따로 정한다. 줄이면 오른쪽 위에 작은 막대만 남고
    /// 모달이 사라져 뒤의 룸 UI(나가기 등)를 누를 수 있다.
    /// </summary>
    public sealed class StageSelectPanel : MonoBehaviour
    {
        private const string StarCharacter = "★";

        [SerializeField] private StageSelection _selection;

        [Tooltip("열고 닫을 모달 전체. 이 컴포넌트가 붙은 오브젝트와 달라야 꺼진 동안에도 상태를 받는다.")]
        [SerializeField] private GameObject _modalRoot;

        [Header("상단")]
        [SerializeField] private TMP_Text _controllerText;
        [SerializeField] private Button _minimizeButton;
        [SerializeField] private Button _closeButton;

        [Header("스테이지")]
        [SerializeField] private TMP_Text _stageNumberText;
        [SerializeField] private TMP_Text _stageNameText;
        [SerializeField] private Image _thumbnailImage;
        [SerializeField] private GameObject _thumbnailPlaceholder;
        [SerializeField] private TMP_Text[] _starTexts;
        [SerializeField] private TMP_Text _goalText;

        [Header("조작")]
        [SerializeField] private Button _startButton;

        [Header("최소화")]
        [Tooltip("최소화했을 때만 보이는 막대. 모달 밖에 두어야 뒤를 가리지 않는다.")]
        [SerializeField] private GameObject _minimizedRoot;
        [SerializeField] private TMP_Text _minimizedStageNameText;
        [SerializeField] private TMP_Text[] _minimizedStarTexts;
        [SerializeField] private Button _maximizeButton;

        [Header("색")]
        [SerializeField] private Color _filledStarColor = new Color(1f, 0.82f, 0.2f, 1f);
        [SerializeField] private Color _emptyStarColor = new Color(1f, 1f, 1f, 0.2f);
        [SerializeField] private Color _emptyThumbnailColor = new Color(0.3f, 0.32f, 0.36f, 1f);

        private bool _isMinimized;
        private bool _wasOpen;

        /// <summary>
        /// 이 기기에서 단계 선택 모달이 화면을 덮고 있는지. 덮는 동안에는 머리 위 이름표가
        /// 모달 위로 떠오르지 않게 가린다. 최소화해 작은 막대만 남은 동안은 가리지 않는다.
        /// </summary>
        public static bool IsModalCovering { get; private set; }

        private void Awake()
        {
            _modalRoot.SetActive(false);
            _minimizedRoot.SetActive(false);
            SoundEffects.BindButtons(_minimizeButton, _maximizeButton, _closeButton, _startButton);
            _minimizeButton.onClick.AddListener(() => SetMinimized(true));
            _maximizeButton.onClick.AddListener(() => SetMinimized(false));
            if (_selection == null)
            {
                Debug.LogError("StageSelectPanel에 StageSelection이 지정되어 있지 않습니다.", this);
                return;
            }

            _closeButton.onClick.AddListener(_selection.RequestClose);
            _startButton.onClick.AddListener(_selection.RequestStartStage);
            _selection.StateChanged += Refresh;

            // 동적으로 들어오는 이름이 패널을 뚫지 않게, 한 줄로 고정하고 길면 글자를 줄여 맞춘다.
            ConfigureDynamicLabel(_controllerText);
            ConfigureDynamicLabel(_stageNameText);
            ConfigureDynamicLabel(_minimizedStageNameText);
        }

        /// <summary>
        /// 동적으로 바뀌는 이름(닉네임·스테이지 이름)을 한 줄에 고정한다. 길어지면 글자를 줄여
        /// 맞추고, 최소 크기로도 넘치면 …로 잘라 패널을 뚫고 나가지 않게 한다.
        /// </summary>
        private static void ConfigureDynamicLabel(TMP_Text text)
        {
            if (text == null)
                return;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            float baseSize = text.fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMax = baseSize;
            text.fontSizeMin = Mathf.Max(8f, baseSize * 0.55f);
        }

        private void Start()
        {
            // 스폰 알림이 이 컴포넌트보다 먼저 지나갔을 수 있으므로 현재 상태로 한 번 맞춘다.
            Refresh();
        }

        private void OnDestroy()
        {
            // 로비를 벗어나며 사라져도 가림 상태가 남지 않게 되돌린다.
            IsModalCovering = false;
            if (_selection != null)
                _selection.StateChanged -= Refresh;
        }

        private void Refresh()
        {
            bool isOpen = _selection != null && _selection.IsOpen;
            // 새로 열릴 때는 이전에 줄여 두었더라도 크게 보여준다.
            if (isOpen && !_wasOpen)
            {
                SoundEffects.Play(Sound.ComputerOpen, volume: 0.48f);
                _isMinimized = false;
            }
            _wasOpen = isOpen;

            bool modalCovering = isOpen && !_isMinimized;
            _modalRoot.SetActive(modalCovering);
            _minimizedRoot.SetActive(isOpen && _isMinimized);
            IsModalCovering = modalCovering;
            if (!isOpen)
                return;

            bool canControl = _selection.IsLocalController;
            _controllerText.text = canControl ? "내가 고르는 중" : $"{GetControllerName()} 님이 고르는 중";

            StageDefinition stage = _selection.CurrentStage;
            ShowStage(stage);

            // 누를 수 없는 버튼은 숨긴다. 시작 버튼만은 남겨 무엇을 기다리는지 알 수 있게 한다.
            _closeButton.gameObject.SetActive(canControl);
            _startButton.interactable = canControl && stage != null;
        }

        private void ShowStage(StageDefinition stage)
        {
            _stageNumberText.text = stage != null ? $"STAGE {stage.Code}" : string.Empty;
            _stageNameText.text = stage != null ? stage.DisplayName : string.Empty;
            _minimizedStageNameText.text = _stageNameText.text;
            _goalText.text = stage != null ? $"목표: {stage.Goal}" : string.Empty;

            Sprite thumbnail = stage != null ? stage.Thumbnail : null;
            _thumbnailImage.sprite = thumbnail;
            _thumbnailImage.color = thumbnail != null ? Color.white : _emptyThumbnailColor;
            _thumbnailPlaceholder.SetActive(thumbnail == null);

            int stars = StageProgress.GetStars(stage);
            ShowStars(_starTexts, stars);
            ShowStars(_minimizedStarTexts, stars);
        }

        private void ShowStars(TMP_Text[] starTexts, int stars)
        {
            for (int index = 0; index < starTexts.Length; index++)
            {
                starTexts[index].text = StarCharacter;
                starTexts[index].color = index < stars ? _filledStarColor : _emptyStarColor;
            }
        }

        private void SetMinimized(bool minimized)
        {
            _isMinimized = minimized;
            Refresh();
        }

        private string GetControllerName()
        {
            string nickname = _selection.ControllerNickname;
            return string.IsNullOrEmpty(nickname) ? "다른 플레이어" : nickname;
        }
    }
}
