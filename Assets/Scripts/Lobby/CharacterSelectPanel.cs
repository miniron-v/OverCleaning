using System;
using OverCleaning.InGame;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 체크인 컴퓨터의 캐릭터 선택 화면. 이 기기의 플레이어가 캐릭터 선택 의자에 앉아 있는 동안 화면을 덮는다.
    /// 캐릭터 모델은 마을 아래 멀리 따로 세우고 캐릭터마다 카메라로 찍어 자리마다 보여준다.
    /// 고른 캐릭터는 앞으로 나서며 밝아지고, 한 번 깡충 뛴 뒤 좌우로 몸을 흔든다.
    /// 열려 있는 동안에만 모델과 카메라를 두고, 닫으면 모두 지운다.
    /// </summary>
    public sealed class CharacterSelectPanel : MonoBehaviour
    {
        [Serializable]
        private struct Slot
        {
            public Button Button;
            public RawImage Model;
            public Image Shadow;
            public Image Plate;
            public TMP_Text Name;
        }

        private static readonly Vector3 StagePosition = new Vector3(0f, -500f, 0f);

        /// <summary>모델 사이 거리. 카메라마다 옆 모델이 보이지 않을 만큼 띄운다.</summary>
        private const float ModelSpacing = 10f;
        private const float FadeDuration = 0.15f;
        private const float Sharpness = 12f;
        private const float SelectedScale = 1.06f;
        private const float UnselectedScale = 0.92f;

        /// <summary>모델이 정면보다 살짝 옆을 보게 해 입체감을 준다.</summary>
        private const float RestYaw = -15f;
        private const float SwayAngle = 20f;
        private const float SwaySpeed = 2f;
        private const float HopDuration = 0.35f;
        /// <summary>모델 키에 대한 깡충 높이의 비율.</summary>
        private const float HopHeight = 0.12f;
        /// <summary>모델 키에 대한 화면 높이의 비율. 깡충 뛰어도 머리가 잘리지 않게 조금 넉넉히 둔다.</summary>
        private const float FrameHeight = 1.3f;
        /// <summary>모델 키에 대한 카메라 높이의 비율. 발이 그림 아래 끝에서 조금 떠 그림자 위에 서게 한다.</summary>
        private const float FrameCenter = 0.57f;
        private const float FieldOfView = 20f;

        [Tooltip("열고 닫을 화면 전체. 이 컴포넌트가 붙은 오브젝트와 달라야 꺼진 동안에도 앉았는지 살핀다.")]
        [SerializeField] private CanvasGroup _modalRoot;
        [SerializeField] private Slot[] _slots;
        [SerializeField] private Button _confirmButton;

        [Header("색")]
        [SerializeField] private Color _unselectedModelColor = new Color(0.42f, 0.4f, 0.4f, 1f);
        [SerializeField] private Color _plateColor = new Color(0.2f, 0.15f, 0.11f, 1f);
        [SerializeField] private Color _selectedPlateColor = new Color(1f, 0.8f, 0.42f, 1f);
        [SerializeField] private Color _nameColor = new Color(0.95f, 0.91f, 0.84f, 0.7f);
        [SerializeField] private Color _selectedNameColor = new Color(0.13f, 0.1f, 0.07f, 1f);
        [SerializeField] private Color _shadowColor = new Color(0f, 0f, 0f, 0.35f);
        [SerializeField] private Color _selectedShadowColor = new Color(1f, 0.8f, 0.42f, 0.3f);

        private GameObject _stage;
        private Transform[] _models;
        private RenderTexture[] _textures;
        private float _modelHeight;
        private float _hopStartTime;

        private void Awake()
        {
            _modalRoot.gameObject.SetActive(false);
            for (int index = 0; index < _slots.Length; index++)
            {
                int slotIndex = index;
                _slots[index].Button.onClick.AddListener(() => Select(slotIndex));
            }

            _confirmButton.onClick.AddListener(StandUp);
        }

        private void Update()
        {
            Chair chair = Chair.LocalCharacterSelect;
            PlayerCharacter character = chair != null ? chair.SeatedCharacter : null;
            if (character == null)
            {
                Close();
                return;
            }

            if (_stage == null)
                Open(character);
            Animate(1f - Mathf.Exp(-Sharpness * Time.unscaledDeltaTime));
        }

        private void OnDestroy() => Close();

        private void Select(int index)
        {
            if (index == PlayerCharacter.LocalIndex)
                return;
            PlayerCharacter.LocalIndex = index;
            _hopStartTime = Time.unscaledTime;
        }

        private static void StandUp()
        {
            if (Chair.LocalCharacterSelect != null)
                Chair.LocalCharacterSelect.Interact();
        }

        private void Open(PlayerCharacter character)
        {
            // 그림 크기를 화면 픽셀에 맞추려면 자리 크기가 정해져 있어야 하므로 먼저 켠다.
            _modalRoot.gameObject.SetActive(true);
            _modalRoot.alpha = 0f;
            Canvas.ForceUpdateCanvases();
            float scaleFactor = GetComponentInParent<Canvas>().scaleFactor;

            int count = Mathf.Min(character.Count, _slots.Length);
            _stage = new GameObject("Character Select Stage");
            _stage.transform.position = StagePosition;
            _models = new Transform[count];
            _textures = new RenderTexture[count];
            _modelHeight = 0f;
            for (int index = 0; index < count; index++)
            {
                GameObject model = Instantiate(character.GetModel(index), _stage.transform);
                model.SetActive(true);
                model.transform.localPosition = GetModelPosition(index);
                model.transform.localRotation = Quaternion.Euler(0f, RestYaw, 0f);
                model.transform.localScale = Vector3.one;
                _models[index] = model.transform;
                foreach (Renderer modelRenderer in model.GetComponentsInChildren<Renderer>())
                    _modelHeight = Mathf.Max(_modelHeight, modelRenderer.bounds.max.y - StagePosition.y);
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                _slots[index].Button.gameObject.SetActive(index < count);
                if (index >= count)
                    continue;
                _slots[index].Name.text = character.GetName(index);
                _textures[index] = CreateCamera(index, _slots[index].Model.rectTransform.rect.size * scaleFactor);
                _slots[index].Model.texture = _textures[index];
            }

            _hopStartTime = Time.unscaledTime;
            Animate(1f);
        }

        private void Close()
        {
            if (_stage == null)
                return;
            Destroy(_stage);
            foreach (RenderTexture texture in _textures)
            {
                texture.Release();
                Destroy(texture);
            }

            _stage = null;
            _modalRoot.gameObject.SetActive(false);
        }

        /// <summary>모델 하나를 비추는 카메라. 그림은 자리 크기와 같은 비율로, 배경은 투명하게 찍는다.</summary>
        private RenderTexture CreateCamera(int index, Vector2 pixelSize)
        {
            var texture = new RenderTexture(Mathf.Max(1, Mathf.CeilToInt(pixelSize.x)),
                Mathf.Max(1, Mathf.CeilToInt(pixelSize.y)), 24)
            {
                name = "Character Select",
                antiAliasing = 4,
            };

            // 모델이 앞(+Z)을 보므로 카메라는 앞에서 뒤를 본다.
            GameObject cameraObject = new GameObject("Camera", typeof(Camera));
            cameraObject.transform.SetParent(_stage.transform, false);
            float distance = _modelHeight * FrameHeight * 0.5f / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            cameraObject.transform.localPosition = GetModelPosition(index) + new Vector3(0f, _modelHeight * FrameCenter, distance);
            cameraObject.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            Camera previewCamera = cameraObject.GetComponent<Camera>();
            previewCamera.fieldOfView = FieldOfView;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = Color.clear;
            previewCamera.targetTexture = texture;
            // 마을 아래라 위의 건물이 그림자를 드리울 수 있다.
            previewCamera.GetUniversalAdditionalCameraData().renderShadows = false;
            return texture;
        }

        private static Vector3 GetModelPosition(int index) => new Vector3(index * ModelSpacing, 0f, 0f);

        /// <summary>고른 자리와 나머지를 목표 모습으로 blend만큼 옮긴다. 1이면 바로 맞춘다.</summary>
        private void Animate(float blend)
        {
            _modalRoot.alpha = Mathf.MoveTowards(_modalRoot.alpha, 1f, Time.unscaledDeltaTime / FadeDuration);
            float elapsed = Time.unscaledTime - _hopStartTime;
            for (int index = 0; index < _models.Length; index++)
            {
                bool isSelected = index == PlayerCharacter.LocalIndex;
                Slot slot = _slots[index];
                Transform modelImage = slot.Model.rectTransform;
                modelImage.localScale = Vector3.Lerp(modelImage.localScale,
                    Vector3.one * (isSelected ? SelectedScale : UnselectedScale), blend);
                slot.Model.color = Color.Lerp(slot.Model.color, isSelected ? Color.white : _unselectedModelColor, blend);
                slot.Shadow.color = Color.Lerp(slot.Shadow.color, isSelected ? _selectedShadowColor : _shadowColor, blend);
                slot.Plate.color = Color.Lerp(slot.Plate.color, isSelected ? _selectedPlateColor : _plateColor, blend);
                slot.Name.color = Color.Lerp(slot.Name.color, isSelected ? _selectedNameColor : _nameColor, blend);

                float yaw = RestYaw + (isSelected ? Mathf.Sin(Time.unscaledTime * SwaySpeed) * SwayAngle : 0f);
                _models[index].localRotation = Quaternion.Slerp(_models[index].localRotation,
                    Quaternion.Euler(0f, yaw, 0f), blend);
                float hop = isSelected && elapsed < HopDuration
                    ? Mathf.Sin(Mathf.PI * elapsed / HopDuration) * HopHeight * _modelHeight
                    : 0f;
                _models[index].localPosition = GetModelPosition(index) + Vector3.up * hop;
            }
        }
    }
}
