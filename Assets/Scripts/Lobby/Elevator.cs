using System;
using System.Collections.Generic;
using OverCleaning.InGame;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 호텔 엘리베이터 한 대. 층은 서로 떨어진 곳에 따로 지어져 있어, 층마다 문과 칸이 하나씩 있다.
    /// 엘리베이터가 있는 층과 문 상태는 서버가 정하고, 문과 층 표시는 각 기기가 그 상태를 따라 그린다.
    ///
    /// 부르면 한 층씩 오가 그 층에 서서 문을 연다. 안에서 층을 고르면 문을 닫고 그 층으로 간다.
    /// 도착하면 출발한 층의 칸 안에 있던 사람을 모두 도착한 층 칸의 같은 자리로 옮긴다.
    /// 몸은 자기 것만 직접 움직이므로, 각 기기가 자기 캐릭터가 칸 안에 있었는지 보고 스스로 옮긴다.
    /// </summary>
    public sealed class Elevator : NetworkBehaviour
    {
        [Serializable]
        private struct Floor
        {
            [Tooltip("층 표시에 쓸 이름. 예: 1F")]
            public string Name;
            [Tooltip("칸 바닥 가운데. 층마다 같은 방향으로 놓여 있어야 한다.")]
            public Transform Car;
            [Tooltip("왼쪽 문짝. 로컬 -X로 열린다.")]
            public Transform DoorLeft;
            [Tooltip("오른쪽 문짝. 로컬 +X로 열린다.")]
            public Transform DoorRight;
            [Tooltip("문 위의 층 표시.")]
            public TMP_Text Indicator;
        }

        private enum Phase
        {
            Closed,
            Open,
            Closing,
            Moving,
        }

        [SerializeField] private Floor[] _floors;

        [Tooltip("칸 안으로 볼 영역의 크기. 칸 바닥 가운데 기준 로컬 좌표이며, 아래 끝이 바닥이다.")]
        [SerializeField] private Vector3 _carSize = new Vector3(2.4f, 3f, 2.2f);
        [Tooltip("문짝이 옆으로 밀려 들어가는 거리.")]
        [Min(0f)] [SerializeField] private float _doorTravel = 1.1f;
        [Min(0.1f)] [SerializeField] private float _doorDuration = 0.6f;
        [Tooltip("문이 다 열린 뒤 아무도 층을 고르지 않으면 닫기까지 기다리는 시간(초).")]
        [Min(0f)] [SerializeField] private float _doorHoldTime = 4f;
        [Tooltip("층을 골랐을 때 문을 닫기까지 기다리는 시간(초). 함께 탈 사람이 들어올 틈을 준다.")]
        [Min(0f)] [SerializeField] private float _departDelay = 1f;
        [Tooltip("한 층을 지나는 데 걸리는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _floorTravelTime = 1.2f;

        [SerializeField] private CameraFollow _cameraFollow;

        private readonly NetworkVariable<int> _currentFloor = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> _doorsOpen = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> _isMoving = new NetworkVariable<bool>();

        // 서버만 쓴다.
        private readonly List<int> _requests = new List<int>();
        private Phase _phase;
        private float _timer;
        private int _departureFloor;

        // 각 기기가 쓴다. 문짝이 열린 정도(0~1)와 닫혔을 때의 자리.
        private float[] _doorOpenAmounts;
        private Vector3[] _closedLeft;
        private Vector3[] _closedRight;

        public int FloorCount => _floors.Length;
        public int CurrentFloor => _currentFloor.Value;
        public bool IsMoving => _isMoving.Value;

        public string GetFloorName(int floor) => _floors[floor].Name;

        private void Awake()
        {
            _doorOpenAmounts = new float[_floors.Length];
            _closedLeft = new Vector3[_floors.Length];
            _closedRight = new Vector3[_floors.Length];
            for (int index = 0; index < _floors.Length; index++)
            {
                _closedLeft[index] = _floors[index].DoorLeft.localPosition;
                _closedRight[index] = _floors[index].DoorRight.localPosition;
            }
        }

        public override void OnNetworkSpawn()
        {
            _currentFloor.OnValueChanged += OnCurrentFloorChanged;
            ShowCurrentFloor();
        }

        public override void OnNetworkDespawn()
        {
            _currentFloor.OnValueChanged -= OnCurrentFloorChanged;
        }

        /// <summary>그 층으로 엘리베이터를 부르거나, 칸 안에서 그 층을 고른다.</summary>
        public void Request(int floor)
        {
            if (IsSpawned)
                RequestRpc(floor);
        }

        /// <summary>그 층의 칸 안에 있는지. 칸이 실제로 그 층에 있는지는 따지지 않는다.</summary>
        public bool IsInsideCar(int floor, Vector3 position)
        {
            Vector3 local = _floors[floor].Car.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= _carSize.x * 0.5f && Mathf.Abs(local.z) <= _carSize.z * 0.5f &&
                   local.y >= -0.5f && local.y <= _carSize.y;
        }

        private void Update()
        {
            if (IsServer)
                UpdatePhase(Time.deltaTime);
            AnimateDoors(Time.deltaTime);
        }

        [Rpc(SendTo.Server)]
        private void RequestRpc(int floor)
        {
            if (floor < 0 || floor >= _floors.Length)
                return;

            if (floor == _currentFloor.Value && !_isMoving.Value)
            {
                // 이미 이 층에 있으면 문을 다시 연다.
                Open();
                return;
            }

            if (!_requests.Contains(floor))
                _requests.Add(floor);
            if (_phase == Phase.Open)
                _timer = Mathf.Min(_timer, _departDelay);
        }

        private void UpdatePhase(float deltaTime)
        {
            _timer -= deltaTime;
            switch (_phase)
            {
                case Phase.Closed:
                    if (_requests.Count > 0)
                        Depart();
                    break;
                case Phase.Open:
                    if (_timer <= 0f)
                    {
                        _doorsOpen.Value = false;
                        _phase = Phase.Closing;
                        _timer = _doorDuration;
                    }
                    break;
                case Phase.Closing:
                    if (_timer <= 0f)
                        _phase = Phase.Closed;
                    break;
                case Phase.Moving:
                    if (_timer <= 0f)
                        PassFloor();
                    break;
            }
        }

        private void Open()
        {
            _doorsOpen.Value = true;
            _phase = Phase.Open;
            _timer = _doorDuration + (_requests.Count > 0 ? _departDelay : _doorHoldTime);
        }

        private void Depart()
        {
            int target = _requests[0];
            if (target == _currentFloor.Value)
            {
                _requests.RemoveAt(0);
                Open();
                return;
            }

            _departureFloor = _currentFloor.Value;
            _isMoving.Value = true;
            _phase = Phase.Moving;
            _timer = _floorTravelTime;
        }

        /// <summary>한 층을 지난다. 목표 층에 닿으면 칸 안 사람을 옮기고 문을 연다.</summary>
        private void PassFloor()
        {
            int target = _requests[0];
            _currentFloor.Value += Math.Sign(target - _currentFloor.Value);
            if (_currentFloor.Value != target)
            {
                _timer = _floorTravelTime;
                return;
            }

            _requests.RemoveAt(0);
            _isMoving.Value = false;
            ArrivedRpc(_departureFloor, target);
            Open();
        }

        [Rpc(SendTo.Everyone)]
        private void ArrivedRpc(int departureFloor, int arrivalFloor)
        {
            NetworkObject player = NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
            if (player == null || !IsInsideCar(departureFloor, player.transform.position))
                return;

            // 칸은 층마다 같은 방향으로 놓여 있으므로 칸 사이 거리만큼 그대로 옮기면 같은 자리다.
            Vector3 position = player.transform.position +
                               (_floors[arrivalFloor].Car.position - _floors[departureFloor].Car.position);
            player.transform.position = position;
            if (player.TryGetComponent(out Rigidbody body))
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
            }
            if (player.TryGetComponent(out NetworkTransform networkTransform))
                networkTransform.Teleport(position, player.transform.rotation, player.transform.localScale);
            _cameraFollow.SnapToTarget();
        }

        /// <summary>엘리베이터가 서 있는 층의 문만 열린 상태를 따라 미끄러진다.</summary>
        private void AnimateDoors(float deltaTime)
        {
            for (int index = 0; index < _floors.Length; index++)
            {
                bool isOpen = IsSpawned && _doorsOpen.Value && !_isMoving.Value && _currentFloor.Value == index;
                _doorOpenAmounts[index] = Mathf.MoveTowards(_doorOpenAmounts[index], isOpen ? 1f : 0f,
                    deltaTime / _doorDuration);
                float offset = Mathf.SmoothStep(0f, 1f, _doorOpenAmounts[index]) * _doorTravel;
                _floors[index].DoorLeft.localPosition = _closedLeft[index] + Vector3.left * offset;
                _floors[index].DoorRight.localPosition = _closedRight[index] + Vector3.right * offset;
            }
        }

        private void OnCurrentFloorChanged(int previous, int current) => ShowCurrentFloor();

        /// <summary>모든 층의 문 위에 엘리베이터가 지금 있는 층을 띄운다.</summary>
        private void ShowCurrentFloor()
        {
            string name = _floors[_currentFloor.Value].Name;
            foreach (Floor floor in _floors)
                floor.Indicator.text = name;
        }
    }
}
