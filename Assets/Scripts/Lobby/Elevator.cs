using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 호텔 엘리베이터 한 대. 층은 세로로 쌓여 있고, 칸 하나가 승강로를 오르내린다. 문과 층 표시는 층마다 있다.
    /// 엘리베이터가 있는 층, 문 상태, 가는 길은 서버가 정하고, 칸 높이와 문은 각 기기가 그 상태를 따라 그린다.
    ///
    /// 부르면 그 층으로 가서 문을 연다. 안에서 층을 고르면 문을 닫고 그 층으로 간다.
    /// 처음에는 천천히 빨라지고 마지막 층 앞에서 천천히 멈추며, 그 사이는 같은 빠르기로 지난다.
    /// 서버는 출발한 시각만 알리고, 칸 높이는 각 기기가 같은 서버 시각으로 계산한다.
    /// 몸은 높이가 묶인 채 평면에서만 움직이고 자기 것만 직접 움직이므로, 각 기기가 자기 캐릭터를 칸 바닥에 맞춰 싣는다.
    /// </summary>
    public sealed class Elevator : NetworkBehaviour
    {
        [Serializable]
        private struct Floor
        {
            [Tooltip("층 표시에 쓸 이름. 예: 1F")]
            public string Name;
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

        [Tooltip("아래층부터 위층 순서.")]
        [SerializeField] private Floor[] _floors;

        [Tooltip("칸 전체. 기준점이 칸 바닥 가운데이며, 1층에 선 자리에 놓는다.")]
        [SerializeField] private Transform _car;
        [Tooltip("칸 안으로 볼 영역의 크기. 칸 바닥 가운데 기준 로컬 좌표이며, 아래 끝이 바닥이다.")]
        [SerializeField] private Vector3 _carSize = new Vector3(2.4f, 3f, 2.2f);
        [Tooltip("층과 층 사이의 높이.")]
        [Min(0.1f)] [SerializeField] private float _floorHeight = 5f;
        [Tooltip("문짝이 옆으로 밀려 들어가는 거리.")]
        [Min(0f)] [SerializeField] private float _doorTravel = 1.1f;
        [Min(0.1f)] [SerializeField] private float _doorDuration = 0.6f;
        [Tooltip("문이 다 열린 뒤 아무도 층을 고르지 않으면 닫기까지 기다리는 시간(초).")]
        [Min(0f)] [SerializeField] private float _doorHoldTime = 4f;
        [Tooltip("층을 골랐을 때 문을 닫기까지 기다리는 시간(초). 함께 탈 사람이 들어올 틈을 준다.")]
        [Min(0f)] [SerializeField] private float _departDelay = 1f;
        [Tooltip("한 층을 지나는 데 걸리는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _floorTravelTime = 1.2f;

        private readonly NetworkVariable<int> _currentFloor = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> _doorsOpen = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> _isMoving = new NetworkVariable<bool>();
        // 지금 가는 길. 떠난 층, 가는 층, 떠난 서버 시각.
        private readonly NetworkVariable<int> _rideOrigin = new NetworkVariable<int>();
        private readonly NetworkVariable<int> _rideTarget = new NetworkVariable<int>();
        private readonly NetworkVariable<double> _rideStartTime = new NetworkVariable<double>();

        // 서버만 쓴다.
        private readonly List<int> _requests = new List<int>();
        private Phase _phase;
        private float _timer;

        // 각 기기가 쓴다. 문짝이 열린 정도(0~1)와 닫혔을 때의 자리, 1층에 선 칸의 자리.
        private float[] _doorOpenAmounts;
        private Vector3[] _closedLeft;
        private Vector3[] _closedRight;
        private Vector3 _carRest;

        public int FloorCount => _floors.Length;
        public int CurrentFloor => _currentFloor.Value;
        public bool IsMoving => _isMoving.Value;

        public string GetFloorName(int floor) => _floors[floor].Name;

        /// <summary>그 높이에 가장 가까운 층.</summary>
        public int GetFloorAt(float height) =>
            Mathf.Clamp(Mathf.RoundToInt((height - _carRest.y) / _floorHeight), 0, _floors.Length - 1);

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

            _carRest = _car.position;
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

        /// <summary>칸 안에 있는지.</summary>
        public bool IsInsideCar(Vector3 position)
        {
            Vector3 local = _car.InverseTransformPoint(position);
            return IsAboveCar(position) && local.y >= -0.5f && local.y <= _carSize.y;
        }

        private void Update()
        {
            if (IsServer)
                UpdatePhase(Time.deltaTime);
            AnimateDoors(Time.deltaTime);
            _car.position = _carRest + Vector3.up * (GetCarFloor() * _floorHeight);
        }

        /// <summary>몸은 물리로 움직이므로 칸에 싣는 일도 물리 단계에서 한다.</summary>
        private void FixedUpdate() => CarryLocalPlayer();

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
                    AdvanceRide();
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

            _rideOrigin.Value = _currentFloor.Value;
            _rideTarget.Value = target;
            _rideStartTime.Value = NetworkManager.ServerTime.Time;
            _isMoving.Value = true;
            _phase = Phase.Moving;
        }

        /// <summary>
        /// 지나는 층을 표시에 알리고, 목표 층에 닿으면 문을 연다.
        /// 칸 높이를 그리는 각 기기와 같은 서버 시각으로 재야, 사람을 다 싣기 전에 멈추지 않는다.
        /// </summary>
        private void AdvanceRide()
        {
            float carFloor = GetCarFloor();
            _currentFloor.Value = Mathf.RoundToInt(carFloor);
            if (!Mathf.Approximately(carFloor, _rideTarget.Value))
                return;

            _requests.Remove(_rideTarget.Value);
            _isMoving.Value = false;
            Open();
        }

        /// <summary>칸이 지금 있는 층. 층 사이를 지나는 중이면 소수다.</summary>
        private float GetCarFloor()
        {
            if (!IsSpawned)
                return 0f;
            if (!_isMoving.Value)
                return _currentFloor.Value;

            int distance = Mathf.Abs(_rideTarget.Value - _rideOrigin.Value);
            float elapsed = (float)((NetworkManager.ServerTime.Time - _rideStartTime.Value) / _floorTravelTime);
            float travelled = GetTravelled(Mathf.Clamp(elapsed, 0f, distance), distance);
            return _rideOrigin.Value + Math.Sign(_rideTarget.Value - _rideOrigin.Value) * travelled;
        }

        /// <summary>
        /// 떠난 뒤 elapsed(층을 지나는 시간 단위)만큼 지났을 때 간 층 수.
        /// 처음 반 층은 천천히 빨라지고 마지막 반 층은 천천히 멈추며, 그 사이는 한 단위에 한 층씩 간다.
        /// </summary>
        private static float GetTravelled(float elapsed, int distance)
        {
            if (elapsed < 0.5f)
                return 0.5f * EaseIn(elapsed / 0.5f);
            if (elapsed > distance - 0.5f)
                return distance - 0.5f * EaseIn((distance - elapsed) / 0.5f);
            return elapsed;
        }

        /// <summary>0에서 천천히 출발해 끝에서 같은 빠르기(기울기 1)가 되어, 같은 빠르기의 구간과 매끄럽게 이어진다.</summary>
        private static float EaseIn(float value) => 2f * value * value - value * value * value;

        /// <summary>내 캐릭터가 칸 안에 있으면 칸 바닥 높이에 맞춰 싣는다.</summary>
        private void CarryLocalPlayer()
        {
            NetworkObject player = NetworkManager != null && NetworkManager.LocalClient != null
                ? NetworkManager.LocalClient.PlayerObject
                : null;
            if (player == null || !player.TryGetComponent(out Rigidbody body) || !IsInsideCar(body.position))
                return;

            float height = _car.position.y;
            if (Mathf.Approximately(body.position.y, height))
                return;
            // 몸은 높이가 묶인 채 평면에서만 움직이므로 Rigidbody만 옮기면 높이가 되돌아간다. Transform도 함께 옮긴다.
            Vector3 position = body.position;
            position.y = height;
            player.transform.position = position;
            body.position = position;
        }

        /// <summary>칸 바닥 위(높이는 따지지 않음)에 있는지.</summary>
        private bool IsAboveCar(Vector3 position)
        {
            Vector3 local = _car.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= _carSize.x * 0.5f && Mathf.Abs(local.z) <= _carSize.z * 0.5f;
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
