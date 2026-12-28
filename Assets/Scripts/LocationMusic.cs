using System.Collections.Generic;
using OverCleaning.InGame;
using OverCleaning.Lobby;
using OverCleaning.Network;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OverCleaning
{
    /// <summary>
    /// 시작 화면과 대기방(1~4층·엘리베이터)의 위치에 맞춰 배경음악을 부드럽게 전환한다.
    /// 스테이지에서는 GameRound가 스테이지 전용 음악을 재생하므로 여기서는 자동으로 잦아든다.
    /// </summary>
    public sealed class LocationMusic : MonoBehaviour
    {
        private const string ResourceFolder = "Music/";
        private const string StartTrack = "StartTheme";
        private const string LobbyTrack = "LobbyTheme";
        private const string Floor2Track = "Floor2Theme";
        private const string Floor3Track = "Floor3Theme";
        private const string Floor4Track = "Floor4Theme";
        private const string ElevatorTrack = "ElevatorTheme";

        private const float DefaultVolume = 0.16f;
        private const float ElevatorVolume = 0.14f;
        private const float FadeSpeed = 0.22f;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private AudioSource _activeSource;
        private AudioSource _fadingSource;
        private string _currentTrack;
        private float _activeTargetRatio;

        private string _cachedSceneName;
        private bool _hasGameRound;
        private Elevator _elevator;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (FindAnyObjectByType<LocationMusic>() != null)
                return;

            GameObject host = new GameObject(nameof(LocationMusic));
            DontDestroyOnLoad(host);
            host.AddComponent<LocationMusic>();
        }

        private void Awake()
        {
            _activeSource = CreateSource();
            _fadingSource = CreateSource();
            RefreshSceneCache();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshSceneCache();
        }

        private void RefreshSceneCache()
        {
            _cachedSceneName = SceneManager.GetActiveScene().name;
            _hasGameRound = FindAnyObjectByType<GameRound>() != null;
            _elevator = _cachedSceneName == GameSession.RoomSceneName ? FindAnyObjectByType<Elevator>() : null;
        }

        private void Update()
        {
            string desiredTrack = ResolveTrackName();
            if (desiredTrack != _currentTrack)
                SwitchTrack(desiredTrack);

            UpdateVolumes();
        }

        private string ResolveTrackName()
        {
            if (_hasGameRound)
                return null;

            if (_cachedSceneName == GameSession.StartSceneName)
                return StartTrack;

            if (_cachedSceneName != GameSession.RoomSceneName)
                return null;

            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.LocalClient != null
                ? manager.LocalClient.PlayerObject
                : null;
            if (player == null)
                return LobbyTrack;

            Vector3 position = player.transform.position;
            if (_elevator != null && _elevator.IsSpawned && _elevator.IsInsideCar(position))
                return ElevatorTrack;

            int floor = HotelFloorCulling.GetFloorAt(position.y);
            switch (floor)
            {
                case 1: return Floor2Track;
                case 2: return Floor3Track;
                case 3: return Floor4Track;
                default: return LobbyTrack;
            }
        }

        private void SwitchTrack(string trackName)
        {
            _currentTrack = trackName;

            // 기존 재생 중이던 트랙은 페이드아웃 슬롯으로 넘긴다.
            if (_fadingSource.isPlaying)
                _fadingSource.Stop();
            (_activeSource, _fadingSource) = (_fadingSource, _activeSource);

            if (string.IsNullOrEmpty(trackName))
            {
                _activeSource.Stop();
                _activeSource.clip = null;
                _activeTargetRatio = 0f;
                return;
            }

            AudioClip clip = LoadClip(trackName);
            if (clip == null)
                return;

            _activeSource.clip = clip;
            _activeSource.volume = 0f;
            _activeSource.Play();
            _activeTargetRatio = trackName == ElevatorTrack ? ElevatorVolume : DefaultVolume;
        }

        private void UpdateVolumes()
        {
            float musicScale = SoundSettings.MusicVolume;
            float drowsinessDuck = Mathf.Lerp(1f, 0.45f, DozeOverlay.ScreenDrowsiness);
            float step = FadeSpeed * Time.unscaledDeltaTime;

            if (_activeSource.isPlaying)
            {
                float target = _activeTargetRatio * musicScale * drowsinessDuck;
                _activeSource.volume = Mathf.MoveTowards(_activeSource.volume, target, step);
            }

            if (_fadingSource.isPlaying)
            {
                _fadingSource.volume = Mathf.MoveTowards(_fadingSource.volume, 0f, step * 1.4f);
                if (_fadingSource.volume <= 0.0001f)
                {
                    _fadingSource.volume = 0f;
                    _fadingSource.Stop();
                }
            }
        }

        private AudioClip LoadClip(string trackName)
        {
            if (!_clips.TryGetValue(trackName, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>(ResourceFolder + trackName);
                _clips.Add(trackName, clip);
            }

            return clip;
        }

        private AudioSource CreateSource()
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }
    }
}
