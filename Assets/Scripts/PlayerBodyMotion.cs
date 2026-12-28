using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 캐릭터의 동작에 맞춰 연기, 별, 잠꼬대 글자를 내고, 달리는 쪽으로 몸을 기울인다. 동작은 본 애니메이션 클립이 그린다.
    /// 달리는 방향과 보는 방향은 물건을 들면 달라지므로, 방향이 있는 기울기만 여기서 모델과 캐릭터 사이의 Body에 준다.
    /// 위치 변화만 보고 그려 다른 플레이어의 캐릭터도 똑같이 움직인다.
    /// PlayerModelFacing이 이번 프레임의 방향과 걷는지를 정한 뒤에 돈다.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class PlayerBodyMotion : MonoBehaviour
    {
        /// <summary>부딪친 순간 납작하게 멈춰 있는 시간(초). CrashBack·CrashForward 클립이 눌려 있는 시간이고, 튕겨나는 것도 이만큼 기다린다(PlayerCrash).</summary>
        public const float HitPause = 0.1f;

        /// <summary>이 시간 안에 또 부르면 같은 부딪침으로 본다. 넘어지는 클립의 길이와 같다.</summary>
        private const float CrashDuration = 1.25f;
        private const float SlipDuration = 1.45f;
        /// <summary>클립에서 몸이 바닥에 떨어지는 때(초).</summary>
        private const float CrashLandTime = 0.48f;
        private const float SlipLandTime = 0.4f;
        private const float SlipTrailEndTime = 1f;
        private const float SlipTrailInterval = 0.07f;

        private const float RunLean = 7f;

        private static readonly Sound[] Footsteps =
        {
            Sound.StepLeft, Sound.StepRight, Sound.StepLeftSoft,
            Sound.StepRightFirm, Sound.StepLeftFirm, Sound.StepRightSoft,
        };

        private const float SnoreInterval = 0.9f;
        private const float SnoreSoundInterval = 2.4f;
        private const float SnoreDrowsiness = 0.25f;

        [Tooltip("Model과 캐릭터 모델 사이의 축. 발이 기준점이다.")]
        [SerializeField] private Transform _body;

        private PlayerModelFacing _facing;
        private Vector3 _previousPosition;
        private Vector3 _moveDirection = Vector3.forward;
        private bool _wasWalking;
        private int _previousStep = -1;
        private Vector3 _lean;
        private float _fallTime = float.NegativeInfinity;
        private float _fallDuration;
        private float _landTime;
        private bool _isSlipping;
        private bool _hasLanded = true;
        private float _nextTrailTime;
        private float _nextSnoreTime;
        private float _nextSnoreSoundTime;

        private void Awake() => _facing = GetComponent<PlayerModelFacing>();

        private void OnEnable() => _previousPosition = transform.position;

        /// <summary>
        /// 부딪쳐 direction 쪽으로 튕겨난다. 주인은 예측으로 먼저, 서버 확정으로 또 부르므로 뒤의 것은 무시한다.
        /// </summary>
        public void PlayCrash(Vector3 direction)
        {
            if (Time.time - _fallTime < CrashDuration)
                return;

            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.000001f ? direction.normalized : -_facing.Forward;
            BeginFall(CrashDuration, CrashLandTime, false);
            SoundEffects.Play(Sound.Crash, transform.position, 0.82f, 0.25f);
            _facing.PlayCrash(direction);

            // 둘이 부딪치면 저마다 상대와 맞닿은 쪽에서 반씩 터뜨린다.
            Vector3 contact = transform.position - direction * 0.42f;
            CartoonEffects.PuffRing(contact + Vector3.up * 0.15f, 7, 0.25f, new Vector2(3.7f, 0.9f), 0.28f, 0.5f);
            CartoonEffects.StarBurst(contact + Vector3.up, 5, new Vector2(2.4f, 2.6f));
        }

        /// <summary>물웅덩이를 밟아 넘어진다.</summary>
        public void PlaySlip()
        {
            BeginFall(SlipDuration, SlipLandTime, true);
            SoundEffects.Play(Sound.Slip, transform.position);
            _facing.PlaySlip();
            CartoonEffects.PuffRing(transform.position + Vector3.up * 0.1f, 5, 0.1f, new Vector2(2.2f, 1.2f), 0.24f, 0.4f);
        }

        private void BeginFall(float duration, float landTime, bool isSlipping)
        {
            _fallTime = Time.time;
            _fallDuration = duration;
            _landTime = landTime;
            _isSlipping = isSlipping;
            _hasLanded = false;
        }

        /// <summary>먼지 뭉치를 던지는 몸짓.</summary>
        public void PlayThrow() => _facing.PlayThrow();

        /// <summary>먼지를 다 버리고 땀을 훔치며 한숨 돌린다.</summary>
        public void PlayCheer() => _facing.PlayCheer();

        private void LateUpdate()
        {
            Vector3 delta = Vector3.ProjectOnPlane(transform.position - _previousPosition, Vector3.up);
            _previousPosition = transform.position;

            float sinceFall = Time.time - _fallTime;
            bool isFalling = sinceFall < _fallDuration;
            bool isRunning = _facing.IsWalking && !_facing.IsAttached && !isFalling;
            if (isRunning && delta.sqrMagnitude > 0.000001f)
                _moveDirection = delta.normalized;

            if (isFalling)
                UpdateFall(sinceFall);
            else if (!_facing.IsAttached)
                UpdateSteps(isRunning, delta.magnitude);
            _wasWalking = isRunning;
            UpdateSnore();

            Vector3 lean = isRunning ? _moveDirection * RunLean : Vector3.zero;
            _lean = Vector3.Lerp(_lean, lean, 1f - Mathf.Exp(-12f * Time.deltaTime));
            Vector3 localLean = _body.parent.InverseTransformDirection(_lean);
            _body.localRotation = Quaternion.AngleAxis(localLean.magnitude, Vector3.Cross(Vector3.up, localLean));
        }

        private void UpdateSteps(bool isRunning, float distance)
        {
            if (_wasWalking && !isRunning)
                PuffStop();
            int step = isRunning ? _facing.StepIndex : -1;
            if (step >= 0 && step != _previousStep)
            {
                float speed = Time.deltaTime > 0f ? distance / Time.deltaTime : 0f;
                float volume = Mathf.Lerp(0.07f, 0.125f, speed / 5f);
                if (!_facing.IsOwner)
                    volume *= 0.6f;
                SoundEffects.Play(Footsteps[step % Footsteps.Length], transform.position, volume);
                PuffStep(step % 2 == 0 ? -0.14f : 0.14f);
            }
            _previousStep = step;
        }

        /// <summary>떨어지는 순간 바닥에서 연기가 퍼지고, 미끄러지는 동안에는 지나온 자리에 연기를 남긴다.</summary>
        private void UpdateFall(float time)
        {
            if (!_hasLanded && time >= _landTime)
            {
                _hasLanded = true;
                SoundEffects.Play(Sound.Land, transform.position, 0.55f, 0.16f);
                CartoonEffects.PuffRing(transform.position + Vector3.up * 0.1f, 8, 0.15f, new Vector2(3f, 0.5f), 0.28f, 0.45f);
                if (_isSlipping)
                    CartoonEffects.StarBurst(transform.position + Vector3.up * 0.4f, 4, new Vector2(2f, 2.4f));
            }
            if (!_isSlipping || !_hasLanded || time > SlipTrailEndTime || Time.time < _nextTrailTime)
                return;
            _nextTrailTime = Time.time + SlipTrailInterval;
            Vector3 side = Random.insideUnitSphere * 0.18f;
            side.y = 0.1f;
            CartoonEffects.Puff(transform.position + side, Vector3.up * 0.6f, 0.2f, 0.4f);
        }

        /// <summary>조는 동안 머리 위로 Z가 떠오른다. 깊이 잠들수록 커진다.</summary>
        private void UpdateSnore()
        {
            float drowsiness = _facing.Drowsiness;
            if (drowsiness < SnoreDrowsiness || Time.time < _nextSnoreTime)
                return;
            _nextSnoreTime = Time.time + SnoreInterval;
            if (Time.time >= _nextSnoreSoundTime)
            {
                _nextSnoreSoundTime = Time.time + SnoreSoundInterval;
                SoundEffects.Play(Sound.Snore, transform.position, 0.24f * drowsiness, 1.5f);
            }
            CartoonEffects.Snore(_facing.HeadPosition + Vector3.up * 0.45f, Mathf.Lerp(0.16f, 0.32f, drowsiness));
        }

        /// <summary>발 뒤로 연기를 남긴다. side는 이번에 디딘 발이다.</summary>
        private void PuffStep(float side)
        {
            Vector3 sideways = Vector3.Cross(Vector3.up, _moveDirection);
            Vector3 offset = _moveDirection * -0.3f + sideways * side + Vector3.up * 0.12f;
            CartoonEffects.Puff(transform.position + offset, _moveDirection * -0.8f + Vector3.up * 0.7f, 0.24f, 0.42f);
        }

        /// <summary>급히 멈추면 앞쪽으로 연기가 밀려난다.</summary>
        private void PuffStop()
        {
            // 스폰 직후 위치 보정만 일어난 경우에는 발을 디디지 않았다.
            if (_previousStep >= 0)
                SoundEffects.Play(Sound.Scuff, transform.position, _facing.IsOwner ? 0.075f : 0.045f, 0.2f);
            Vector3 sideways = Vector3.Cross(Vector3.up, _moveDirection);
            for (int index = -2; index <= 2; index++)
            {
                Vector3 offset = _moveDirection * 0.35f + sideways * (index * 0.12f) + Vector3.up * 0.1f;
                CartoonEffects.Puff(transform.position + offset,
                    _moveDirection * 2.4f + sideways * (index * 0.55f) + Vector3.up * 0.8f,
                    0.3f - Mathf.Abs(index) * 0.04f, 0.5f);
            }
        }

        /// <summary>amount에서 시작해 0으로 잦아드는 출렁임.</summary>
        internal static float Spring(float time, float amount, float frequency, float damping) =>
            amount * Mathf.Exp(-damping * time) * Mathf.Cos(frequency * 2f * Mathf.PI * time);
    }
}
