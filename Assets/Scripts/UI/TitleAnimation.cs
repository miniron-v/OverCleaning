using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning
{
    /// <summary>
    /// 시작 화면 배경 연출. 엘리베이터 문이 한 번 열리고, 그 뒤의 햄스터는 그림을 번갈아 바꾸며 지글거린다.
    /// </summary>
    public sealed class TitleAnimation : MonoBehaviour
    {
        [SerializeField] private Image _hamster;
        [SerializeField] private Image _elevator;
        [SerializeField] private Sprite[] _hamsterFrames;
        [Tooltip("닫힌 문부터 순서대로. 다 지나가면 문을 숨긴다.")]
        [SerializeField] private Sprite[] _elevatorFrames;

        [Tooltip("문이 열리기 전에 닫힌 채로 보여주는 시간(초).")]
        [SerializeField] private float _closedDuration = 0.5f;
        [Tooltip("그림 한 장을 보여주는 시간(초). 문은 8프레임이라 0.125초면 1초에 걸쳐 열린다.")]
        [SerializeField] private float _frameDuration = 0.125f;

        private void Start()
        {
            StartCoroutine(OpenElevator());
            StartCoroutine(AnimateHamster());
        }

        private IEnumerator OpenElevator()
        {
            _elevator.sprite = _elevatorFrames[0];
            yield return new WaitForSeconds(_closedDuration);
            foreach (Sprite frame in _elevatorFrames)
            {
                _elevator.sprite = frame;
                yield return new WaitForSeconds(_frameDuration);
            }

            // 마지막 8번째 프레임은 문이 완전히 열린 빈 그림이다.
            _elevator.enabled = false;
        }

        private IEnumerator AnimateHamster()
        {
            for (int index = 0; ; index = (index + 1) % _hamsterFrames.Length)
            {
                _hamster.sprite = _hamsterFrames[index];
                yield return new WaitForSeconds(_frameDuration);
            }
        }
    }
}
