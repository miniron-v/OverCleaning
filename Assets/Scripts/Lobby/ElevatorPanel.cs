using OverCleaning.InGame;
using OverCleaning.Interaction;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 엘리베이터 칸 안의 층 버튼 패널. 누르면 층을 고르는 창이 이 기기에만 뜬다.
    /// 층 버튼을 누르거나 숫자 키로 고르면 엘리베이터에 그 층을 알리고 창을 닫는다.
    /// 칸을 벗어나거나 엘리베이터가 움직이기 시작하면 창이 저절로 닫힌다.
    /// </summary>
    public sealed class ElevatorPanel : MonoBehaviour, IInteractable
    {
        private const float ButtonWidth = 64f;
        private const float ButtonHeight = 48f;
        private const float ButtonGap = 12f;
        private const float Padding = 24f;

        [SerializeField] private Elevator _elevator;

        [Tooltip("이 패널이 있는 칸의 층. 엘리베이터의 층 순서(1층이 0)를 따른다.")]
        [Min(0)] [SerializeField] private int _floor;

        private bool _isOpen;

        public bool CanInteract => _elevator != null && _elevator.IsSpawned && !_elevator.IsMoving &&
                                   _elevator.CurrentFloor == _floor;

        public string Prompt => _isOpen ? "닫기" : "층 선택";

        public void Interact() => _isOpen = !_isOpen;

        private void Update()
        {
            if (!_isOpen)
                return;
            if (!CanInteract || !IsLocalPlayerInside())
            {
                _isOpen = false;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            for (int floor = 0; floor < _elevator.FloorCount; floor++)
            {
                if (keyboard[Key.Digit1 + floor].wasPressedThisFrame)
                    Choose(floor);
            }
        }

        private bool IsLocalPlayerInside()
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            return player != null && _elevator.IsInsideCar(_floor, player.transform.position);
        }

        private void Choose(int floor)
        {
            _elevator.Request(floor);
            _isOpen = false;
        }

        private void OnGUI()
        {
            if (!_isOpen)
                return;

            int count = _elevator.FloorCount;
            float width = Padding * 2f + count * ButtonWidth + (count - 1) * ButtonGap;
            const float height = 150f;
            float left = (Screen.width - width) * 0.5f;
            float top = Screen.height * 0.62f - height * 0.5f;
            HudStyle.Panel(new Rect(left, top, width, height));
            GUI.Label(new Rect(left, top + 14f, width, 28f), "층 선택", HudStyle.TitleCenterStyle);

            for (int floor = 0; floor < count; floor++)
            {
                var rect = new Rect(left + Padding + floor * (ButtonWidth + ButtonGap), top + 52f, ButtonWidth, ButtonHeight);
                // 지금 있는 층을 고르면 문이 다시 열린다.
                string label = floor == _floor
                    ? $"<color=#{HudStyle.AccentHex}>{_elevator.GetFloorName(floor)}</color>"
                    : _elevator.GetFloorName(floor);
                if (GUI.Button(rect, label, new GUIStyle(GUI.skin.button) { richText = true, fontSize = 18 }))
                    Choose(floor);
            }

            GUI.Label(new Rect(left, top + height - 32f, width, 18f), $"숫자 키 1~{count}로도 고를 수 있습니다",
                new GUIStyle(HudStyle.HintStyle) { alignment = TextAnchor.MiddleCenter });
        }
    }
}
