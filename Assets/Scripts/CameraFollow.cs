using OverCleaning.Lobby;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 자기 캐릭터를 일정한 거리에서 따라간다. 차에 타도 캐릭터가 좌석에 실제로 앉아 있으므로 그대로 따라간다.
    /// 대상은 자기 캐릭터가 스폰될 때 정해진다.
    /// 넓은 곳에서는 시야각을 키워 더 멀리 보여주고, 차에 타면 더 키운다.
    /// 소파에 앉으면 천천히 낮게 내려와 캐릭터를 더 옆에서 본다. 앉은 동안은 마우스가 있는 쪽으로
    /// 캐릭터 둘레를 조금 돌고, 마우스 휠로 가까이 당기거나 멀리 뺀다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Vector3 _offset = new Vector3(0f, 18f, -13f);
        [Min(0.1f)] [SerializeField] private float _smoothTime = 0.15f;

        [Tooltip("소파에 앉았을 때의 거리. 앉은 동안은 이 자리에서 대상을 바라본다.")]
        [SerializeField] private Vector3 _seatedOffset = new Vector3(0f, 9f, -12f);

        [Tooltip("앉고 일어날 때 카메라가 옮겨 가는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _seatTransitionTime = 1f;

        [Tooltip("앉아서 마우스를 화면 끝에 두었을 때 캐릭터 둘레를 도는 각도. x는 좌우, y는 위아래.")]
        [SerializeField] private Vector2 _seatedOrbitAngle = new Vector2(15f, 10f);

        [Tooltip("앉아서 마우스를 움직이거나 휠을 굴렸을 때 카메라가 따라오는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _seatedLookSmoothTime = 0.6f;

        [Tooltip("앉아서 휠로 바꿀 수 있는 거리 배율. x가 가장 가까이, y가 가장 멀리.")]
        [SerializeField] private Vector2 _seatedDistanceRange = new Vector2(0.6f, 1.4f);

        [Tooltip("휠 한 칸에 바뀌는 거리 배율.")]
        [Min(0.01f)] [SerializeField] private float _seatedDistanceStep = 0.1f;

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
        private Vector2 _orbit;
        private Vector2 _orbitVelocity;
        private float _distanceScale = 1f;
        private float _targetDistanceScale = 1f;
        private float _distanceScaleVelocity;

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
            Vector3 focusTarget = Target.position + Vector3.up * (_seatHeight * Mathf.SmoothStep(0f, 1f, _seatBlend));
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
            Vector3 seatedAngles = Quaternion.LookRotation(-_seatedOffset).eulerAngles;
            float blend = Mathf.SmoothStep(0f, 1f, _seatBlend);
            // 마우스를 오른쪽에 두면 카메라가 왼쪽으로, 위에 두면 아래로 돈다.
            float pitch = Mathf.LerpAngle(normalAngles.x, seatedAngles.x - _orbit.y * _seatedOrbitAngle.y, blend);
            float yaw = Mathf.LerpAngle(normalAngles.y, seatedAngles.y + _orbit.x * _seatedOrbitAngle.x, blend);
            float distance = Mathf.Lerp(_offset.magnitude, _seatedOffset.magnitude * _distanceScale, blend);

            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.position = _focus - transform.forward * distance;
        }

        /// <summary>
        /// 앉은 정도와 마우스로 돌린 각도, 휠로 바꾼 거리를 천천히 따라가게 한다.
        /// 일어나면 모두 처음으로 돌아간다.
        /// </summary>
        private void UpdateSeatedView()
        {
            bool isSeated = IsSeated;
            if (isSeated && Target != null)
                _seatHeight = Chair.LocalResting.Seat.position.y - Target.position.y;
            _seatBlend = Mathf.MoveTowards(_seatBlend, isSeated ? 1f : 0f, Time.deltaTime / _seatTransitionTime);

            Vector2 targetOrbit = Vector2.zero;
            Mouse mouse = Mouse.current;
            if (isSeated && mouse != null)
            {
                Vector2 position = mouse.position.ReadValue();
                targetOrbit = new Vector2(Mathf.Clamp(position.x / Screen.width * 2f - 1f, -1f, 1f),
                    Mathf.Clamp(position.y / Screen.height * 2f - 1f, -1f, 1f));
                // 휠 한 칸의 값은 기기마다 달라 방향만 쓴다. 위로 굴리면 가까이 당긴다.
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f)
                    _targetDistanceScale = Mathf.Clamp(_targetDistanceScale - Mathf.Sign(scroll) * _seatedDistanceStep,
                        _seatedDistanceRange.x, _seatedDistanceRange.y);
            }
            else
            {
                _targetDistanceScale = 1f;
            }

            _orbit = Vector2.SmoothDamp(_orbit, targetOrbit, ref _orbitVelocity, _seatedLookSmoothTime);
            _distanceScale = Mathf.SmoothDamp(_distanceScale, _targetDistanceScale, ref _distanceScaleVelocity,
                _seatedLookSmoothTime);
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
