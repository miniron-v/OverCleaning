using OverCleaning.Interaction;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 호텔 엘리베이터 앞의 부르기 버튼. 누르면 엘리베이터가 이 층으로 와서 문을 연다.
    /// 엘리베이터가 한 대뿐이라 올라가기·내려가기 버튼 모두 똑같이 부른다.
    /// </summary>
    public sealed class ElevatorButton : MonoBehaviour, IInteractable
    {
        [SerializeField] private Elevator _elevator;

        [Tooltip("이 버튼이 있는 층. 엘리베이터의 층 순서(1층이 0)를 따른다.")]
        [Min(0)] [SerializeField] private int _floor;

        public bool CanInteract => _elevator != null && _elevator.IsSpawned;

        public string Prompt => "엘리베이터 부르기";

        public void Interact() => _elevator.Request(_floor);
    }
}
