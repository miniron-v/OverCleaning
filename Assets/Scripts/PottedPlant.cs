using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 제자리로 옮겨 놓아야 하는 화분. 들면 놓을 자리가 빛나는 사각형으로 보이고,
    /// 그 근처에서 내려놓으면 자리에 딱 맞춰 놓인다. 놓인 뒤에도 다시 들어 옮길 수 있다.
    ///
    /// 들림 여부는 모든 기기에 전해지므로 표시도 모두가 같이 본다.
    /// </summary>
    public sealed class PottedPlant : CarriableItem
    {
        [Tooltip("화분을 놓을 자리.")]
        [SerializeField] private PlacementMarker _spot;
        [Tooltip("내려놓는 순간 화분이 자리에서 이 거리(m, 바닥 기준) 안이면 자리에 맞춰 놓는다.")]
        [Min(0.1f)] [SerializeField] private float _snapRadius = 1.2f;

        protected override string ItemName => "화분";

        /// <summary>
        /// 몸 앞에 붙여 안아 든다. 몸(반지름 0.4m)과 화분(반지름 0.3m)이 맞닿는 거리이고,
        /// 바닥에서 살짝 들어 올린다.
        /// </summary>
        protected override Vector3 HeldLocalPosition => new Vector3(0f, 0.25f, 0.65f);

        /// <summary>든 사람은 화분이 향한 쪽을 본다. 화분이 돌면 몸도 함께 돈다.</summary>
        public override Vector3 HeldFacingDirection => transform.forward;

        /// <summary>
        /// 들고 있으면 보는 쪽으로 돈다. 자리가 몸 앞이라 돌 때 자리도 함께 돌려,
        /// 늘 몸 정면에 붙어 있게 한다. 뭉친 먼지와 같은 방식이다.
        /// </summary>
        public override void AimAt(Vector3 facingDirection)
        {
            if (!IsHeld || !IsOwner || facingDirection.sqrMagnitude < 0.000001f)
                return;

            Quaternion target = Quaternion.LookRotation(facingDirection, Vector3.up);
            float alpha = 1f - Mathf.Exp(-10f * Time.fixedDeltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, alpha);
            transform.localPosition = transform.localRotation * HeldLocalPosition;
        }

        protected override void OnCarryChanged()
        {
            if (_spot != null)
                _spot.SetVisible(IsHeld);
        }

        /// <summary>자리 근처에서 놓으면 자리로 끌어당긴다. 자리에 사람이 서 있는 등 막혀 있으면 평소대로 놓는다.</summary>
        protected override bool TryGetSnapDropPosition(Rigidbody holderBody, out Vector3 position)
        {
            position = default;
            if (_spot == null)
                return false;

            Vector3 offset = _spot.transform.position - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > _snapRadius * _snapRadius)
                return false;
            if (!CanPlace(holderBody.position, _spot.transform.position, holderBody))
                return false;

            position = _spot.transform.position;
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            if (_spot == null)
                return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(_spot.transform.position, _snapRadius);
        }
    }
}
