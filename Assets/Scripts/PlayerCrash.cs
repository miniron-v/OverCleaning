using OverCleaning.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 플레이어끼리 부딪치면 잠깐 기절한다. 들고 있던 물건을 그 자리에 떨어뜨리고,
    /// 몸에 붙어 있던 털먼지가 주변 바닥에 흩어진다. 달리는 차에 치이면 훨씬 멀리 튕겨난다.
    ///
    /// 부딪침은 각자 자기 캐릭터의 기기에서 재고, 한쪽이 보고하면 서버가 양쪽을 함께
    /// 기절시킨다. 기절한 모습(머리 위 별은 StunStars, 몸짓은 PlayerBodyMotion)은 모든 기기에서 그려야 하므로 이 컴포넌트는
    /// 자기 캐릭터가 아니어도 꺼지지 않고, 자기 것만 해야 하는 일은 안에서 가린다.
    /// </summary>
    public sealed class PlayerCrash : NetworkBehaviour
    {
        [Tooltip("부딪친 뒤 움직이지 못하는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _stunDuration = 1.2f;
        [Tooltip("물웅덩이에 미끄러져 넘어졌을 때 못 움직이는 시간(초). 길수록 더 오래 주르륵 밀려난다.")]
        [Min(0.1f)] [SerializeField] private float _slipStunDuration = 1.4f;
        [Tooltip("부딪친 반대쪽으로 튕겨나는 속도.")]
        [Min(0f)] [SerializeField] private float _knockbackSpeed = 3f;

        [Tooltip("물웅덩이에 들어선 속도에 이만큼 곱해 미끄러져 나간다. 클수록 더 멀리 날아간다.")]
        [Min(1f)] [SerializeField] private float _slipLaunchMultiplier = 2.2f;
        [Tooltip("천천히 들어서도 최소 이 속도로는 미끄러진다(m/s). 드라마틱하게 멀리 미끄러지게 한다.")]
        [Min(0f)] [SerializeField] private float _slipMinLaunchSpeed = 7f;
        [Tooltip("미끄러지는 속도가 1초에 줄어드는 비율. 부딪침 감쇠보다 작아 빙판처럼 멀리 미끄러진다.")]
        [Min(0.1f)] [SerializeField] private float _slipDamping = 1.6f;

        [Header("화면 흔들림")]
        [Tooltip("부딪치거나 미끄러질 때 내 화면을 흔드는 세기(튕겨나는 속도에 곱한다). 0이면 흔들지 않는다.")]
        [Min(0f)] [SerializeField] private float _shakeScale = 0.03f;
        [Tooltip("화면 흔들림이 잦아드는 시간(초).")]
        [Min(0f)] [SerializeField] private float _shakeDuration = 0.3f;

        /// <summary>화면 흔들림 세기의 하한·상한. 가벼운 충돌도 느껴지되 차에 치여도 과하지 않게 한다.</summary>
        private const float MinShake = 0.15f;
        private const float MaxShake = 0.9f;

        /// <summary>튕겨난 속도가 1초에 줄어드는 비율. 기절이 끝날 즈음이면 거의 멈춘다.</summary>
        private const float KnockbackDamping = 4f;

        /// <summary>지금 튕겨난(또는 미끄러지는) 속도에 걸린 감쇠. 부딪침과 미끄러짐이 다르다.</summary>
        private float _activeDamping = KnockbackDamping;

        /// <summary>
        /// 차에 치이면 튕겨나는 속도(m/s). 사람과 부딪칠 때보다 훨씬 빠르다.
        /// 차의 속도와 같은 빠르기로 튕겨나고, 20 ÷ 감쇠 4 = 약 5m로 차 길이(4.4m)보다 조금 더 날아간다.
        /// </summary>
        private const float CarKnockbackSpeed = 20f;
        [Tooltip("부딪칠 때 주변에 흩어질 털먼지 수. 흩어진 먼지는 다시 빨아들여야 한다.")]
        [Min(0)] [SerializeField] private int _furDustCount = 10;
        [Min(0.1f)] [SerializeField] private float _furDustRadius = 1.5f;

        /// <summary>서버가 정한다. 이 시각(서버 시간)까지 기절이다.</summary>
        private readonly NetworkVariable<double> _stunnedUntil = new NetworkVariable<double>();

        private PlayerMovement _playerMovement;
        private PlayerCharacter _character;
        private PlayerInteractor _interactor;
        private PlayerBodyMotion _bodyMotion;
        private Rigidbody _body;
        private DustField _dustField;
        private bool _movementFrozen;

        /// <summary>서버 확정이 도착하기 전까지의 로컬 예측. 없으면 확정이 오기까지
        /// 몇 프레임 동안 이동 코드가 튕겨난 속도를 덮어써 버린다.</summary>
        private float _predictedStunEndTime;

        /// <summary>납작하게 멈췄다가 튕겨날 속도와 그 시각. 멈춤 없이 튕겨나면 쓰지 않는다.</summary>
        private Vector3 _pendingKnockback;
        private float _knockbackStartTime;

        public bool IsStunned => IsSpawned && NetworkManager.ServerTime.Time < _stunnedUntil.Value;

        /// <summary>튕겨나거나 미끄러져 제 뜻대로 움직이지 못하는지. 주인은 서버 확정 전의 예측도 포함한다.</summary>
        public bool IsKnocked => IsMovementFrozen;

        private bool IsMovementFrozen => IsStunned || Time.time < _predictedStunEndTime;

        private void Awake()
        {
            _playerMovement = GetComponent<PlayerMovement>();
            _character = GetComponent<PlayerCharacter>();
            _interactor = GetComponent<PlayerInteractor>();
            _bodyMotion = GetComponent<PlayerBodyMotion>();
            _body = GetComponent<Rigidbody>();
        }

        private void Update() => UpdateMovementFrozen();

        private void UpdateMovementFrozen()
        {
            if (!IsOwner || _playerMovement == null)
                return;

            // 기절 동안 걷기와 상호작용을 멈춘다. 끝나면 돌려준다.
            bool frozen = IsMovementFrozen;
            if (frozen == _movementFrozen)
                return;
            _movementFrozen = frozen;
            _playerMovement.SetLocked(this, frozen);
            if (_interactor != null)
                _interactor.enabled = !frozen;
            if (frozen)
                _playerMovement.ResetInputState();
        }

        private void FixedUpdate()
        {
            if (!IsOwner || !_movementFrozen)
                return;

            // 부딪친 순간 잠깐 멈췄다가 튕겨난다.
            if (_knockbackStartTime > 0f)
            {
                bool isPausing = Time.time < _knockbackStartTime;
                _body.linearVelocity = isPausing ? Vector3.zero : _pendingKnockback;
                if (!isPausing)
                    _knockbackStartTime = 0f;
                return;
            }

            // 튕겨난 속도를 서서히 줄인다. 기절이 끝날 즈음이면 거의 멈춘다.
            float decay = Mathf.Exp(-_activeDamping * Time.fixedDeltaTime);
            Vector3 velocity = _body.linearVelocity;
            _body.linearVelocity = new Vector3(velocity.x * decay, velocity.y, velocity.z * decay);
        }

        private void OnCollisionEnter(Collision collision)
        {
            // 부딪침은 자기 캐릭터의 기기에서만 센다. 남의 캐릭터는 위치만 따라올 뿐이다.
            if (!IsSpawned || !IsOwner || IsMovementFrozen || collision.rigidbody == null)
                return;
            PlayerCrash other = collision.rigidbody.GetComponent<PlayerCrash>();
            if (other == null)
                return;

            // 부딪친 반대쪽으로 튕겨난다. 서버 확정을 기다리지 않고 바로 몸이 반응해야
            // 부딪친 느낌이 난다.
            Vector3 direction = _body.position - collision.rigidbody.position;
            ApplyKnockback(direction, _knockbackSpeed, _stunDuration, pause: PlayerBodyMotion.HitPause);
            _bodyMotion.PlayCrash(direction);

            ReportCrashRpc(other);
        }

        /// <summary>
        /// 둘이 부딪친 것이므로 서버가 양쪽을 함께 기절시킨다. 멈춰 있던 쪽의 기기에서는
        /// 상대가 튕겨나간 뒤의 위치만 받아 충돌이 아예 잡히지 않을 수 있기 때문에,
        /// 한쪽의 보고만으로 둘 다 처리한다. 양쪽이 다 보고하면 뒤의 것은 무시된다.
        /// </summary>
        [Rpc(SendTo.Server)]
        private void ReportCrashRpc(NetworkBehaviourReference otherReference, RpcParams rpcParams = default)
        {
            // 자기 캐릭터의 부딪침만 받아 준다.
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
                return;

            if (otherReference.TryGet(out PlayerCrash other))
            {
                ServerApplyCrash(_body.position - other._body.position, _knockbackSpeed);
                other.ServerApplyCrash(other._body.position - _body.position, other._knockbackSpeed);
            }
            else
            {
                ServerApplyCrash(Vector3.zero, _knockbackSpeed);
            }
        }

        /// <summary>
        /// 서버에서만 부른다. 치임은 운전자 화면에서 잡고 날아갈 방향도 거기서 정한다(Car).
        /// 치인 사람만 기절하고, 차와 운전자는 그대로 달린다.
        /// </summary>
        internal void ServerApplyCarHit(Vector3 direction)
        {
            ServerApplyCrash(direction, CarKnockbackSpeed);
        }

        /// <summary>
        /// 물웅덩이에 미끄러져 넘어졌다. 내 기기에서 부른다(웅덩이 판정이 내 발 밑이라서).
        /// 가던 방향 그대로 주르륵 밀려나며 잠깐 기절한다. 충돌과 달리 전적에 세지 않고
        /// 털먼지도 흩지 않는다 — 넘어진 것이지 부딪친 것이 아니다.
        /// </summary>
        public void RequestSlip(Vector3 slideVelocity)
        {
            if (!IsOwner || !IsSpawned || IsMovementFrozen || slideVelocity.sqrMagnitude < 0.01f)
                return;

            // 서버 확정을 기다리지 않고 바로 미끄러져야 밟은 느낌이 난다.
            // 들어선 속도에 배수를 곱하되 최소 속도는 보장해, 느리게 밟아도 쭈욱 멀리 미끄러진다.
            // 감쇠도 부딪침보다 작게 줘 빙판처럼 미끄러지다 벽이나 물건에 부딪쳐 멈춘다.
            float launchSpeed = Mathf.Max(slideVelocity.magnitude * _slipLaunchMultiplier, _slipMinLaunchSpeed);
            ApplyKnockback(slideVelocity, launchSpeed, _slipStunDuration, _slipDamping);
            _bodyMotion.PlaySlip();
            ReportSlipRpc();
            PlaySlipRpc();
        }

        /// <summary>넘어지는 몸짓을 다른 화면에서도 그린다.</summary>
        [Rpc(SendTo.NotMe)]
        private void PlaySlipRpc() => _bodyMotion.PlaySlip();

        [Rpc(SendTo.Server)]
        private void ReportSlipRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || IsStunned)
                return;

            _stunnedUntil.Value = NetworkManager.ServerTime.Time + _slipStunDuration;

            // 미끄러져도 든 것은 놓친다.
            CarriableItem heldItem = GetComponentInChildren<CarriableItem>();
            if (heldItem != null)
                heldItem.ServerForceDrop();
        }

        /// <summary>서버에서만 부른다. 기절시키고, 든 것을 떨어뜨리고, 털먼지를 흩는다.</summary>
        private void ServerApplyCrash(Vector3 knockbackDirection, float knockbackSpeed)
        {
            if (IsStunned)
                return;

            _stunnedUntil.Value = NetworkManager.ServerTime.Time + _stunDuration;

            // 전적에 더한다. 전적은 한 판 동안만 세므로 판이 없는 대기방에서는 세지 않는다.
            PlayerScore score = GetComponent<PlayerScore>();
            if (score != null && FindAnyObjectByType<GameRound>() != null)
                score.ServerAddCrash();

            // 들고 있던 것은 그 자리에 떨어뜨린다.
            CarriableItem heldItem = GetComponentInChildren<CarriableItem>();
            if (heldItem != null)
                heldItem.ServerForceDrop();

            // 모든 기기에서 충돌 당시의 캐릭터로 먼지 모양과 리뷰용 출처를 정한다.
            int characterIndex = _character != null ? _character.SelectedIndex : -1;
            PlayCrashRpc(_body.position, knockbackDirection, Random.Range(1, int.MaxValue), characterIndex);

            // 제 기기에서 충돌을 못 잡은 쪽도 튕겨나도록 주인에게 알린다.
            KnockbackRpc(knockbackDirection, knockbackSpeed);
        }

        [Rpc(SendTo.Owner)]
        private void KnockbackRpc(Vector3 direction, float speed)
        {
            // 제 기기에서 이미 예측으로 튕겨났으면 두 번 하지 않는다.
            if (Time.time < _predictedStunEndTime)
                return;
            // 차는 멈추지 않고 달려오므로 치이면 바로 날아간다.
            ApplyKnockback(direction, speed, _stunDuration,
                pause: speed > _knockbackSpeed ? 0f : PlayerBodyMotion.HitPause);
        }

        private void ApplyKnockback(Vector3 direction, float speed, float stunDuration, float damping = KnockbackDamping,
            float pause = 0f)
        {
            _activeDamping = damping;
            _predictedStunEndTime = Time.time + stunDuration;
            // RPC는 프레임 초반에 오므로 Update까지 기다리면 그 사이 이동 코드가 튕겨난 속도를 덮어쓴다.
            // 걷기를 막으면 걷던 속도가 멈추므로, 막은 뒤에 튕겨낸다.
            UpdateMovementFrozen();

            direction.y = 0f;
            _pendingKnockback = direction.normalized * speed;
            _knockbackStartTime = pause > 0f ? Time.time + pause : 0f;
            if (pause <= 0f && direction.sqrMagnitude > 0.000001f)
                _body.linearVelocity = _pendingKnockback;

            // 내 화면을 충격 세기에 비례해 잠깐 흔든다. 넉백은 내 기기에서만 일어나므로 내 카메라만 흔들린다.
            if (!IsOwner || _shakeScale <= 0f || _shakeDuration <= 0f)
                return;
            Camera camera = Camera.main;
            if (camera == null)
                return;
            if (!camera.TryGetComponent(out CameraShake shake))
                shake = camera.gameObject.AddComponent<CameraShake>();
            shake.Shake(Mathf.Clamp(speed * _shakeScale, MinShake, MaxShake), _shakeDuration);
        }

        /// <summary>
        /// 부딪친 몸짓을 모든 화면에서 그리고 털먼지를 흩는다. 털먼지는 모두의 바닥에 같은 자리로 흩어져야 한다. 시드로 맞춘다.
        /// 출처는 "Fur:캐릭터 이름"이다. 리뷰가 누구 털이 남았는지 말할 때 쓴다.
        /// </summary>
        [Rpc(SendTo.Everyone)]
        private void PlayCrashRpc(Vector3 center, Vector3 direction, int seed, int characterIndex)
        {
            _bodyMotion.PlayCrash(direction);
            if (_furDustCount <= 0)
                return;
            if (_dustField == null)
                _dustField = FindAnyObjectByType<DustField>();
            if (_dustField == null)
                return;

            Texture2D texture = null;
            string origin = DustField.FloorDustOrigin;
            if (_character != null && characterIndex >= 0 && characterIndex < _character.Count)
            {
                texture = _character.GetCrashDustTexture(characterIndex);
                origin = $"Fur:{_character.GetName(characterIndex)}";
            }
            _dustField.SpillDust(center, _furDustRadius, _furDustCount, seed, texture, origin);
        }
    }
}
