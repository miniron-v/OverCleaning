using System.Collections.Generic;
using OverCleaning.Network;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 세로로 쌓인 호텔에서 내 캐릭터가 있는 층만 그린다. 보는 사람마다 따로 정한다.
    /// 위에서 내려다보는 화면이라 위층 바닥이 아래층을 가리기 때문이다. 그리지 않는 층은 그림자도 드리우지 않는다.
    /// 다른 층에 있는 사람과, 다른 층에 서 있는 엘리베이터 칸도 그리지 않는다. 칸에 타 있으면 칸은 늘 그린다.
    /// 콜라이더는 그대로 두므로 층마다의 충돌은 변하지 않는다.
    /// </summary>
    public sealed class HotelFloorCulling : MonoBehaviour
    {
        [SerializeField] private Elevator _elevator;

        [Tooltip("층마다 그 층의 모든 것을 담은 부모. 엘리베이터의 층 순서(아래층부터)와 같다.")]
        [SerializeField] private Transform[] _floorRoots;

        [Tooltip("엘리베이터 칸 전체.")]
        [SerializeField] private Transform _car;

        private static HotelFloorCulling _instance;

        private readonly List<NetworkObject> _remotePlayers = new List<NetworkObject>();
        private readonly List<Renderer> _playerRenderers = new List<Renderer>();
        private readonly List<Renderer> _floorRenderers = new List<Renderer>();
        private Renderer[] _carRenderers;
        private int _visibleFloor = -1;
        private bool _isCarVisible = true;

        public static event System.Action VisibleFloorChanged;

        /// <summary>해당 높이의 호텔 층. 호텔이 없는 씬은 모두 같은 층으로 취급한다.</summary>
        public static int GetFloorAt(float height) =>
            _instance != null ? _instance._elevator.GetFloorAt(height) : -1;

        /// <summary>그 자리가 지금 그리지 않는 층인지. 머리 위 이름표처럼 따로 그리는 것도 숨길 때 쓴다. 호텔이 없으면 false.</summary>
        public static bool IsHidden(Vector3 position) =>
            _instance != null && _instance._visibleFloor >= 0 &&
            GetFloorAt(position.y) != _instance._visibleFloor;

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void Awake()
        {
            _instance = this;
            _carRenderers = _car.GetComponentsInChildren<Renderer>(true);
        }

        private void LateUpdate()
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (player == null || !_elevator.IsSpawned)
                return;

            int floor = _elevator.GetFloorAt(player.transform.position.y);
            ShowFloor(floor);
            SetCarVisible(_elevator.IsInsideCar(player.transform.position) ||
                          _elevator.GetFloorAt(_car.position.y) == floor);
            HidePlayersOnOtherFloors(manager, floor);
        }

        private void ShowFloor(int floor)
        {
            if (_visibleFloor == floor)
                return;
            _visibleFloor = floor;
            for (int index = 0; index < _floorRoots.Length; index++)
            {
                // 층이 바뀔 때마다 새로 모은다. 번호판 글자가 다른 폰트 아틀라스에 있으면
                // TMP가 실행 중에 SubMesh 렌더러를 만들어, 처음에 모은 목록으로는 숨겨지지 않는다.
                _floorRoots[index].GetComponentsInChildren(true, _floorRenderers);
                foreach (Renderer floorRenderer in _floorRenderers)
                    floorRenderer.enabled = index == floor;
            }
            VisibleFloorChanged?.Invoke();
        }

        private void SetCarVisible(bool isVisible)
        {
            if (_isCarVisible == isVisible)
                return;
            _isCarVisible = isVisible;
            foreach (Renderer carRenderer in _carRenderers)
                carRenderer.enabled = isVisible;
        }

        private void HidePlayersOnOtherFloors(NetworkManager manager, int floor)
        {
            RemotePlayers.Collect(manager, _remotePlayers);
            foreach (NetworkObject spawned in _remotePlayers)
            {
                bool isVisible = _elevator.GetFloorAt(spawned.transform.position.y) == floor;
                spawned.GetComponentsInChildren(true, _playerRenderers);
                foreach (Renderer playerRenderer in _playerRenderers)
                    playerRenderer.enabled = isVisible;
            }
        }
    }
}
