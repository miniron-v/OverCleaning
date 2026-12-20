using OverCleaning.InGame;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.Interaction
{
    /// <summary>
    /// 주변에서 가장 가까운 상호작용 대상을 찾아 안내하고, 상호작용 키를 누르면 실행한다.
    /// 자기 캐릭터에서만 켜둔다. 남의 캐릭터에서 켜지면 안내가 겹쳐 보인다.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        private const string InteractActionName = "Interact";

        [Tooltip("키 안내에 쓸 PlayerInput. 비워두면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private PlayerInput _playerInput;

        [Min(0.1f)] [SerializeField] private float _interactionRadius = 1.5f;
        [SerializeField] private LayerMask _interactableLayers = ~0;

        private readonly Collider[] _overlapBuffer = new Collider[32];
        private IInteractable _target;

        private void Awake()
        {
            if (_playerInput == null)
                _playerInput = GetComponent<PlayerInput>();
        }

        private void OnDisable()
        {
            SetTarget(null);
        }

        private void Update()
        {
            SetTarget(FindClosestTarget());
        }

        /// <summary>대상이 바뀌면 이전 것의 하이라이트를 끄고 새것을 켠다.</summary>
        private void SetTarget(IInteractable target)
        {
            if (ReferenceEquals(_target, target))
                return;

            // 씬이 바뀌며 파괴된 대상일 수 있다. 파괴된 것의 하이라이트는 끌 것도 없다.
            if (_target is IHighlightable previous &&
                _target is Component previousComponent && previousComponent != null)
                previous.SetHighlighted(false);

            _target = target;
            if (_target is IHighlightable next)
                next.SetHighlighted(true);
        }

        // PlayerInput "Send Messages" 방식: Interact 액션이 수행되면 호출된다.
        private void OnInteract(InputValue value)
        {
            // Send Messages는 꺼진 컴포넌트에도 전달되므로 직접 걸러낸다.
            if (!isActiveAndEnabled || !value.isPressed)
                return;

            IInteractable target = FindClosestTarget();
            if (target != null)
                target.Interact();
        }

        private IInteractable FindClosestTarget()
        {
            // 잡은 소파는 탐색 반경을 벗어나거나 다른 물건이 가까워져도 바로 놓을 수 있다.
            CoopCarriable lifted = CoopCarriable.LocalLiftedItem;
            if (lifted != null)
                return lifted;

            Vector3 center = transform.position + Vector3.up * 0.5f;
            int count = Physics.OverlapSphereNonAlloc(center, _interactionRadius, _overlapBuffer,
                _interactableLayers, QueryTriggerInteraction.Collide);

            IInteractable closest = null;
            float closestDistance = float.MaxValue;
            for (int index = 0; index < count; index++)
            {
                Collider candidate = _overlapBuffer[index];
                IInteractable interactable = candidate.GetComponentInParent<IInteractable>();
                if (interactable == null || !interactable.CanInteract)
                    continue;

                float distance = (candidate.ClosestPoint(center) - center).sqrMagnitude;
                if (distance >= closestDistance)
                    continue;
                closest = interactable;
                closestDistance = distance;
            }

            return closest;
        }

        private void OnGUI()
        {
            // 캐릭터 선택 화면은 키 안내를 직접 그리고, 소파에 앉아 쉬는 동안에는 안내를 숨긴다.
            if (_target == null || OverCleaning.Lobby.Chair.LocalCharacterSelect != null ||
                OverCleaning.Lobby.Chair.LocalResting != null)
                return;

            // 키가 셔플되어도 맞는 안내가 나오도록 실제 바인딩에서 이름을 읽는다.
            string keyName = GetInteractKeyName();
            string message = string.IsNullOrEmpty(keyName)
                ? _target.Prompt
                : $"<color=#{OverCleaning.InGame.HudStyle.AccentHex}><b>{keyName}</b></color>  {_target.Prompt}";
            const float width = 340f;
            const float height = 40f;
            Vector2 virtualScreen = OverCleaning.InGame.HudStyle.VirtualScreen;
            Matrix4x4 previousMatrix = OverCleaning.InGame.HudStyle.BeginScaled();
            OverCleaning.InGame.HudStyle.Pill(
                new Rect((virtualScreen.x - width) * 0.5f, virtualScreen.y - height - 44f, width, height),
                message);
            GUI.matrix = previousMatrix;
        }

        private string GetInteractKeyName()
        {
            // 대기방과 스테이지 맵에 같은 이름의 액션이 있으므로 지금 쓰는 맵에서 찾는다.
            InputActionMap map = _playerInput != null ? _playerInput.currentActionMap : null;
            if (map == null)
                return string.Empty;
            InputAction action = map.FindAction(InteractActionName);
            return action != null ? action.GetBindingDisplayString() : string.Empty;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, _interactionRadius);
        }
    }
}
