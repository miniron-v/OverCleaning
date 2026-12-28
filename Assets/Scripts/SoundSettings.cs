using System;
using OverCleaning.InGame;
using OverCleaning.Network;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OverCleaning
{
    /// <summary>
    /// 사용자가 전체·배경음악·효과음 음량과 음소거를 조절하고 저장한다.
    /// 시작 화면과 대기방(로비)에서 Esc 키로 설정창을 열어 조절할 수 있으며, 게임 중에는 열리지 않는다.
    /// </summary>
    public sealed class SoundSettings : MonoBehaviour
    {
        private const string MasterVolumeKey = "OverCleaning.Sound.Master";
        private const string MusicVolumeKey = "OverCleaning.Sound.Music";
        private const string EffectsVolumeKey = "OverCleaning.Sound.Effects";
        private const string MutedKey = "OverCleaning.Sound.Muted";

        private const float PreviewInterval = 0.14f;
        private const float PanelWidth = 360f;
        private const float PanelHeight = 258f;

        private static bool _isLoaded;
        private static float _masterVolume = 1f;
        private static float _musicVolume = 1f;
        private static float _effectsVolume = 1f;
        private static bool _isMuted;

        private static Texture2D _buttonTexture;
        private static Texture2D _buttonHoverTexture;
        private static GUIStyle _buttonStyle;
        private static GUIStyle _activeButtonStyle;
        private static GUIStyle _percentStyle;
        private static GUIStyle _hintCenterStyle;
        private static GUIStyle _sliderThumbStyle;

        private float _lastPreviewTime = float.NegativeInfinity;

        /// <summary>음량이나 음소거가 바뀌면 재생 중인 소리들이 바로 따라가도록 알린다.</summary>
        public static event Action Changed;

        public static bool IsPanelOpen { get; private set; }

        public static float MasterVolume
        {
            get
            {
                EnsureLoaded();
                return _masterVolume;
            }
            set => SetMasterVolume(value);
        }

        public static float MusicVolume
        {
            get
            {
                EnsureLoaded();
                return _musicVolume;
            }
            set => SetMusicVolume(value);
        }

        public static float EffectsVolume
        {
            get
            {
                EnsureLoaded();
                return _effectsVolume;
            }
            set => SetEffectsVolume(value);
        }

        public static bool IsMuted
        {
            get
            {
                EnsureLoaded();
                return _isMuted;
            }
            set => SetMuted(value);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            EnsureLoaded();
            if (Application.isBatchMode || FindAnyObjectByType<SoundSettings>() != null)
                return;

            GameObject host = new GameObject(nameof(SoundSettings));
            DontDestroyOnLoad(host);
            host.AddComponent<SoundSettings>();
        }

        public static void ResetDefaults()
        {
            EnsureLoaded();
            _masterVolume = 1f;
            _musicVolume = 1f;
            _effectsVolume = 1f;
            _isMuted = false;
            ApplyAndSave();
        }

        public static void Open() => IsPanelOpen = true;

        /// <summary>시작 화면과 대기방(로비)에서만 설정창을 열 수 있다.</summary>
        public static bool CanOpenInScene(string sceneName) =>
            sceneName == GameSession.StartSceneName || sceneName == GameSession.RoomSceneName;

        private static bool CanOpenHere => CanOpenInScene(SceneManager.GetActiveScene().name);

        private static void EnsureLoaded()
        {
            if (_isLoaded)
                return;

            _isLoaded = true;
            _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f));
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
            _effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsVolumeKey, 1f));
            _isMuted = PlayerPrefs.GetInt(MutedKey, 0) != 0;
            ApplyListenerVolume();
        }

        private static void SetMasterVolume(float volume)
        {
            EnsureLoaded();
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_masterVolume, clamped))
                return;

            _masterVolume = clamped;
            if (_isMuted && clamped > 0f)
                _isMuted = false;
            ApplyAndSave();
        }

        private static void SetMusicVolume(float volume)
        {
            EnsureLoaded();
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_musicVolume, clamped))
                return;

            _musicVolume = clamped;
            ApplyAndSave();
        }

        private static void SetEffectsVolume(float volume)
        {
            EnsureLoaded();
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(_effectsVolume, clamped))
                return;

            _effectsVolume = clamped;
            ApplyAndSave();
        }

        private static void SetMuted(bool muted)
        {
            EnsureLoaded();
            if (_isMuted == muted)
                return;

            _isMuted = muted;
            ApplyAndSave();
        }

        private static void ApplyListenerVolume()
        {
            AudioListener.volume = _isMuted ? 0f : _masterVolume;
        }

        private static void ApplyAndSave()
        {
            ApplyListenerVolume();
            PlayerPrefs.SetFloat(MasterVolumeKey, _masterVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, _musicVolume);
            PlayerPrefs.SetFloat(EffectsVolumeKey, _effectsVolume);
            PlayerPrefs.SetInt(MutedKey, _isMuted ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!CanOpenInScene(scene.name))
                IsPanelOpen = false;
        }

        private void Update()
        {
            if (!CanOpenHere)
            {
                IsPanelOpen = false;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                TogglePanel();
        }

        private void TogglePanel()
        {
            IsPanelOpen = !IsPanelOpen;
            SoundEffects.PlayButton();
        }

        private void OnGUI()
        {
            if (!IsPanelOpen || !CanOpenHere)
                return;

            EnsureStyles();
            int previousDepth = GUI.depth;
            GUI.depth = -100;
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();

            Vector2 screen = HudStyle.VirtualScreen;
            Color previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.48f);
            GUI.DrawTexture(new Rect(0f, 0f, screen.x, screen.y), Texture2D.whiteTexture);
            GUI.color = previousColor;

            Rect panelRect = new Rect(
                (screen.x - PanelWidth) * 0.5f,
                (screen.y - PanelHeight) * 0.5f,
                PanelWidth,
                PanelHeight);
            DrawPanel(panelRect);

            GUI.matrix = previousMatrix;
            GUI.depth = previousDepth;
        }

        private void DrawPanel(Rect panelRect)
        {
            HudStyle.Panel(panelRect);

            float contentLeft = panelRect.x + 20f;
            float contentWidth = panelRect.width - 40f;
            float top = panelRect.y + 18f;

            GUI.Label(new Rect(contentLeft, top, contentWidth - 64f, 24f),
                "설정", HudStyle.TitleStyle);
            if (GUI.Button(new Rect(panelRect.xMax - 74f, top - 2f, 54f, 26f), "닫기", _buttonStyle))
                TogglePanel();

            GUI.Label(new Rect(contentLeft, top + 34f, contentWidth, 18f),
                "음향", HudStyle.HintStyle);

            float rowTop = top + 58f;
            float newMaster = DrawSliderRow(contentLeft, rowTop, contentWidth, "전체", MasterVolume);
            if (!Mathf.Approximately(newMaster, MasterVolume))
            {
                MasterVolume = newMaster;
                PlayPreviewSound();
            }

            float newMusic = DrawSliderRow(contentLeft, rowTop + 36f, contentWidth, "배경음악", MusicVolume);
            if (!Mathf.Approximately(newMusic, MusicVolume))
                MusicVolume = newMusic;

            float newEffects = DrawSliderRow(contentLeft, rowTop + 72f, contentWidth, "효과음", EffectsVolume);
            if (!Mathf.Approximately(newEffects, EffectsVolume))
            {
                EffectsVolume = newEffects;
                PlayPreviewSound();
            }

            float buttonTop = panelRect.yMax - 68f;
            float halfWidth = (contentWidth - 10f) * 0.5f;
            string muteLabel = IsMuted ? "음소거 해제" : "음소거";
            if (GUI.Button(new Rect(contentLeft, buttonTop, halfWidth, 30f),
                    muteLabel, IsMuted ? _activeButtonStyle : _buttonStyle))
            {
                IsMuted = !IsMuted;
                if (!IsMuted)
                    SoundEffects.PlayButton();
            }

            if (GUI.Button(new Rect(contentLeft + halfWidth + 10f, buttonTop, halfWidth, 30f),
                    "기본값", _buttonStyle))
            {
                ResetDefaults();
                SoundEffects.PlayButton();
            }

            GUI.Label(new Rect(contentLeft, panelRect.yMax - 28f, contentWidth, 18f),
                "ESC 키로 닫기", _hintCenterStyle);
        }

        private float DrawSliderRow(float left, float top, float width, string label, float value)
        {
            const float labelWidth = 68f;
            const float percentWidth = 44f;
            const float gap = 8f;

            GUI.Label(new Rect(left, top, labelWidth, 22f), label, HudStyle.BodyStyle);

            float sliderLeft = left + labelWidth + gap;
            float sliderWidth = width - labelWidth - percentWidth - gap * 2f;
            Rect sliderRect = new Rect(sliderLeft, top + 3f, sliderWidth, 16f);
            Rect trackRect = new Rect(sliderLeft, top + 7f, sliderWidth, 8f);

            Color fillColor = IsMuted ? new Color(0.5f, 0.5f, 0.55f, 0.7f) : HudStyle.Accent;
            HudStyle.Bar(trackRect, value, fillColor);

            float updated = GUI.HorizontalSlider(sliderRect, value, 0f, 1f, GUIStyle.none, _sliderThumbStyle);

            float knobSize = 14f;
            float knobX = sliderLeft + (sliderWidth - knobSize) * Mathf.Clamp01(updated);
            Rect knobRect = new Rect(knobX, top + 4f, knobSize, knobSize);
            Color knobColor = IsMuted ? new Color(0.75f, 0.75f, 0.8f) : Color.white;
            HudStyle.Bar(knobRect, 1f, knobColor);

            string percentText = $"{Mathf.RoundToInt(updated * 100f)}%";
            GUI.Label(new Rect(left + width - percentWidth, top, percentWidth, 22f),
                percentText, _percentStyle);

            return updated;
        }

        private void PlayPreviewSound()
        {
            if (IsMuted || MasterVolume <= 0f || EffectsVolume <= 0f)
                return;
            if (Time.unscaledTime - _lastPreviewTime < PreviewInterval)
                return;

            _lastPreviewTime = Time.unscaledTime;
            SoundEffects.PlayButton();
        }

        private static void EnsureStyles()
        {
            if (_buttonStyle != null && _buttonTexture != null)
                return;

            _buttonTexture = CreateSolidTexture(new Color(0.14f, 0.14f, 0.2f, 0.92f));
            _buttonHoverTexture = CreateSolidTexture(new Color(0.24f, 0.22f, 0.3f, 0.96f));

            _buttonStyle = new GUIStyle(HudStyle.BodyStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { background = _buttonTexture, textColor = new Color(1f, 1f, 1f, 0.92f) },
                hover = { background = _buttonHoverTexture, textColor = HudStyle.Accent },
                active = { background = _buttonHoverTexture, textColor = HudStyle.Accent },
            };

            _activeButtonStyle = new GUIStyle(_buttonStyle)
            {
                normal = { background = _buttonHoverTexture, textColor = HudStyle.Accent },
            };

            _percentStyle = new GUIStyle(HudStyle.HintStyle)
            {
                alignment = TextAnchor.MiddleRight,
                fontSize = 12,
                normal = { textColor = new Color(1f, 1f, 1f, 0.78f) },
            };

            _hintCenterStyle = new GUIStyle(HudStyle.HintStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12,
            };

            _sliderThumbStyle = new GUIStyle(GUIStyle.none)
            {
                fixedWidth = 14f,
                fixedHeight = 16f,
            };
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                name = "SoundSettingsButton",
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
