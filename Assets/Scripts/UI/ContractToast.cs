using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning
{
    /// <summary>
    /// 계약서에 도장을 찍듯 나타나는 안내 메시지. 거절은 붉은 도장으로 잠깐, 진행 상황은 검은 도장으로 계속 보여준다.
    /// </summary>
    public sealed class ContractToast : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private Image _border;
        [SerializeField] private TMP_Text _text;

        [SerializeField] private Color _errorColor = new Color(0.70f, 0.12f, 0.12f, 1f);
        [SerializeField] private Color _progressColor = new Color(0.13f, 0.11f, 0.09f, 1f);
        [SerializeField] private float _stampDuration = 0.12f;
        [SerializeField] private float _stampStartScale = 1.5f;
        [Tooltip("거절 메시지가 사라지기 전까지 보이는 시간(초).")]
        [SerializeField] private float _errorDuration = 2.5f;
        [SerializeField] private float _fadeDuration = 0.4f;

        private void Awake() => _group.alpha = 0f;

        // 창을 닫으면 코루틴이 끊기므로, 다시 열었을 때 남아 있지 않게 지운다.
        private void OnDisable() => _group.alpha = 0f;

        public void ShowError(string message) => Show(message, _errorColor, true);

        public void ShowProgress(string message) => Show(message, _progressColor, false);

        private void Show(string message, Color color, bool disappears)
        {
            _text.text = message;
            _text.color = color;
            _border.color = color;
            StopAllCoroutines();
            StartCoroutine(Stamp(disappears));
        }

        private IEnumerator Stamp(bool disappears)
        {
            for (float time = 0f; time < _stampDuration; time += Time.unscaledDeltaTime)
            {
                float progress = time / _stampDuration;
                _group.alpha = progress;
                transform.localScale = Vector3.one * Mathf.Lerp(_stampStartScale, 1f, progress);
                yield return null;
            }

            _group.alpha = 1f;
            transform.localScale = Vector3.one;
            if (!disappears)
                yield break;

            yield return new WaitForSecondsRealtime(_errorDuration);
            for (float time = 0f; time < _fadeDuration; time += Time.unscaledDeltaTime)
            {
                _group.alpha = 1f - time / _fadeDuration;
                yield return null;
            }

            _group.alpha = 0f;
        }
    }
}
