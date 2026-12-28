using System.Collections.Generic;
using OverCleaning.Lobby;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning
{
    // Assets/Resources/SoundEffects의 파일 이름과 같다.
    internal enum Sound
    {
        StepLeft, StepRight, StepLeftSoft, StepRightSoft, StepLeftFirm, StepRightFirm,
        Scuff, Crash, Slip, Land, Snore,
        EmoteHelp, EmoteAngry, EmoteSad, EmoteHappy,
        PickUp, PutDown, SofaLift, SofaSettle,
        VacuumMotor, Suction, VacuumFull, Sweep, Gather, Mop, WindowWipe, SpotClean,
        BroomLift, BroomSetDown, DustpanCollect, DustpanFull, DustpanPour,
        DustThrow, DustBurst, Gulp, BigGulp, BinTip, BinStand,
        Button, Select, ComputerOpen, KeyStop, RoundStart, ClockTick, RoundClear, TimeUp,
        ElevatorOpen, ElevatorClose, WaterBurst,
    }

    /// <summary>한 화면에서 들리는 짧은 효과음은 카메라의 재생기를 돌려 쓴다.</summary>
    internal sealed class SoundEffects : MonoBehaviour
    {
        private readonly AudioSource[] _voices = new AudioSource[12];
        private readonly float[] _voiceBaseVolumes = new float[12];
        private readonly Dictionary<Sound, float> _nextPlayTime = new Dictionary<Sound, float>();
        private readonly Dictionary<Sound, AudioClip> _clips = new Dictionary<Sound, AudioClip>();
        private readonly System.Random _pitchRandom = new System.Random();

        private void OnEnable() => SoundSettings.Changed += RefreshVoiceVolumes;

        private void OnDisable() => SoundSettings.Changed -= RefreshVoiceVolumes;

        private void RefreshVoiceVolumes()
        {
            float scale = SoundSettings.EffectsVolume;
            for (int index = 0; index < _voices.Length; index++)
            {
                AudioSource voice = _voices[index];
                if (voice != null && voice.isPlaying)
                    voice.volume = _voiceBaseVolumes[index] * scale;
            }
        }

        public static void BindButtons(params Button[] buttons)
        {
            foreach (Button button in buttons)
                button.onClick.AddListener(PlayButton);
        }

        public static void PlayButton() => Play(Sound.Button, volume: 0.4f);

        public static void Play(Sound sound, Vector3? position = null, float volume = 0.6f, float interval = 0.055f)
        {
            Camera camera = Camera.main;
            if (camera == null)
                return;

            float pan = 0f;
            if (position.HasValue)
                volume *= GetBalance(camera, position.Value, out pan);
            if (volume <= 0f)
                return;

            if (!camera.TryGetComponent(out SoundEffects effects))
                effects = camera.gameObject.AddComponent<SoundEffects>();
            effects.PlayOnce(sound, volume, pan, interval);
        }

        // 위에서 내려다보는 카메라의 높이와 줌에 관계없이 화면 안쪽의 소리는 또렷하게 들린다.
        public static float GetBalance(Camera camera, Vector3 position, out float pan)
        {
            pan = 0f;
            if (camera == null || HotelFloorCulling.IsHidden(position))
                return 0f;

            Vector3 point = camera.WorldToViewportPoint(position);
            pan = Mathf.Clamp(point.x - 0.5f, -0.65f, 0.65f);
            float distance = Mathf.Max(Mathf.Abs(point.x - 0.5f), Mathf.Abs(point.y - 0.5f));
            return point.z > 0f ? Mathf.InverseLerp(0.95f, 0.35f, distance) : 0f;
        }

        public static AudioClip Load(Sound sound) => Resources.Load<AudioClip>("SoundEffects/" + sound);

        private void PlayOnce(Sound sound, float volume, float pan, float interval)
        {
            // 같은 순간 들어오는 양쪽의 충돌이나 여러 먼지의 수량 변경을 한 번만 울린다.
            if (_nextPlayTime.TryGetValue(sound, out float next) && Time.unscaledTime < next)
                return;

            if (!_clips.TryGetValue(sound, out AudioClip clip))
            {
                clip = Load(sound);
                _clips.Add(sound, clip);
            }

            for (int index = 0; index < _voices.Length; index++)
            {
                if (_voices[index] == null)
                {
                    _voices[index] = gameObject.AddComponent<AudioSource>();
                    _voices[index].playOnAwake = false;
                }
                AudioSource voice = _voices[index];
                if (voice.isPlaying)
                    continue;
                _voiceBaseVolumes[index] = volume;
                voice.clip = clip;
                voice.volume = volume * SoundSettings.EffectsVolume;
                voice.panStereo = pan;
                voice.pitch = 0.95f + (float)_pitchRandom.NextDouble() * 0.1f;
                voice.Play();
                _nextPlayTime[sound] = Time.unscaledTime + interval;
                return;
            }
        }
    }
}
