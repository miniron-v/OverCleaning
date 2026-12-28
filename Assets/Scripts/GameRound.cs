using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using OverCleaning.Network;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 한 판의 흐름을 맡는다. 엄마가 돌아오기 전(제한시간 안)에 다 치우면 성공,
    /// 시간이 다하면 입력을 막고 '체크인!'을 띄운 뒤 실패로 결과를 보여 준다.
    ///
    /// 판정은 서버가 한다. 남은 시간은 서버 시간 기준이라 모두 같은 숫자를 보고,
    /// 남은 먼지는 각 기기의 DustField가 이미 같게 맞춰져 있어 그대로 보여 주면 된다.
    /// 결과 화면을 잠시 보여 준 뒤 전원을 대기방으로 돌려보낸다.
    /// </summary>
    public sealed class GameRound : NetworkBehaviour
    {
        private enum RoundState
        {
            Countdown,
            Playing,
            Cleared,
            Failed,
        }

        [Tooltip("한 판의 제한시간(초).")]
        [Min(10f)] [SerializeField] private float _roundDuration = 180f;
        [SerializeField] private AudioClip _backgroundMusic;
        [Range(0f, 1f)] [SerializeField] private float _musicVolume = 0.18f;
        private AudioSource _musicSource;
        [Tooltip("시작 전 바뀐 키를 보여 주는 시간(초). 끝나기 전에는 아무도 움직이지 못한다. 마지막 1초는 바뀐 키를 보여 준다.")]
        [Min(2.5f)] [SerializeField] private float _countdownDuration = 4f;
        [Tooltip("바뀐 키를 보여 줄 때 쓰는 글자 없는 키캡 그림.")]
        [SerializeField] private Texture2D _keycapImage;
        [Tooltip("확인을 누르지 않아도 대기방으로 돌아가는 시간(초). 자리 비운 사람을 위한 보조다.")]
        [Min(1f)] [SerializeField] private float _resultDuration = 20f;
        [Tooltip("시간이 다했을 때 결과 대신 '체크인!'만 보여 주는 시간(초).")]
        [Min(0f)] [SerializeField] private float _timeUpDuration = 2.5f;
        [SerializeField] private DustField _dustField;
        [Tooltip("얼룩이 있는 스테이지만 지정한다. 비우면 먼지만으로 판정한다.")]
        [SerializeField] private GrimeField _grimeField;
        [Tooltip("빗자루로 모은 먼지 뭉치들. 지정하면 쓰레기통에 쏟아야 끝난 것으로 친다.")]
        [SerializeField] private DustClump[] _dustClumps = new DustClump[0];
        [SerializeField] private GameScreen _gameScreen;
        [SerializeField] private RoundTimerBar _timerBar;
        [SerializeField] private TimeUpBanner _timeUpBanner;
        [Tooltip("판이 끝난 뒤 남길 리뷰. 비우면 리뷰 없이 결과만 보여 준다.")]
        [SerializeField] private ReviewBook _reviewBook;
        [SerializeField] private ReviewCard _reviewCard;

        /// <summary>서버가 판이 끝날 때 적는다. 리뷰의 별점, 리뷰 쓴 손님 번호, 내용.</summary>
        private readonly NetworkVariable<int> _reviewStars = new NetworkVariable<int>();
        private readonly NetworkVariable<int> _reviewerIndex = new NetworkVariable<int>();
        private readonly NetworkVariable<FixedString512Bytes> _reviewComment =
            new NetworkVariable<FixedString512Bytes>();

        /// <summary>서버에서만 쓴다. 플레이를 시작할 때의 지저분함 점수. 별점의 기준이 된다.</summary>
        private int _initialMessScore;

        /// <summary>서버가 정한다. 판이 끝나는 서버 시각.</summary>
        private readonly NetworkVariable<double> _endTime = new NetworkVariable<double>();

        private readonly NetworkVariable<int> _state =
            new NetworkVariable<int>((int)RoundState.Countdown);

        /// <summary>지금 씬의 판. 카운트다운 동안 이동을 묶는 데 쓴다.</summary>
        private static GameRound _current;

        /// <summary>시작 전 카운트다운 동안 참이다. 판이 없는 씬(대기방)에서는 늘 거짓이다.</summary>
        public static bool IsMovementLocked =>
            _current != null && _current.IsSpawned && _current.State == RoundState.Countdown;

        internal static bool HasEnded => _current != null && _current.IsSpawned &&
            (_current.State == RoundState.Cleared || _current.State == RoundState.Failed);

        private int _nextKey;
        private int _lastTick;

        /// <summary>서버에서만 쓴다. 결과 화면을 닫고 대기방으로 돌아갈 시각.</summary>
        private double _returnTime;

        /// <summary>이 기기에서 시간이 다한 것을 본 시각.</summary>
        private float _timeUpStartTime;

        /// <summary>이 기기에서 리뷰 카드를 띄웠는가. 결과가 보이는 순간 한 번만 띄운다.</summary>
        private bool _isReviewShown;

        private RoundState State => (RoundState)_state.Value;

        private double RemainingSeconds =>
            IsSpawned ? System.Math.Max(0.0, _endTime.Value - NetworkManager.ServerTime.Time) : 0.0;

        public override void OnNetworkSpawn()
        {
            _current = this;
            _nextKey = 0;
            _lastTick = 6;
            // 처음에는 카운트다운이 끝나는 시각을 담는다. 플레이로 넘어갈 때 제한시간으로 바뀐다.
            if (IsServer)
                _endTime.Value = NetworkManager.ServerTime.Time + _countdownDuration;

            _state.OnValueChanged += OnStateChanged;
            OnStateChanged(0, _state.Value);
        }

        public override void OnNetworkDespawn()
        {
            if (_current == this)
                _current = null;
            _state.OnValueChanged -= OnStateChanged;
            if (_musicSource != null)
                _musicSource.Stop();
        }

        /// <summary>
        /// 판이 끝나면 모든 기기가 각자 자기 입력을 막는다. 시간이 다했으면 '체크인!'도 띄운다.
        /// 플레이어는 씬마다 새로 스폰되므로 대기방에서 다시 풀 필요가 없다.
        /// </summary>
        private void OnStateChanged(int previous, int current)
        {
            RoundState state = (RoundState)current;
            if (state == RoundState.Playing)
            {
                SoundEffects.Play(Sound.RoundStart);
                if (_backgroundMusic != null)
                {
                    if (_musicSource == null)
                        _musicSource = gameObject.AddComponent<AudioSource>();
                    _musicSource.playOnAwake = false;
                    _musicSource.loop = true;
                    _musicSource.clip = _backgroundMusic;
                    _musicSource.volume = 0f;
                    _musicSource.Play();
                }
            }
            if (state != RoundState.Cleared && state != RoundState.Failed)
                return;
            SoundEffects.Play(state == RoundState.Cleared ? Sound.RoundClear : Sound.TimeUp, volume: 0.75f);
            BlockLocalInput();
            if (state != RoundState.Failed)
                return;
            _timeUpStartTime = Time.unscaledTime;
            _timeUpBanner.Play();
        }

        /// <summary>
        /// 이동, 상호작용 등 모든 입력을 끄고 눌려 있던 상태를 지운다. 입력을 끄면 떼는 콜백이
        /// 오지 않아 계속 미끄러지므로 이동을 비우고, 누르던 중의 들기 키가 뗀 것으로 읽혀
        /// 내려놓지 않도록 ItemCarrier도 끈다(꺼질 때 하던 꾹 누르기를 멈춘다).
        /// </summary>
        private void BlockLocalInput()
        {
            NetworkObject player = NetworkManager.LocalClient?.PlayerObject;
            if (player == null)
                return;
            if (player.TryGetComponent(out PlayerInput playerInput))
                playerInput.DeactivateInput();
            if (player.TryGetComponent(out PlayerMovement movement))
                movement.ResetInputState();
            if (player.TryGetComponent(out ItemCarrier carrier))
                carrier.enabled = false;
        }

        private void Update()
        {
            if (!IsSpawned)
                return;

            UpdateHud();
            UpdateCountdownSounds();
            UpdateMusic();
            if (!IsServer)
                return;

            if (State == RoundState.Countdown)
            {
                // 다 센 뒤부터 제한시간이 돈다. 카운트다운만큼 플레이 시간이 깎이지 않는다.
                if (RemainingSeconds <= 0.0)
                {
                    _state.Value = (int)RoundState.Playing;
                    _endTime.Value = NetworkManager.ServerTime.Time + _roundDuration;
                    if (_reviewBook != null)
                        _initialMessScore = _reviewBook.Score(CollectLeftovers());
                }
                return;
            }

            if (State == RoundState.Playing)
            {
                if (IsEverythingCleaned())
                    FinishRound(RoundState.Cleared);
                else if (RemainingSeconds <= 0.0)
                    FinishRound(RoundState.Failed);
                return;
            }

            if (NetworkManager.ServerTime.Time >= _returnTime && _gameScreen != null)
            {
                // 두 번 부르지 않도록 돌아갈 시각을 미뤄 둔다. 씬이 바뀌면 같이 사라진다.
                _returnTime = double.MaxValue;
                _gameScreen.EndGame();
            }
        }

        /// <summary>
        /// 지정된 청소 대상이 모두 비었는가. 대상마다 깔리기 전의 0개를 다 치운 것으로
        /// 오해하지 않도록 IsBuilt를 함께 본다. 아무 대상도 없으면 거짓이다.
        /// </summary>
        private bool IsEverythingCleaned()
        {
            if (_dustField == null && _grimeField == null)
                return false;
            if (_dustField != null && (!_dustField.IsBuilt || _dustField.RemainingDustCount > 0))
                return false;
            if (_grimeField != null && (!_grimeField.IsBuilt || _grimeField.RemainingCount > 0))
                return false;
            // 쓸어 모으기만 한 먼지는 아직 치운 것이 아니다. 쓰레기통에 쏟아야 끝난다.
            if (RemainingClumpDust > 0)
                return false;
            return true;
        }

        /// <summary>뭉친 먼지들에 남아 있는 먼지 수의 합.</summary>
        private int RemainingClumpDust
        {
            get
            {
                int total = 0;
                foreach (DustClump clump in _dustClumps)
                {
                    if (clump != null)
                        total += clump.StoredDustCount;
                }

                return total;
            }
        }

        /// <summary>
        /// 아직 남은 지저분함을 종류별로 센다. 리뷰가 별점과 내용을 정하는 데 쓴다.
        /// 새로 따질 것이 생기면 그 종류 이름으로 개수를 더하면 된다.
        /// </summary>
        private Dictionary<string, int> CollectLeftovers()
        {
            var leftovers = new Dictionary<string, int>();
            if (_dustField != null)
                _dustField.AddRemainingByOrigin(leftovers);
            if (_grimeField != null)
                _grimeField.AddRemainingByKind(leftovers);
            if (RemainingClumpDust > 0)
                leftovers["Clump"] = RemainingClumpDust;
            return leftovers;
        }

        /// <summary>서버에서만 부른다. 남은 것을 보고 리뷰를 써 모두에게 내려보낸다.</summary>
        private void WriteReview()
        {
            if (_reviewBook == null)
                return;

            Dictionary<string, int> leftovers = CollectLeftovers();
            int stars = _reviewBook.RateStars(_reviewBook.Score(leftovers), _initialMessScore);
            FixedString512Bytes comment = default;
            comment.CopyFromTruncated(_reviewBook.WriteComment(stars, leftovers));
            _reviewStars.Value = stars;
            _reviewerIndex.Value = Random.Range(0, Mathf.Max(1, _reviewBook.ReviewerCount));
            _reviewComment.Value = comment;
        }

        private void FinishRound(RoundState result)
        {
            WriteReview();
            _state.Value = (int)result;
            // '체크인!'을 보여 주는 동안은 결과를 보는 시간에서 빼지 않는다.
            double timeUp = result == RoundState.Failed ? _timeUpDuration : 0.0;
            _returnTime = NetworkManager.ServerTime.Time + timeUp + _resultDuration;
        }

        /// <summary>누가 눌렀든 확인 한 번이면 전원이 돌아간다. 판정은 서버가 한다.</summary>
        [Rpc(SendTo.Server)]
        private void RequestReturnRpc()
        {
            if (State == RoundState.Cleared || State == RoundState.Failed)
                _returnTime = NetworkManager.ServerTime.Time;
        }

        private void OnGUI()
        {
            if (!IsSpawned)
                return;

            Matrix4x4 previousMatrix = HudStyle.BeginScaled();
            if (State == RoundState.Countdown)
                DrawCountdown();
            else if (State != RoundState.Playing && !IsShowingTimeUp)
                DrawResultDashboard();
            GUI.matrix = previousMatrix;
        }

        private void UpdateMusic()
        {
            if (_musicSource == null || !_musicSource.isPlaying)
                return;

            // 마지막 5초의 시계 소리에 자리를 내주고 결과가 나오면 빠르게 잦아든다.
            float target = RemainingSeconds <= 5.5 ? _musicVolume * 0.5f : _musicVolume;
            if (State != RoundState.Playing)
                target = 0f;
            float speed = target < _musicSource.volume ? 0.8f : 0.28f;
            _musicSource.volume = Mathf.MoveTowards(_musicSource.volume, target, speed * Time.unscaledDeltaTime);
            if (State != RoundState.Playing && _musicSource.volume == 0f)
                _musicSource.Stop();
        }

        // OnGUI는 한 프레임에도 여러 번 호출되므로 시간에 따른 소리는 Update에서 낸다.
        private void UpdateCountdownSounds()
        {
            if (State == RoundState.Countdown)
            {
                float elapsed = _countdownDuration - (float)RemainingSeconds;
                while (_nextKey < KeyReveal.DefaultKeys.Length && elapsed >= KeyReveal.StopTime(_nextKey, _countdownDuration))
                {
                    SoundEffects.Play(Sound.KeyStop, volume: 0.5f);
                    _nextKey++;
                }
            }
            else if (State == RoundState.Playing)
            {
                int seconds = Mathf.CeilToInt((float)RemainingSeconds);
                if (seconds > 0 && seconds < _lastTick)
                {
                    SoundEffects.Play(Sound.ClockTick, volume: 0.42f);
                    _lastTick = seconds;
                }
            }
        }

        /// <summary>시간이 다한 뒤 결과 대신 '체크인!'을 보여 주는 동안 참이다.</summary>
        private bool IsShowingTimeUp =>
            State == RoundState.Failed && Time.unscaledTime - _timeUpStartTime < _timeUpDuration;

        /// <summary>플레이 중에는 남은 시간 막대를, '체크인!'이 끝나면 결과만 보이게 한다.</summary>
        private void UpdateHud()
        {
            if (State == RoundState.Playing)
                _timerBar.Show(RemainingSeconds, _roundDuration, RemainingTargetsSummary);
            else
                _timerBar.Hide();

            if (State == RoundState.Failed && !IsShowingTimeUp)
                _timeUpBanner.Hide();

            bool isShowingResult = (State == RoundState.Cleared || State == RoundState.Failed) && !IsShowingTimeUp;
            if (isShowingResult && HasReview && !_isReviewShown)
                ShowReview();
        }

        private bool HasReview => _reviewBook != null && _reviewCard != null;

        private void ShowReview()
        {
            _isReviewShown = true;
            string nickname = "";
            Texture2D portrait = null;
            if (_reviewBook.ReviewerCount > 0)
            {
                ReviewBook.Reviewer reviewer = _reviewBook.GetReviewer(_reviewerIndex.Value);
                nickname = reviewer.Nickname;
                portrait = reviewer.Portrait;
            }

            _reviewCard.Show(nickname, portrait, _reviewStars.Value, _reviewComment.Value.ToString());
        }

        /// <summary>시작 전 화면 가운데에 키캡을 돌려 이번 판의 바뀐 이동 키를 보여 준다.</summary>
        private void DrawCountdown()
        {
            float elapsed = _countdownDuration - (float)RemainingSeconds;
            KeyReveal.Draw(_keycapImage, elapsed, _countdownDuration, LocalMoveKeys());
        }

        /// <summary>
        /// 이 기기 플레이어의 지금 이동 키. 위, 왼, 아래, 오른 순이다. 키는 플레이어마다 따로 섞이므로
        /// 자기 PlayerInput에서 읽는다. 아직 플레이어가 없으면 null이다.
        /// </summary>
        private string[] LocalMoveKeys()
        {
            NetworkObject player = NetworkManager.LocalClient?.PlayerObject;
            if (player == null || !player.TryGetComponent(out PlayerInput playerInput)
                || playerInput.currentActionMap == null)
                return null;

            string[] actionNames = { "MoveUp", "MoveLeft", "MoveDown", "MoveRight" };
            var keys = new string[actionNames.Length];
            for (int index = 0; index < actionNames.Length; index++)
            {
                InputAction action = playerInput.currentActionMap.FindAction(actionNames[index]);
                if (action == null || action.bindings.Count == 0)
                    return null;
                keys[index] = action.GetBindingDisplayString(0);
            }

            return keys;
        }

        /// <summary>시간 막대 아래에 적을 남은 청소 대상들.</summary>
        private string RemainingTargetsSummary
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>();
                if (_dustField != null)
                    parts.Add($"먼지 {_dustField.RemainingDustCount}");
                if (_grimeField != null)
                    parts.Add($"얼룩 {_grimeField.RemainingCount}");
                if (RemainingClumpDust > 0)
                    parts.Add($"뭉친 먼지 {RemainingClumpDust}");
                return string.Join("   |   ", parts);
            }
        }

        /// <summary>리뷰 카드가 화면 위쪽 절반을 쓰므로, 결과판은 가운데에서 이만큼 아래부터 그린다.</summary>
        private const float BelowReviewGap = 16f;

        private void DrawResultDashboard()
        {
            const float width = 420f;
            PlayerScore[] scores = FindObjectsByType<PlayerScore>(FindObjectsSortMode.None);
            System.Array.Sort(scores, (left, right) => left.OwnerClientId.CompareTo(right.OwnerClientId));

            float height = 158f + scores.Length * 26f;
            float panelLeft = (HudStyle.VirtualScreen.x - width) * 0.5f;
            float panelTop = HasReview
                ? HudStyle.VirtualScreen.y * 0.5f + BelowReviewGap
                : (HudStyle.VirtualScreen.y - height) * 0.5f;
            HudStyle.Panel(new Rect(panelLeft, panelTop, width, height));

            bool cleared = State == RoundState.Cleared;
            string titleColor = cleared ? "7CE38B" : "FF6B5E";
            string title = cleared ? "청소 완료!" : "엄마가 도착했다…";
            GUI.Label(new Rect(panelLeft, panelTop + 16f, width, 28f),
                $"<color=#{titleColor}>{title}</color>", HudStyle.TitleCenterStyle);

            GUI.Label(new Rect(panelLeft + 28f, panelTop + 56f, width - 56f, 20f),
                $"<color=#{HudStyle.AccentHex}><b>이름</b></color>",
                HudStyle.BodyStyle);
            GUI.Label(new Rect(panelLeft + 28f, panelTop + 56f, width - 56f, 20f),
                $"<color=#{HudStyle.AccentHex}><b>청소한 먼지{new string(' ', 8)}충돌</b></color>",
                new GUIStyle(HudStyle.BodyStyle) { alignment = TextAnchor.MiddleRight });
            for (int index = 0; index < scores.Length; index++)
            {
                PlayerScore score = scores[index];
                var row = new Rect(panelLeft + 28f, panelTop + 80f + index * 26f, width - 56f, 20f);
                GUI.Label(row, score.Nickname, HudStyle.BodyStyle);
                GUI.Label(row, $"{score.CleanedDustCount}개{new string(' ', 10)}{score.CrashCount}회",
                    new GUIStyle(HudStyle.BodyStyle) { alignment = TextAnchor.MiddleRight });
            }

            if (GUI.Button(new Rect(panelLeft + (width - 140f) * 0.5f, panelTop + height - 66f, 140f, 34f),
                    "확인"))
                RequestReturnRpc();

            GUI.Label(new Rect(panelLeft, panelTop + height - 26f, width, 18f),
                "확인을 누르면 대기방으로 돌아갑니다",
                new GUIStyle(HudStyle.HintStyle) { alignment = TextAnchor.MiddleCenter });
        }
    }
}
