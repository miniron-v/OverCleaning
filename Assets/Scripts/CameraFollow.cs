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
    /// 올려다보다 바닥에 닿으면 바닥 위에 머물 만큼만 천천히 다가가고, 다시 내려다보면 원래 줌으로 돌아간다.
    /// 앉은 캐릭터를 가구 등이 거의 다 가리면 가린 것 앞까지 천천히 다가간다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Vector3 _offset = new Vector3(0f, 18f, -13f);
        [Min(0.1f)] [SerializeField] private float _smoothTime = 0.15f;

        [Tooltip("앉고 일어날 때 카메라가 도는 속도(초당 도). 많이 돌아야 하는 자리일수록 오래 걸린다.")]
        [Min(1f)] [SerializeField] private float _seatTurnSpeed = 60f;

        [Tooltip("소파에 앉았을 때 처음 내려다보는 각도(수평이 0). 마우스를 움직이면 아래 둘러보는 각도로 옮겨 간다. 거리는 아래 줌이 정한다.")]
        [Range(-89f, 89f)] [SerializeField] private float _seatedStartPitch = 15f;

        [Tooltip("앉아서 마우스를 화면 끝에 두었을 때 지면과 수평인 방향에서 캐릭터 둘레를 도는 각도. x는 좌우, y는 위아래.")]
        [SerializeField] private Vector2 _seatedOrbitAngle = new Vector2(30f, 15f);

        [Tooltip("앉아서 마우스를 움직이거나 휠을 굴렸을 때 카메라가 따라오는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _seatedLookSmoothTime = 0.6f;

        [Tooltip("앉아서 휠로 바꾸는 줌의 끝. 화면 세로에서 x는 가장 멀리서 캐릭터 전체가, y는 가장 가까이서 얼굴이 차지하는 비율. 앉으면 가장 멀리서 시작한다. 가장 멀리서 둘러봐도 로비 벽 안에 머물 만큼 가까워야 한다.")]
        [SerializeField] private Vector2 _seatedScreenRatio = new Vector2(0.5f, 0.8f);

        [Tooltip("줌을 맞출 캐릭터 키와 얼굴 크기(m).")]
        [Min(0.01f)] [SerializeField] private float _characterHeight = 1.7f;
        [Min(0.01f)] [SerializeField] private float _faceHeight = 1f;

        [Tooltip("앉은 자리에서 얼굴 가운데까지의 높이(m). 가까이 당길수록 화면 가운데가 몸 가운데에서 얼굴로 옮겨 간다.")]
        [Min(0f)] [SerializeField] private float _faceCenterHeight = 1.1f;

        [Tooltip("휠 한 칸에 바뀌는 줌. 가장 멀리가 0, 가장 가까이가 1.")]
        [Min(0.01f)] [SerializeField] private float _seatedZoomStep = 0.05f;

        [Tooltip("앉아서 다 잠들었을 때 다가가는 거리(m). 졸수록 이만큼까지 다가가고, 깨면 휠로 정한 거리로 돌아간다. 가장 가까운 줌보다 다가가지는 않는다.")]
        [Min(0f)] [SerializeField] private float _dozeApproachDistance = 2f;

        [Tooltip("앉아서 올려다볼 때 카메라가 바닥(캐릭터 발 높이)에서 떨어져 있는 최소 높이(m). 닿으면 이 높이에 머물 만큼만 다가간다.")]
        [Min(0f)] [SerializeField] private float _floorClearance = 0.2f;

        [Tooltip("앉아서 캐릭터가 이 비율 이상 가려지면 벽처럼 여겨 가린 것 앞까지 다가간다. 조금 가린 정도로는 다가가지 않는다.")]
        [Range(0f, 1f)] [SerializeField] private float _occludedRatio = 0.8f;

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

        /// <summary>서 있으면 0, 앉아 있으면 1. 앉고 일어날 때 그 사이를 천천히 오간다.</summary>
        private float _seatBlend;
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
        /// <summary>바닥에 막혀 줌으로 정한 거리보다 다가간 거리(m). 막힌 만큼을 천천히 따라간다.</summary>
        private float _floorApproach;
        private float _floorApproachVelocity;
        /// <summary>캐릭터를 거의 다 가린 것 앞으로 나오려고 다가간 거리(m). 막힌 만큼을 천천히 따라간다.</summary>
        private float _obstacleApproach;
        private float _obstacleApproachVelocity;

        /// <summary>가려졌는지 볼 때 캐릭터 키를 나눠 살피는 점 수.</summary>
        private const int OcclusionSamples = 5;
        /// <summary>가린 것 앞으로 나올 때 그 면에서 더 띄우는 거리(m).</summary>
        private const float ObstacleClearance = 0.2f;

        // 부딪침·미끄러짐 때 주는 화면 흔들림. 자리는 매 프레임 새로 구하므로 더한 변위를 걷어낼 필요가 없다.
        private float _shakeAmplitude;
        private float _shakeRemaining;
        private float _shakeDuration;

        public Transform Target { get; set; }

        /// <summary>넓게 볼지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsWide { get; set; }

        /// <summary>차에 탔는지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsRiding { get; set; }

        private static bool IsSeated => Chair.LocalResting != null;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _normalFieldOfView = _camera.fieldOfView;
            _focus = transform.position - _offset;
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
            float closeness = Mathf.Log(SeatedDistance() / FarDistance) / Mathf.Log(NearDistance / FarDistance);
            float focusHeight = _seatHeight + Mathf.Lerp(_characterHeight * 0.5f, _faceCenterHeight, closeness);
            Vector3 focusTarget = Target.position + Vector3.up * (focusHeight * Mathf.SmoothStep(0f, 1f, _seatBlend));
            _focus = Vector3.SmoothDamp(_focus, focusTarget, ref _velocity, _smoothTime);
            ApplyView();
            transform.position += UpdateShake();
        }

        /// <summary>
        /// 각도와 거리를 정한 뒤 가운데 둘 점에서 그만큼 물러난다. 앉고 일어날 때와 둘레를 돌 때도
        /// 각도와 거리만 바뀌므로 캐릭터는 늘 화면 가운데에 있다.
        /// </summary>
        private void ApplyView()
        {
            Vector3 normalAngles = Quaternion.LookRotation(-_offset).eulerAngles;
            float blend = Mathf.SmoothStep(0f, 1f, _seatBlend);
            float pitch = Mathf.LerpAngle(normalAngles.x, _seatedLook.x, blend);
            float yaw = Mathf.LerpAngle(normalAngles.y, _seatFacingYaw + _seatedLook.y, blend);
            float distance = Mathf.Lerp(_offset.magnitude, SeatedDistance(), blend);

            // 올려다보다 카메라가 바닥에 닿으면 바닥 위에 머물 만큼만 둘러보는 속도로 천천히 다가가고,
            // 다 다가가기 전에는 지금 거리에서 바닥에 닿지 않는 각도까지만 내려간다. 다시 내려다보면 천천히 멀어진다.
            if (Target != null)
            {
                float heightAboveFloor = Mathf.Max(0f, _focus.y - Target.position.y - _floorClearance);
                float descent = Mathf.Sin(-pitch * Mathf.Deg2Rad);
                float targetApproach = descent > 0f ? Mathf.Max(0f, distance - heightAboveFloor / descent) : 0f;
                _floorApproach = Mathf.SmoothDamp(_floorApproach, targetApproach, ref _floorApproachVelocity, _seatedLookSmoothTime);
                distance = Mathf.Max(0.1f, distance - _floorApproach);
                pitch = Mathf.Max(pitch, -Mathf.Asin(Mathf.Clamp01(heightAboveFloor / distance)) * Mathf.Rad2Deg);
            }

            // 다가가기 전 자리에서 가려졌는지 보므로, 다가간 뒤 안 가려졌다고 다시 물러나지 않는다.
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            float targetObstacleApproach = IsSeated && Target != null ? ObstacleApproach(rotation, distance) : 0f;
            _obstacleApproach = Mathf.SmoothDamp(_obstacleApproach, targetObstacleApproach, ref _obstacleApproachVelocity, _seatedLookSmoothTime);
            distance = Mathf.Max(0.1f, distance - _obstacleApproach);

            transform.rotation = rotation;
            transform.position = _focus - transform.forward * distance;
        }

        /// <summary>
        /// 이 각도와 거리에서 앉은 캐릭터가 거의 다 가려지면, 가린 것 중 캐릭터 쪽 면 앞까지 다가갈 거리. 아니면 0.
        /// 캐릭터 키를 몇 점으로 나눠 각 점에서 카메라 쪽으로 선을 긋고, 막힌 점의 비율로 가려진 정도를 잰다.
        /// </summary>
        private float ObstacleApproach(Quaternion rotation, float distance)
        {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 cameraPosition = _focus - forward * distance;
            int blockedCount = 0;
            float approach = 0f;
            for (int i = 0; i < OcclusionSamples; i++)
            {
                float height = _seatHeight + _characterHeight * (i + 0.5f) / OcclusionSamples;
                Vector3 point = Target.position + Vector3.up * height;
                if (!Physics.Linecast(point, cameraPosition, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                blockedCount++;
                approach = Mathf.Max(approach, Vector3.Dot(hit.point - cameraPosition, forward) + ObstacleClearance);
            }

            return blockedCount >= OcclusionSamples * _occludedRatio ? approach : 0f;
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
            bool isSeated = IsSeated;
            if (isSeated && Target != null)
            {
                Transform seat = Chair.LocalResting.Seat;
                _seatHeight = seat.position.y - Target.position.y;
                _seatFacingYaw = seat.eulerAngles.y + 180f;
            }
            // 평소 시점과 앉은 시점 사이의 각도만큼 걸리게 해, 어느 자리든 같은 속도로 돈다.
            Quaternion normalRotation = Quaternion.LookRotation(-_offset);
            Quaternion seatedRotation = Quaternion.Euler(_seatedLook.x, _seatFacingYaw + _seatedLook.y, 0f);
            float turnAngle = Mathf.Max(1f, Quaternion.Angle(normalRotation, seatedRotation));
            _seatBlend = Mathf.MoveTowards(_seatBlend, isSeated ? 1f : 0f, Time.deltaTime * _seatTurnSpeed / turnAngle);
            // 앉아 쉬는 동안은 마우스 위치로만 둘러보므로 커서를 숨긴다.
            Cursor.visible = !isSeated;

            Vector2 targetLook = new Vector2(_seatedStartPitch, 0f);
            Mouse mouse = Mouse.current;
            if (isSeated && mouse != null)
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
