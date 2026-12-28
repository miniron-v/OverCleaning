using System;
using OverCleaning.InGame;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 체크인 컴퓨터의 캐릭터 선택 화면. 이 기기의 플레이어가 캐릭터 선택 의자에 앉아 있는 동안 화면을 덮는다.
    /// 캐릭터 모델은 마을 아래 멀리 따로 세우고 캐릭터마다 카메라로 찍어 자리마다 보여준다.
    /// 고른 캐릭터가 가운데에 크게 서고, 바로 옆 캐릭터만 작게 양옆에 선다.
    /// 캐릭터의 움직임은 애니메이션이다. 모두 지쳐서 숨 쉬며 졸다가, 불려 나오면 놀란 뒤 한숨 쉬며 처지고,
    /// 자리가 바뀌면 떠밀려 휘청이고, 끝에서 더 밀면 벽에 부딪힌다.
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
        }

        private static readonly Vector3 StagePosition = new Vector3(0f, -500f, 0f);

        // 애니메이터 상태 이름. 몸(Body) 레이어와 기울기(Lean) 레이어가 따로 움직인다.
        private const int BodyLayer = 0;
        private const int LeanLayer = 1;
        private const string IdleState = "Idle";
        private const string CalledState = "Called";
        /// <summary>떠밀린 방향(화면 기준)으로 이름이 붙어 있다.</summary>
        private const string PushLeftState = "PushLeft";
        private const string PushRightState = "PushRight";
        /// <summary>부딪힌 벽의 방향(화면 기준)으로 이름이 붙어 있다.</summary>
        private const string BumpLeftState = "BumpLeft";
        private const string BumpRightState = "BumpRight";
        /// <summary>가운데에서 밀려난 캐릭터가 다시 졸기 시작하기까지 섞는 시간.</summary>
        private const float IdleBlendDuration = 0.25f;

        /// <summary>모델 사이 거리. 카메라마다 옆 모델이 보이지 않을 만큼 띄운다.</summary>
        private const float ModelSpacing = 10f;
        private const float Sharpness = 12f;
        /// <summary>가운데에서 옆 캐릭터까지의 화면 거리.</summary>
        private const float NeighborOffset = 560f;
        private const float NeighborScale = 0.7f;
        /// <summary>자리를 옮기는 스프링. 덜 잡아 줘서 목표를 조금 지나쳤다 돌아온다.</summary>
        private const float SlideStiffness = 300f;
        private const float SlideDamping = 18f;

        /// <summary>모델이 정면보다 살짝 옆을 보게 해 입체감을 준다.</summary>
        private const float RestYaw = -15f;
        /// <summary>모델 키에 대한 화면 높이의 비율. 놀라 뛰어도 머리가 잘리지 않게 조금 넉넉히 둔다.</summary>
        private const float FrameHeight = 1.3f;
        /// <summary>모델 키에 대한 카메라 높이의 비율. 발이 그림 아래 끝에서 조금 떠 그림자 위에 서게 한다.</summary>
        private const float FrameCenter = 0.57f;
        private const float FieldOfView = 20f;

        [Tooltip("열고 닫을 화면 전체. 이 컴포넌트가 붙은 오브젝트와 달라야 꺼진 동안에도 앉았는지 살핀다.")]
        [SerializeField] private CanvasGroup _modalRoot;
        [SerializeField] private Slot[] _slots;
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private Button _previousButton;
        [SerializeField] private Button _nextButton;
        [SerializeField] private Button _confirmButton;
        [Tooltip("선택 화면에서 캐릭터를 움직이는 애니메이터. 모델을 감싼 Lean/Body를 움직인다.")]
        [SerializeField] private RuntimeAnimatorController _actorController;

        [SerializeField] private Color _shadowColor = new Color(0.17f, 0.14f, 0.13f, 0.25f);

        private GameObject _stage;
        private PlayerCharacter _character;
        private Animator[] _actors;
        private RenderTexture[] _textures;
        private float[] _slideVelocities;
        private float _modelHeight;

        private void Awake()
        {
            _modalRoot.gameObject.SetActive(false);
            for (int index = 0; index < _slots.Length; index++)
            {
                int slotIndex = index;
                _slots[index].Button.onClick.AddListener(() => Select(slotIndex));
            }

            _previousButton.onClick.AddListener(() => Step(-1));
            _nextButton.onClick.AddListener(() => Step(1));
            SoundEffects.BindButtons(_confirmButton);
            _confirmButton.onClick.AddListener(StandUp);

            // 긴 캐릭터 이름이 이름표를 뚫지 않게 한 줄로 고정하고, 길면 글자를 줄여 맞춘다.
            if (_nameText != null)
            {
                _nameText.textWrappingMode = TextWrappingModes.NoWrap;
                _nameText.overflowMode = TextOverflowModes.Ellipsis;
                float baseSize = _nameText.fontSize;
                _nameText.enableAutoSizing = true;
                _nameText.fontSizeMax = baseSize;
                _nameText.fontSizeMin = Mathf.Max(8f, baseSize * 0.55f);
            }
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
            ReadArrowKeys();
            Animate(Time.unscaledDeltaTime);
        }

        private void OnDestroy() => Close();

        private void Select(int index)
        {
            int previous = PlayerCharacter.LocalIndex;
            if (index == previous)
                return;
            PlayerCharacter.LocalIndex = index;
            SoundEffects.Play(Sound.Select, volume: 0.45f);

            // 자리가 바뀌면 모두 떠밀린다. 오른쪽 캐릭터를 고르면 줄이 화면 왼쪽으로 밀린다.
            string push = index > previous ? PushLeftState : PushRightState;
            foreach (Animator actor in _actors)
                actor.Play(push, LeanLayer, 0f);
            _actors[previous].CrossFadeInFixedTime(IdleState, IdleBlendDuration, BodyLayer);
            _actors[index].Play(CalledState, BodyLayer, 0f);
            ShowSelected();
        }

        /// <summary>옆 캐릭터를 고른다. 끝에서 더 밀면 고른 캐릭터가 그쪽 벽에 부딪힌다.</summary>
        private void Step(int direction)
        {
            int current = PlayerCharacter.LocalIndex;
            int next = Mathf.Clamp(current + direction, 0, _actors.Length - 1);
            if (next == current)
            {
                SoundEffects.Play(Sound.PutDown, volume: 0.35f);
                _actors[current].Play(direction < 0 ? BumpLeftState : BumpRightState, LeanLayer, 0f);
            }
            else
                Select(next);
        }

        private void ReadArrowKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
                Step(-1);
            else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
                Step(1);
        }

        /// <summary>고른 캐릭터의 이름을 쓰고, 옆 캐릭터보다 앞에 그린다.</summary>
        private void ShowSelected()
        {
            int selected = PlayerCharacter.LocalIndex;
            _nameText.text = _character.GetName(selected);
            _slots[selected].Button.transform.SetAsLastSibling();
        }

        private static void StandUp()
        {
            if (Chair.LocalCharacterSelect != null)
                Chair.LocalCharacterSelect.Interact();
        }

        private void Open(PlayerCharacter character)
        {
            SoundEffects.Play(Sound.ComputerOpen, volume: 0.48f);
            // 그림 크기를 화면 픽셀에 맞추려면 자리 크기가 정해져 있어야 하므로 먼저 켠다.
            _modalRoot.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            float scaleFactor = GetComponentInParent<Canvas>().scaleFactor;

            _character = character;
            int count = Mathf.Min(character.Count, _slots.Length);
            _stage = new GameObject("Character Select Stage");
            _stage.transform.position = StagePosition;
            _actors = new Animator[count];
            _textures = new RenderTexture[count];
            _slideVelocities = new float[count];
            _modelHeight = 0f;
            for (int index = 0; index < count; index++)
            {
                _actors[index] = CreateActor(character.GetModel(index), index);
                foreach (Renderer modelRenderer in _actors[index].GetComponentsInChildren<Renderer>())
                    _modelHeight = Mathf.Max(_modelHeight, modelRenderer.bounds.max.y - StagePosition.y);
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                _slots[index].Button.gameObject.SetActive(index < count);
                if (index >= count)
                    continue;
                _textures[index] = CreateCamera(index, _slots[index].Model.rectTransform.rect.size * scaleFactor);
                _slots[index].Model.texture = _textures[index];
            }

            // 저마다 다른 때에 졸도록 시작 시점을 흩뜨리고, 앉은 순간 고른 캐릭터가 불려 나온다.
            foreach (Animator actor in _actors)
                actor.Play(IdleState, BodyLayer, Random.value);
            _actors[PlayerCharacter.LocalIndex].Play(CalledState, BodyLayer, 0f);
            ShowSelected();
            Animate(0f);
        }

        /// <summary>모델을 Lean, Body 두 겹으로 감싸 애니메이터를 단다. 둘 다 발이 기준점이다.</summary>
        private Animator CreateActor(GameObject modelPrefab, int index)
        {
            GameObject actorObject = new GameObject("Actor", typeof(Animator));
            actorObject.transform.SetParent(_stage.transform, false);
            actorObject.transform.localPosition = GetModelPosition(index);
            Transform lean = new GameObject("Lean").transform;
            lean.SetParent(actorObject.transform, false);
            Transform body = new GameObject("Body").transform;
            body.SetParent(lean, false);

            GameObject model = Instantiate(modelPrefab, body);
            model.SetActive(true);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, RestYaw, 0f);
            model.transform.localScale = Vector3.one;

            Animator actor = actorObject.GetComponent<Animator>();
            actor.runtimeAnimatorController = _actorController;
            actor.updateMode = AnimatorUpdateMode.UnscaledTime;
            actor.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return actor;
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

        /// <summary>고른 자리를 가운데로, 나머지를 옆으로 옮긴다. deltaTime이 0이면 바로 맞춘다.</summary>
        private void Animate(float deltaTime)
        {
            bool snap = deltaTime <= 0f;
            float blend = snap ? 1f : 1f - Mathf.Exp(-Sharpness * deltaTime);
            // 프레임이 크게 밀려도 스프링이 튀지 않게 한 번에 진행할 시간을 줄인다.
            float step = Mathf.Min(deltaTime, 1f / 30f);
            int selected = PlayerCharacter.LocalIndex;
            _previousButton.gameObject.SetActive(selected > 0);
            _nextButton.gameObject.SetActive(selected < _actors.Length - 1);

            for (int index = 0; index < _actors.Length; index++)
            {
                int offset = index - selected;
                bool isSelected = offset == 0;
                // 바로 옆보다 먼 캐릭터는 화면 밖으로 밀어내며 지운다.
                bool isVisible = Mathf.Abs(offset) <= 1;
                Slot slot = _slots[index];
                slot.Button.interactable = isVisible;

                var slotRect = (RectTransform)slot.Button.transform;
                float target = offset * NeighborOffset;
                float x = slotRect.anchoredPosition.x;
                if (snap)
                {
                    x = target;
                    _slideVelocities[index] = 0f;
                }
                else
                {
                    _slideVelocities[index] += (SlideStiffness * (target - x) - SlideDamping * _slideVelocities[index]) * step;
                    x += _slideVelocities[index] * step;
                }

                slotRect.anchoredPosition = new Vector2(x, slotRect.anchoredPosition.y);
                slotRect.localScale = Vector3.Lerp(slotRect.localScale,
                    Vector3.one * (isSelected ? 1f : NeighborScale), blend);

                // 옆 캐릭터도 제 색 그대로 두고, 크기와 자리로만 물러나게 한다.
                float alpha = isVisible ? 1f : 0f;
                slot.Model.color = Color.Lerp(slot.Model.color, new Color(1f, 1f, 1f, alpha), blend);
                slot.Shadow.color = Color.Lerp(slot.Shadow.color,
                    new Color(_shadowColor.r, _shadowColor.g, _shadowColor.b, _shadowColor.a * alpha), blend);
            }
        }
    }
}
