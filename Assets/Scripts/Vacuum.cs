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
        [Tooltip("보는 쪽으로 도는 속도(도/초).")]
        [Min(30f)] [SerializeField] private float _turnSpeed = 420f;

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
        private CapsuleCollider _holderCollider;
        private AudioSource _motor;
        private float _motorSpeed;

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

        /// <summary>든 사람의 모델은 청소기가 도는 방향을 따라간다.</summary>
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
            StopMotor();
            _storedDust.OnValueChanged -= OnStoredDustChanged;
            base.OnNetworkDespawn();
        }

        protected override void OnCarryChanged()
        {
            // 들었을 때는 플레이어의 캡슐만 이동을 막고, 바닥에 놓으면 다시 고체가 된다.
            if (IsHeld)
            {
                if (_holderCollider != null)
                    Physics.IgnoreCollision(_bodyCollider, _holderCollider, false);
                _holderCollider = HolderBody.GetComponent<CapsuleCollider>();
            }
            _bodyCollider.enabled = !IsHeld;
            UpdateRunning();
        }

        private void FixedUpdate()
        {
            if (IsHeld || _holderCollider == null)
                return;

            // 놓을 자리가 없거나 동기화 중 몸과 겹쳤다면 놓은 사람만 빠져나갈 때까지 충돌을 미룬다.
            Rigidbody body = _holderCollider.attachedRigidbody;
            bool overlaps = Physics.ComputePenetration(_bodyCollider, transform.position, transform.rotation,
                _holderCollider, body.position, body.rotation, out _, out _);
            Physics.IgnoreCollision(_bodyCollider, _holderCollider, overlaps);
            if (!overlaps)
                _holderCollider = null;
        }

        private void LateUpdate()
        {
            if (IsServer && _serverEmptying)
                UpdateServerEmptying();

            UpdateRunning();
            UpdateSuction();
            UpdateMotor();
        }

        private void UpdateMotor()
        {
            // 먼지통을 비우는 동안은 다른 화면에서도 모터가 잦아든다.
            bool running = IsSpawned && IsRunning && !IsEmptying && !GameRound.HasEnded;
            if (!running && _motorSpeed <= 0f)
                return;

            if (_motor == null)
            {
                _motor = gameObject.AddComponent<AudioSource>();
                _motor.playOnAwake = false;
                _motor.clip = SoundEffects.Load(Sound.VacuumMotor);
                _motor.loop = true;
            }

            _motorSpeed = Mathf.MoveTowards(_motorSpeed, running ? 1f : 0f, Time.deltaTime * 6f);
            if (_motorSpeed <= 0f)
            {
                StopMotor();
                return;
            }

            float balance = SoundEffects.GetBalance(Camera.main, SuctionPosition, out float pan);
            _motor.panStereo = pan;
            _motor.volume = 0.18f * _motorSpeed * balance * SoundSettings.EffectsVolume;
            _motor.pitch = Mathf.Lerp(0.62f, 1f, _motorSpeed);
            if (!_motor.isPlaying)
                _motor.Play();
        }

        private void StopMotor()
        {
            _motorSpeed = 0f;
            if (_motor != null)
                _motor.Stop();
        }

        private void OnDisable()
        {
            StopMotor();
            UpdateRunning();
            if (_dustField != null)
                _dustField.CancelSuctionFor(this);
        }

        /// <summary>이동 방향으로 돌고, 벽 가까이에서는 노즐을 몸쪽으로 당긴다.</summary>
        public override void AimAt(Vector3 facingDirection)
        {
            if (!IsHeld || !IsOwner || facingDirection.sqrMagnitude < 0.000001f)
                return;

            Quaternion target = Quaternion.LookRotation(facingDirection, Vector3.up);
            Quaternion rotation = Quaternion.RotateTowards(transform.rotation, target, _turnSpeed * Time.fixedDeltaTime);
            Vector3 forward = rotation * Vector3.forward;
            Vector3 scale = transform.lossyScale;
            Vector3 halfExtents = Vector3.Scale(_bodyCollider.size, scale) * 0.5f;
            Vector3 center = Vector3.Scale(_bodyCollider.center, scale);
            Vector3 start = HolderBody.position + Vector3.up * center.y;
            int count = Physics.BoxCastNonAlloc(start, halfExtents, forward, _castBuffer,
                rotation, center.z, _obstacleLayers, QueryTriggerInteraction.Ignore);
            float reach = count == _castBuffer.Length ? 0f : center.z;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _castBuffer[index];
                if (!IsIgnoredCollider(hit.collider, HolderBody))
                    reach = Mathf.Min(reach, Mathf.Max(0f, hit.distance - 0.01f));
            }

            transform.rotation = rotation;
            transform.localPosition = Quaternion.Inverse(HolderBody.rotation) * (forward * (reach - center.z));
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
            if (newCount > previousCount)
                SoundEffects.Play(IsFull ? Sound.VacuumFull : Sound.Suction, SuctionPosition,
                    IsFull ? 0.55f : 0.32f, 0.12f);
            if (newCount == 0)
                _suctionElapsedTime = 0f;
            // 담긴 먼지는 쓰레기통에 비울 때만 줄어든다.
            if (newCount < previousCount && _trashCan != null)
                PlayEmptyingEffect(newCount == 0);
            UpdateRunning();
            UpdateNozzleColor();
        }

        private void PlayEmptyingEffect(bool isFinished)
        {
            if (!isFinished)
            {
                _trashCan.PlayGulp();
                return;
            }

            _trashCan.PlayBigGulp();
            if (HolderBody != null)
                HolderBody.GetComponent<PlayerBodyMotion>().PlayCheer();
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
