using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning.Network
{
    /// <summary>
    /// 접속한 사람마다 플레이어를 하나씩 스폰한다.
    /// 이 컴포넌트가 있는 씬에서만 만들어, 시작 화면에는 플레이어가 생기지 않는다.
    ///
    /// 프리팹을 NetworkManager에 등록하지 않고 여기서 들고 있는 이유가 있다.
    /// 등록해두면 호스트가 접속하는 순간 Netcode가 시작 화면에서 먼저 스폰해버린다.
    /// </summary>
    public sealed class PlayerSpawner : MonoBehaviour
    {
        [Tooltip("스폰할 플레이어 프리팹. NetworkObject가 있어야 한다.")]
        [SerializeField] private GameObject _playerPrefab;

        [Tooltip("스폰 위치. 비어 있으면 이 오브젝트 자리에 겹쳐서 만든다.")]
        [SerializeField] private Transform[] _spawnPoints;

        [Tooltip("켜면 접속해도 바로 스폰하지 않고, 호스트 기기에서 스폰 키를 누를 때 만든다. 테스트 씬용.")]
        [SerializeField] private bool _spawnOnKey;

        [Tooltip("스폰 키. 호스트 기기에서 누르면 아직 없는 모든 접속자의 플레이어를 만든다.")]
        [SerializeField] private Key _spawnKey = Key.Space;

        private NetworkManager _manager;
        private bool _isServerReady;

        /// <summary>
        /// 누가 어느 스폰 지점을 쓰고 있는지. clientId는 재접속할 때마다 커지므로
        /// clientId로 지점을 정하면 나갔다 들어온 사람이 남아 있는 사람과 겹친다.
        /// </summary>
        private readonly Dictionary<ulong, int> _pointIndexByClient = new Dictionary<ulong, int>();

        private IEnumerator Start()
        {
            _manager = NetworkManager.Singleton;
            if (_manager == null)
            {
                Debug.LogWarning("NetworkManager가 없어 플레이어를 스폰하지 못했습니다.", this);
                yield break;
            }

            // 스폰은 서버만 한다. 참가자는 서버가 만든 것을 받기만 한다.
            // 호스트가 씬 시작보다 늦게 뜰 수 있으므로(테스트 씬의 포트 사다리처럼
            // 빈 포트를 찾는 동안) 포기하지 않고 서버가 되기를 기다린다.
            // 그 사이 참가자로 붙었다면 스폰은 호스트의 몫이니 그대로 빠진다.
            while (!_manager.IsServer)
            {
                if (_manager.IsConnectedClient)
                    yield break;
                yield return null;
            }

            // 이전 씬의 플레이어가 정리되기를 한 프레임 기다린다.
            // 아직 남아 있으면 이미 있는 것으로 보고 새로 만들지 않는다.
            yield return null;
            _isServerReady = true;
            _manager.OnClientDisconnectCallback += ReleasePoint;

            // 키 스폰 방식에서는 접속해도 바로 만들지 않는다. 키를 누를 때 모아서 만든다.
            if (_spawnOnKey)
                yield break;

            _manager.OnClientConnectedCallback += SpawnFor;
            foreach (ulong clientId in _manager.ConnectedClientsIds)
                SpawnFor(clientId);
        }

        /// <summary>키 스폰 방식. 호스트 기기에서 키를 누르면 아직 없는 모두를 스폰한다.</summary>
        private void Update()
        {
            if (!_spawnOnKey || !_isServerReady || _manager == null || !_manager.IsServer)
                return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[_spawnKey].wasPressedThisFrame)
                return;

            foreach (ulong clientId in _manager.ConnectedClientsIds)
                SpawnFor(clientId);
        }

        private void OnGUI()
        {
            // 아직 안 만든 사람이 있을 때만 호스트 화면에 안내를 띄운다.
            if (!_spawnOnKey || !_isServerReady || _manager == null || !_manager.IsServer)
                return;
            foreach (ulong clientId in _manager.ConnectedClientsIds)
            {
                if (!_manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
                    client.PlayerObject == null)
                {
                    Vector2 virtualScreen = OverCleaning.InGame.HudStyle.VirtualScreen;
                    Matrix4x4 previousMatrix = OverCleaning.InGame.HudStyle.BeginScaled();
                    GUI.Box(new Rect((virtualScreen.x - 280f) * 0.5f, virtualScreen.y - 60f, 280f, 30f),
                        $"{_spawnKey} 키: 플레이어 스폰");
                    GUI.matrix = previousMatrix;
                    return;
                }
            }
        }

        private void OnDestroy()
        {
            if (_manager != null)
            {
                _manager.OnClientConnectedCallback -= SpawnFor;
                _manager.OnClientDisconnectCallback -= ReleasePoint;
            }
        }

        /// <summary>나간 사람의 지점을 비워, 다음에 들어오는 사람이 쓰게 한다.</summary>
        private void ReleasePoint(ulong clientId)
        {
            _pointIndexByClient.Remove(clientId);
        }

        private void SpawnFor(ulong clientId)
        {
            // 씬을 다시 들어와도 이미 있는 플레이어를 또 만들지 않는다.
            if (_manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) &&
                client.PlayerObject != null)
                return;

            if (_playerPrefab == null)
            {
                Debug.LogError("PlayerSpawner에 플레이어 프리팹이 지정되어 있지 않습니다.", this);
                return;
            }

            GetSpawnPose(clientId, out Vector3 position, out Quaternion rotation);
            GameObject player = Instantiate(_playerPrefab, position, rotation);
            // 씬이 바뀌면 함께 사라지게 한다. 남겨두면 다음 씬에 이전 위치 그대로 따라와
            // 스폰 지점도 무시되고 키 배치를 다시 정할 기회도 없다.
            player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
        }

        /// <summary>
        /// 아무도 쓰지 않는 스폰 지점 중 앞쪽 것을 준다. 지점이 없으면 이 오브젝트 자리에 만든다.
        /// </summary>
        private void GetSpawnPose(ulong clientId, out Vector3 position, out Quaternion rotation)
        {
            if (_spawnPoints == null || _spawnPoints.Length == 0)
            {
                position = transform.position;
                rotation = transform.rotation;
                return;
            }

            int index = 0;
            while (_pointIndexByClient.ContainsValue(index))
                index++;
            // 지점보다 사람이 많으면 어쩔 수 없이 겹친다.
            index %= _spawnPoints.Length;
            _pointIndexByClient[clientId] = index;

            Transform point = _spawnPoints[index];
            position = point.position;
            rotation = point.rotation;
        }
    }
}
