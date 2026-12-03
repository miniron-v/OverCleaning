using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 자기 캐릭터를 일정한 거리에서 따라간다. 차에 타도 캐릭터가 좌석에 실제로 앉아 있으므로 그대로 따라간다.
    /// 대상은 자기 캐릭터가 스폰될 때 정해진다.
    /// 넓은 곳에서는 시야각을 키워 더 멀리 보여주고, 차에 타면 더 키운다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Vector3 _offset = new Vector3(0f, 18f, -13f);
        [Min(0.1f)] [SerializeField] private float _smoothTime = 0.15f;

        [Tooltip("넓게 볼 때의 시야각. 평소 시야각은 카메라에 설정된 값이다.")]
        [Range(1f, 179f)] [SerializeField] private float _wideFieldOfView = 45f;

        [Tooltip("차에 탔을 때의 시야각. 넓게 볼 때보다 우선한다.")]
        [Range(1f, 179f)] [SerializeField] private float _ridingFieldOfView = 60f;

        [Tooltip("시야각이 바뀌는 속도(초당 도).")]
        [Min(1f)] [SerializeField] private float _zoomSpeed = 60f;

        private Camera _camera;
        private float _normalFieldOfView;
        private Vector3 _velocity;

        // 부딪침·미끄러짐 때 주는 화면 흔들림. 이번 프레임에 더한 변위는 다음 프레임에 걷어낸다.
        private float _shakeAmplitude;
        private float _shakeRemaining;
        private float _shakeDuration;
        private Vector3 _appliedShake;

        public Transform Target { get; set; }

        /// <summary>넓게 볼지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsWide { get; set; }

        /// <summary>차에 탔는지. 바꾸면 시야각이 부드럽게 따라간다.</summary>
        public bool IsRiding { get; set; }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _normalFieldOfView = _camera.fieldOfView;
        }

        /// <summary>대상이 순간이동했을 때 따라 미끄러지지 않고 바로 그 자리로 옮긴다.</summary>
        public void SnapToTarget()
        {
            if (Target == null)
                return;
            transform.position = Target.position + _offset;
            _velocity = Vector3.zero;
            _appliedShake = Vector3.zero;
        }

        private void LateUpdate()
        {
            float fieldOfView = IsRiding ? _ridingFieldOfView : IsWide ? _wideFieldOfView : _normalFieldOfView;
            _camera.fieldOfView = Mathf.MoveTowards(_camera.fieldOfView, fieldOfView, _zoomSpeed * Time.deltaTime);

            if (Target == null)
                return;

            // 지난 프레임에 더한 흔들림을 걷어내고 실제 따라갈 자리를 먼저 구한다.
            transform.position -= _appliedShake;
            transform.position = Vector3.SmoothDamp(transform.position, Target.position + _offset,
                ref _velocity, _smoothTime);
            _appliedShake = UpdateShake();
            transform.position += _appliedShake;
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
