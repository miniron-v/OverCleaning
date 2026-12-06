using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 판이 끝난 뒤 손님이 남긴 리뷰 카드. 카드가 살짝 아래에서 떠오르며 나타나고,
    /// 별이 왼쪽부터 하나씩 쾅 하고 찍힌다. 받은 별 중 마지막 별 앞에서 가장 오래 뜸을 들이고, 뒤로 갈수록 카드가 더 크게 흔들린다.
    /// 내용은 별이 다 박힌 뒤 아래에서 떠오른다. 실제 시간으로 움직인다.
    /// 그림은 프리팹에서, 타이밍은 아래 값과 곡선으로 고친다.
    /// </summary>
    public sealed class ReviewCard : MonoBehaviour
    {
        [Header("그림")]
        [SerializeField] private GameObject _content;
        [SerializeField] private CanvasGroup _canvasGroup;
        [Tooltip("떠오르고 흔들리는 카드.")]
        [SerializeField] private RectTransform _card;
        [SerializeField] private RawImage _portrait;
        [Tooltip("프로필 사진이 없을 때 닉네임 첫 글자를 대신 보여 준다.")]
        [SerializeField] private TMP_Text _portraitInitial;
        [SerializeField] private TMP_Text _nicknameText;
        [SerializeField] private TMP_Text _commentText;
        [Tooltip("빈 자리 위에 찍히는 별. 왼쪽부터.")]
        [SerializeField] private RectTransform[] _stars = new RectTransform[0];
        [Tooltip("별이 박힐 때 퍼지는 번쩍임. 별과 같은 순서.")]
        [SerializeField] private Image[] _starFlashes = new Image[0];

        [Header("등장")]
        [SerializeField] private float _enterDuration = 0.4f;
        [Tooltip("처음에 아래로 내려가 있는 거리.")]
        [SerializeField] private float _enterOffset = 60f;
        [Tooltip("별이 다 박힌 뒤 내용이 떠오르기 시작할 때까지(초).")]
        [SerializeField] private float _commentDelay = 0.25f;
        [Tooltip("내용이 처음에 아래로 내려가 있는 거리.")]
        [SerializeField] private float _commentOffset = 24f;

        [Header("별")]
        [Tooltip("나타난 뒤 별 찍기를 시작할 때까지(초).")]
        [SerializeField] private float _starsStartDelay = 0.35f;
        [Tooltip("받은 별 중 마지막 별이 찍히기 전 뜸 들이는 시간(초). 별 개수와 상관없이 마지막 별이 가장 길다.")]
        [SerializeField] private float _lastStarWait = 0.6f;
        [Tooltip("마지막 별에서 앞으로 한 칸 갈 때마다 뜸이 이 배로 줄어든다.")]
        [SerializeField] private float _earlierStarWaitRatio = 0.55f;
        [Tooltip("찍히기 시작한 뒤 시간(초)에 따른 별 크기. 크게 내려와 박힌 뒤 출렁인다.")]
        [SerializeField] private AnimationCurve _stampScale = new AnimationCurve(
            new Keyframe(0f, 2.6f, 0f, 0f), new Keyframe(0.12f, 0.85f, -10f, 0f),
            new Keyframe(0.2f, 1.12f), new Keyframe(0.3f, 0.97f), new Keyframe(0.38f, 1f));
        [Tooltip("별이 박히는 순간(초). 이때부터 번쩍이고 카드가 흔들린다.")]
        [SerializeField] private float _stampImpactTime = 0.12f;
        [Tooltip("내려오며 돌아가 있던 각도.")]
        [SerializeField] private float _stampTilt = -30f;
        [SerializeField] private float _flashDuration = 0.35f;
        [SerializeField] private float _flashGrowth = 1f;

        [Header("카드 반동")]
        [Tooltip("별이 박힐 때 카드가 커지는 정도. 마지막 별일수록 세다.")]
        [SerializeField] private float _punchScale = 0.04f;
        [SerializeField] private float _shakeStrength = 7f;
        [Tooltip("받은 별 중 마지막 별이 박힐 때 반동에 곱한다.")]
        [SerializeField] private float _lastStarBoost = 1.8f;
        [Tooltip("반동이 잦아드는 빠르기.")]
        [SerializeField] private float _punchDamping = 12f;

        private Vector2 _cardPosition;
        private Vector2 _commentPosition;
        private float _startTime;
        private int _starCount;

        private void Awake()
        {
            _cardPosition = _card.anchoredPosition;
            _commentPosition = _commentText.rectTransform.anchoredPosition;
            _content.SetActive(false);
        }

        public void Show(string nickname, Texture2D portrait, int stars, string comment)
        {
            _nicknameText.text = nickname;
            _portrait.texture = portrait;
            _portrait.enabled = portrait != null;
            _portraitInitial.text = portrait == null && nickname.Length > 0 ? nickname.Substring(0, 1) : "";
            _commentText.text = comment;
            _starCount = Mathf.Clamp(stars, 0, _stars.Length);
            _startTime = Time.unscaledTime;
            _content.SetActive(true);
            Apply(0f);
        }

        private void Update()
        {
            if (_content.activeSelf)
                Apply(Time.unscaledTime - _startTime);
        }

        /// <summary>나타난 뒤 elapsed초의 모습으로 맞춘다.</summary>
        private void Apply(float elapsed)
        {
            float enter = EaseOut(elapsed / _enterDuration);
            _canvasGroup.alpha = enter;

            float punch = 0f;
            float allStampedTime = _starsStartDelay;
            // 별마다 뜸을 들인 뒤 찍고, 박히고 나서 다음 별의 뜸이 시작된다.
            // 뜸은 받은 별 중 마지막 별을 기준으로 앞으로 갈수록 짧다.
            float stampTime = _starsStartDelay;
            for (int index = 0; index < _stars.Length; index++)
            {
                if (index < _starCount)
                    stampTime += _lastStarWait * Mathf.Pow(_earlierStarWaitRatio, _starCount - 1 - index);
                float local = index < _starCount ? elapsed - stampTime : -1f;
                ApplyStar(index, local);

                float afterImpact = local - _stampImpactTime;
                if (afterImpact >= 0f)
                {
                    // 뒤의 별일수록, 받은 별 중 마지막이면 더 세게 흔든다.
                    float strength = Mathf.Lerp(0.5f, 1f, index / (float)Mathf.Max(1, _stars.Length - 1));
                    if (index == _starCount - 1)
                        strength *= _lastStarBoost;
                    punch = Mathf.Max(punch, strength * Mathf.Exp(-afterImpact * _punchDamping));
                }

                stampTime += _stampImpactTime;
                if (index == _starCount - 1)
                    allStampedTime = stampTime;
            }

            // 내용은 별이 다 박힌 뒤 카드처럼 아래에서 떠오른다.
            float comment = EaseOut((elapsed - allStampedTime - _commentDelay) / _enterDuration);
            _commentText.alpha = comment;
            _commentText.rectTransform.anchoredPosition = _commentPosition + Vector2.down * (_commentOffset * (1f - comment));

            Vector2 shake = new Vector2(
                Mathf.PerlinNoise(elapsed * 40f, 0f) - 0.5f,
                Mathf.PerlinNoise(0f, elapsed * 40f) - 0.5f) * (_shakeStrength * 2f * punch);
            _card.anchoredPosition = _cardPosition + Vector2.down * (_enterOffset * (1f - enter)) + shake;
            _card.localScale = Vector3.one * (1f + _punchScale * punch);
        }

        /// <summary>0에서 1로 빠르게 다가가다 부드럽게 멈춘다. 범위 밖은 0 또는 1이다.</summary>
        private static float EaseOut(float ratio) => 1f - Mathf.Pow(1f - Mathf.Clamp01(ratio), 3f);

        /// <summary>찍히기 시작한 뒤 local초의 별. 음수면 아직 빈 자리만 보인다.</summary>
        private void ApplyStar(int index, float local)
        {
            RectTransform star = _stars[index];
            star.gameObject.SetActive(local >= 0f);
            if (local >= 0f)
            {
                star.localScale = Vector3.one * _stampScale.Evaluate(local);
                star.localRotation = Quaternion.Euler(0f, 0f,
                    Mathf.Lerp(_stampTilt, 0f, Mathf.Clamp01(local / _stampImpactTime)));
            }

            Image flash = _starFlashes[index];
            float flashRatio = (local - _stampImpactTime) / _flashDuration;
            flash.enabled = flashRatio >= 0f && flashRatio < 1f;
            if (!flash.enabled)
                return;
            float eased = 1f - (1f - flashRatio) * (1f - flashRatio);
            flash.rectTransform.localScale = Vector3.one * (1f + _flashGrowth * eased);
            Color color = flash.color;
            color.a = 1f - flashRatio;
            flash.color = color;
        }
    }
}
