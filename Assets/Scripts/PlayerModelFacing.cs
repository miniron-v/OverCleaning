using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 캐릭터 모델을 실제로 이동한 방향으로 돌리되, 물건을 들었으면 그 물건 쪽을 본다.
    /// 루트를 돌리면 들고 있는 청소기가 충돌 검사 없이 함께 돌아가므로 모델만 돌린다.
    /// 이동은 위치 변화로, 든 물건은 자식 관계로 읽으므로 둘 다 입력 없이도
    /// 원격 플레이어가 같은 방향을 본다. 걷는 동작도 같은 위치 변화로 정한다.
    /// 졸기 시작과 깨기, 깜짝 놀라는 순간만 주인이 모두에게 알리고, 조는 동작은 화면마다 애니메이션이 그린다.
    /// </summary>
    public sealed class PlayerModelFacing : NetworkBehaviour
    {
        [Tooltip("돌릴 모델. 고를 수 있는 캐릭터 모델을 모두 자식으로 둔다.")]
        [SerializeField] private Transform _model;
        [Min(1f)] [SerializeField] private float _turnSpeed = 720f;

        /// <summary>1초에 이만큼(m) 넘게 움직이면 걷는 동작을 한다. 걷는 속도(5)보다 한참 작다.</summary>
        private const float WalkingSpeed = 0.5f;

        /// <summary>달리는 동작을 원래 빠르기로 재생할 이동 속도(m/s). 느리게 걸으면 동작도 느려진다.</summary>
        private const float RunClipMoveSpeed = 5f;
        private const float RunSpeedDamping = 0.08f;

        /// <summary>한 바퀴에 두 걸음(Run 클립).</summary>
        private const int StepsPerRunLoop = 2;

        private const string HeadBoneName = "spine.006";
        /// <summary>머리 본(목 위)에서 머리 가운데까지(m).</summary>
        private const float HeadCenterHeight = 0.3f;

        private const int BodyLayer = 0;
        private const int ActionLayer = 2;

        private static readonly int RunStateId = Animator.StringToHash("Run");
        private static readonly int CrashBackStateId = Animator.StringToHash("CrashBack");
        private static readonly int CrashForwardStateId = Animator.StringToHash("CrashForward");
        private static readonly int SlipStateId = Animator.StringToHash("Slip");
        private static readonly int ThrowStateId = Animator.StringToHash("Throw");
        private static readonly int CheerStateId = Animator.StringToHash("Cheer");
        private static readonly int RunSpeedId = Animator.StringToHash("RunSpeed");
        private static readonly int IsSittingId = Animator.StringToHash("IsSitting");
        private static readonly int IsCarryingId = Animator.StringToHash("IsCarrying");
        private static readonly int IsWalkingId = Animator.StringToHash("IsWalking");
        private static readonly int IsDozingId = Animator.StringToHash("IsDozing");
        private static readonly int StartleId = Animator.StringToHash("Startle");
        private static readonly int DrowsinessId = Animator.StringToHash("Drowsiness");

        private Animator _animator;
        private Transform _head;
        private PlayerCrash _crash;
        private Vector3 _previousPosition;

        /// <summary>
        /// 정해지면 이동 방향 대신 이 대상과 같은 쪽을 바로 본다. 예: 차에 탄 동안의 차.
        /// 차 위에서 생기는 위치 변화는 걸은 방향이 아니기 때문이다.
        /// </summary>
        public Transform FacingTarget { get; set; }

        /// <summary>
        /// 정해지면 모델을 이 자리에 둔다. 예: 의자에 앉은 동안의 앉는 자리.
        /// 높이는 다른 화면에 전해지지 않으므로, 몸은 바닥에 둔 채 모델만 올려 모든 화면에서 같게 그린다.
        /// </summary>
        public Transform SeatPoint { get; set; }

        /// <summary>
        /// 앉아서 조는 정도. 0은 깨어 있음, 1은 다 잠듦. 조는 동작(Doze, Sleep 클립)의 Drowsiness 커브를 읽는다.
        /// 화면 효과가 캐릭터의 동작과 같은 때 짙어지게 한다.
        /// </summary>
        public float Drowsiness => _animator != null && _animator.isActiveAndEnabled ? _animator.GetFloat(DrowsinessId) : 0f;

        /// <summary>걷는 중인지. 튕겨나거나 앉거나 차에 탄 동안의 위치 변화는 걷는 것이 아니다.</summary>
        public bool IsWalking { get; private set; }

        /// <summary>의자나 차에 붙어 있는지.</summary>
        public bool IsAttached => FacingTarget != null || SeatPoint != null;

        /// <summary>물건을 혼자 들었거나 함께 들고 있는지.</summary>
        public bool IsCarrying { get; private set; }

        /// <summary>지금까지 디딘 걸음 수. 달리는 동작이 아니면 -1이다. 짝수면 왼발이다.</summary>
        public int StepIndex
        {
            get
            {
                if (_animator == null || !_animator.isActiveAndEnabled)
                    return -1;
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(BodyLayer);
                return state.shortNameHash == RunStateId ? Mathf.FloorToInt(state.normalizedTime * StepsPerRunLoop) : -1;
            }
        }

        /// <summary>머리 가운데. 넘어지거나 앉으면 함께 움직인다. 모델이 아직 없으면 서 있는 머리 높이다.</summary>
        public Vector3 HeadPosition =>
            _head != null ? _head.position + _head.up * HeadCenterHeight : transform.position + Vector3.up * 1.15f;

        /// <summary>모델이 보는 방향.</summary>
        public Vector3 Forward => _model.forward;

        /// <summary>졸고 있는지. 졸기 시작할 때와 깰 때만 바뀌므로, 졸음은 화면마다 같은 클립으로 그린다.</summary>
        public bool IsDozing => _isDozing.Value;

        private readonly NetworkVariable<bool> _isDozing =
            new NetworkVariable<bool>(writePerm: NetworkVariableWritePermission.Owner);
        private Vector3 _modelLocalPosition;

        /// <summary>졸다가 깜짝 놀라 깬다(Startle 클립). 주인이 부르면 다른 화면에서도 놀란다.</summary>
        public void Startle()
        {
            PlayStartle();
            if (IsOwner)
                StartleRpc();
        }

        [Rpc(SendTo.NotMe)]
        private void StartleRpc() => PlayStartle();

        private void PlayStartle()
        {
            if (_animator != null && _animator.isActiveAndEnabled)
                _animator.SetTrigger(StartleId);
        }

        /// <summary>direction 쪽으로 튕겨나 넘어진다. 등 쪽이면 엉덩방아를, 앞쪽이면 배로 넘어진다.</summary>
        public void PlayCrash(Vector3 direction) =>
            Play(Vector3.Dot(direction, Forward) > 0f ? CrashForwardStateId : CrashBackStateId, BodyLayer);

        /// <summary>발이 앞으로 솟구치며 미끄러져 넘어진다.</summary>
        public void PlaySlip() => Play(SlipStateId, BodyLayer);

        /// <summary>던지기와 한숨 돌리기는 상체만 써서 걸으면서도 한다.</summary>
        public void PlayThrow() => Play(ThrowStateId, ActionLayer);

        public void PlayCheer() => Play(CheerStateId, ActionLayer);

        private void Play(int stateId, int layer)
        {
            if (_animator != null && _animator.isActiveAndEnabled)
                _animator.CrossFadeInFixedTime(stateId, 0.03f, layer, 0f);
        }

        /// <summary>졸기 시작한다. 주인만 부를 수 있다.</summary>
        public void BeginDoze()
        {
            if (IsOwner)
                _isDozing.Value = true;
        }

        /// <summary>졸음에서 깬다. 주인만 부를 수 있다.</summary>
        public void EndDoze()
        {
            if (IsOwner)
                _isDozing.Value = false;
        }

        private void Awake()
        {
            _modelLocalPosition = _model.localPosition;
            _crash = GetComponent<PlayerCrash>();
        }

        private void OnEnable()
        {
            _previousPosition = transform.position;
        }

        private void LateUpdate()
        {
            Vector3 delta = transform.position - _previousPosition;
            _previousPosition = transform.position;
            bool isKnocked = _crash.IsKnocked;
            float moveDistance = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
            IsWalking = FacingTarget == null && !isKnocked && moveDistance > WalkingSpeed * Time.deltaTime;
            CoopCarriable lifted = IsSpawned ? CoopCarriable.FindLiftedBy(OwnerClientId) : null;
            CarriableItem heldItem = GetComponentInChildren<CarriableItem>();
            IsCarrying = lifted != null || heldItem != null;
            // 캐릭터를 바꾸면 켜진 모델이 달라지므로, 쓰던 동작이 꺼지면 켜진 모델의 것을 다시 찾는다.
            if (_animator == null || !_animator.isActiveAndEnabled)
            {
                _animator = _model.GetComponentInChildren<Animator>();
                _head = _animator != null ? FindBone(_animator.transform, HeadBoneName) : null;
            }
            if (_animator != null)
            {
                _animator.SetBool(IsWalkingId, IsWalking);
                if (IsWalking)
                    _animator.SetFloat(RunSpeedId, Mathf.Clamp(moveDistance / (Time.deltaTime * RunClipMoveSpeed), 0.5f, 1.5f),
                        RunSpeedDamping, Time.deltaTime);
                _animator.SetBool(IsCarryingId, IsCarrying);
                _animator.SetBool(IsSittingId, SeatPoint != null);
                // 앉은 동안만 존다.
                _animator.SetBool(IsDozingId, IsDozing && SeatPoint != null);
            }
            if (SeatPoint != null)
                _model.position = SeatPoint.position;
            else
                _model.localPosition = _modelLocalPosition;
            if (FacingTarget != null)
            {
                _model.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(FacingTarget.forward, Vector3.up), Vector3.up);
                return;
            }

            // 튕겨나는 동안은 부딪친 순간의 방향을 그대로 본다. 밀리는 쪽으로 돌아서면 걷는 것처럼 보인다.
            if (isKnocked)
                return;

            // 함께 드는 물건(소파)을 잡고 있으면 그쪽이 먼저다. 잡은 목록이 동기화되는
            // 값이라 남의 화면에서도 잡은 사람이 물건을 바라본다.
            // 든 물건이 있으면 그쪽을 본다. 물건이 보는 방향을 정해 주면(청소기의 실제 방향)
            // 그 방향을 따르고, 아니면 물건이 놓인 쪽을 본다. 장착한 물건이 몸 중심에 붙어
            // 방향을 알 수 없을 때만 이동 방향을 그대로 쓴다.
            Vector3 direction = Vector3.zero;
            if (lifted != null)
                direction = lifted.transform.position - transform.position;
            if (direction.sqrMagnitude < 0.000001f && heldItem != null)
            {
                direction = heldItem.HeldFacingDirection;
                if (direction.sqrMagnitude < 0.000001f)
                    direction = heldItem.transform.position - transform.position;
            }
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.000001f)
            {
                direction = delta;
                direction.y = 0f;
            }
            if (direction.sqrMagnitude < 0.000001f)
                return;

            Quaternion target = Quaternion.LookRotation(direction, Vector3.up);
            _model.rotation = Quaternion.RotateTowards(_model.rotation, target, _turnSpeed * Time.deltaTime);
        }

        private static Transform FindBone(Transform root, string boneName)
        {
            foreach (Transform bone in root.GetComponentsInChildren<Transform>())
            {
                if (bone.name == boneName)
                    return bone;
            }
            return null;
        }
    }
}
