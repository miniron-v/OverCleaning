using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 물건을 든 사람 쪽 처리. 물건 로직은 CarriableItem 쪽이 맡고 여기서는 사람이 하는
    /// 일만 한다: 든 물건에 보는 쪽을 알려주고, 들기 키의 짧게/길게를 가려 내려놓기와
    /// 물건마다의 꾹 누르기(청소기 비우기, 빗자루 쓸어 담기)를 시킨다.
    ///
    /// 들기 키 하나로 조작한다. 줍기는 PlayerInteractor가 누르는 순간 처리하고,
    /// 든 뒤에는 짧게 눌렀다 떼면 내려놓는다. 꾹 누르면 물건의 꾹 누르기가 가능한 동안
    /// 이어지고, 중간에 떼면 거기까지만 된다. 무엇을 할지는 물건(CanHoldUse)이 정한다.
    ///
    /// 키 상태는 콜백 대신 매 프레임 읽는다. 키 셔플이 맵을 껐다 켜는 순간
    /// 뗌 콜백이 사라져도 눌림이 남지 않는다.
    /// </summary>
    [RequireComponent(typeof(PlayerMovement))]
    [DefaultExecutionOrder(100)]
    public sealed class ItemCarrier : MonoBehaviour
    {
        private const string InteractActionName = "Interact";

        [Tooltip("이보다 짧게 누르면 내려놓기, 길게 누르고 있으면 물건의 꾹 누르기다(초).")]
        [Min(0.05f)] [SerializeField] private float _holdThreshold = 0.3f;

        private PlayerMovement _playerMovement;
        private PlayerInput _playerInput;
        private CarriableItem _heldItem;
        private bool _interactWasPressed;
        private bool _isTrackingPress;
        private enum ShortPressAction { None, Drop, Use }
        private ShortPressAction _shortPressAction;
        private float _pressElapsedTime;
        private bool _isHoldUsing;

        /// <summary>든 물건이 청소기일 때만 값이 있다. 비우기와 HUD는 청소기만의 것이다.</summary>
        private Vacuum HeldVacuum => _heldItem as Vacuum;

        private void Awake()
        {
            _playerMovement = GetComponent<PlayerMovement>();
            _playerInput = GetComponent<PlayerInput>();
        }

        private void OnDisable()
        {
            StopHoldUse();
            _isTrackingPress = false;
            _interactWasPressed = false;
        }

        private void Update()
        {
            // 누름 시작은 지난 프레임의 들림 상태로 가린다. 줍기도 같은 키라서,
            // 호스트에서는 줍는 탭과 같은 프레임에 물건이 이미 붙어 버리는데,
            // 그 탭을 여기서 또 받으면 떼는 순간 도로 내려놓는다.
            bool isPressed = IsInteractPressed();
            if (isPressed && !_interactWasPressed)
                BeginPress();
            _interactWasPressed = isPressed;

            // 서버가 들린 물건을 내 자식으로 붙여 준다. 남이 든 물건은 그 사람 밑에 있으므로
            // 여기서 찾히지 않는다.
            _heldItem = GetComponentInChildren<CarriableItem>();

            // 무거운 물건을 들면 느려진다. 내려놓으면 돌아온다.
            // 제자리에서 하는 꾹 누르기(빗자루질)를 하는 동안은 아예 묶인다.
            float speedMultiplier = _heldItem != null ? _heldItem.CarrySpeedMultiplier : 1f;
            if (_isHoldUsing && _heldItem != null && _heldItem.HoldUseLocksMovement)
                speedMultiplier = 0f;
            _playerMovement.SpeedMultiplier = speedMultiplier;

            // 줍기로 시작한 누름도 이어서 추적한다. 주운 그 손으로 계속 꾹 누르면
            // 바로 꾹 누르기(비우기, 쓸기)가 되고, 다만 뗄 때 내려놓지는 않는다.
            // 그래야 줍는 탭을 뗄 때 도로 내려놓는 일이 없다.
            if (isPressed && !_isTrackingPress && _heldItem != null)
            {
                _isTrackingPress = true;
                _shortPressAction = ShortPressAction.None;
                _pressElapsedTime = 0f;
            }

            if (_isTrackingPress)
                UpdatePress(isPressed);
        }

        private void FixedUpdate()
        {
            if (_heldItem != null)
                _heldItem.AimAt(_playerMovement.FacingDirection);
        }

        /// <summary>들고 있지 않을 때의 누름은 줍기라서 PlayerInteractor의 몫이다.</summary>
        private void BeginPress()
        {
            if (_heldItem == null)
                return;
            _isTrackingPress = true;
            _pressElapsedTime = 0f;
            _shortPressAction = ShortPressAction.Drop;

            if (!_heldItem.CanTapUse)
                return;

            // 쓰레받기는 키를 뗄 때까지 비우지 않는다. 창문닦이는 누르는 즉시 닦는다.
            _shortPressAction = _heldItem.TapOnRelease ? ShortPressAction.Use : ShortPressAction.None;
            if (!_heldItem.TapOnRelease)
                _heldItem.TapUse();
        }

        private void UpdatePress(bool isPressed)
        {
            if (_heldItem == null)
            {
                StopHoldUse();
                _isTrackingPress = false;
                return;
            }

            if (!isPressed)
            {
                StopHoldUse();
                _isTrackingPress = false;
                if (_pressElapsedTime >= _holdThreshold)
                    return;

                // 비우려고 누른 뒤 통에서 멀어져도 도구를 떨어뜨리지 않는다.
                if (_shortPressAction == ShortPressAction.Use && _heldItem.CanTapUse)
                    _heldItem.TapUse();
                else if (_shortPressAction == ShortPressAction.Drop)
                    _heldItem.RequestDrop();
                return;
            }

            _pressElapsedTime += Time.deltaTime;
            if (!_isHoldUsing && _pressElapsedTime >= _holdThreshold && _heldItem.CanHoldUse)
                BeginHoldUse();

            // 다 했거나(비우기 끝, 쓰레기 없음) 자리가 어긋나면 멈춘다. 키를 계속 누르고 있어도 된다.
            if (_isHoldUsing && !_heldItem.CanHoldUse)
                StopHoldUse();
        }

        private void BeginHoldUse()
        {
            _isHoldUsing = true;
            _heldItem.BeginHoldUse();
        }

        private void StopHoldUse()
        {
            if (!_isHoldUsing)
                return;
            _isHoldUsing = false;
            if (_heldItem != null)
                _heldItem.EndHoldUse();
        }

        /// <summary>
        /// 들기 키의 눌림을 지금 쓰는 액션 맵에서 읽는다. 셔플로 자리가 바뀌어도 그대로 따라간다.
        /// </summary>
        private bool IsInteractPressed()
        {
            InputActionMap map = _playerInput != null ? _playerInput.currentActionMap : null;
            if (map == null)
                return false;
            InputAction action = map.FindAction(InteractActionName);
            return action != null && action.IsPressed();
        }

        private void OnGUI()
        {
            Vacuum vacuum = HeldVacuum;
            if (vacuum == null)
                return;

            // 비우는 중 표시는 서버가 내려주는 값이라 모두가 같은 것을 본다.
            // 머리 위 진행 막대는 Vacuum이 모든 기기에서 그린다.
            string status = vacuum.IsEmptying ? "먼지통 비우는 중" :
                vacuum.IsFull ? "가득 참 — 비워주세요" :
                vacuum.IsRunning ? "청소 중" : "작동 정지";
            string hint = vacuum.StoredDustCount == 0 ? "먼지통이 비어 있습니다 · 짧게 눌러 내려놓기" :
                vacuum.CanEmptyDustBin() ? "꾹: 먼지통 비우기 · 짧게: 내려놓기" :
                "먼지를 버리려면 쓰레기통 가까이 가세요";

            Matrix4x4 previousMatrix = HudStyle.BeginScaled();
            var panel = new Rect(16f, 118f, 320f, 96f);
            HudStyle.Panel(panel);
            GUI.Label(new Rect(32f, 130f, 288f, 20f),
                $"청소기  <color=#FFFFFFD9><size=12>{status}</size></color>", HudStyle.TitleStyle);
            HudStyle.Bar(new Rect(32f, 154f, 288f, 10f),
                (float)vacuum.StoredDustCount / vacuum.DustCapacity,
                vacuum.IsFull ? HudStyle.Bad : HudStyle.Accent);
            GUI.Label(new Rect(32f, 168f, 288f, 18f),
                $"먼지통 {vacuum.StoredDustCount}/{vacuum.DustCapacity}" +
                (vacuum.ReservedDustCount > 0 ? $"  ·  흡입 중 {vacuum.ReservedDustCount}" : string.Empty),
                HudStyle.BodyStyle);
            GUI.Label(new Rect(32f, 186f, 288f, 16f), hint, HudStyle.HintStyle);
            GUI.matrix = previousMatrix;
        }
    }
}
