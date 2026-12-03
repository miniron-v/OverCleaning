using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 엘리베이터 칸 안의 조작반. 이 기기의 캐릭터가 칸 안에 있는 동안 화면 오른쪽에 저절로 뜬다.
    /// 위의 표시창은 엘리베이터가 지금 있는 층을 보여주고, 아래 층 버튼을 누르거나 숫자 키로 그 층을 고른다.
    /// 누른 버튼은 그 층에 도착할 때까지 불이 들어와 있다.
    /// </summary>
    public sealed class ElevatorControlPanel : MonoBehaviour
    {
        private const int NoFloor = -1;

        [SerializeField] private Elevator _elevator;
        [Tooltip("켜고 끌 조작반 전체. 이 컴포넌트가 붙은 오브젝트와 달라야 꺼진 동안에도 칸 안인지 살핀다.")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TMP_Text _display;
        [Tooltip("층 순서(1층이 0)대로 놓인 층 버튼.")]
        [SerializeField] private Button[] _floorButtons;

        [SerializeField] private Color _buttonColor = new Color32(0xE1, 0xD0, 0xB4, 0xFF);
        [Tooltip("누른 층 버튼의 불빛. 호텔 조명 색이다.")]
        [SerializeField] private Color _litButtonColor = new Color32(0xFF, 0xC9, 0x7E, 0xFF);

        private int _pressedFloor = NoFloor;

        private void Awake()
        {
            _panelRoot.SetActive(false);
            for (int index = 0; index < _floorButtons.Length; index++)
            {
                int floor = index;
                _floorButtons[index].onClick.AddListener(() => Press(floor));
            }
        }

        private void Update()
        {
            bool isInside = IsLocalPlayerInsideCar();
            if (_panelRoot.activeSelf != isInside)
                _panelRoot.SetActive(isInside);
            if (!isInside)
            {
                _pressedFloor = NoFloor;
                return;
            }

            if (_pressedFloor == _elevator.CurrentFloor && !_elevator.IsMoving)
                _pressedFloor = NoFloor;
            ReadNumberKeys();

            _display.text = _elevator.GetFloorName(_elevator.CurrentFloor);
            for (int floor = 0; floor < _floorButtons.Length; floor++)
                _floorButtons[floor].image.color = floor == _pressedFloor ? _litButtonColor : _buttonColor;
        }

        private bool IsLocalPlayerInsideCar()
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (player == null || _elevator == null || !_elevator.IsSpawned)
                return false;
            for (int floor = 0; floor < _elevator.FloorCount; floor++)
            {
                if (_elevator.IsInsideCar(floor, player.transform.position))
                    return true;
            }

            return false;
        }

        private void ReadNumberKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            for (int floor = 0; floor < _floorButtons.Length; floor++)
            {
                if (keyboard[Key.Digit1 + floor].wasPressedThisFrame)
                    Press(floor);
            }
        }

        /// <summary>지금 서 있는 층을 누르면 문만 다시 열리므로 불을 켜지 않는다.</summary>
        private void Press(int floor)
        {
            _elevator.Request(floor);
            if (floor != _elevator.CurrentFloor || _elevator.IsMoving)
                _pressedFloor = floor;
        }
    }
}
