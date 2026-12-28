using System.Collections.Generic;
using OverCleaning.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 서버는 함께 든 사람들의 입력으로만 물건을 옮긴다.
    /// 각 기기는 자신의 캐릭터를 잡은 자리에 붙인다. 이 보정은 물건 이동에 반영하지 않는다.
    /// </summary>
    [DefaultExecutionOrder(100)] // PlayerMovement가 속도를 정한 뒤에 붙드는 보정을 한다.
    public sealed class CoopCarriable : NetworkBehaviour, IInteractable, IHighlightable
    {
        [Tooltip("함께 들어야 하는 인원.")]
        [Min(2)] [SerializeField] private int _requiredLifters = 2;
        [Tooltip("이보다 가까워야 잡을 수 있고, 들다가 멀어지면 놓친다.")]
        [Min(0.1f)] [SerializeField] private float _holdRange = 1.6f;
        [Tooltip("들렸을 때 떠오르는 높이.")]
        [Min(0f)] [SerializeField] private float _liftHeight = 0.25f;
        [Tooltip("캐릭터가 잡은 자리를 따라가는 속도. 클수록 빨리 따라붙는다.")]
        [Min(0.1f)] [SerializeField] private float _followSharpness = 20f;
        [Tooltip("안내 문구에 쓸 이름.")]
        [SerializeField] private string _itemName = "소파";
        [Tooltip("일부만 잡았을 때 잡은 쪽이 들리는 각도(도). 자리는 그대로고 기울기만 바뀐다.")]
        [Min(0f)] [SerializeField] private float _partialTiltAngle = 7f;
        [Tooltip("함께 든 사람들이 같은 방향으로 걸을 때의 속도.")]
        [Min(0f)] [SerializeField] private float _carrySpeed = 2.75f;
        [Tooltip("들려 가는 동안 막혀야 하는 벽과 장애물 레이어.")]
        [SerializeField] private LayerMask _obstacleLayers = ~0;

        /// <summary>잡고 있는 사람들. 서버가 넣고 빼며 모두에게 내려간다.</summary>
        private readonly NetworkList<ulong> _lifterClientIds = new NetworkList<ulong>();

        /// <summary>씬에 살아 있는 함께 들기 물건들. 누가 무엇을 잡았는지 어느 기기서나 찾게 한다.</summary>
        private static readonly List<CoopCarriable> Active = new List<CoopCarriable>();

        /// <summary>
        /// 이 사람이 잡고 있는 함께 들기 물건. 없으면 null이다. 잡은 목록이 동기화되는
        /// 값이라 어느 기기에서 물어도 같은 답이 나온다 — 남의 화면에서도 잡은 사람이
        /// 물건을 바라보게 하는 데 쓴다.
        /// </summary>
        public static CoopCarriable FindLiftedBy(ulong clientId)
        {
            foreach (CoopCarriable carriable in Active)
            {
                if (carriable != null && carriable.IsSpawned &&
                    carriable._lifterClientIds.Contains(clientId))
                    return carriable;
            }

            return null;
        }

        public static CoopCarriable LocalLiftedItem
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                return manager != null && manager.IsListening ? FindLiftedBy(manager.LocalClientId) : null;
            }
        }

        private BoxCollider _bodyCollider;

        private float _restHeight;
        private Quaternion _restRotation;
        private readonly Dictionary<ulong, Vector3> _moveInputs = new Dictionary<ulong, Vector3>();

        private Vector2 _lastInput;
        private CapsuleCollider _localLifter;
        private Vector3 _localGrabOffset;

        public bool IsFullyLifted => IsSpawned && _lifterClientIds.Count >= _requiredLifters;

        private bool IsLocalPlayerLifting =>
            IsSpawned && _lifterClientIds.Contains(NetworkManager.LocalClientId);

        /// <summary>
        /// 잡고 있으면 놓기, 아니면 자리가 남아 있고 손이 비어 있을 때만 잡기 대상이 된다.
        /// </summary>
        public bool CanInteract
        {
            get
            {
                if (!isActiveAndEnabled || !IsSpawned)
                    return false;
                if (IsLocalPlayerLifting)
                    return true;
                return _lifterClientIds.Count < _requiredLifters && !IsLocalPlayerCarryingItem;
            }
        }

        public string Prompt => IsLocalPlayerLifting
            ? $"{_itemName} 놓기"
            : $"{_itemName} 들기 ({_lifterClientIds.Count}/{_requiredLifters})";

        /// <summary>청소기나 쓰레기통을 든 손으로는 함께 들 수 없다.</summary>
        private static bool IsLocalPlayerCarryingItem
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                if (manager == null || !manager.IsListening || manager.SpawnManager == null)
                    return false;
                NetworkObject player = manager.SpawnManager.GetLocalPlayerObject();
                return player != null && player.GetComponentInChildren<CarriableItem>() != null;
            }
        }

        private BodyHighlighter _highlighter;

        private void Awake()
        {
            _bodyCollider = GetComponent<BoxCollider>();
            _highlighter = new BodyHighlighter(this);
        }

        /// <summary>내 상호작용 대상으로 잡히면 몸통이 밝아진다. 보는 사람 기기만의 연출이다.</summary>
        public void SetHighlighted(bool highlighted)
        {
            _highlighter?.SetHighlighted(highlighted);
        }

        public override void OnNetworkSpawn()
        {
            Active.Add(this);
            _lifterClientIds.OnListChanged += OnLiftersChanged;
            if (!IsServer)
                return;
            _restHeight = transform.position.y;
            _restRotation = transform.rotation;
        }

        private void OnLiftersChanged(NetworkListEvent<ulong> change)
        {
            _moveInputs.Clear();
            _lastInput = Vector2.zero;
            if (change.Type == NetworkListEvent<ulong>.EventType.Add)
                SoundEffects.Play(IsFullyLifted ? Sound.SofaLift : Sound.PickUp, transform.position);
            else if (change.Type == NetworkListEvent<ulong>.EventType.RemoveAt)
                SoundEffects.Play(_lifterClientIds.Count == _requiredLifters - 1 ? Sound.SofaSettle : Sound.PutDown,
                    transform.position);
        }

        public void Interact()
        {
            if (IsSpawned)
                ToggleLiftRpc();
        }

        [Rpc(SendTo.Server)]
        private void ToggleLiftRpc(RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            int index = _lifterClientIds.IndexOf(senderClientId);
            if (index >= 0)
            {
                _lifterClientIds.RemoveAt(index);
                return;
            }

            if (_lifterClientIds.Count >= _requiredLifters || FindLiftedBy(senderClientId) != null)
                return;
            Rigidbody body = FindPlayerBody(senderClientId);
            if (body == null || !IsInHoldRange(body) ||
                body.GetComponentInChildren<CarriableItem>() != null)
                return;

            _lifterClientIds.Add(senderClientId);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer)
                return;

            PruneLifters();

            UpdateRestPose();
            if (IsFullyLifted && transform.position.y >= _restHeight + _liftHeight - 0.01f &&
                !GameRound.IsMovementLocked && !GameRound.HasEnded)
                MoveFromInputs();
        }

        /// <summary>
        /// 다 들리기 전의 자세. 일부만 잡았으면 잡은 쪽 모서리가 살짝 들려 "잡혔다"는
        /// 티를 내고, 아무도 없으면 제자리에 내려앉는다. 자리는 그대로다 — 기울기만 바뀐다.
        /// </summary>
        private void UpdateRestPose()
        {
            Quaternion targetRotation = _restRotation;
            float targetHeight = _restHeight;

            if (IsFullyLifted)
            {
                targetHeight += _liftHeight;
            }
            else if (_lifterClientIds.Count > 0)
            {
                Vector3 midpoint = Vector3.zero;
                int counted = 0;
                for (int index = 0; index < _lifterClientIds.Count; index++)
                {
                    Rigidbody body = FindPlayerBody(_lifterClientIds[index]);
                    if (body == null)
                        continue;
                    midpoint += body.position;
                    counted++;
                }

                if (counted > 0)
                {
                    Vector3 towardLifter = midpoint / counted - transform.position;
                    towardLifter.y = 0f;
                    if (towardLifter.sqrMagnitude > 0.0001f)
                    {
                        // 잡은 쪽이 올라가는 축으로 기울이고, 반대쪽 모서리가
                        // 바닥을 파고들지 않게 그만큼 살짝 띄운다.
                        Vector3 axis = Vector3.Cross(Vector3.up, towardLifter.normalized);
                        targetRotation = Quaternion.AngleAxis(-_partialTiltAngle, axis) * _restRotation;
                        targetHeight = _restHeight + 0.08f;
                    }
                }
            }

            float alpha = 1f - Mathf.Exp(-8f * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, alpha);
            Vector3 position = transform.position;
            position.y = Mathf.Lerp(position.y, targetHeight, alpha);
            transform.position = position;
        }

        /// <summary>나갔거나 멀어졌거나 다른 것을 집은 사람은 잡기에서 빠진다.</summary>
        private void PruneLifters()
        {
            for (int index = _lifterClientIds.Count - 1; index >= 0; index--)
            {
                Rigidbody body = FindPlayerBody(_lifterClientIds[index]);
                if (body == null || !IsInHoldRange(body) ||
                    body.GetComponentInChildren<CarriableItem>() != null)
                    _lifterClientIds.RemoveAt(index);
            }
        }

        [Rpc(SendTo.Server)]
        private void SetMoveInputRpc(Vector2 input, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (IsFullyLifted && _lifterClientIds.Contains(sender))
                _moveInputs[sender] = Vector3.ClampMagnitude(new Vector3(input.x, 0f, input.y), 1f);
        }

        private void MoveFromInputs()
        {
            Vector3 sum = Vector3.zero;
            for (int index = 0; index < _lifterClientIds.Count; index++)
            {
                _moveInputs.TryGetValue(_lifterClientIds[index], out Vector3 input);
                sum += input;
            }

            // 같은 방향으로 밀면 직진하고, 양 끝이 서로 다르게 움직이면 중심을 축으로 돈다.
            ulong first = _lifterClientIds[0];
            ulong last = _lifterClientIds[_lifterClientIds.Count - 1];
            _moveInputs.TryGetValue(first, out Vector3 firstInput);
            _moveInputs.TryGetValue(last, out Vector3 lastInput);
            if (sum == Vector3.zero && firstInput == lastInput)
                return;

            float step = _carrySpeed * Time.deltaTime;
            Vector3 target = transform.position + sum * (step / _lifterClientIds.Count);
            transform.position = ClampAgainstObstacles(transform.position, target);

            Vector3 axis = FindPlayerBody(last).position - FindPlayerBody(first).position;
            axis.y = 0f;
            float turn = Vector3.Cross(axis, lastInput - firstInput).y / Mathf.Max(1f, axis.sqrMagnitude);
            if (Mathf.Abs(turn) > 0.0001f)
            {
                Quaternion rotation = Quaternion.AngleAxis(turn * step * Mathf.Rad2Deg, Vector3.up);
                _restRotation = rotation * _restRotation;
                transform.rotation = _restRotation;
                ResolvePenetration();
            }
        }

        private readonly RaycastHit[] _castBuffer = new RaycastHit[8];

        /// <summary>
        /// 가려는 자리까지 몸통으로 쓸어 보고, 벽에 걸리면 그 앞까지만 간다.
        /// 든 사람들은 비켜 가도 물건이 벽을 지나치지 않는다. 잡은 사람과
        /// 자기 자신은 장애물로 치지 않는다.
        /// </summary>
        private Vector3 ClampAgainstObstacles(Vector3 from, Vector3 to)
        {
            Vector3 displacement = to - from;
            float distance = displacement.magnitude;
            if (distance < 0.0001f)
                return to;

            Vector3 scale = transform.lossyScale;
            Vector3 halfExtents = Vector3.Scale(_bodyCollider.size, scale) * 0.5f;
            Vector3 center = from + transform.rotation *
                Vector3.Scale(_bodyCollider.center, scale);
            Vector3 direction = displacement / distance;
            int count = Physics.BoxCastNonAlloc(center, halfExtents, direction, _castBuffer,
                transform.rotation, distance, _obstacleLayers, QueryTriggerInteraction.Ignore);
            float allowed = AllowedDistance(count, distance);

            // 앞에서 당기는 사람과 벽 사이에도 설 자리를 남긴다.
            for (int index = 0; index < _lifterClientIds.Count && allowed > 0f; index++)
            {
                Rigidbody body = FindPlayerBody(_lifterClientIds[index]);
                CapsuleCollider capsule = body.GetComponent<CapsuleCollider>();
                Vector3 middle = body.position + capsule.center;
                Vector3 end = Vector3.up * (capsule.height * 0.5f - capsule.radius);
                count = Physics.CapsuleCastNonAlloc(middle - end, middle + end, capsule.radius - 0.01f,
                    direction, _castBuffer, allowed, _obstacleLayers, QueryTriggerInteraction.Ignore);
                allowed = AllowedDistance(count, allowed);
            }

            return from + direction * allowed;
        }

        private float AllowedDistance(int count, float allowed)
        {
            for (int index = 0; index < count; index++)
            {
                Collider hit = _castBuffer[index].collider;
                if (hit == _bodyCollider || IsLifterCollider(hit))
                    continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0f, _castBuffer[index].distance - 0.02f));
            }

            return allowed;
        }

        private readonly Collider[] _overlapBuffer = new Collider[8];

        /// <summary>
        /// 벽에 파고든 만큼 밀어낸다. 콜라이더가 있어도 자리를 직접 옮기는 물건이라, 특히 잡은
        /// 사람들이 돌리면(회전은 막지 않는다) 모서리가 벽으로 들어갈 수 있다. 겹친 깊이와 방향을
        /// 재어 수평으로 그만큼 빼내, 애초에 벽에 박히지 않게 한다. 잡은 사람과 자기 자신은 뺀다.
        /// </summary>
        private void ResolvePenetration()
        {
            Vector3 scale = transform.lossyScale;
            Vector3 halfExtents = Vector3.Scale(_bodyCollider.size, scale) * 0.5f;
            Vector3 center = transform.position + transform.rotation *
                Vector3.Scale(_bodyCollider.center, scale);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, _overlapBuffer,
                transform.rotation, _obstacleLayers, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                Collider other = _overlapBuffer[index];
                if (other == _bodyCollider || IsLifterCollider(other))
                    continue;
                if (!Physics.ComputePenetration(
                        _bodyCollider, transform.position, transform.rotation,
                        other, other.transform.position, other.transform.rotation,
                        out Vector3 pushDirection, out float pushDistance))
                    continue;

                // 바닥으로 솟거나 가라앉지 않게 수평 성분으로만 밀어낸다.
                pushDirection.y = 0f;
                if (pushDirection.sqrMagnitude < 0.000001f)
                    continue;
                transform.position += pushDirection.normalized * pushDistance;
            }
        }

        private bool IsLifterCollider(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body == null)
                return false;
            NetworkObject player = body.GetComponent<NetworkObject>();
            return player != null && player.IsPlayerObject && _lifterClientIds.Contains(player.OwnerClientId);
        }

        private void FixedUpdate()
        {
            if (!IsLocalPlayerLifting)
            {
                ReleaseLocalLifter();
                return;
            }

            Rigidbody body = LocalPlayerBody;
            if (body == null)
                return;

            PlayerMovement movement = body.GetComponent<PlayerMovement>();
            Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            if (_localLifter == null)
            {
                _localLifter = body.GetComponent<CapsuleCollider>();
                // 한쪽만 들려 기울어진 상태에서도 수평인 소파의 표면을 기준으로 잡는다.
                Vector3 local = Quaternion.Inverse(yaw) * (body.position - transform.position);
                Vector3 center = Vector3.Scale(_bodyCollider.center, transform.lossyScale);
                Vector3 size = Vector3.Scale(_bodyCollider.size, transform.lossyScale);
                local.y = center.y;
                Vector3 surface = new Bounds(center, size).ClosestPoint(local);
                float clearance = _localLifter.radius + _localLifter.contactOffset + _bodyCollider.contactOffset;
                _localGrabOffset = surface + (local - surface).normalized * clearance;
                Physics.IgnoreCollision(_localLifter, _bodyCollider, true);
                movement.SetLocked(this, true);
            }

            bool blocked = movement.IsLockedExcept(this);
            Vector2 input = IsFullyLifted && !blocked ? movement.MoveInput : Vector2.zero;
            if (input != _lastInput)
            {
                _lastInput = input;
                SetMoveInputRpc(input);
            }

            if (blocked || body.isKinematic)
                return;
            Vector3 offset = transform.position + yaw * _localGrabOffset - body.position;
            offset.y = 0f;
            body.linearVelocity = Vector3.ClampMagnitude(offset * _followSharpness, 5f);
        }

        private void ReleaseLocalLifter()
        {
            if (_localLifter == null)
                return;

            Physics.IgnoreCollision(_localLifter, _bodyCollider, false);
            _localLifter.GetComponent<PlayerMovement>().SetLocked(this, false);
            _localLifter = null;
            _lastInput = Vector2.zero;
        }

        public override void OnNetworkDespawn()
        {
            Active.Remove(this);
            _lifterClientIds.OnListChanged -= OnLiftersChanged;
            _moveInputs.Clear();
            ReleaseLocalLifter();
        }

        private static Rigidbody LocalPlayerBody
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                if (manager == null || !manager.IsListening || manager.SpawnManager == null)
                    return null;
                NetworkObject player = manager.SpawnManager.GetLocalPlayerObject();
                return player != null ? player.GetComponent<Rigidbody>() : null;
            }
        }

        private bool IsInHoldRange(Rigidbody body)
        {
            Vector3 hand = body.position + Vector3.up * 0.5f;
            return Vector3.Distance(hand, _bodyCollider.ClosestPoint(hand)) <= _holdRange;
        }

        private Rigidbody FindPlayerBody(ulong clientId)
        {
            if (NetworkManager == null || NetworkManager.SpawnManager == null)
                return null;
            NetworkObject player = NetworkManager.SpawnManager.GetPlayerNetworkObject(clientId);
            return player != null ? player.GetComponent<Rigidbody>() : null;
        }
    }
}
