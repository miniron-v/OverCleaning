using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>고정 카메라와 추적 카메라 모두 시점 계산이 끝난 뒤 화면을 흔든다.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class CameraShake : MonoBehaviour
    {
        private float _amplitude;
        private float _duration;
        private float _remaining;
        private Vector3 _restPosition;
        private bool _offsetApplied;

        public void Shake(float amplitude, float duration)
        {
            _amplitude = Mathf.Max(_amplitude, amplitude);
            _duration = Mathf.Max(_duration, duration);
            _remaining = Mathf.Max(_remaining, duration);
        }

        // 고정 카메라도 매 프레임 원래 자리에서 시작하도록 이전 변위를 걷어낸다.
        private void Update() => RestorePosition();

        private void OnDisable() => RestorePosition();

        private void RestorePosition()
        {
            if (!_offsetApplied)
                return;
            transform.position = _restPosition;
            _offsetApplied = false;
        }

        private void LateUpdate()
        {
            if (_remaining <= 0f)
                return;

            float falloff = _remaining / _duration;
            Vector2 offset = Random.insideUnitCircle * (_amplitude * falloff * falloff);
            _restPosition = transform.position;
            transform.position += transform.right * offset.x + transform.up * offset.y;
            _offsetApplied = true;

            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
                _amplitude = _duration = 0f;
        }
    }
}
