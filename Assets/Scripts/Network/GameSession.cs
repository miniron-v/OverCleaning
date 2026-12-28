using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Lobbies;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OverCleaning.Network
{
    /// <summary>
    /// 방 생성과 참가를 담당한다. Relay 연결은 세션 옵션이 대신 처리하므로
    /// 이 클래스는 방 코드와 현재 세션만 들고 있는다.
    /// </summary>
    public static class GameSession
    {
        public const int MaxPlayers = 4;
        public const string StartSceneName = "Start";
        public const string RoomSceneName = "Room";

        private static bool _isJoining;
        private static bool _isSceneLoading;

        private const string NicknameProperty = "nickname";

        public static ISession Current { get; private set; }

        /// <summary>
        /// 호스트가 Netcode 접속과 세션 참가자를 짝지어 둔다.
        /// 접속이 끊겨도 세션은 참가자를 스스로 빼지 않으므로 호스트가 이 짝으로 찾아 뺀다.
        /// </summary>
        private static readonly Dictionary<ulong, string> _playerIdsByClient = new Dictionary<ulong, string>();

        /// <summary>참가에 쓰는 방 코드. 세션이 없으면 빈 문자열이다.</summary>
        public static string Code => Current != null ? Current.Code : string.Empty;

        public static async Task<ISession> CreateAsync(string nickname)
        {
            await GameServices.SignInAsync();

            SessionOptions options = new SessionOptions
            {
                MaxPlayers = MaxPlayers,
                IsPrivate = true,
                PlayerProperties = BuildPlayerProperties(nickname),
            }.WithRelayNetwork();

            try
            {
                Current = await MultiplayerService.Instance.CreateSessionAsync(options);
            }
            catch (SessionException exception)
            {
                throw await FindCauseAsync(exception, () => LobbyService.Instance.GetJoinedLobbiesAsync());
            }

            // 방을 다시 만들어도 한 번만 받도록 먼저 뺀다.
            NetworkManager.Singleton.OnClientDisconnectCallback -= RemoveDisconnectedPlayer;
            NetworkManager.Singleton.OnClientDisconnectCallback += RemoveDisconnectedPlayer;
            Debug.Log($"방을 만들었습니다. 코드: {Current.Code}");
            return Current;
        }

        /// <summary>
        /// 참가자는 접속하면 Netcode가 곧바로 호스트의 씬으로 옮긴다.
        /// beforeEnter를 주면 씬은 미리 불러 두고, 그 작업을 마칠 때까지 화면 전환만 미룬다.
        /// </summary>
        public static async Task<ISession> JoinAsync(string code, string nickname,
            Func<Task> beforeEnter = null)
        {
            _isJoining = true;
            _isSceneLoading = false;
            try
            {
                return await ConnectAsync(code, nickname, beforeEnter);
            }
            catch
            {
                LostConnectionWhileEntering = _isSceneLoading;
                throw;
            }
            finally
            {
                _isJoining = false;
            }
        }

        private static async Task<ISession> ConnectAsync(string code, string nickname, Func<Task> beforeEnter)
        {
            await GameServices.SignInAsync();

            JoinSessionOptions options = new JoinSessionOptions
            {
                PlayerProperties = BuildPlayerProperties(nickname),
            };

            // 씬 관리자는 접속을 시작할 때 새로 만들어지므로 그때 이벤트를 건다.
            NetworkManager manager = NetworkManager.Singleton;
            void WatchScenes() => HoldNextScene(manager.SceneManager, beforeEnter);

            // 코드는 대소문자를 가리지 않도록 서버가 쓰는 대문자로 맞춘다.
            code = code.Trim().ToUpperInvariant();
            manager.OnClientStarted += WatchScenes;
            try
            {
                Current = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, options);
            }
            catch (SessionException exception) when (!_isSceneLoading)
            {
                throw await FindCauseAsync(exception, () => ProbeJoinAsync(code));
            }
            finally
            {
                manager.OnClientStarted -= WatchScenes;
            }

            Debug.Log($"방에 참가했습니다. 코드: {Current.Code}");
            return Current;
        }

        /// <summary>다음에 불러오는 씬 하나만 beforeEnter를 마칠 때까지 켜지 않는다.</summary>
        private static void HoldNextScene(NetworkSceneManager sceneManager, Func<Task> beforeEnter)
        {
            if (beforeEnter == null)
                return;

            sceneManager.OnSceneEvent += HoldScene;

            void HoldScene(SceneEvent sceneEvent)
            {
                if (sceneEvent.SceneEventType != SceneEventType.Load)
                    return;

                sceneManager.OnSceneEvent -= HoldScene;
                _isSceneLoading = true;
                _ = HoldSceneAsync(sceneEvent.AsyncOperation, beforeEnter);
            }
        }

        private static async Task HoldSceneAsync(AsyncOperation sceneLoad, Func<Task> beforeEnter)
        {
            sceneLoad.allowSceneActivation = false;
            Task preparing = beforeEnter();
            // 참가하다 접속이 끊겼으면 실패로 확정될 때까지 기다린다. 불러오던 씬은 취소할 수 없어,
            // 일단 켠 뒤 그 씬이 시작 화면으로 돌려보낸다.
            while (!LostConnectionWhileEntering &&
                   (!preparing.IsCompleted || _isJoining && !IsNetworkRunning))
                await Awaitable.NextFrameAsync();
            sceneLoad.allowSceneActivation = true;
        }

        /// <summary>
        /// 세션 패키지는 가득 찬 방이나 끊긴 네트워크 같은 로비 오류를 모두 Unknown으로 바꿔 돌려준다.
        /// 그때만 로비에 직접 다시 물어 원래 오류를 찾는다. 찾지 못하면 받은 예외를 그대로 돌려준다.
        /// </summary>
        private static async Task<Exception> FindCauseAsync(SessionException exception, Func<Task> probe)
        {
            if (exception.Error != SessionError.Unknown || exception.InnerException != null)
                return exception;

            try
            {
                await probe();
            }
            catch (LobbyServiceException cause)
            {
                return cause;
            }

            return exception;
        }

        /// <summary>참가할 수 없는 이유를 로비의 예외로 알아낸다. 그사이 자리가 나서 들어가졌으면 바로 나온다.</summary>
        private static async Task ProbeJoinAsync(string code)
        {
            string lobbyId = (await LobbyService.Instance.JoinLobbyByCodeAsync(code)).Id;
            await LobbyService.Instance.RemovePlayerAsync(lobbyId, GameServices.PlayerId);
        }

        /// <summary>
        /// 고른 스테이지의 씬으로 전원을 옮긴다. 호스트만 호출한다.
        /// Netcode의 씬 관리가 참가자들의 씬도 함께 옮긴다.
        /// </summary>
        public static void LoadStageScene(string sceneName) => LoadNetworkScene(sceneName);

        /// <summary>
        /// 룸으로 이동한다. 방에 처음 들어갈 때와 게임이 끝난 뒤 모두 쓴다.
        /// 호스트만 씬을 바꾸고, 참가자는 서버가 있는 씬으로 따라온다.
        /// beforeEnter를 주면 그 작업을 마칠 때까지 호스트의 화면 전환을 미룬다.
        /// </summary>
        public static void EnterRoom(Func<Task> beforeEnter = null)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsServer)
                HoldNextScene(manager.SceneManager, beforeEnter);
            LoadNetworkScene(RoomSceneName);
        }

        /// <summary>
        /// 씬 관리가 켜져 있으면 Unity가 아니라 Netcode를 통해 씬을 바꿔야 상태가 어긋나지 않는다.
        /// 참가자는 호스트가 정한 씬으로 자동으로 이동하므로 아무것도 하지 않는다.
        /// </summary>
        private static void LoadNetworkScene(string sceneName)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null)
            {
                Debug.LogWarning("NetworkManager가 없어 씬을 바꾸지 못했습니다.");
                return;
            }

            // 참가자는 접속하면서 서버가 있는 씬으로 동기화되므로 직접 바꾸지 않는다.
            if (!manager.IsServer)
                return;

            SceneEventProgressStatus status =
                manager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
                Debug.LogError($"씬 '{sceneName}' 전환에 실패했습니다: {status}");
        }

        public static bool IsNetworkRunning
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                return manager != null && manager.IsListening && !manager.ShutdownInProgress;
            }
        }

        /// <summary>룸을 불러오는 도중에 접속이 끊겨 참가하지 못했는지. 시작 화면이 알린 뒤 지운다.</summary>
        public static bool LostConnectionWhileEntering { get; set; }

        public static async Task LeaveAsync()
        {
            if (Current == null)
                return;
            await Current.LeaveAsync();
            Current = null;
            _playerIdsByClient.Clear();
        }

        /// <summary>참가자가 접속하면 자기 세션 플레이어 ID를 알려온다. 호스트에서만 불린다.</summary>
        public static void RegisterClient(ulong clientId, string playerId) => _playerIdsByClient[clientId] = playerId;

        /// <summary>
        /// 팅긴 참가자를 세션에서 뺀다. 스스로 나간 경우는 이미 빠져 있으므로 건너뛴다.
        /// </summary>
        private static async void RemoveDisconnectedPlayer(ulong clientId)
        {
            // 호스트 자신이 끊기는 것은 방을 닫는 것이므로 세션 정리는 LeaveAsync에 맡긴다.
            if (clientId == NetworkManager.ServerClientId)
                return;
            if (!_playerIdsByClient.Remove(clientId, out string playerId))
                return;
            if (Current == null || !Current.IsHost || !HasPlayer(playerId))
                return;

            try
            {
                await Current.AsHost().RemovePlayerAsync(playerId);
                Debug.Log($"접속이 끊긴 참가자를 방에서 뺐습니다: {playerId}");
            }
            catch (Exception exception)
            {
                // 확인하는 사이에 스스로 나갔을 수 있다. 결과는 같으므로 경고만 남긴다.
                Debug.LogWarning($"참가자를 방에서 빼지 못했습니다: {exception.Message}");
            }
        }

        private static bool HasPlayer(string playerId)
        {
            foreach (IReadOnlyPlayer player in Current.Players)
            {
                if (player.Id == playerId)
                    return true;
            }
            return false;
        }

        private static Dictionary<string, PlayerProperty> BuildPlayerProperties(
            string nickname)
        {
            return new Dictionary<string, PlayerProperty>
            {
                // 같은 방의 다른 참가자도 읽어야 하므로 공개 범위로 둔다.
                [NicknameProperty] = new PlayerProperty(nickname, VisibilityPropertyOptions.Member),
            };
        }

        /// <summary>참가자의 닉네임. 값이 없으면 빈 문자열이다.</summary>
        public static string GetNickname(IReadOnlyPlayer player)
        {
            if (player?.Properties != null &&
                player.Properties.TryGetValue(NicknameProperty, out PlayerProperty property))
                return property.Value;
            return string.Empty;
        }

        /// <summary>이 기기 플레이어의 닉네임. 세션이 없으면 빈 문자열이다.</summary>
        public static string LocalNickname => Current != null ? GetNickname(Current.CurrentPlayer) : string.Empty;
    }
}
