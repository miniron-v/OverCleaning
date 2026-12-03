using OverCleaning.Interaction;
using OverCleaning.Stages;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 대기방 마을의 길가에 스테이지마다 하나씩 놓인 건물의 문.
    /// 건물 벽에는 붙이지 않는다. 벽에 붙이면 문이 아닌 곳에 다가가도 안내가 뜬다.
    /// 상호작용하면 자기 스테이지로 단계 선택의 주도권을 잡거나 내려놓는다.
    /// 누군가 고르는 중이면 다른 사람은 상호작용할 수 없다.
    /// </summary>
    public sealed class StageSelectObject : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private StageSelection _selection;

        [Tooltip("상호작용하면 열릴 스테이지. 스테이지 목록에 있어야 한다.")]
        [SerializeField] private StageDefinition _stage;

        [Tooltip("누가 고르는 중인지 색으로 알려줄 부분. 비워두면 색을 바꾸지 않는다.")]
        [SerializeField] private Renderer _indicatorRenderer;

        [SerializeField] private Color _idleColor = new Color(0.35f, 0.75f, 1f, 1f);
        [SerializeField] private Color _selectingColor = new Color(1f, 0.82f, 0.2f, 1f);

        private MaterialPropertyBlock _indicatorProperties;

        public bool CanInteract => _selection != null && _selection.IsSpawned &&
                                   (!_selection.IsOpen || _selection.IsLocalController);

        public string Prompt => _selection != null && _selection.IsLocalController ? "선택 취소" : "맵 선택";

        private void Awake()
        {
            _indicatorProperties = new MaterialPropertyBlock();
            if (_selection == null)
            {
                Debug.LogError("StageSelectObject에 StageSelection이 지정되어 있지 않습니다.", this);
                return;
            }
            _selection.StateChanged += UpdateIndicator;
        }

        private void Start()
        {
            UpdateIndicator();
        }

        private void OnDestroy()
        {
            if (_selection != null)
                _selection.StateChanged -= UpdateIndicator;
        }

        public void Interact()
        {
            if (CanInteract)
                _selection.ToggleControl(_stage);
        }

        private void UpdateIndicator()
        {
            if (_indicatorRenderer == null)
                return;
            // 문마다 같은 선택 상태를 보므로, 지금 고르는 스테이지가 이 문의 것일 때만 켠다.
            bool isSelecting = _selection != null && _selection.IsOpen && _selection.CurrentStage == _stage;
            _indicatorRenderer.GetPropertyBlock(_indicatorProperties);
            _indicatorProperties.SetColor(BaseColorId, isSelecting ? _selectingColor : _idleColor);
            _indicatorRenderer.SetPropertyBlock(_indicatorProperties);
        }
    }
}
