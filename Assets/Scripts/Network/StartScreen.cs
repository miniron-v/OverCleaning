using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.Network
{
    /// <summary>
    /// 계약서 모양의 시작 창. 이름(닉네임)과 소속(팀 코드)을 적고, 팀 생성이나 참가를 고른 뒤 서명하면 시작한다.
    /// 화면에서 말하는 팀은 코드의 방(Room)이다.
    /// 진행할 수 없으면 이유를 도장 모양 메시지로 알린다.
    /// </summary>
    public sealed class StartScreen : MonoBehaviour
    {
        [SerializeField] private TMP_InputField _nicknameField;
        [SerializeField] private TMP_InputField _roomCodeField;
        [SerializeField] private Toggle _createRoomToggle;
        [SerializeField] private Toggle _joinRoomToggle;
        [SerializeField] private Button _signButton;
        [Tooltip("서명하기를 누르면 버튼 자리에 나타나는 흐린 (서명) 칸.")]
        [SerializeField] private GameObject _seal;
        [SerializeField] private Button _backButton;
        [SerializeField] private ContractToast _toast;
        [SerializeField] private SignatureWriter _signature;
        [Tooltip("서명을 마친 뒤 계약서가 줄어들기 전까지 보여 주는 시간(초).")]
        [SerializeField] private float _signedDuration = 0.15f;
        [SerializeField] private ContractPage _page;

        private string Nickname => _nicknameField.text.Trim();
        private string RoomCode => _roomCodeField.text.Trim();

        private void Awake()
        {
            SoundEffects.BindButtons(_signButton);
            _signButton.onClick.AddListener(Sign);
            _createRoomToggle.onValueChanged.AddListener(PlayCheckSound);
            _joinRoomToggle.onValueChanged.AddListener(PlayCheckSound);
        }

        /// <summary>서명할 때 기다리지 않도록 로그인을 미리 해 둔다. 실패하면 서명할 때 다시 시도한다.</summary>
        private async void Start()
        {
            if (GameSession.LostConnectionWhileEntering)
            {
                GameSession.LostConnectionWhileEntering = false;
                _toast.ShowError("입장하는 중에 연결이 끊겼습니다.");
            }

            try
            {
                await GameServices.SignInAsync();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"미리 로그인하지 못했습니다: {exception.Message}");
            }
        }

        private static void PlayCheckSound(bool isOn)
        {
            if (isOn)
                SoundEffects.PlayButton();
        }

        private void Sign()
        {
            if (Nickname.Length == 0)
            {
                _toast.ShowError("닉네임을 적어 주세요.");
                _nicknameField.Select();
            }
            else if (_createRoomToggle.isOn)
            {
                _ = RunSessionTaskAsync("팀을 만드는 중...", _ => GameSession.CreateAsync(Nickname));
            }
            else if (!_joinRoomToggle.isOn)
            {
                _toast.ShowError("팀 생성과 팀 참가 중 하나를 골라 주세요.");
            }
            else if (RoomCode.Length == 0)
            {
                _toast.ShowError("팀 코드를 적어 주세요.");
                _roomCodeField.Select();
            }
            else
            {
                _ = RunSessionTaskAsync("팀에 들어가는 중...",
                    beforeEnter => GameSession.JoinAsync(RoomCode, Nickname, beforeEnter));
            }
        }

        /// <summary>
        /// 방 생성과 참가는 실패 처리와 버튼 잠금이 같으므로 한곳에서 처리한다.
        /// 기다리는 시간을 줄이려고 서명하는 동안 접속하고, 입장은 서명을 마치고 계약서 전체를 보여 준 뒤에 한다.
        /// </summary>
        private async Task RunSessionTaskAsync(string progressMessage, Func<Func<Task>, Task> sessionTask)
        {
            SetInteractable(false);
            _toast.ShowProgress(progressMessage);
            try
            {
                Task signing = SignAsync();
                Func<Task> beforeEnter = () => FinishContractAsync(signing);
                await sessionTask(beforeEnter);
                // 씬을 넘어가면 이 오브젝트는 사라지므로 잠금을 되돌리지 않는다.
                // 참가자는 호스트가 있는 씬으로 Netcode가 알아서 옮겨준다.
                GameSession.EnterRoom(beforeEnter);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                // 룸이 이미 켜지고 있으면 이 화면은 곧 사라진다. 다시 열린 시작 화면에서 알린다.
                if (GameSession.LostConnectionWhileEntering)
                    return;
                _signature.Clear();
                _toast.ShowError(SessionErrorMessage.Get(exception));
                SetInteractable(true);
            }
        }

        private async Task FinishContractAsync(Task signing)
        {
            await signing;
            await _page.ZoomOutAsync(() => GameSession.IsNetworkRunning);
        }

        private async Task SignAsync()
        {
            try
            {
                await _signature.WriteAsync(Nickname);
                await Awaitable.WaitForSecondsAsync(_signedDuration, destroyCancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 서명은 연출이므로 실패해도 입장을 막지 않는다.
                Debug.LogException(exception, this);
            }
        }

        private void SetInteractable(bool interactable)
        {
            _createRoomToggle.interactable = interactable;
            _joinRoomToggle.interactable = interactable;
            _signButton.gameObject.SetActive(interactable);
            _seal.SetActive(!interactable);
            _backButton.interactable = interactable;
            _nicknameField.interactable = interactable;
            _roomCodeField.interactable = interactable;
        }
    }
}
