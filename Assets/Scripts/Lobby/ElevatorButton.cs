using OverCleaning.Interaction;
using TMPro;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 호텔 엘리베이터 앞의 부르기 버튼. 누르면 엘리베이터가 이 층으로 와서 문을 연다.
    /// 한 층의 버튼 묶음 전체에 하나 붙는다. 엘리베이터가 한 대뿐이라 올라가기·내려가기 버튼 모두 똑같이 부른다.
    /// 부르는 동안 버튼에 불이 들어오고, 엘리베이터가 이 층에 서면 꺼진다. 부름은 엘리베이터가 모두에게 맞춘다.
    /// 버튼 위 표시창에는 엘리베이터가 지금 있는 층을 띄운다.
    /// </summary>
    public sealed class ElevatorButton : MonoBehaviour, IInteractable
    {
        [SerializeField] private Elevator _elevator;

        [Tooltip("이 버튼이 있는 층. 엘리베이터의 층 순서(1층이 0)를 따른다.")]
        [Min(0)] [SerializeField] private int _floor;

        [Tooltip("불이 들어올 버튼들.")]
        [SerializeField] private Renderer[] _buttonRenderers;
        [Tooltip("객실 문 램프와 같은 색으로 맞춘다.")]
        [SerializeField] private Color _idleColor = new Color(1f, 0.945f, 0.839f, 1f);
        [SerializeField] private Color _litColor = new Color(1f, 0.663f, 0.302f, 1f);
        [Tooltip("엘리베이터가 지금 있는 층을 띄울 표시창 글자.")]
        [SerializeField] private TMP_Text _currentFloorDisplay;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private MaterialPropertyBlock _buttonProperties;
        private bool? _isLit;

        public bool CanInteract => _elevator != null && _elevator.IsSpawned;

        public string Prompt => "엘리베이터 부르기";

        public void Interact() => _elevator.Call(_floor);

        private void Awake() => _buttonProperties = new MaterialPropertyBlock();

        private void Update()
        {
            _currentFloorDisplay.text = CanInteract ? _elevator.GetFloorName(_elevator.CurrentFloor) : string.Empty;
            bool isLit = CanInteract && _elevator.IsHallCallRegistered(_floor);
            if (_isLit == isLit)
                return;
            _isLit = isLit;
            foreach (Renderer buttonRenderer in _buttonRenderers)
            {
                buttonRenderer.GetPropertyBlock(_buttonProperties);
                _buttonProperties.SetColor(BaseColorId, isLit ? _litColor : _idleColor);
                buttonRenderer.SetPropertyBlock(_buttonProperties);
            }
        }
    }
}
