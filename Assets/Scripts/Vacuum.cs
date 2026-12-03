using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 청소기 본체. 먼지통과 흡입을 스스로 맡는다.
    /// 씬에 놓인 물건이라 같은 씬의 DustField와 TrashCan을 직접 참조할 수 있다.
    /// 들고 나르기는 CarriableItem이 맡고, 여기에는 청소기만의 것이 남는다.
    /// </summary>
    public sealed class Vacuum : CarriableItem
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Transform _suctionPoint;
        [SerializeField] private Renderer _nozzleRenderer;
        [SerializeField] private DustField _dustField;
        [SerializeField] private TrashCan _trashCan;
        [Min(0.01f)] [SerializeField] private float _suctionRadius = 1f;
        [Min(0.01f)] [SerializeField] private float _suctionInterval = 0.25f;
        [Min(1)] [SerializeField] private int _dustPerSuction = 5;
        [Min(0.01f)] [SerializeField] private float _suctionDuration = 0.2f;
        [Min(1)] [SerializeField] private int _dustCapacity = 50;
        [Tooltip("비우는 동안 초당 쓰레기통으로 옮기는 먼지 수. 적게 담겼으면 그만큼 빨리 끝난다.")]
        [Min(1f)] [SerializeField] private float _emptyDustPerSecond = 10f;
        [Tooltip("보는 쪽으로 도는 속도(도/초). 벽에 막히면 그 앞에서 멈춘다.")]
        [Min(30f)] [SerializeField] private float _turnSpeed = 420f;

        [Header("좁은 틈 통과")]
        [Tooltip("켜면, 청소기가 벽에 걸려 더 돌지 못할 때 걸린 곳을 축 삼아 청소기를 틈과 나란히 돌리고 " +
                 "든 사람을 그 틈을 따라 밀어, 좁은 틈을 자연스럽게 빠져나가게 한다.")]
        [SerializeField] private bool _threadNarrowGaps = true;
        [Tooltip("틈을 따라 밀어 주는 세기(m/s). 든 사람이 벽을 파고들며 밀 때만 작동한다. 클수록 적극적으로 비집고 든다.")]
        [Min(0f)] [SerializeField] private float _gapThreadAssist = 2.5f;

        /// <summary>서버가 정한다. 먼지통에 든 확정 수량. 모두가 같은 숫자를 본다.</summary>
        private readonly NetworkVariable<int> _storedDust = new NetworkVariable<int>();

        /// <summary>
        /// 서버가 정한다. 비우는 중인지와 비우기 시작 수량.
        /// 비우는 모습(머리 위 진행 막대)을 모든 기기가 같이 본다.
        /// </summary>
        private readonly NetworkVariable<bool> _emptying = new NetworkVariable<bool>();
        private readonly NetworkVariable<int> _emptyStartCount = new NetworkVariable<int>();

        private MaterialPropertyBlock _nozzleProperties;
        private Camera _statusCamera;

        /// <summary>
        /// 흡입 연출이 끝나기를 기다리는 수량. 빨아들이는 사람의 기기에만 있다.
        /// 확정 수량은 서버에서 오므로, 도착하기 전에 용량을 넘겨 빨지 않도록 이것만 따로 센다.
        /// </summary>
        private int _reservedDust;

        private bool _suctionPaused;
        private float _suctionElapsedTime;

        /// <summary>서버에서만 쓴다. 비우는 중인지와, 아직 1개가 안 된 비우기 진행분.</summary>
        private bool _serverEmptying;
        private float _emptyAccumulator;

        public bool IsRunning { get; private set; }
        public Vector3 SuctionPosition => _suctionPoint.position;
        public float SuctionRadius => _suctionRadius;
        public int StoredDustCount => _storedDust.Value;
        public int ReservedDustCount => _reservedDust;
        public int DustCapacity => _dustCapacity;
        public bool IsFull => _storedDust.Value >= _dustCapacity;
        public bool IsEmptying => _emptying.Value;
        private bool HasDustSpace => _storedDust.Value + _reservedDust < _dustCapacity;

        protected override string ItemName => "청소기";

        /// <summary>
        /// 든 사람은 청소기가 실제로 향한 쪽을 본다. 벽에 막혀 청소기가 못 돌면
        /// 사람도 돌지 않으므로, 그대로 움직이면 끌고 가는 모습이 된다.
        /// </summary>
        public override Vector3 HeldFacingDirection => transform.forward;

        protected override void Awake()
        {
            base.Awake();
            _nozzleProperties = new MaterialPropertyBlock();

            if (_suctionPoint == null || _nozzleRenderer == null)
            {
                Debug.LogError("Vacuum의 흡입구와 노즐 Renderer를 지정하세요.", this);
                enabled = false;
                return;
            }

            UpdateNozzleColor();
        }

        public override void OnNetworkSpawn()
        {
            _storedDust.OnValueChanged += OnStoredDustChanged;
            base.OnNetworkSpawn();
        }

        public override void OnNetworkDespawn()
        {
            _storedDust.OnValueChanged -= OnStoredDustChanged;
            base.OnNetworkDespawn();
        }

        protected override void OnCarryChanged()
        {
            UpdateRunning();
        }

        private void LateUpdate()
        {
            if (IsServer && _serverEmptying)
                UpdateServerEmptying();

            UpdateRunning();
            UpdateSuction();
        }

        private void OnDisable()
        {
            UpdateRunning();
            if (_dustField != null)
                _dustField.CancelSuctionFor(this);
        }

        /// <summary>
        /// 든 사람이 보는 쪽으로 돌린다. 든 사람의 기기에서만 불린다.
        ///
        /// 일정한 각속도로 돈다. 이번 물리 단계에 돌 수 있는 만큼만 작은 조각으로
        /// 나눠 돌며 조각마다 길을 검사하고, 벽에 걸리는 조각 앞에서 멈춘다.
        /// 남은 각도에 따라 빨라지거나 한 번에 홱 도는 일 없이 늘 같은 빠르기라
        /// 몸이 도는 대로 청소기가 예측대로 따라온다.
        /// </summary>
        public override void AimAt(Vector3 facingDirection)
        {
            if (!IsHeld || !IsOwner || facingDirection.sqrMagnitude < 0.000001f)
                return;

            Quaternion start = transform.rotation;
            Quaternion target = Quaternion.LookRotation(facingDirection, Vector3.up);
            float angle = Quaternion.Angle(start, target);
            if (angle < 0.01f)
                return;

            // 이번 단계에 돌 각도. 속도 제한을 넘지 않는다.
            float turn = Mathf.Min(angle, _turnSpeed * Time.fixedDeltaTime);
            Quaternion reachable = Quaternion.RotateTowards(start, target, turn);

            Vector3 scale = transform.lossyScale;
            Vector3 halfExtents = Vector3.Scale(_bodyCollider.size, scale) * 0.5f;
            Vector3 centerOffset = Vector3.Scale(_bodyCollider.center, scale);
            float reach = new Vector2(centerOffset.x, centerOffset.z).magnitude +
                          new Vector2(halfExtents.x, halfExtents.z).magnitude;

            // 회전 경로도 검사해 얇은 벽을 가로질러 돌지 못하게 한다.
            const float SubStepDegrees = 4f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(turn / SubStepDegrees));
            float padding = reach * (turn / steps) * Mathf.Deg2Rad;
            for (int step = 1; step <= steps; step++)
            {
                Quaternion candidate = Quaternion.Slerp(start, reachable, (float)step / steps);
                if (OverlapsObstacle(candidate, halfExtents, centerOffset, padding))
                    break;
                transform.rotation = candidate;
            }

            // 가려는 쪽 벽에 밀고 있으면 벽을 따라 미끄러지며 청소기를 틈과 나란히 돌려,
            // 좁은 곳에서도 걸리지 않고 비집고 지나가게 한다.
            if (_threadNarrowGaps)
                AssistNarrowMovement(halfExtents, centerOffset);
        }

        /// <summary>
        /// 좁은 곳을 수월하게 지나가게 돕는다. 든 사람이 가려는 쪽을 청소기 상자로 미리 쓸어 보고
        /// 벽에 닿으면, (1) 벽을 파고드는 속도 성분을 빼 벽을 따라 미끄러지게 하고(막혀 서지 않는다),
        /// (2) 청소기를 그 미끄러지는 쪽(벽과 나란)으로 돌려 긴 몸이 틈을 가로막지 않게 한다.
        /// 걸린 곳을 축 삼아 사람과 청소기가 함께 돌며 지나는 모습이 된다. 든 사람이 실제로
        /// 움직이고 있고 벽을 파고들 때만 작동해, 서 있거나 벽에서 멀어지는 사람은 건드리지 않는다.
        /// </summary>
        private void AssistNarrowMovement(Vector3 halfExtents, Vector3 centerOffset)
        {
            if (HolderBody == null || HolderBody.isKinematic)
                return;

            Vector3 velocity = HolderBody.linearVelocity;
            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            float speed = planar.magnitude;
            if (speed < 0.2f)
                return;
            Vector3 moveDirection = planar / speed;

            // 가려는 쪽으로 청소기 상자를 살짝 쓸어 벽에 닿는 면의 법선을 얻는다. 처음부터
            // 겹친 채 시작하면 법선이 불안정하므로, 시작점을 조금 뒤로 물려 쓸어 본다.
            Vector3 pivotPosition = HolderBody.position + HolderBody.rotation * transform.localPosition;
            Vector3 center = pivotPosition + transform.rotation * centerOffset;
            const float Skin = 0.1f;
            Vector3 origin = center - moveDirection * Skin;
            float probe = speed * Time.fixedDeltaTime + Skin + 0.06f;
            int count = Physics.BoxCastNonAlloc(origin, halfExtents, moveDirection, _castBuffer,
                transform.rotation, probe, _obstacleLayers, QueryTriggerInteraction.Ignore);

            Vector3 normal = Vector3.zero;
            float nearest = float.MaxValue;
            for (int index = 0; index < count && index < _castBuffer.Length; index++)
            {
                RaycastHit hit = _castBuffer[index];
                if (hit.distance <= 0.0001f || IsIgnoredCollider(hit.collider, HolderBody))
                    continue;
                if (hit.distance < nearest)
                {
                    nearest = hit.distance;
                    normal = hit.normal;
                }
            }

            normal.y = 0f;
            if (normal.sqrMagnitude < 0.000001f)
                return;
            normal.Normalize();

            // 벽에서 멀어지는 중이면 돕지 않는다.
            float into = Vector3.Dot(velocity, normal);
            if (into >= 0f)
                return;

            // 벽을 파고드는 성분을 빼 벽을 따라 미끄러진다.
            velocity -= normal * into;
            Vector3 slide = new Vector3(velocity.x, 0f, velocity.z);
            float slideSpeed = slide.magnitude;
            if (slideSpeed < 0.0001f)
                return;
            Vector3 slideDirection = slide / slideSpeed;

            // 벽을 따라 최소한의 속도는 유지해, 좁은 틈을 비집고 들어가게 한다.
            float along = Mathf.Max(slideSpeed, Mathf.Min(speed, _gapThreadAssist));
            Vector3 assisted = slideDirection * along;
            HolderBody.linearVelocity = new Vector3(assisted.x, HolderBody.linearVelocity.y, assisted.z);

            // 청소기를 미끄러지는 쪽(벽과 나란)으로 돌려 틈을 가로막지 않게 한다.
            Quaternion alignTarget = Quaternion.LookRotation(slideDirection, Vector3.up);
            Quaternion aligned = Quaternion.RotateTowards(
                transform.rotation, alignTarget, _turnSpeed * Time.fixedDeltaTime);
            if (!OverlapsObstacle(aligned, halfExtents, centerOffset, 0f))
                transform.rotation = aligned;
        }

        /// <summary>먼지를 버리는 동안 흡입을 멈춰 둔다.</summary>
        public void SetSuctionPaused(bool paused)
        {
            if (_suctionPaused == paused)
                return;
            _suctionPaused = paused;
            UpdateRunning();
            if (paused && _dustField != null)
                _dustField.CancelSuctionFor(this);
        }

        /// <summary>지금 이 자리에서 쓰레기통에 먼지를 버릴 수 있는가.</summary>
        public bool CanEmptyDustBin()
        {
            return IsHeld && StoredDustCount > 0 && _trashCan != null &&
                _trashCan.CanReceiveDust(HandPosition, HolderBody);
        }

        /// <summary>쓰레기통 옆에서 꾹 누르면 먼지통을 비운다.</summary>
        public override bool CanHoldUse => CanEmptyDustBin();

        public override void BeginHoldUse()
        {
            // 비우는 동안에는 빨아들이지 않는다. 비우자마자 다시 차는 것을 막는다.
            SetSuctionPaused(true);
            RequestBeginEmptying();
        }

        public override void EndHoldUse()
        {
            SetSuctionPaused(false);
            RequestEndEmptying();
        }

        /// <summary>비우기 시작을 서버에 알린다. 든 사람이 키를 누르고 있는 동안만 비워진다.</summary>
        public void RequestBeginEmptying()
        {
            if (IsSpawned && IsHeldByLocalPlayer)
                BeginEmptyingRpc();
        }

        /// <summary>키를 뗐다고 서버에 알린다. 그때까지 빠져나간 먼지는 그대로 버려진 것이다.</summary>
        public void RequestEndEmptying()
        {
            if (IsSpawned && IsHeldByLocalPlayer)
                EndEmptyingRpc();
        }

        [Rpc(SendTo.Server)]
        private void BeginEmptyingRpc(RpcParams rpcParams = default)
        {
            if (!IsFromHolder(rpcParams) || !CanEmptyDustBin())
                return;
            _serverEmptying = true;
            _emptyAccumulator = 0f;
            _emptyStartCount.Value = _storedDust.Value;
            _emptying.Value = true;
        }

        [Rpc(SendTo.Server)]
        private void EndEmptyingRpc(RpcParams rpcParams = default)
        {
            if (!IsFromHolder(rpcParams))
                return;
            _serverEmptying = false;
            _emptying.Value = false;
        }

        /// <summary>
        /// 서버에서 돈다. 누르고 있는 동안 초당 일정량씩 쓰레기통으로 옮기므로
        /// 적게 담겼으면 빨리 끝나고, 중간에 떼면 그때까지 빠진 만큼만 비워진다.
        /// 수량은 NetworkVariable이라 빠져나가는 모습이 모든 화면에 그대로 보인다.
        /// </summary>
        private void UpdateServerEmptying()
        {
            if (!CanEmptyDustBin())
            {
                _serverEmptying = false;
                _emptying.Value = false;
                return;
            }

            _emptyAccumulator += Time.deltaTime * _emptyDustPerSecond;
            int amount = Mathf.Min((int)_emptyAccumulator, _storedDust.Value);
            if (amount <= 0)
                return;

            _emptyAccumulator -= amount;
            if (_trashCan.TryReceiveDust(HandPosition, HolderBody, amount))
            {
                _storedDust.Value -= amount;
            }
            else
            {
                _serverEmptying = false;
                _emptying.Value = false;
            }
        }

        /// <summary>
        /// 흡입 연출이 끝난 먼지를 서버에 알린다. 빨아들인 사람의 기기에서만 불린다.
        /// 서버가 수량을 올리고 나머지 기기에 그 먼지를 지우라고 전한다.
        /// </summary>
        [Rpc(SendTo.Server)]
        private void ReportDustRemovedRpc(int dustId, RpcParams rpcParams = default)
        {
            if (!IsFromHolder(rpcParams))
                return;

            if (_storedDust.Value < _dustCapacity)
                _storedDust.Value++;

            // 빨아들인 사람의 전적에 더한다.
            PlayerScore score = HolderBody != null ? HolderBody.GetComponent<PlayerScore>() : null;
            if (score != null)
                score.ServerAddCleanedDust(1);

            RemoveDustRpc(dustId);
        }

        /// <summary>빨아들인 사람은 이미 지웠으므로 그 사람만 빼고 보낸다.</summary>
        [Rpc(SendTo.NotOwner)]
        private void RemoveDustRpc(int dustId)
        {
            if (_dustField != null)
                _dustField.RemoveDustById(dustId);
        }

        private void OnStoredDustChanged(int previousCount, int newCount)
        {
            if (newCount == 0)
                _suctionElapsedTime = 0f;
            UpdateRunning();
            UpdateNozzleColor();
        }

        /// <summary>먼지가 흡입구에서 보이는가. 벽 반대편의 먼지는 빨리지 않는다.</summary>
        public bool CanReachDust(Vector3 position)
        {
            if (!IsRunning)
                return false;
            Vector3 displacement = position - SuctionPosition;
            if (displacement.sqrMagnitude < 0.000001f)
                return true;

            int count = Physics.RaycastNonAlloc(SuctionPosition, displacement.normalized, _castBuffer,
                displacement.magnitude, _obstacleLayers, QueryTriggerInteraction.Ignore);
            if (count == _castBuffer.Length)
                return false;
            for (int index = 0; index < count; index++)
            {
                if (!IsIgnoredCollider(_castBuffer[index].collider, HolderBody))
                    return false;
            }

            return true;
        }

        internal bool TryReserveDust()
        {
            if (!IsRunning || !HasDustSpace)
                return false;
            _reservedDust++;
            return true;
        }

        internal void ReleaseDustReservation()
        {
            if (_reservedDust > 0)
                _reservedDust--;
        }

        internal void CompleteDustSuction(int dustId)
        {
            ReleaseDustReservation();
            // 수량을 직접 올리지 않는다. 서버가 확정해 모두에게 같은 숫자를 내려준다.
            ReportDustRemovedRpc(dustId);
        }

        /// <summary>든 사람의 손 높이. 쓰레기통까지의 거리를 재는 기준이다.</summary>
        private Vector3 HandPosition => HolderBody.position + Vector3.up * 0.5f;

        private void UpdateSuction()
        {
            // 먼지를 실제로 없애는 것은 든 사람의 기기에서만 한다. 각자 없애면 화면이 갈라진다.
            if (!IsOwner || !IsRunning || _dustField == null || !_dustField.isActiveAndEnabled ||
                !HasDustSpace)
                return;

            _suctionElapsedTime += Time.deltaTime;
            if (_suctionElapsedTime < _suctionInterval)
                return;

            // 프레임 지연 뒤 여러 회차를 한꺼번에 흡입하지 않는다.
            _suctionElapsedTime %= _suctionInterval;
            _dustField.BeginSuction(this, _dustPerSuction, _suctionDuration);
        }

        private void UpdateRunning()
        {
            bool running = IsHeld && !IsFull && !_suctionPaused && isActiveAndEnabled;
            if (IsRunning == running)
                return;
            IsRunning = running;
            _suctionElapsedTime = 0f;
            UpdateNozzleColor();
        }

        private bool OverlapsObstacle(Quaternion rotation, Vector3 halfExtents, Vector3 centerOffset, float padding)
        {
            // FixedUpdate에서는 보간된 화면 위치 대신 Rigidbody의 물리 위치를 사용한다.
            Vector3 pivotPosition = HolderBody.position + HolderBody.rotation * transform.localPosition;
            Vector3 center = pivotPosition + rotation * centerOffset;
            halfExtents += new Vector3(padding, 0f, padding);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, _overlapBuffer,
                rotation, _obstacleLayers, QueryTriggerInteraction.Ignore);
            if (count == _overlapBuffer.Length)
                return true;
            for (int index = 0; index < count; index++)
            {
                if (!IsIgnoredCollider(_overlapBuffer[index], HolderBody))
                    return true;
            }

            return false;
        }

        private void UpdateNozzleColor()
        {
            if (_nozzleRenderer == null || _nozzleProperties == null)
                return;
            _nozzleRenderer.GetPropertyBlock(_nozzleProperties);
            _nozzleProperties.SetColor(BaseColorId, IsFull ? Color.red : IsRunning ? Color.green : Color.gray);
            _nozzleRenderer.SetPropertyBlock(_nozzleProperties);
        }

        /// <summary>
        /// 비우는 모습을 머리 위 진행 막대로 보여 준다. 비우는 중 여부와 수량이
        /// 서버에서 내려오는 값이라, 든 사람뿐 아니라 모든 기기에서 같이 보인다.
        /// </summary>
        private void OnGUI()
        {
            if (!IsSpawned || !IsEmptying || !IsHeld)
                return;
            if (_statusCamera == null)
                _statusCamera = Camera.main;
            if (_statusCamera == null)
                return;

            Vector3 screenPosition = _statusCamera.WorldToScreenPoint(
                HolderBody.position + Vector3.up * 2.3f);
            if (screenPosition.z <= 0f)
                return;

            // 시작 수량 대비 얼마나 빠져나갔는가. 수량은 서버가 깎아 내려주는 값이다.
            float progress = _emptyStartCount.Value > 0
                ? 1f - (float)_storedDust.Value / _emptyStartCount.Value
                : 1f;
            float uiScale = HudStyle.UiScale;
            float left = screenPosition.x / uiScale - 85f;
            float top = (Screen.height - screenPosition.y) / uiScale - 46f;
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();
            HudStyle.Panel(new Rect(left, top, 170f, 46f));
            GUI.Label(new Rect(left + 14f, top + 8f, 142f, 16f), "먼지통 비우는 중...",
                HudStyle.BodyStyle);
            HudStyle.Bar(new Rect(left + 14f, top + 28f, 142f, 8f), progress, HudStyle.Good);
            GUI.matrix = previousMatrix;
        }

        private void OnDrawGizmosSelected()
        {
            if (_suctionPoint == null)
                return;
            Gizmos.color = IsRunning ? Color.green : Color.yellow;
            Gizmos.DrawWireSphere(_suctionPoint.position, _suctionRadius);
            Gizmos.DrawRay(_suctionPoint.position, _suctionPoint.forward * _suctionRadius);
        }
    }
}
