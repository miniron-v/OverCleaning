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
    ///
    /// 한 층을 지나는 동안 앞 절반은 떠나는 층의 칸이 한 층 높이만큼 오르거나 내려가고,
    /// 뒤 절반은 닿는 층의 칸이 반대쪽에서 다가와 제자리에 선다. 절반에서 칸 안 사람을 닿는 층 칸으로 옮긴다.
    /// 처음 떠날 때만 천천히 빨라지고 마지막 층에서만 천천히 멈추며, 중간 층은 같은 빠르기로 지난다.
    /// 서버는 구간이 시작된 시각만 알리고, 칸 높이는 각 기기가 그 시각으로 계산한다.
    /// 몸은 자기 것만 직접 움직이므로, 각 기기가 자기 캐릭터를 칸 바닥에 맞춰 싣고 옮긴다.
    /// </summary>
    public sealed class Elevator : NetworkBehaviour
    {
        [Serializable]
        private struct Floor
        {
            [Tooltip("층 표시에 쓸 이름. 예: 1F")]
            public string Name;
            [Tooltip("칸 바닥 가운데. 층마다 같은 방향으로 놓여 있어야 한다. 부모가 칸 전체이며 오르내릴 때 함께 움직인다.")]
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
        [Tooltip("한 층을 지나는 동안 칸이 오르내리는 높이.")]
        [Min(0f)] [SerializeField] private float _rideHeight = 3f;

        [SerializeField] private CameraFollow _cameraFollow;

        private readonly NetworkVariable<int> _currentFloor = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> _doorsOpen = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> _isMoving = new NetworkVariable<bool>();
        // 지금 가는 길. 처음 떠난 층, 가는 층, 지금 지나는 구간의 떠난 층과 그 구간이 시작된 서버 시각.
        private readonly NetworkVariable<int> _rideOrigin = new NetworkVariable<int>();
        private readonly NetworkVariable<int> _rideTarget = new NetworkVariable<int>();
        private readonly NetworkVariable<int> _segmentFrom = new NetworkVariable<int>();
        private readonly NetworkVariable<double> _segmentStartTime = new NetworkVariable<double>();

        // 서버만 쓴다.
        private readonly List<int> _requests = new List<int>();
        private Phase _phase;
        private float _timer;
        private bool _hasPassedHalf;

        // 각 기기가 쓴다. 문짝이 열린 정도(0~1)와 닫혔을 때의 자리, 칸이 섰을 때 바닥 가운데와 칸 전체의 자리.
        private float[] _doorOpenAmounts;
        private Vector3[] _closedLeft;
        private Vector3[] _closedRight;
        private Vector3[] _carRests;
        private Vector3[] _cabinRests;

        public int FloorCount => _floors.Length;
        public int CurrentFloor => _currentFloor.Value;
        public bool IsMoving => _isMoving.Value;

        public string GetFloorName(int floor) => _floors[floor].Name;

        private void Awake()
        {
            _doorOpenAmounts = new float[_floors.Length];
            _closedLeft = new Vector3[_floors.Length];
            _closedRight = new Vector3[_floors.Length];
            _carRests = new Vector3[_floors.Length];
            _cabinRests = new Vector3[_floors.Length];
            for (int index = 0; index < _floors.Length; index++)
            {
                _closedLeft[index] = _floors[index].DoorLeft.localPosition;
                _closedRight[index] = _floors[index].DoorRight.localPosition;
                _carRests[index] = _floors[index].Car.position;
                _cabinRests[index] = _floors[index].Car.parent.position;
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
            for (int index = 0; index < _floors.Length; index++)
                _floors[index].Car.parent.position = _cabinRests[index] + Vector3.up * GetCarOffset(index);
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
            _isMoving.Value = true;
            _phase = Phase.Moving;
            _segmentFrom.Value = _currentFloor.Value;
            _segmentStartTime.Value = NetworkManager.ServerTime.Time;
            _hasPassedHalf = false;
        }

        /// <summary>
        /// 구간의 절반에서 층을 넘기고, 구간이 끝나면 다음 구간으로 잇거나 목표 층에 서서 문을 연다.
        /// 칸 높이를 그리는 각 기기와 같은 서버 시각으로 재야, 사람을 다 옮기기 전에 멈추지 않는다.
        /// </summary>
        private void AdvanceRide()
        {
            TryGetSegment(out _, out _, out float progress);
            int target = _rideTarget.Value;
            if (!_hasPassedHalf && progress >= 0.5f)
            {
                _currentFloor.Value += Math.Sign(target - _currentFloor.Value);
                _hasPassedHalf = true;
            }

            if (progress < 1f)
                return;

            if (_currentFloor.Value != target)
            {
                // 다음 구간은 앞 구간이 끝난 시각부터 세어 빠르기가 끊기지 않게 한다.
                _segmentFrom.Value = _currentFloor.Value;
                _segmentStartTime.Value += _floorTravelTime;
                _hasPassedHalf = false;
                return;
            }

            _requests.Remove(target);
            _isMoving.Value = false;
            Open();
        }

        /// <summary>지나는 구간의 떠난 층과 닿을 층, 구간 안에서 간 정도(0~1). 움직이지 않으면 false.</summary>
        private bool TryGetSegment(out int from, out int to, out float progress)
        {
            from = _segmentFrom.Value;
            to = from + Math.Sign(_rideTarget.Value - _rideOrigin.Value);
            progress = 0f;
            if (!IsSpawned || !_isMoving.Value)
                return false;
            progress = Mathf.Clamp01((float)((NetworkManager.ServerTime.Time - _segmentStartTime.Value) / _floorTravelTime));
            return true;
        }

        /// <summary>그 층 칸이 제자리에서 오르내린 높이.</summary>
        private float GetCarOffset(int floor)
        {
            if (!TryGetSegment(out int from, out int to, out float progress))
                return 0f;
            float direction = to - from;
            if (floor == from && progress < 0.5f)
            {
                float travelled = progress * 2f;
                return direction * _rideHeight * (from == _rideOrigin.Value ? EaseIn(travelled) : travelled);
            }

            if (floor == to && progress >= 0.5f)
            {
                float remaining = 1f - (progress * 2f - 1f);
                return -direction * _rideHeight * (to == _rideTarget.Value ? EaseIn(remaining) : remaining);
            }

            return 0f;
        }

        /// <summary>0에서 천천히 출발해 끝에서 같은 빠르기(기울기 1)가 되어, 같은 빠르기의 구간과 매끄럽게 이어진다.</summary>
        private static float EaseIn(float value) => 2f * value * value - value * value * value;

        /// <summary>
        /// 내 캐릭터가 움직이는 칸 위에 있으면 칸 바닥 높이에 맞춰 싣는다.
        /// 구간 절반을 넘었는데 아직 떠난 층 칸 위에 있으면 닿을 층 칸의 같은 자리로 옮긴다.
        /// </summary>
        private void CarryLocalPlayer()
        {
            NetworkObject player = NetworkManager != null && NetworkManager.LocalClient != null
                ? NetworkManager.LocalClient.PlayerObject
                : null;
            if (player == null || !player.TryGetComponent(out Rigidbody body))
                return;

            Vector3 position = body.position;
            if (!TryGetSegment(out int from, out int to, out float progress))
            {
                // 높이는 저절로 돌아오지 않으므로, 멈춘 칸 위에 조금이라도 뜨거나 가라앉아 있으면 바닥에 맞춘다.
                for (int floor = 0; floor < _floors.Length; floor++)
                {
                    if (IsAboveCar(floor, position) && !Mathf.Approximately(position.y, _carRests[floor].y))
                        SetHeight(player, body, _carRests[floor].y);
                }

                return;
            }

            int carFloor = progress < 0.5f ? from : to;
            if (progress >= 0.5f && IsAboveCar(from, position))
            {
                // 칸은 층마다 같은 방향으로 놓여 있으므로 칸 사이 거리만큼 그대로 옮기면 같은 자리다.
                position += _carRests[to] - _carRests[from];
                position.y = _carRests[to].y + GetCarOffset(to);
                Teleport(player, body, position);
                return;
            }

            if (IsAboveCar(carFloor, position))
                SetHeight(player, body, _carRests[carFloor].y + GetCarOffset(carFloor));
        }

        /// <summary>몸은 높이가 묶인 채 평면에서만 움직이므로 Rigidbody만 옮기면 높이가 되돌아간다. Transform도 함께 옮긴다.</summary>
        private static void SetHeight(NetworkObject player, Rigidbody body, float height)
        {
            Vector3 position = body.position;
            position.y = height;
            player.transform.position = position;
            body.position = position;
        }

        /// <summary>칸 바닥 위(높이는 따지지 않음)에 있는지. 오르내리는 칸에서 떨어지지 않았는지 볼 때 쓴다.</summary>
        private bool IsAboveCar(int floor, Vector3 position)
        {
            Vector3 local = _floors[floor].Car.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= _carSize.x * 0.5f && Mathf.Abs(local.z) <= _carSize.z * 0.5f;
        }

        private void Teleport(NetworkObject player, Rigidbody body, Vector3 position)
        {
            player.transform.position = position;
            body.position = position;
            body.linearVelocity = Vector3.zero;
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
