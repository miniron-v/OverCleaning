using System;
using System.Collections.Generic;
using OverCleaning.Network;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 호텔 엘리베이터 한 대. 층은 세로로 쌓여 있고, 칸 하나가 승강로를 오르내린다. 문은 층마다 있다.
    ///
    /// 실제 엘리베이터처럼 칸 안 층 버튼은 누르면 등록되고 다시 누르면 취소되며, 바깥 버튼은 그 층을 부른다.
    /// 가는 방향 앞쪽에서 등록된 층 가운데 지금 빠르기로 멈출 수 있는 가장 가까운 층에 선다.
    /// 등록이 바뀌면 가던 중에도 바로 목표를 고쳐, 지금 자리와 빠르기에서 이어지게 다시 가속·감속한다.
    /// 앞쪽에 등록된 층이 없으면 멈출 수 있는 가장 가까운 층에 선다.
    ///
    /// 칸의 움직임은 서버가 언제, 어디서, 어떤 빠르기로 떠나 몇 층에 서는지만 알리고,
    /// 칸 높이는 각 기기가 같은 서버 시각으로 같은 식을 풀어 그린다.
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
        }

        /// <summary>한 번의 움직임. 위치는 층 단위(1층이 0)이고 빠르기는 1초에 가는 층 수다. 방향이 0이면 서 있다.</summary>
        private struct Ride : INetworkSerializable
        {
            public double StartTime;
            public float StartPosition;
            public float StartSpeed;
            public int Direction;
            public int Target;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref StartTime);
                serializer.SerializeValue(ref StartPosition);
                serializer.SerializeValue(ref StartSpeed);
                serializer.SerializeValue(ref Direction);
                serializer.SerializeValue(ref Target);
            }
        }

        [Tooltip("아래층부터 위층 순서.")]
        [SerializeField] private Floor[] _floors;

        [Tooltip("칸 전체. 기준점이 칸 바닥 가운데이며, 1층에 선 자리에 놓는다.")]
        [SerializeField] private Transform _car;
        [Tooltip("칸 안으로 볼 영역의 크기. 칸 바닥 가운데 기준 로컬 좌표이며, 아래 끝이 바닥이다.")]
        [SerializeField] private Vector3 _carSize = new Vector3(2.4f, 3f, 2.2f);
        [Tooltip("칸 앞을 막는 보이지 않는 벽. 층 문이 닫힌 자리에 두고, 칸이 움직이는 동안만 켜서 층 사이로 나가지 못하게 한다.")]
        [SerializeField] private Collider _carGate;
        [Tooltip("층과 층 사이의 높이.")]
        [Min(0.1f)] [SerializeField] private float _floorHeight = 5f;
        [Tooltip("문짝이 옆으로 밀려 들어가는 거리.")]
        [Min(0f)] [SerializeField] private float _doorTravel = 1.1f;
        [Min(0.1f)] [SerializeField] private float _doorOpenDuration = 1f;
        [Min(0.1f)] [SerializeField] private float _doorCloseDuration = 1.5f;
        [Tooltip("문이 다 열린 뒤 닫기까지 기다리는 시간(초). 열림 버튼을 누르면 다시 센다.")]
        [Min(0f)] [SerializeField] private float _doorHoldTime = 3f;
        [Tooltip("다 빨라진 뒤 한 층을 지나는 데 걸리는 시간(초).")]
        [Min(0.1f)] [SerializeField] private float _floorTravelTime = 1.2f;
        [Tooltip("서 있다가 다 빨라지기까지 가는 거리(층). 멈출 때도 같은 거리에 걸쳐 느려진다.")]
        [Min(0.05f)] [SerializeField] private float _accelerationDistance = 0.5f;

        private readonly NetworkVariable<int> _currentFloor = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> _doorsOpen = new NetworkVariable<bool>();
        private readonly NetworkVariable<Ride> _ride = new NetworkVariable<Ride>();
        /// <summary>칸 안에서 등록한 층. 층마다 한 비트다. 조작반 불빛에 쓰므로 모두에게 알린다.</summary>
        private readonly NetworkVariable<int> _carCalls = new NetworkVariable<int>();
        /// <summary>바깥 버튼으로 부른 층. 층마다 한 비트다. 바깥 버튼 불빛에 쓰므로 모두에게 알린다.</summary>
        private readonly NetworkVariable<int> _hallCalls = new NetworkVariable<int>();

        private readonly List<NetworkObject> _remotePlayers = new List<NetworkObject>();

        // 서버만 쓴다.
        private int _lastDirection = 1;
        private float _holdTimer;

        // 각 기기가 쓴다. 문짝이 열린 정도(0~1)와 닫혔을 때의 자리, 1층에 선 칸의 자리.
        private float[] _doorOpenAmounts;
        private Vector3[] _closedLeft;
        private Vector3[] _closedRight;
        private Vector3 _carRest;

        public int FloorCount => _floors.Length;
        public int CurrentFloor => _currentFloor.Value;
        public bool IsMoving => _ride.Value.Direction != 0;

        private float CruiseSpeed => 1f / _floorTravelTime;
        private float Acceleration => CruiseSpeed * CruiseSpeed / (2f * _accelerationDistance);

        public string GetFloorName(int floor) => _floors[floor].Name;

        /// <summary>칸 안에서 그 층을 등록해 두었는지.</summary>
        public bool IsCarCallRegistered(int floor) => (_carCalls.Value & (1 << floor)) != 0;

        /// <summary>바깥 버튼으로 그 층을 불러 두었는지.</summary>
        public bool IsHallCallRegistered(int floor) => (_hallCalls.Value & (1 << floor)) != 0;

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

        public override void OnNetworkSpawn() => _doorsOpen.OnValueChanged += OnDoorsChanged;

        public override void OnNetworkDespawn() => _doorsOpen.OnValueChanged -= OnDoorsChanged;

        private void OnDoorsChanged(bool previous, bool open)
        {
            SoundEffects.Play(open ? Sound.ElevatorOpen : Sound.ElevatorClose, _floors[CurrentFloor].DoorLeft.position);
        }

        /// <summary>바깥 버튼. 그 층으로 부른다.</summary>
        public void Call(int floor)
        {
            if (IsSpawned)
            {
                SoundEffects.PlayButton();
                CallRpc(floor);
            }
        }

        /// <summary>칸 안 층 버튼. 등록되어 있지 않으면 등록하고, 등록되어 있으면 취소한다.</summary>
        public void ToggleCarCall(int floor)
        {
            if (IsSpawned)
                ToggleCarCallRpc(floor);
        }

        /// <summary>열림 버튼. 서 있으면 문을 열고, 열려 있으면 닫기까지 다시 기다린다.</summary>
        public void PressOpen()
        {
            if (IsSpawned)
                OpenRpc();
        }

        /// <summary>닫힘 버튼. 열려 있으면 기다리지 않고 바로 닫는다.</summary>
        public void PressClose()
        {
            if (IsSpawned)
                CloseRpc();
        }

        /// <summary>칸 안에 있는지.</summary>
        public bool IsInsideCar(Vector3 position)
        {
            Vector3 local = _car.InverseTransformPoint(position);
            return IsAboveCar(position) && local.y >= -0.5f && local.y <= _carSize.y;
        }

        private void Update()
        {
            AnimateDoors(Time.deltaTime);
            if (IsServer)
                UpdateServer(Time.deltaTime);
            _car.position = _carRest + Vector3.up * (GetCarPosition() * _floorHeight);
            _carGate.enabled = IsSpawned && IsMoving;
        }

        /// <summary>몸은 물리로 움직이므로 칸에 싣는 일도 물리 단계에서 한다.</summary>
        private void FixedUpdate() => CarryLocalPlayer();

        /// <summary>
        /// 다른 사람의 높이는 네트워크로 늦게 와서, 칸이 움직이는 동안 바닥에 묻히거나 떠 보인다.
        /// 칸 바닥 위에 있는 다른 사람은 이 기기가 그린 칸 바닥 높이에 맞춰 그린다.
        /// NetworkTransform이 다른 사람의 자리를 정한(PreLateUpdate) 뒤라 LateUpdate에서 고친다.
        /// </summary>
        private void LateUpdate()
        {
            if (!IsSpawned)
                return;
            float height = _car.position.y;
            RemotePlayers.Collect(NetworkManager, _remotePlayers);
            foreach (NetworkObject spawned in _remotePlayers)
            {
                if (!IsAboveCar(spawned.transform.position))
                    continue;
                Vector3 position = spawned.transform.position;
                position.y = height;
                spawned.transform.position = position;
            }
        }

        [Rpc(SendTo.Server)]
        private void CallRpc(int floor)
        {
            if (!IsValidFloor(floor))
                return;
            if (IsStoppedAt(floor))
                OpenDoors();
            else
                _hallCalls.Value |= 1 << floor;
        }

        [Rpc(SendTo.Server)]
        private void ToggleCarCallRpc(int floor)
        {
            if (!IsValidFloor(floor))
                return;
            // 서 있는 층을 누르면 실제 엘리베이터처럼 문만 다시 연다.
            if (IsStoppedAt(floor))
                OpenDoors();
            else
                _carCalls.Value ^= 1 << floor;
        }

        [Rpc(SendTo.Server)]
        private void OpenRpc()
        {
            if (!IsMoving)
                OpenDoors();
        }

        [Rpc(SendTo.Server)]
        private void CloseRpc()
        {
            if (!IsMoving && _doorsOpen.Value)
                _doorsOpen.Value = false;
        }

        private bool IsValidFloor(int floor) => floor >= 0 && floor < _floors.Length;

        private bool IsStoppedAt(int floor) => !IsMoving && _currentFloor.Value == floor;

        private bool IsRequested(int floor) => ((_carCalls.Value | _hallCalls.Value) &(1 << floor)) != 0;

        private void OpenDoors()
        {
            _doorsOpen.Value = true;
            _holdTimer = _doorHoldTime;
        }

        private void UpdateServer(float deltaTime)
        {
            if (IsMoving)
            {
                UpdateRide();
                return;
            }

            int floor = _currentFloor.Value;
            if (IsRequested(floor))
            {
                // 서 있는 층에 온 부름은 바로 받아 문을 연다.
                ClearCalls(floor);
                OpenDoors();
            }

            float doorAmount = _doorOpenAmounts[floor];
            if (_doorsOpen.Value)
            {
                // 다 열린 뒤부터 기다린다.
                if (doorAmount >= 1f)
                {
                    _holdTimer -= deltaTime;
                    if (_holdTimer <= 0f)
                        _doorsOpen.Value = false;
                }

                return;
            }

            // 문이 다 닫혀야 떠난다.
            if (doorAmount <= 0f && (_carCalls.Value | _hallCalls.Value) != 0)
                Depart();
        }

        /// <summary>서 있다가 떠난다. 가던 방향에 등록된 층이 있으면 그쪽으로, 없으면 반대쪽으로 간다.</summary>
        private void Depart()
        {
            int floor = _currentFloor.Value;
            int direction = HasRequestBeyond(floor, _lastDirection) ? _lastDirection : -_lastDirection;
            if (!HasRequestBeyond(floor, direction))
                return;
            _lastDirection = direction;
            StartRide(floor, 0f, direction, FindNearestRequest(floor, direction));
        }

        /// <summary>
        /// 가는 중에 목표를 고르고, 바뀌었으면 지금 자리와 빠르기에서 다시 잡는다. 목표에 서면 문을 연다.
        /// 칸 높이를 그리는 각 기기와 같은 서버 시각으로 재야, 사람을 다 싣기 전에 멈추지 않는다.
        /// </summary>
        private void UpdateRide()
        {
            Ride ride = _ride.Value;
            float elapsed = (float)(NetworkManager.ServerTime.Time - ride.StartTime);
            Evaluate(ride, elapsed, out float position, out float speed, out bool hasArrived);
            _currentFloor.Value = Mathf.Clamp(Mathf.RoundToInt(position), 0, _floors.Length - 1);

            if (hasArrived)
            {
                _currentFloor.Value = ride.Target;
                _ride.Value = default;
                ClearCalls(ride.Target);
                OpenDoors();
                return;
            }

            int target = ChooseStop(position, speed, ride.Direction, ride.Target);
            if (target != ride.Target)
                StartRide(position, speed, ride.Direction, target);
        }

        private void StartRide(float position, float speed, int direction, int target)
        {
            _ride.Value = new Ride
            {
                StartTime = NetworkManager.ServerTime.Time,
                StartPosition = position,
                StartSpeed = speed,
                Direction = direction,
                Target = target,
            };
        }

        /// <summary>
        /// 가는 방향 앞쪽에서 등록된 층 가운데 지금 빠르기로 멈출 수 있는 가장 가까운 층.
        /// 그런 층이 없으면 멈출 수 있는 가장 가까운 층에 선다.
        /// 지금 목표는 멈추도록 잡아 둔 층이라, 느려지는 동안 계산 오차로 빠지지 않게 늘 후보로 둔다.
        /// </summary>
        private int ChooseStop(float position, float speed, int direction, int currentTarget)
        {
            float stoppingDistance = speed * speed / (2f * Acceleration);
            int nearestStop = -1;
            int nearestRequest = -1;
            for (int floor = 0; floor < _floors.Length; floor++)
            {
                float distance = (floor - position) * direction;
                if (floor != currentTarget && distance < stoppingDistance)
                    continue;
                if (nearestStop < 0 || distance < (nearestStop - position) * direction)
                    nearestStop = floor;
                if (IsRequested(floor) && (nearestRequest < 0 || distance < (nearestRequest - position) * direction))
                    nearestRequest = floor;
            }

            return nearestRequest >= 0 ? nearestRequest : nearestStop;
        }

        private bool HasRequestBeyond(int floor, int direction)
        {
            for (int other = floor + direction; other >= 0 && other < _floors.Length; other += direction)
            {
                if (IsRequested(other))
                    return true;
            }

            return false;
        }

        private int FindNearestRequest(int floor, int direction)
        {
            for (int other = floor + direction; other >= 0 && other < _floors.Length; other += direction)
            {
                if (IsRequested(other))
                    return other;
            }

            return floor;
        }

        private void ClearCalls(int floor)
        {
            _hallCalls.Value &= ~(1 << floor);
            _carCalls.Value &= ~(1 << floor);
        }

        /// <summary>칸이 지금 있는 위치(층 단위). 층 사이를 지나는 중이면 소수다.</summary>
        private float GetCarPosition()
        {
            if (!IsSpawned)
                return 0f;
            Ride ride = _ride.Value;
            if (ride.Direction == 0)
                return _currentFloor.Value;
            Evaluate(ride, (float)(NetworkManager.ServerTime.Time - ride.StartTime), out float position, out _, out _);
            return position;
        }

        /// <summary>
        /// 떠난 뒤 elapsed초가 지났을 때의 위치와 빠르기. 떠날 때 빠르기에서 다 빨라질 때까지 일정하게 빨라지고,
        /// 다 빨라진 빠르기로 가다가, 목표 층 앞에서 일정하게 느려져 선다. 거리가 짧으면 다 빨라지기 전에 느려진다.
        /// </summary>
        private void Evaluate(Ride ride, float elapsed, out float position, out float speed, out bool hasArrived)
        {
            float acceleration = Acceleration;
            float distance = Mathf.Abs(ride.Target - ride.StartPosition);
            float startSpeed = ride.StartSpeed;
            float peakSpeed = Mathf.Min(CruiseSpeed,
                Mathf.Sqrt(acceleration * distance + startSpeed * startSpeed * 0.5f));
            peakSpeed = Mathf.Max(peakSpeed, startSpeed);

            float speedUpTime = (peakSpeed - startSpeed) / acceleration;
            float speedUpDistance = (peakSpeed * peakSpeed - startSpeed * startSpeed) / (2f * acceleration);
            float slowDownTime = peakSpeed / acceleration;
            float slowDownDistance = peakSpeed * peakSpeed / (2f * acceleration);
            float cruiseDistance = Mathf.Max(0f, distance - speedUpDistance - slowDownDistance);
            float cruiseTime = peakSpeed > 0f ? cruiseDistance / peakSpeed : 0f;

            float travelled;
            hasArrived = false;
            if (elapsed < speedUpTime)
            {
                travelled = startSpeed * elapsed + 0.5f * acceleration * elapsed * elapsed;
                speed = startSpeed + acceleration * elapsed;
            }
            else if (elapsed < speedUpTime + cruiseTime)
            {
                travelled = speedUpDistance + peakSpeed * (elapsed - speedUpTime);
                speed = peakSpeed;
            }
            else if (elapsed < speedUpTime + cruiseTime + slowDownTime)
            {
                float slowing = elapsed - speedUpTime - cruiseTime;
                travelled = speedUpDistance + cruiseDistance + peakSpeed * slowing - 0.5f * acceleration * slowing * slowing;
                speed = peakSpeed - acceleration * slowing;
            }
            else
            {
                travelled = distance;
                speed = 0f;
                hasArrived = true;
            }

            position = ride.StartPosition + ride.Direction * Mathf.Min(travelled, distance);
        }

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

        /// <summary>엘리베이터가 서 있는 층의 문만 열린 상태를 따라 미끄러진다. 닫히다가 다시 열면 그 자리에서 되돌아간다.</summary>
        private void AnimateDoors(float deltaTime)
        {
            for (int index = 0; index < _floors.Length; index++)
            {
                bool isOpen = IsSpawned && _doorsOpen.Value && IsStoppedAt(index);
                float duration = isOpen ? _doorOpenDuration : _doorCloseDuration;
                _doorOpenAmounts[index] = Mathf.MoveTowards(_doorOpenAmounts[index], isOpen ? 1f : 0f,
                    deltaTime / duration);
                float offset = Mathf.SmoothStep(0f, 1f, _doorOpenAmounts[index]) * _doorTravel;
                _floors[index].DoorLeft.localPosition = _closedLeft[index] + Vector3.left * offset;
                _floors[index].DoorRight.localPosition = _closedRight[index] + Vector3.right * offset;
            }
        }
    }
}
