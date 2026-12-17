using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 캐릭터 모델을 실제로 이동한 방향으로 돌리되, 물건을 들었으면 그 물건 쪽을 본다.
    /// 루트를 돌리면 들고 있는 청소기가 충돌 검사 없이 함께 돌아가므로 모델만 돌린다.
    /// 이동은 위치 변화로, 든 물건은 자식 관계로 읽으므로 둘 다 입력 없이도
    /// 원격 플레이어가 같은 방향을 본다. 걷는 동작도 같은 위치 변화로 정한다.
    /// 조는 정도와 깜짝 깨는 순간은 주인이 정해 모두에게 알린다.
    /// </summary>
    public sealed class PlayerModelFacing : NetworkBehaviour
    {
        [Tooltip("돌릴 모델. 고를 수 있는 캐릭터 모델을 모두 자식으로 둔다.")]
        [SerializeField] private Transform _model;
        [Min(1f)] [SerializeField] private float _turnSpeed = 720f;

        [Header("졸기")]
        [Tooltip("다 잠들었을 때 앞으로 숙이는 각도.")]
        [SerializeField] private float _dozeTilt = 30f;
        [Tooltip("졸 때 좌우로 꾸벅이는 각도.")]
        [SerializeField] private float _dozeSway = 5f;
        [Tooltip("깜짝 놀라 튀어 오르는 높이와 시간(초).")]
        [SerializeField] private float _startleHeight = 0.35f;
        [Min(0.05f)] [SerializeField] private float _startleDuration = 0.35f;

        /// <summary>1초에 이만큼(m) 넘게 움직이면 걷는 동작을 한다. 걷는 속도(5)보다 한참 작다.</summary>
        private const float WalkingSpeed = 0.5f;

        private static readonly int IsWalkingId = Animator.StringToHash("IsWalking");

        private Animator _animator;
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

        /// <summary>앉아서 조는 정도. 0은 깨어 있음, 1은 다 잠듦. 앉은 동안만 모델을 숙인다. 주인만 바꿀 수 있다.</summary>
        public float Drowsiness
        {
            get => _drowsiness.Value;
            set
            {
                if (IsOwner)
                    _drowsiness.Value = value;
            }
        }

        private readonly NetworkVariable<float> _drowsiness =
            new NetworkVariable<float>(writePerm: NetworkVariableWritePermission.Owner);
        private Vector3 _modelLocalPosition;
        private float _startleTime = -10f;

        /// <summary>졸다가 깜짝 놀라 깬다. 앉은 자리에서 튀어 오르며 뒤로 젖힌다. 주인이 부르면 다른 화면에서도 놀란다.</summary>
        public void Startle()
        {
            _startleTime = Time.time;
            if (IsOwner)
                StartleRpc();
        }

        [Rpc(SendTo.NotMe)]
        private void StartleRpc() => _startleTime = Time.time;

        private void Awake()
        {
            _modelLocalPosition = _model.localPosition;
        }

        private void OnEnable()
        {
            _previousPosition = transform.position;
        }

        private void LateUpdate()
        {
            Vector3 delta = transform.position - _previousPosition;
            _previousPosition = transform.position;
            bool isWalking = FacingTarget == null &&
                             Vector3.ProjectOnPlane(delta, Vector3.up).magnitude > WalkingSpeed * Time.deltaTime;
            // 캐릭터를 바꾸면 켜진 모델이 달라지므로, 쓰던 동작이 꺼지면 켜진 모델의 것을 다시 찾는다.
            if (_animator == null || !_animator.isActiveAndEnabled)
                _animator = _model.GetComponentInChildren<Animator>();
            if (_animator != null)
                _animator.SetBool(IsWalkingId, isWalking);
            // 놀란 순간 1, 짧게 튀어 올랐다 내려앉으며 0이 된다.
            float startle = Mathf.Sin(Mathf.PI * Mathf.Clamp01((Time.time - _startleTime) / _startleDuration));
            if (SeatPoint != null)
                _model.position = SeatPoint.position + Vector3.up * (_startleHeight * startle);
            else
                _model.localPosition = _modelLocalPosition;
            if (FacingTarget != null)
            {
                // 앉은 자리를 축으로 졸수록 앞으로 숙이고 천천히 좌우로 꾸벅인다. 놀라면 뒤로 젖힌다.
                float doze = SeatPoint != null ? Drowsiness : 0f;
                Quaternion lean = Quaternion.Euler(doze * _dozeTilt - startle * 15f, 0f,
                    Mathf.Sin(Time.time * 1.5f) * _dozeSway * doze);
                _model.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(FacingTarget.forward, Vector3.up), Vector3.up) * lean;
                return;
            }

            // 함께 드는 물건(소파)을 잡고 있으면 그쪽이 먼저다. 잡은 목록이 동기화되는
            // 값이라 남의 화면에서도 잡은 사람이 물건을 바라본다.
            // 든 물건이 있으면 그쪽을 본다. 물건이 보는 방향을 정해 주면(청소기의 실제 방향)
            // 그 방향을 따르고, 아니면 물건이 놓인 쪽을 본다. 장착한 물건이 몸 중심에 붙어
            // 방향을 알 수 없을 때만 이동 방향을 그대로 쓴다.
            Vector3 direction = Vector3.zero;
            Transform lifted = IsSpawned ? CoopCarriable.FindLiftedBy(OwnerClientId) : null;
            if (lifted != null)
                direction = lifted.position - transform.position;
            CarriableItem heldItem = direction.sqrMagnitude < 0.000001f
                ? GetComponentInChildren<CarriableItem>()
                : null;
            if (heldItem != null)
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
    }
}
