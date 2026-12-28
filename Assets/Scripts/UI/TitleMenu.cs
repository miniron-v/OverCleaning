using System;
using System.Collections;
using OverCleaning.Network;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OverCleaning
{
    /// <summary>
    /// 시작 화면의 START / OPTION / EXIT 메뉴. W/S로 옮기고 엔터나 E로 고르며, 마우스로도 고를 수 있다.
    /// </summary>
    public sealed class TitleMenu : MonoBehaviour, IPointerMoveHandler
    {
        [SerializeField] private GameObject _buttonRoot;
        [SerializeField] private Button _startButton;
        [SerializeField] private Button _optionButton;
        [SerializeField] private Button _exitButton;

        [Header("START를 누르면 뜨는 창")]
        [SerializeField] private GameObject _startPanel;
        [SerializeField] private TMP_InputField _nicknameField;
        [SerializeField] private Button _backButton;

        [Header("선택 표시")]
        [SerializeField] private Color _unselectedColor = new Color(0.72f, 0.72f, 0.72f, 1f);

        private GraphicRaycaster _raycaster;
        private Button[] _buttons;
        private int _selectedIndex;

        private void Awake()
        {
            _raycaster = GetComponentInParent<GraphicRaycaster>();
            _buttons = new[] { _startButton, _optionButton, _exitButton };
            // 비스듬한 글자라 그림의 투명한 귀퉁이가 옆 버튼과 겹친다. 보이는 부분만 눌리게 한다.
            foreach (Button button in _buttons)
                button.image.alphaHitTestMinimumThreshold = 0.1f;
            BindButton(_startButton, OpenStartPanel);
            BindButton(_optionButton, SoundSettings.Open);
            BindButton(_exitButton, ExitGame);
            _backButton.onClick.AddListener(CloseStartPanel);
            SoundEffects.BindButtons(_backButton);
            // 입장하다 접속이 끊겨 돌아왔으면 계약서에서 이유를 알리고 바로 다시 시도할 수 있게 한다.
            if (GameSession.LostConnectionWhileEntering)
                OpenStartPanel();
            else
                CloseStartPanel();
            ShowSelected();
        }

        private void Update()
        {
            // 설정 창은 uGUI가 아니라서 클릭을 막지 못하므로, 열려 있는 동안 뒤 화면이 눌리지 않게 끈다.
            _raycaster.enabled = !SoundSettings.IsPanelOpen;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !_buttonRoot.activeSelf || SoundSettings.IsPanelOpen)
                return;

            if (keyboard.wKey.wasPressedThisFrame)
                Select(_selectedIndex - 1);
            else if (keyboard.sKey.wasPressedThisFrame)
                Select(_selectedIndex + 1);
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
                _buttons[_selectedIndex].onClick.Invoke();
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            int index = Array.FindIndex(_buttons,
                button => button.gameObject == eventData.pointerCurrentRaycast.gameObject);
            if (index >= 0)
                Select(index);
        }

        private static void BindButton(Button button, Action action)
        {
            button.onClick.AddListener(() =>
            {
                SoundEffects.PlayButton();
                action();
            });
        }

        private void Select(int index)
        {
            index = Mathf.Clamp(index, 0, _buttons.Length - 1);
            if (index == _selectedIndex)
                return;
            _selectedIndex = index;
            SoundEffects.Play(Sound.Select, volume: 0.4f);
            ShowSelected();
        }

        private void ShowSelected()
        {
            for (int index = 0; index < _buttons.Length; index++)
                _buttons[index].image.color = index == _selectedIndex ? Color.white : _unselectedColor;
        }

        private void OpenStartPanel()
        {
            _buttonRoot.SetActive(false);
            _startPanel.SetActive(true);
            StartCoroutine(FocusNickname());
        }

        /// <summary>메뉴를 고른 E나 엔터가 닉네임 칸에 입력되지 않도록 키를 뗀 뒤에 커서를 둔다.</summary>
        private IEnumerator FocusNickname()
        {
            Keyboard keyboard = Keyboard.current;
            yield return new WaitUntil(() =>
                keyboard == null || !keyboard.eKey.isPressed && !keyboard.enterKey.isPressed);
            yield return null;
            if (_startPanel.activeSelf)
                _nicknameField.Select();
        }

        private void CloseStartPanel()
        {
            _startPanel.SetActive(false);
            _buttonRoot.SetActive(true);
        }

        private static void ExitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
