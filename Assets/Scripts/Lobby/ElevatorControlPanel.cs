using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 엘리베이터 칸 안의 조작반. 이 기기의 캐릭터가 칸 안에 있는 동안 화면 오른쪽에 저절로 뜬다.
    /// 위의 표시창은 엘리베이터가 지금 있는 층을 보여준다. 층 버튼은 누르면 등록되고 다시 누르면 취소되며,
    /// 등록된 버튼은 불이 들어온다. 등록은 엘리베이터가 모두에게 맞추므로 함께 탄 사람의 조작반에도 똑같이 켜진다.
    /// 아래에 열림·닫힘 버튼이 있다. 숫자 키로 층 버튼을, Q·R 키로 열림·닫힘 버튼을 누를 수 있다.
    /// 열림·닫힘 버튼 모서리에 키를 적어 두고, 키를 누르는 동안 그 버튼도 눌려 보여 키와 버튼을 잇는다.
    /// </summary>
    public sealed class ElevatorControlPanel : MonoBehaviour
    {
        [SerializeField] private Elevator _elevator;
        [Tooltip("켜고 끌 조작반 전체. 이 컴포넌트가 붙은 오브젝트와 달라야 꺼진 동안에도 칸 안인지 살핀다.")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TMP_Text _display;
        [Tooltip("층 순서(1층이 0)대로 놓인 층 버튼.")]
        [SerializeField] private Button[] _floorButtons;
        [SerializeField] private Button _openButton;
        [SerializeField] private Button _closeButton;

        private const Key OpenKey = Key.Q;
        private const Key CloseKey = Key.R;

        [SerializeField] private Color _buttonColor = new Color32(0xE1, 0xD0, 0xB4, 0xFF);
        [Tooltip("등록된 층 버튼의 불빛. 호텔 조명 색이다.")]
        [SerializeField] private Color _litButtonColor = new Color32(0xFF, 0xC9, 0x7E, 0xFF);

        private void Awake()
        {
            _panelRoot.SetActive(false);
            SoundEffects.BindButtons(_floorButtons);
            SoundEffects.BindButtons(_openButton, _closeButton);
            for (int index = 0; index < _floorButtons.Length; index++)
            {
                int floor = index;
                _floorButtons[index].onClick.AddListener(() => _elevator.ToggleCarCall(floor));
            }

            _openButton.onClick.AddListener(() => _elevator.PressOpen());
            _closeButton.onClick.AddListener(() => _elevator.PressClose());
        }

        private void Update()
        {
            bool isInside = IsLocalPlayerInsideCar();
            if (_panelRoot.activeSelf != isInside)
                _panelRoot.SetActive(isInside);
            if (!isInside)
                return;

            ReadKeys();
            _display.text = _elevator.GetFloorName(_elevator.CurrentFloor);
            for (int floor = 0; floor < _floorButtons.Length; floor++)
            {
                _floorButtons[floor].image.color =
                    _elevator.IsCarCallRegistered(floor) ? _litButtonColor : _buttonColor;
            }
        }

        private bool IsLocalPlayerInsideCar()
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return player != null && _elevator != null && _elevator.IsSpawned &&
                   _elevator.IsInsideCar(player.transform.position);
        }

        private void ReadKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            for (int floor = 0; floor < _floorButtons.Length; floor++)
            {
                if (ReadKey(keyboard[Key.Digit1 + floor], _floorButtons[floor]))
                    _elevator.ToggleCarCall(floor);
            }

            if (ReadKey(keyboard[OpenKey], _openButton))
                _elevator.PressOpen();
            if (ReadKey(keyboard[CloseKey], _closeButton))
                _elevator.PressClose();
        }

        /// <summary>키를 누른 동안 그 버튼도 눌린 모양을 보여, 어느 키가 어느 버튼인지 눌러 보며 알게 한다. 이번 프레임에 눌렸으면 true.</summary>
        private static bool ReadKey(KeyControl key, Button button)
        {
            if (key.wasPressedThisFrame)
            {
                SoundEffects.PlayButton();
                button.targetGraphic.CrossFadeColor(button.colors.pressedColor, 0f, true, true);
            }
            else if (key.wasReleasedThisFrame)
                button.targetGraphic.CrossFadeColor(button.colors.normalColor, button.colors.fadeDuration, true, true);
            return key.wasPressedThisFrame;
        }
    }
}
