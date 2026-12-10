using OverCleaning.InGame;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 소파에 앉아 쉬는 동안 입력이 없으면 캐릭터가 꾸벅꾸벅 졸고, 그만큼 화면 가장자리가 어두워지며 카메라가 다가간다.
    /// 조금 졸다가 잠깐 깨고, 다시 잠들면 화면이 다 검어진다.
    /// 무엇이든 입력하면 어느 때든 깜짝 놀라 깨고, 다시 가만히 있으면 처음부터 되풀이한다.
    /// 내 화면에서만 보인다.
    /// </summary>
    public sealed class DozeOverlay : MonoBehaviour
    {
        [Tooltip("졸음만큼 짙어지는 가장자리 그림.")]
        [SerializeField] private Image _vignette;
        [Tooltip("졸음만큼 화면 전체를 어둡게 덮는 검은 판. 다 잠들면 화면이 검어진다.")]
        [SerializeField] private Image _blackout;

        [Header("타이밍(초)")]
        [Tooltip("입력이 없을 때 졸기 시작하기까지.")]
        [SerializeField] private float _idleDelay = 5f;
        [Tooltip("처음 졸며 빠져드는 시간.")]
        [SerializeField] private float _firstDozeDuration = 5f;
        [Tooltip("잠깐 깨어 있는 시간.")]
        [SerializeField] private float _awakeDuration = 2f;
        [Tooltip("다시 졸아 다 잠들기까지.")]
        [SerializeField] private float _deepSleepDuration = 5f;
        [Tooltip("졸음이 따라가는 빠르기(초당). 잠깐 깰 때 고개가 이만큼 빨리 든다.")]
        [SerializeField] private float _drowsinessSpeed = 5f;
        [Tooltip("깨어날 때 비네트와 카메라가 돌아오는 시간. 처음엔 빠르고 끝엔 느리다.")]
        [Min(0.01f)] [SerializeField] private float _wakeFadeDuration = 0.6f;

        [Header("졸음(0~1)")]
        [Tooltip("처음 졸 때 빠져드는 깊이.")]
        [Range(0f, 1f)] [SerializeField] private float _firstDozeDepth = 0.7f;
        [Tooltip("잠깐 깨었을 때 남는 졸음.")]
        [Range(0f, 1f)] [SerializeField] private float _awakeDepth = 0.1f;

        private PlayerModelFacing _facing;
        private float _idleTime;
        private float _drowsiness;
        private float _fadeFrom;
        private float _fadeStartTime = -10f;

        /// <summary>
        /// 화면(비네트와 카메라)에 보이는 졸음. 졸 때는 캐릭터와 같이 오르고, 깰 때는 천천히 빠진다.
        /// 내 캐릭터가 앉아 쉬지 않으면 0이다.
        /// </summary>
        public static float ScreenDrowsiness { get; private set; }

        private void OnDestroy() => ScreenDrowsiness = 0f;

        private void Update()
        {
            Chair chair = Chair.LocalResting;
            PlayerCharacter character = chair != null ? chair.SeatedCharacter : null;
            PlayerModelFacing facing = character != null ? character.GetComponent<PlayerModelFacing>() : null;
            if (facing != _facing)
            {
                if (_facing != null)
                    _facing.Drowsiness = 0f;
                _facing = facing;
                _idleTime = 0f;
                _drowsiness = 0f;
            }

            if (_facing != null)
            {
                if (HasInput())
                {
                    // 졸기 전이면 기다린 시간만 처음부터 다시 센다.
                    if (_idleTime >= _idleDelay)
                    {
                        _facing.Startle();
                        StartWakeFade();
                    }
                    _idleTime = 0f;
                    _drowsiness = 0f;
                }
                else
                {
                    float briefWakeTime = _idleDelay + _firstDozeDuration;
                    if (_idleTime < briefWakeTime && _idleTime + Time.deltaTime >= briefWakeTime)
                        StartWakeFade();
                    _idleTime += Time.deltaTime;
                    _drowsiness = Mathf.MoveTowards(_drowsiness, TargetDrowsiness(_idleTime - _idleDelay),
                        _drowsinessSpeed * Time.deltaTime);
                }
                _facing.Drowsiness = _drowsiness;
            }

            // 깨면 화면은 그때 보이던 만큼에서 천천히 빠지고, 다시 졸면 캐릭터를 따라 오른다.
            ScreenDrowsiness = Mathf.Max(_drowsiness, WakeFade());

            // 비네트와 검은 판은 화면 졸음을 그대로 따라 함께 짙어지고 옅어진다.
            SetAlpha(_vignette, ScreenDrowsiness);
            SetAlpha(_blackout, ScreenDrowsiness);
        }

        private void StartWakeFade()
        {
            _fadeFrom = ScreenDrowsiness;
            _fadeStartTime = Time.time;
        }

        /// <summary>깨어난 뒤 남은 화면 졸음. 처음엔 빠르게, 끝엔 느리게 빠진다.</summary>
        private float WakeFade()
        {
            float progress = Mathf.Clamp01((Time.time - _fadeStartTime) / _wakeFadeDuration);
            float remaining = 1f - progress;
            return _fadeFrom * remaining * remaining * remaining;
        }

        /// <summary>
        /// 졸기 시작한 뒤 시간에 따른 졸음. 빠져들다, 잠깐 깨고, 다시 다 잠든다.
        /// 빠져들 때는 처음엔 느리고 끝엔 빠르다.
        /// </summary>
        private float TargetDrowsiness(float time)
        {
            if (time < 0f)
                return 0f;
            if (time < _firstDozeDuration)
                return _firstDozeDepth * EaseIn(time / _firstDozeDuration);
            time -= _firstDozeDuration + _awakeDuration;
            if (time < 0f)
                return _awakeDepth;
            return Mathf.Lerp(_awakeDepth, 1f, EaseIn(time / _deepSleepDuration));
        }

        private static float EaseIn(float progress)
        {
            progress = Mathf.Clamp01(progress);
            return progress * progress * progress;
        }

        /// <summary>키를 누르거나 마우스를 움직이거나 누르거나 휠을 굴리면 입력이다.</summary>
        private static bool HasInput()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            return (keyboard != null && keyboard.anyKey.isPressed) ||
                   (mouse != null && (mouse.delta.ReadValue() != Vector2.zero ||
                                      mouse.scroll.ReadValue() != Vector2.zero ||
                                      mouse.leftButton.isPressed || mouse.rightButton.isPressed ||
                                      mouse.middleButton.isPressed));
        }

        private static void SetAlpha(Image image, float alpha)
        {
            image.enabled = alpha > 0f;
            Color color = image.color;
            color.a = alpha;
            image.color = color;
        }
    }
}
