using System;
using OverCleaning.InGame;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OverCleaning
{
    /// <summary>
    /// 사용자가 전체·배경음악·효과음 음량과 음소거를 조절하고 저장한다.
    /// 어떤 씬에서든 오른쪽 아래 버튼이나 Esc 키로 패널을 열어 즉시 조절할 수 있다.
    /// </summary>
    public sealed class SoundSettings : MonoBehaviour
    {
        private const string MasterVolumeKey = "OverCleaning.Sound.Master";
        private const string MusicVolumeKey = "OverCleaning.Sound.Music";
        private const string EffectsVolumeKey = "OverCleaning.Sound.Effects";
        private const string MutedKey = "OverCleaning.Sound.Muted";

        private const float PreviewInterval = 0.14f;
        private const float ScreenMargin = 16f;
        private const float ToggleButtonWidth = 104f;
        private const float ToggleButtonHeight = 36f;
        private const float PanelWidth = 304f;
        private const float PanelHeight = 204f;

        private static bool _isLoaded;
        private static float _masterVolume = 1f;
        private static float _musicVolume = 1f;
        private static float _effectsVolume = 1f;
        private static bool _isMuted;

        private static Texture2D _buttonTexture;
        private static Texture2D _buttonHoverTexture;
        private static GUIStyle _toggleStyle;
        private static GUIStyle _activeToggleStyle;
        private static GUIStyle _buttonStyle;
        private static GUIStyle _activeButtonStyle;
        private static GUIStyle _percentStyle;
        private static GUIStyle _sliderThumbStyle;

        private bool _isPanelOpen;
        private float _lastPreviewTime = float.NegativeInfinity;

        /// <summary>음량이나 음소거가 바뀌면 재생 중인 소리들이 바로 따라가도록 알린다.</summary>
        public static event Action Changed;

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

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                TogglePanel();
        }

        private void TogglePanel()
        {
            _isPanelOpen = !_isPanelOpen;
            SoundEffects.PlayButton();
        }

        private void OnGUI()
        {
            EnsureStyles();
            int previousDepth = GUI.depth;
            GUI.depth = -100;
            Matrix4x4 previousMatrix = HudStyle.BeginScaled();

            Vector2 screen = HudStyle.VirtualScreen;
            Rect toggleRect = new Rect(
                screen.x - ScreenMargin - ToggleButtonWidth,
                screen.y - ScreenMargin - ToggleButtonHeight,
                ToggleButtonWidth,
                ToggleButtonHeight);

            string toggleLabel = IsMuted ? "음향 꺼짐" : "음향 설정";
            HudStyle.Panel(toggleRect);
            GUIStyle toggleStyle = _isPanelOpen || IsMuted ? _activeToggleStyle : _toggleStyle;
            if (GUI.Button(toggleRect, toggleLabel, toggleStyle))
                TogglePanel();

            if (_isPanelOpen)
            {
                Rect panelRect = new Rect(
                    screen.x - ScreenMargin - PanelWidth,
                    toggleRect.y - 10f - PanelHeight,
                    PanelWidth,
                    PanelHeight);
                DrawPanel(panelRect);
            }

            GUI.matrix = previousMatrix;
            GUI.depth = previousDepth;
        }

        private void DrawPanel(Rect panelRect)
        {
            HudStyle.Panel(panelRect);

            float contentLeft = panelRect.x + 16f;
            float contentWidth = panelRect.width - 32f;
            float top = panelRect.y + 14f;

            GUI.Label(new Rect(contentLeft, top, contentWidth - 60f, 22f),
                "음향 설정", HudStyle.TitleStyle);
            if (GUI.Button(new Rect(panelRect.xMax - 68f, top - 2f, 52f, 24f), "닫기", _buttonStyle))
                TogglePanel();

            float rowTop = top + 36f;
            float newMaster = DrawSliderRow(contentLeft, rowTop, contentWidth, "전체", MasterVolume);
            if (!Mathf.Approximately(newMaster, MasterVolume))
            {
                MasterVolume = newMaster;
                PlayPreviewSound();
            }

            float newMusic = DrawSliderRow(contentLeft, rowTop + 34f, contentWidth, "배경음악", MusicVolume);
            if (!Mathf.Approximately(newMusic, MusicVolume))
                MusicVolume = newMusic;

            float newEffects = DrawSliderRow(contentLeft, rowTop + 68f, contentWidth, "효과음", EffectsVolume);
            if (!Mathf.Approximately(newEffects, EffectsVolume))
            {
                EffectsVolume = newEffects;
                PlayPreviewSound();
            }

            float buttonTop = panelRect.yMax - 42f;
            float halfWidth = (contentWidth - 8f) * 0.5f;
            string muteLabel = IsMuted ? "음소거 해제" : "음소거";
            if (GUI.Button(new Rect(contentLeft, buttonTop, halfWidth, 28f),
                    muteLabel, IsMuted ? _activeButtonStyle : _buttonStyle))
            {
                IsMuted = !IsMuted;
                if (!IsMuted)
                    SoundEffects.PlayButton();
            }

            if (GUI.Button(new Rect(contentLeft + halfWidth + 8f, buttonTop, halfWidth, 28f),
                    "기본값", _buttonStyle))
            {
                ResetDefaults();
                SoundEffects.PlayButton();
            }
        }

        private float DrawSliderRow(float left, float top, float width, string label, float value)
        {
            const float labelWidth = 64f;
            const float percentWidth = 42f;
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

            _toggleStyle = new GUIStyle(HudStyle.BodyStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { background = null, textColor = new Color(1f, 1f, 1f, 0.92f) },
                hover = { background = null, textColor = HudStyle.Accent },
                active = { background = null, textColor = HudStyle.Accent },
            };

            _activeToggleStyle = new GUIStyle(_toggleStyle)
            {
                normal = { background = null, textColor = HudStyle.Accent },
            };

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
