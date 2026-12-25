using OverCleaning.Lobby;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>기절한 동안 넘어진 머리를 따라다니며 그 위에서 별이 빙글빙글 돈다. 모든 기기에서 그린다.</summary>
    public sealed class StunStars : MonoBehaviour
    {
        private const float StarSize = 0.36f;
        private const float OrbitRadius = 0.5f;
        private const float GrowDuration = 0.12f;
        /// <summary>머리 가운데에서 별이 도는 높이까지(m).</summary>
        private const float HeightAboveHead = 0.5f;

        [SerializeField] private PlayerCrash _crash;
        [SerializeField] private Transform[] _stars;

        private PlayerModelFacing _facing;
        private float _scale;
        private Camera _camera;

        private void Awake() => _facing = _crash.GetComponent<PlayerModelFacing>();

        private void LateUpdate()
        {
            bool isShown = _crash.IsStunned && !HotelFloorCulling.IsHidden(transform.position);
            _scale = Mathf.MoveTowards(_scale, isShown ? 1f : 0f, Time.deltaTime / GrowDuration);
            if (_camera == null)
                _camera = Camera.main;

            Vector3 center = _facing.HeadPosition + Vector3.up * HeightAboveHead;
            for (int index = 0; index < _stars.Length; index++)
            {
                Transform star = _stars[index];
                star.gameObject.SetActive(_scale > 0f);
                if (_scale <= 0f || _camera == null)
                    continue;
                float angle = Time.time * 6f + index * Mathf.PI * 2f / _stars.Length;
                star.position = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * OrbitRadius;
                star.rotation = _camera.transform.rotation;
                star.localScale = Vector3.one * (StarSize * _scale);
            }
        }
    }
}
