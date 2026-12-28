using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>빗자루와 쓰레받기는 한 세트다. 내려놓아도 담은 먼지는 남는다.</summary>
    public sealed class Broom : CarriableItem
    {
        [SerializeField] private DustField _dustField;
        [SerializeField] private TrashCan _trashCan;
        [SerializeField] private Transform _brush;
        [SerializeField] private Transform _dustpan;
        [SerializeField] private Transform _dustPile;
        [Min(1)] [SerializeField] private int _capacity = 30;
        [Tooltip("쓸어 내는 기준 지점. 비우면 물건의 위치를 쓴다.")]
        [SerializeField] private Transform _sweepPoint;
        [Min(0.1f)] [SerializeField] private float _sweepRadius = 1.5f;
        [Tooltip("이 간격(초)마다 범위 안 먼지를 쓸어 치운다.")]
        [Min(0.05f)] [SerializeField] private float _sweepInterval = 0.5f;
        [Tooltip("한 번에 쓸어 치우는 먼지 수. 청소기보다 느긋한 것이 빗자루답다.")]
        [Min(1)] [SerializeField] private int _dustPerSweep = 4;
        [Tooltip("보는 쪽으로 도는 반응 속도. 클수록 빨리 따라붙는다.")]
        [Min(0.1f)] [SerializeField] private float _aimSmoothing = 10f;

        private readonly NetworkVariable<bool> _sweeping = new NetworkVariable<bool>();
        private readonly NetworkVariable<int> _storedDust = new NetworkVariable<int>();
        private readonly int[] _dustIdBuffer = new int[16];
        private float _sweepElapsedTime;
        private Vector3 _panRestPosition;
        private const float EmptyDuration = 0.45f;
        private Vector3 _pileRestPosition;
        private float _emptyTime = float.NegativeInfinity;
        private float _pileScale;
        private Camera _statusCamera;

        internal override Sound PickUpSound => Sound.BroomLift;
        internal override Sound PutDownSound => Sound.BroomSetDown;
        public int StoredDustCount => _storedDust.Value;
        protected override string ItemName => "빗자루 + 쓰레받기";
        public override bool HoldUseLocksMovement => true;
        public override Vector3 HeldFacingDirection => transform.forward;

        private Vector3 SweepPosition => _sweepPoint != null ? _sweepPoint.position : transform.position;
        private Vector3 HandPosition => HolderBody.position + Vector3.up * 0.5f;
        private bool IsPouring => Time.time - _emptyTime < EmptyDuration;
        private bool CanEmptyDustpan => IsHeld && StoredDustCount > 0 && _trashCan != null &&
            _trashCan.CanReceiveDust(HandPosition, HolderBody);
        public override bool TapOnRelease => true;
        // 비우는 동작 중 다시 누른 탭으로 세트를 내려놓지 않는다.
        public override bool CanTapUse => CanEmptyDustpan || IsPouring;
        public override bool CanHoldUse => IsHeld && !IsPouring && _dustField != null && _trashCan != null &&
            StoredDustCount < _capacity;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            // 직접 배치한 세트는 연결하지 않은 씬 참조만 스폰 시 한 번 찾는다.
            if (_dustField == null)
                _dustField = FindAnyObjectByType<DustField>();
            if (_trashCan == null)
                _trashCan = FindAnyObjectByType<TrashCan>();
            _panRestPosition = _dustpan.localPosition;
            _pileRestPosition = _dustPile.localPosition;
            _storedDust.OnValueChanged += OnDustChanged;
            UpdateDustPile();
        }

        public override void OnNetworkDespawn()
        {
            _storedDust.OnValueChanged -= OnDustChanged;
            base.OnNetworkDespawn();
        }

        public override void BeginHoldUse() => SetSweepingRpc(true);
        public override void EndHoldUse()
        {
            if (IsSpawned && IsHeldByLocalPlayer)
                SetSweepingRpc(false);
        }

        protected override void OnCarryChanged()
        {
            _bodyCollider.enabled = !IsHeld;
            if (IsServer && !IsHeld)
                _sweeping.Value = false;
        }

        [Rpc(SendTo.Server)]
        private void SetSweepingRpc(bool sweeping, RpcParams rpcParams = default)
        {
            if (!IsFromHolder(rpcParams))
                return;
            _sweeping.Value = sweeping && CanHoldUse;
        }

        public override void TapUse()
        {
            if (CanEmptyDustpan)
                EmptyDustpanRpc();
        }

        [Rpc(SendTo.Server)]
        private void EmptyDustpanRpc(RpcParams rpcParams = default)
        {
            if (!IsFromHolder(rpcParams) || !IsHeld || _trashCan == null || GameRound.HasEnded ||
                !_trashCan.TryReceiveDust(HandPosition, HolderBody, StoredDustCount, fromDustpan: true))
                return;

            _sweeping.Value = false;
            HolderBody.GetComponent<PlayerScore>()?.ServerAddCleanedDust(StoredDustCount);
            _storedDust.Value = 0;
        }

        private void OnDustChanged(int previous, int current)
        {
            if (current > previous)
            {
                UpdateDustPile();
                Sound sound = current >= _capacity ? Sound.DustpanFull : Sound.DustpanCollect;
                SoundEffects.Play(sound, _dustpan.position, 0.48f, 0.12f);
                return;
            }

            _emptyTime = Time.time;
            SoundEffects.Play(Sound.DustpanPour, _dustpan.position);
        }

        private void UpdateDustPile()
        {
            _dustPile.gameObject.SetActive(StoredDustCount > 0);
            _dustPile.localPosition = _pileRestPosition;
            _pileScale = Mathf.Lerp(0.45f, 1f, (float)StoredDustCount / _capacity);
            _dustPile.localScale = Vector3.one * _pileScale;
        }

        /// <summary>든 사람이 보는 쪽으로 부드럽게 돈다. 작은 도구라 경로 검사는 하지 않는다.</summary>
        public override void AimAt(Vector3 facingDirection)
        {
            if (!IsHeld || !IsOwner || facingDirection.sqrMagnitude < 0.000001f)
                return;

            Quaternion target = Quaternion.LookRotation(facingDirection, Vector3.up);
            float alpha = 1f - Mathf.Exp(-_aimSmoothing * Time.fixedDeltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, alpha);
        }

        private void LateUpdate()
        {
            if (!IsSpawned)
                return;

            bool sweeping = IsHeld && _sweeping.Value && !GameRound.HasEnded;
            if (sweeping && _sweepElapsedTime == 0f)
                SoundEffects.Play(Sound.Sweep, SweepPosition, 0.37f);
            _sweepElapsedTime = sweeping ? _sweepElapsedTime + Time.deltaTime : 0f;
            bool strokeFinished = _sweepElapsedTime >= _sweepInterval;
            if (strokeFinished)
                _sweepElapsedTime = 0f;

            // 솔이 입구에 닿을 때 먼지를 담는다. 이동 중에는 받기를 살짝 들어 올린다.
            float reach = Mathf.Sin(Mathf.PI * _sweepElapsedTime / _sweepInterval);
            _brush.localPosition = Vector3.right * (sweeping ? 0.08f - 0.44f * reach : 0f);
            float progress = Mathf.Clamp01((Time.time - _emptyTime) / EmptyDuration);
            float tip = Mathf.Sin(Mathf.PI * progress);
            // 받기를 기울이는 동안 먼지가 입구 쪽으로 미끄러져 내려간다.
            if (StoredDustCount == 0 && _dustPile.gameObject.activeSelf)
            {
                float poured = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.7f, progress));
                _dustPile.localPosition = _pileRestPosition + Vector3.left * (0.3f * poured);
                _dustPile.localScale = Vector3.one * (_pileScale * (1f - poured));
                if (poured >= 1f)
                    _dustPile.gameObject.SetActive(false);
            }
            float lift = IsHeld && !sweeping ? 0.15f + 0.35f * tip : 0f;
            _dustpan.localPosition = _panRestPosition + Vector3.up * lift;
            _dustpan.localRotation = Quaternion.Euler(0f, 0f, 55f * tip);

            if (IsServer && strokeFinished && _dustField != null && _dustField.isActiveAndEnabled)
                CollectDust();
        }

        private void CollectDust()
        {
            // 서버에서 순서대로 골라야 같은 자리의 먼지가 여러 쓰레받기에 담기지 않는다.
            int count = _dustField.GetDustIdsInRange(SweepPosition, _sweepRadius, _dustIdBuffer);
            int take = Mathf.Min(Mathf.Min(count, _dustPerSweep), _capacity - StoredDustCount);
            for (int index = 0; index < take; index++)
            {
                int dustId = _dustIdBuffer[index];
                _dustField.RemoveDustById(dustId);
                RemoveDustRpc(dustId);
            }

            _storedDust.Value += take;
            if (StoredDustCount >= _capacity)
                _sweeping.Value = false;
        }

        [Rpc(SendTo.NotServer)]
        private void RemoveDustRpc(int dustId)
        {
            if (_dustField != null)
                _dustField.RemoveDustById(dustId);
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsHeld)
                return;

            bool nearBin = IsHeldByLocalPlayer && CanEmptyDustpan;
            bool justEmptied = StoredDustCount == 0 && Time.time - _emptyTime < 1.35f;
            string status = IsPouring ? "비우는 중" :
                _sweeping.Value ? $"쓸어 담는 중  {StoredDustCount}/{_capacity}" :
                justEmptied ? "<color=#78DE8C>비우기 완료</color>" :
                nearBin ? $"<color=#{HudStyle.AccentHex}>짧게 눌러 비우기</color>" : null;
            if (status != null)
                DrawStatus(status);

            if (!IsHeldByLocalPlayer)
                return;

            bool full = StoredDustCount >= _capacity;
            string hint = IsPouring ? "비우는 중 · 끝나면 꾹 눌러 쓸기" :
                _sweeping.Value ? "방향 키로 돌리기 · 손을 떼면 멈춤" :
                nearBin ? (full ? "짧게 눌렀다 떼면 쓰레기통에 비워요" : "짧게 눌러 비우기 · 꾹 눌러 더 쓸기") :
                full ? "가득 찼어요! 쓰레기통으로 옮기세요" :
                StoredDustCount > 0 ? "꾹 눌러 더 쓸기 · 쓰레기통 옆에서 짧게 비우기" :
                "꾹 눌러 쓸기 · 짧게 눌러 내려놓기";
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();
            HudStyle.Panel(new Rect(16f, 118f, 320f, 84f));
            GUI.Label(new Rect(32f, 130f, 288f, 20f),
                $"{ItemName}  <color=#FFFFFFD9><size=12>먼지 {StoredDustCount}/{_capacity}</size></color>",
                HudStyle.TitleStyle);
            HudStyle.Bar(new Rect(32f, 154f, 288f, 8f), (float)StoredDustCount / _capacity,
                full ? HudStyle.Bad : HudStyle.Accent);
            GUI.Label(new Rect(32f, 172f, 288f, 20f), hint, HudStyle.BodyStyle);
            GUI.matrix = previousMatrix;
        }

        private void DrawStatus(string status)
        {
            if (_statusCamera == null)
                _statusCamera = Camera.main;
            if (_statusCamera == null)
                return;

            Vector3 screenPosition = _statusCamera.WorldToScreenPoint(
                HolderBody.position + Vector3.up * 2.3f);
            if (screenPosition.z <= 0f)
                return;
            float uiScale = HudStyle.UiScale;
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();
            HudStyle.Pill(new Rect(screenPosition.x / uiScale - 90f,
                (Screen.height - screenPosition.y) / uiScale - 26f, 180f, 30f), status);
            GUI.matrix = previousMatrix;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(SweepPosition, _sweepRadius);
        }
    }
}
