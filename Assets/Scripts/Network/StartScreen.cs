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
                _ = RunSessionTaskAsync("팀을 만드는 중...", () => GameSession.CreateAsync(Nickname));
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
                _ = RunSessionTaskAsync("팀에 들어가는 중...", () => GameSession.JoinAsync(RoomCode, Nickname));
            }
        }

        /// <summary>
        /// 방 생성과 참가는 실패 처리와 버튼 잠금이 같으므로 한곳에서 처리한다.
        /// </summary>
        private async Task RunSessionTaskAsync(string progressMessage, Func<Task> sessionTask)
        {
            SetInteractable(false);
            _toast.ShowProgress(progressMessage);
            try
            {
                await sessionTask();
                // 씬을 넘어가면 이 오브젝트는 사라지므로 잠금을 되돌리지 않는다.
                // 참가자는 호스트가 있는 씬으로 Netcode가 알아서 옮겨준다.
                GameSession.EnterRoom();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                _toast.ShowError(SessionErrorMessage.Get(exception));
                SetInteractable(true);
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
