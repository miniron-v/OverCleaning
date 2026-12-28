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
        [Tooltip("입력이 없을 때 졸기 시작하기까지. 조는 모습의 타이밍은 캐릭터의 Doze 클립이 정한다.")]
        [SerializeField] private float _idleDelay = 5f;
        [Tooltip("깨어날 때 비네트와 카메라가 돌아오는 시간. 처음엔 빠르고 끝엔 느리다.")]
        [Min(0.01f)] [SerializeField] private float _wakeFadeDuration = 0.6f;

        private PlayerModelFacing _facing;
        private float _idleTime;
        private float _fadeFrom;
        private float _fadeStartTime = -10f;
        private float _previousDrowsiness;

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
                    _facing.EndDoze();
                _facing = facing;
                _idleTime = 0f;
            }

            if (_facing != null)
            {
                // 네트워크로는 졸기 시작할 때와 깰 때만 알린다. 졸기 전의 입력은 기다린 시간만 처음부터 다시 센다.
                if (HasInput())
                {
                    if (_facing.IsDozing)
                    {
                        _facing.Startle();
                        _facing.EndDoze();
                        StartWakeFade();
                    }
                    _idleTime = 0f;
                }
                else
                {
                    _idleTime += Time.deltaTime;
                    if (_idleTime >= _idleDelay && !_facing.IsDozing)
                        _facing.BeginDoze();
                }
            }

            // 깨면 화면은 그때 보이던 만큼에서 천천히 빠지고, 다시 졸면 캐릭터를 따라 오른다.
            // 조는 도중 잠깐 깨는 때는 클립이 정하므로, 졸음이 떨어지기 시작하면 화면도 천천히 빠지게 한다.
            float drowsiness = _facing != null ? _facing.Drowsiness : 0f;
            bool isFading = Time.time - _fadeStartTime < _wakeFadeDuration;
            if (drowsiness < _previousDrowsiness && !isFading)
                StartWakeFade();
            _previousDrowsiness = drowsiness;
            ScreenDrowsiness = Mathf.Max(drowsiness, WakeFade());

            // 가장자리부터 어둡게 하고 깊이 잠들 때 화면 전체를 덮는다.
            SetAlpha(_vignette, ScreenDrowsiness);
            SetAlpha(_blackout, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, ScreenDrowsiness)));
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
