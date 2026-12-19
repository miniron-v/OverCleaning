using OverCleaning.Lobby;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 자기 캐릭터를 일정한 거리에서 따라간다. 차에 타도 캐릭터가 좌석에 실제로 앉아 있으므로 그대로 따라간다.
    /// 대상은 자기 캐릭터가 스폰될 때 정해진다.
    /// 넓은 곳에서는 시야각을 키워 더 멀리 보여주고, 차에 타면 더 키운다.
    /// 소파에 앉으면 천천히 낮게 내려와 소파가 어느 쪽을 향하든 캐릭터를 정면에서 본다. 앉은 동안은 커서를 숨기고, 마우스를 움직이면
    /// 지면과 수평인 방향을 기준으로 마우스가 있는 쪽으로 캐릭터 둘레를 조금 돌고, 마우스 휠로 가까이 당기거나 멀리 뺀다. 앉아서 졸면 졸음만큼 다가간다.
    /// 올려다보다 카메라가 바닥에 닿으면 각도가 멈추고, 줌으로 다가갈수록 더 밑에서 올려다볼 수 있다.
    /// 앉은 동안 카메라는 벽을 넘지 않게 벽 앞까지 다가가고, 천장 아래에 머물 만큼만 내려다본다. 가구에 가려지는 것은 그대로 둔다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Vector3 _offset = new Vector3(0f, 18f, -13f);
        [Min(0.1f)] [SerializeField] private float _smoothTime = 0.15f;

        [Tooltip("앉고 일어날 때 카메라가 도는 것, 낮아지는 것, 다가가는 것이 함께 걸리는 시간(초). 앉았다 바로 일어나거나 다른 자리에 앉아도 그때 자리에서 다시 이만큼 걸린다.")]
        [Min(0.1f)] [SerializeField] private float _seatDuration = 2f;

        [Tooltip("소파에 앉았을 때 처음 내려다보는 각도(수평이 0). 마우스를 움직이면 아래 둘러보는 각도로 옮겨 간다. 거리는 아래 줌이 정한다.")]
        [Range(-89f, 89f)] [SerializeField] private float _seatedStartPitch = 15f;

        [Tooltip("앉아서 마우스를 화면 끝에 두었을 때 지면과 수평인 방향에서 캐릭터 둘레를 도는 각도. x는 좌우, y는 위아래.")]
        [SerializeField] private Vector2 _seatedOrbitAngle = new Vector2(30f, 15f);

        [Tooltip("앉아서 마우스를 움직이거나 휠을 굴렸을 때 카메라가 따라오는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _seatedLookSmoothTime = 0.6f;

        [Tooltip("앉아서 휠로 바꾸는 줌의 끝. 화면 세로에서 x는 가장 멀리서 캐릭터 전체가, y는 가장 가까이서 얼굴이 차지하는 비율. 앉으면 가장 멀리서 시작한다. 벽에 막히면 벽 앞까지 다가간다.")]
        [SerializeField] private Vector2 _seatedScreenRatio = new Vector2(0.3f, 0.8f);

        [Tooltip("줌을 맞출 캐릭터 키와 얼굴 크기(m).")]
        [Min(0.01f)] [SerializeField] private float _characterHeight = 1.7f;
        [Min(0.01f)] [SerializeField] private float _faceHeight = 1f;

        [Tooltip("앉은 자리에서 얼굴 가운데까지의 높이(m). 가까이 당길수록 화면 가운데가 몸 가운데에서 얼굴로 옮겨 간다.")]
        [Min(0f)] [SerializeField] private float _faceCenterHeight = 1.1f;

        [Tooltip("휠 한 칸에 바뀌는 줌. 가장 멀리가 0, 가장 가까이가 1.")]
        [Min(0.01f)] [SerializeField] private float _seatedZoomStep = 0.05f;

        [Tooltip("앉아서 다 잠들었을 때 다가가는 거리(m). 졸수록 이만큼까지 다가가고, 깨면 휠로 정한 거리로 돌아간다. 가장 가까운 줌보다 다가가지는 않는다.")]
        [Min(0f)] [SerializeField] private float _dozeApproachDistance = 2f;

        [Tooltip("앉아서 올려다볼 때 카메라가 바닥(캐릭터 발 높이)에서 떨어져 있는 최소 높이(m). 닿으면 더 올려다보지 못한다.")]
        [Min(0f)] [SerializeField] private float _floorClearance = 0.2f;

        [Tooltip("앉아서 카메라가 넘지 않을 벽과 천장의 레이어. 가구는 넣지 않아, 소파 등에 가려지는 것은 그대로 둔다.")]
        [SerializeField] private LayerMask _seatedWallLayers;

        [Tooltip("넓게 볼 때의 시야각. 평소 시야각은 카메라에 설정된 값이다.")]
        [Range(1f, 179f)] [SerializeField] private float _wideFieldOfView = 45f;

        [Tooltip("차에 탔을 때의 시야각. 넓게 볼 때보다 우선한다.")]
        [Range(1f, 179f)] [SerializeField] private float _ridingFieldOfView = 60f;

        [Tooltip("시야각이 바뀌는 속도(초당 도).")]
        [Min(1f)] [SerializeField] private float _zoomSpeed = 60f;

        private Camera _camera;
        private float _normalFieldOfView;
        /// <summary>화면 가운데에 둘 점. 대상을 조금 늦게 따라간다.</summary>
        private Vector3 _focus;
        private Vector3 _velocity;

        /// <summary>앉아 쉬는 의자. 서 있으면 null. 바뀌면 카메라가 지금 자리에서 새 시점으로 옮겨 가기 시작한다.</summary>
        private Chair _seatedChair;
        /// <summary>앉거나 일어나며 옮겨 가는 진행도. 시작하면 0, 다 옮겨 가면 1.</summary>
        private float _seatProgress = 1f;
        /// <summary>마지막으로 그린 시점. x는 위아래 각도, y는 좌우 각도, z는 가운데 둘 점에서의 거리.</summary>
        private Vector3 _view;
        /// <summary>옮겨 가기 시작할 때의 시점. 앉다 말고 일어나도 그 자리에서 이어 가 튀지 않는다.</summary>
        private Vector3 _fromView;
        /// <summary>가운데 둘 점을 몸 위로 올린 높이(m)와, 옮겨 가기 시작할 때의 그 높이.</summary>
        private float _focusHeight;
        private float _fromFocusHeight;
        /// <summary>마지막으로 앉은 자리의 높이. 일어나는 동안에도 이 높이에서 바닥으로 천천히 내려온다.</summary>
        private float _seatHeight;
        /// <summary>마지막으로 앉은 자리에서 캐릭터 얼굴을 마주 보는 방향. 어느 쪽을 향한 자리든 정면에서 본다.</summary>
        private float _seatFacingYaw;
        /// <summary>앉아서 보는 각도. x는 위아래(수평이 0), y는 앉은 방향에서 좌우로 돈 각도.</summary>
        private Vector2 _seatedLook;
        private Vector2 _seatedLookVelocity;
        /// <summary>앉은 뒤 마우스를 움직였는지. 움직이기 전에는 앉은 방향 그대로 살짝 위에서 본다.</summary>
        private bool _isSeatedLooking;
        /// <summary>앉아서 휠로 정한 줌. 가장 멀리가 0, 가장 가까이가 1.</summary>
        private float _zoom;
        private float _targetZoom;
        private float _zoomVelocity;
        /// <summary>옮겨 가기 시작한 방향에서 새 방향까지 도는 각도(도). 도는 동안 지난 값을 이어 가 도는 쪽이 뒤집히지 않게 한다. 시작하면 NaN.</summary>
        private float _seatTurn;
        /// <summary>벽에 막혀 벽 앞까지 다가간 거리(m). 막힌 만큼을 천천히 따라간다.</summary>
        private float _wallApproach;
        private float _wallApproachVelocity;

        /// <summary>카메라를 벽과 천장에서 띄우는 거리(m). 가까운 클립면이 벽을 뚫지 않을 만큼이다.</summary>
        private const float WallClearance = 0.4f;

        // 부딪침·미끄러짐 때 주는 화면 흔들림. 자리는 매 프레임 새로 구하므로 더한 변위를 걷어낼 필요가 없다.
        private float _shakeAmplitude;
        private float _shakeRemaining;
        private float _shakeDuration;

        public Transform Target { get; set; }

        /// <summary>넓게 볼지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsWide { get; set; }

        /// <summary>차에 탔는지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsRiding { get; set; }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _normalFieldOfView = _camera.fieldOfView;
            _focus = transform.position - _offset;
            _view = _fromView = NormalView;
        }

        /// <summary>서 있을 때의 시점. 위에서 비스듬히 내려다본다.</summary>
        private Vector3 NormalView
        {
            get
            {
                Vector3 angles = Quaternion.LookRotation(-_offset).eulerAngles;
                return new Vector3(angles.x, angles.y, _offset.magnitude);
            }
        }

        /// <summary>대상이 순간이동했을 때 따라 미끄러지지 않고 바로 그 자리로 옮긴다.</summary>
        public void SnapToTarget()
        {
            if (Target == null)
                return;
            _focus = Target.position;
            _velocity = Vector3.zero;
            ApplyView();
        }

        private void LateUpdate()
        {
            float fieldOfView = IsRiding ? _ridingFieldOfView : IsWide ? _wideFieldOfView : _normalFieldOfView;
            _camera.fieldOfView = Mathf.MoveTowards(_camera.fieldOfView, fieldOfView, _zoomSpeed * Time.deltaTime);

            UpdateSeatedView();
            if (Target == null)
                return;

            // 대상(몸)은 앉아도 바닥에 있고 모델만 자리 높이로 올라가므로, 앉은 만큼 그 높이를 더해 모델을 가운데 둔다.
            // 멀리서는 몸 가운데를, 가까이 당길수록 얼굴을 화면 가운데에 둔다.
            float focusHeight = 0f;
            if (_seatedChair != null)
            {
                float closeness = Mathf.Log(SeatedDistance() / FarDistance) / Mathf.Log(NearDistance / FarDistance);
                focusHeight = _seatHeight + Mathf.Lerp(_characterHeight * 0.5f, _faceCenterHeight, closeness);
            }
            _focusHeight = Mathf.Lerp(_fromFocusHeight, focusHeight, Mathf.SmoothStep(0f, 1f, _seatProgress));
            Vector3 focusTarget = Target.position + Vector3.up * _focusHeight;
            _focus = Vector3.SmoothDamp(_focus, focusTarget, ref _velocity, _smoothTime);
            ApplyView();
            transform.position += UpdateShake();
        }

        /// <summary>
        /// 각도와 거리를 정한 뒤 가운데 둘 점에서 그만큼 물러난다. 앉고 일어날 때와 둘레를 돌 때도
        /// 각도와 거리만 바뀌므로 캐릭터는 늘 화면 가운데에 있다.
        /// 앉은 시점을 먼저 방 안에 맞춘 뒤 옮겨 가기 시작한 시점과 섞는다. 앉고 일어나며 도는 도중의 각도로 벽을 살피면
        /// 지나는 길의 벽과 천장에 끌려 다가갔다가 물러나기 때문이다.
        /// </summary>
        private void ApplyView()
        {
            Vector3 view = NormalView;
            if (_seatedChair != null && Target != null)
            {
                view = new Vector3(_seatedLook.x, _seatFacingYaw + _seatedLook.y, SeatedDistance());
                FitSeatedView(ref view.x, view.y, ref view.z);
            }
            else
            {
                // 서 있으면 벽에 막혀 다가간 거리를 비워, 다음에 앉을 때 지난번 거리에서 물러나며 시작하지 않게 한다.
                _wallApproach = _wallApproachVelocity = 0f;
            }

            float blend = Mathf.SmoothStep(0f, 1f, _seatProgress);
            float pitch = Mathf.LerpAngle(_fromView.x, view.x, blend);
            // 새 방향이 시작 방향의 거의 정반대면 마우스로 조금만 돌려도 더 가까운 쪽이 바뀐다.
            // 가까운 쪽을 매번 새로 고르면 도는 도중 반대쪽으로 순간이동하므로, 옮겨 가기 시작할 때 도는 쪽을 정해 끝까지 이어 간다.
            // 어느 쪽으로 돌든 벽 밖을 지나면 그 벽은 안에서만 보이는 면(InteriorSurface)이라 가리지 않는다.
            float turn = Mathf.DeltaAngle(_fromView.y, view.y);
            if (float.IsNaN(_seatTurn))
                _seatTurn = turn;
            turn += 360f * Mathf.Round((_seatTurn - turn) / 360f);
            _seatTurn = turn;
            float yaw = _fromView.y + turn * blend;
            // 거리를 곱으로 섞어 캐릭터가 화면에서 늘 같은 배율로 커진다. 더하기로 섞으면 끝에 몰려 훅 다가간다.
            float distance = _fromView.z * Mathf.Pow(view.z / _fromView.z, blend);
            _view = new Vector3(pitch, yaw, distance);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.position = _focus - transform.forward * distance;
        }

        /// <summary>앉은 시점의 각도와 거리를 바닥 위, 천장 아래, 벽 안에 맞춘다. 가구는 살피지 않으므로 소파 등에 가려지는 것은 그대로 둔다.</summary>
        private void FitSeatedView(ref float pitch, float yaw, ref float distance)
        {
            // 올려다보다 카메라가 바닥에 닿으면 더 내려가지 않고 각도가 멈춘다. 줌으로 다가가면 더 밑에서 올려다볼 수 있다.
            float heightAboveFloor = Mathf.Max(0f, _focus.y - Target.position.y - _floorClearance);
            pitch = Mathf.Max(pitch, -Mathf.Asin(Mathf.Clamp01(heightAboveFloor / distance)) * Mathf.Rad2Deg);

            // 천장 아래에 머물 만큼만 내려다본다. 거리를 줄이면 가장 멀리 본 줌이 천장 높이에 묶이므로 각도를 줄인다.
            if (Physics.Raycast(_focus, Vector3.up, out RaycastHit ceiling, distance, _seatedWallLayers,
                    QueryTriggerInteraction.Ignore))
                pitch = Mathf.Min(pitch, Mathf.Asin(Mathf.Clamp01((ceiling.distance - WallClearance) / distance)) * Mathf.Rad2Deg);

            // 벽을 넘지 않게 벽 앞까지 다가간다. 벽 밖이 비치지 않게 다가갈 때는 바로, 물러날 때는 천천히 따라간다.
            float targetWallApproach = 0f;
            if (Physics.SphereCast(_focus, WallClearance * 0.75f, Quaternion.Euler(pitch, yaw, 0f) * Vector3.back,
                    out RaycastHit wall, distance, _seatedWallLayers, QueryTriggerInteraction.Ignore))
                targetWallApproach = distance - wall.distance;
            if (targetWallApproach >= _wallApproach)
            {
                _wallApproach = targetWallApproach;
                _wallApproachVelocity = 0f;
            }
            else
            {
                _wallApproach = Mathf.SmoothDamp(_wallApproach, targetWallApproach, ref _wallApproachVelocity, _seatedLookSmoothTime);
            }
            distance = Mathf.Max(0.1f, distance - _wallApproach);
        }

        /// <summary>앉아서 가장 멀리 볼 때의 거리. 캐릭터 전체가 화면 세로에서 정한 비율을 차지한다.</summary>
        private float FarDistance => DistanceForScreenRatio(_characterHeight, _seatedScreenRatio.x);

        /// <summary>앉아서 가장 가까이 볼 때의 거리. 얼굴이 화면 세로에서 정한 비율을 차지한다.</summary>
        private float NearDistance => DistanceForScreenRatio(_faceHeight, _seatedScreenRatio.y);

        /// <summary>지금 시야각에서 크기 size(m)인 것이 화면 세로의 ratio만큼 차지하는 거리.</summary>
        private float DistanceForScreenRatio(float size, float ratio) =>
            size / (ratio * 2f * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad));

        /// <summary>
        /// 휠로 정한 줌의 거리에서 졸음만큼 다가간 거리. 휠 한 칸이 늘 같은 비율로 당기도록 거리를 곱으로 나눈다.
        /// 졸아도 가장 가까운 줌보다 다가가지 않는다.
        /// </summary>
        private float SeatedDistance()
        {
            float far = FarDistance;
            float near = NearDistance;
            float distance = far * Mathf.Pow(near / far, _zoom) - _dozeApproachDistance * DozeOverlay.ScreenDrowsiness;
            return Mathf.Max(near, distance);
        }

        /// <summary>
        /// 앉은 정도와 마우스로 돌린 각도, 휠로 바꾼 거리를 천천히 따라가게 한다.
        /// 일어나면 모두 처음으로 돌아간다.
        /// </summary>
        private void UpdateSeatedView()
        {
            // 앉거나 일어나거나 다른 자리에 앉으면, 지금 보이는 시점에서 새 시점으로 늘 같은 시간 동안 옮겨 간다.
            // 옮겨 가는 도중이어도 처음부터 다시 세므로 일찍 끝나지 않고, 새 자리의 방향이 한 번에 섞이지도 않는다.
            if (Chair.LocalResting != _seatedChair)
            {
                _seatedChair = Chair.LocalResting;
                _seatProgress = 0f;
                _fromView = _view;
                _fromFocusHeight = _focusHeight;
                _seatTurn = float.NaN;
            }
            bool isSeated = _seatedChair != null;
            if (isSeated && Target != null)
            {
                Transform seat = _seatedChair.Seat;
                _seatHeight = seat.position.y - Target.position.y;
                _seatFacingYaw = seat.eulerAngles.y + 180f;
            }
            _seatProgress = Mathf.MoveTowards(_seatProgress, 1f, Time.deltaTime / _seatDuration);
            // 앉아 쉬는 동안은 마우스 위치로만 둘러보므로 커서를 숨긴다.
            Cursor.visible = !isSeated;

            // 다 앉기 전에는 둘러보기와 휠을 받지 않아, 다가가는 도중에 목표가 바뀌지 않게 한다.
            bool hasLanded = isSeated && _seatProgress >= 1f;
            Vector2 targetLook = new Vector2(_seatedStartPitch, 0f);
            Mouse mouse = Mouse.current;
            if (hasLanded && mouse != null)
            {
                if (mouse.delta.ReadValue() != Vector2.zero)
                    _isSeatedLooking = true;
                if (_isSeatedLooking)
                {
                    // 지면과 수평인 방향을 기준으로 위아래를 같은 만큼 돌아 캐릭터 아래와 위를 똑같이 볼 수 있다.
                    // 마우스를 오른쪽에 두면 카메라가 왼쪽으로, 위에 두면 아래로 돈다.
                    Vector2 position = mouse.position.ReadValue();
                    float horizontal = Mathf.Clamp(position.x / Screen.width * 2f - 1f, -1f, 1f);
                    float vertical = Mathf.Clamp(position.y / Screen.height * 2f - 1f, -1f, 1f);
                    targetLook = new Vector2(-vertical * _seatedOrbitAngle.y, horizontal * _seatedOrbitAngle.x);
                }
                // 휠 한 칸의 값은 기기마다 달라 방향만 쓴다. 위로 굴리면 가까이 당긴다.
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f)
                    _targetZoom = Mathf.Clamp01(_targetZoom + Mathf.Sign(scroll) * _seatedZoomStep);
            }
            else
            {
                _targetZoom = 0f;
                _isSeatedLooking = false;
            }

            _seatedLook = Vector2.SmoothDamp(_seatedLook, targetLook, ref _seatedLookVelocity, _seatedLookSmoothTime);
            _zoom = Mathf.SmoothDamp(_zoom, _targetZoom, ref _zoomVelocity, _seatedLookSmoothTime);
        }

        /// <summary>
        /// 화면을 잠깐 흔든다. 부딪치거나 미끄러질 때 충격을 더한다. 흔들림은 시간이 지나며 잦아든다.
        /// 이미 흔들리는 중이면 더 센 쪽과 더 긴 쪽을 택한다.
        /// </summary>
        public void Shake(float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f)
                return;
            _shakeAmplitude = Mathf.Max(_shakeAmplitude, amplitude);
            _shakeDuration = Mathf.Max(_shakeDuration, duration);
            _shakeRemaining = Mathf.Max(_shakeRemaining, duration);
        }

        /// <summary>남은 흔들림을 줄이고 이번 프레임에 더할 흔들림 변위를 돌려준다.</summary>
        private Vector3 UpdateShake()
        {
            if (_shakeRemaining <= 0f)
                return Vector3.zero;
            _shakeRemaining -= Time.deltaTime;
            if (_shakeRemaining <= 0f)
            {
                _shakeAmplitude = 0f;
                _shakeDuration = 0f;
                return Vector3.zero;
            }

            // 끝날수록 약해진다. 화면 평면(카메라의 좌우·상하)으로 작게 떨어 흔든다.
            float falloff = _shakeRemaining / _shakeDuration;
            float strength = _shakeAmplitude * falloff * falloff;
            Vector2 random = Random.insideUnitCircle;
            return (transform.right * random.x + transform.up * random.y) * strength;
        }
    }
}
