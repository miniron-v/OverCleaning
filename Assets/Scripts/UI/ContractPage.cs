using System;
using UnityEngine;

namespace OverCleaning
{
    /// <summary>
    /// 세로 A4 비율의 계약서 한 장. 평소에는 우측 하단의 서명란만 화면에 차도록 확대되어 있고,
    /// 서명을 마치면 카메라가 물러나듯 한 장 전체가 보이게 줄어든다.
    /// </summary>
    public sealed class ContractPage : MonoBehaviour
    {
        [Tooltip("종이에 속하지 않아 줄어드는 동안 숨기는 화면 UI.")]
        [SerializeField] private GameObject _overlay;
        [SerializeField] private float _zoomDuration = 1f;
        [Tooltip("클수록 처음에는 더 느리고 끝에서 더 빠르게 줄어든다. 1이면 일정한 속도.")]
        [SerializeField] private float _zoomAcceleration = 5f;
        [Tooltip("다 줄어들었을 때 화면 높이에서 종이가 차지하는 비율.")]
        [SerializeField] private float _heightRatio = 0.94f;

        private RectTransform _rect;
        private Vector2 _closeUpPosition;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _closeUpPosition = _rect.anchoredPosition;
        }

        /// <summary>도중에 canContinue가 거짓이 되면 서명란으로 돌아가고 그만둔다.</summary>
        public async Awaitable ZoomOutAsync(Func<bool> canContinue)
        {
            // 씬을 불러오느라 프레임이 끊겨도 연출을 건너뛰지 않도록 한 프레임의 시간을 제한한다.
            for (float time = 0f; time < _zoomDuration; time += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f))
            {
                if (!canContinue())
                {
                    Show(0f);
                    _overlay.SetActive(true);
                    return;
                }

                _overlay.SetActive(false);
                Show(time / _zoomDuration);
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }

            Show(1f);
        }

        /// <summary>0이면 서명란 확대, 1이면 종이 전체.</summary>
        private void Show(float progress)
        {
            float fullScale = ((RectTransform)_rect.parent).rect.height * _heightRatio / _rect.rect.height;
            // 배율을 지수로 바꿔야 멀어지는 속도가 고르게 보인다. 진행도를 거듭제곱해 느리게 시작해 갈수록 빨라지게 한다.
            float scale = Mathf.Pow(fullScale, Mathf.Pow(progress, _zoomAcceleration));
            _rect.localScale = new Vector3(scale, scale, 1f);
            _rect.anchoredPosition = _closeUpPosition * Mathf.InverseLerp(fullScale, 1f, scale);
        }
    }
}
