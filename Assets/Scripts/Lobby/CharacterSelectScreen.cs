using OverCleaning.InGame;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 체크인 컴퓨터의 캐릭터 선택 화면. 캐릭터 모델을 마을 아래 멀리 늘어놓고 카메라 하나로 찍어,
    /// 그 그림을 카드마다 한 칸씩 잘라 보여준다. 고른 캐릭터는 한 번 깡충 뛰고 좌우로 몸을 흔든다.
    /// 열려 있는 동안에만 모델과 카메라를 두고, 닫으면 모두 지운다.
    /// </summary>
    internal sealed class CharacterSelectScreen
    {
        private static readonly Vector3 StagePosition = new Vector3(0f, -500f, 0f);

        // 크기는 확대(GUI.matrix) 없이 값으로 정한다.
        private const float Padding = 32f;
        private const float TitleHeight = 44f;
        private const float TitleGap = 16f;
        private const float CardWidth = 220f;
        private const float CardHeight = 290f;
        private const float CardGap = 20f;
        private const float ImageInset = 10f;
        private const float ImageHeight = 230f;
        private const float CornerRadius = 14f;
        private const float OutlineWidth = 3f;

        /// <summary>모델이 정면보다 살짝 옆을 보게 해 입체감을 준다.</summary>
        private const float RestYaw = -20f;
        private const float SwayAngle = 25f;
        private const float SwaySpeed = 2f;
        private const float TurnSharpness = 10f;
        private const float HopDuration = 0.35f;
        /// <summary>모델 키에 대한 깡충 높이의 비율.</summary>
        private const float HopHeight = 0.15f;
        /// <summary>모델 키에 대한 한 칸에 보이는 높이의 비율. 깡충 뛰어도 머리가 잘리지 않게 조금 넉넉히 둔다.</summary>
        private const float FrameHeight = 1.35f;
        /// <summary>모델 키에 대한 카메라 높이의 비율. 가운데보다 조금 위를 봐 발밑에 여백을 둔다.</summary>
        private const float FrameCenter = 0.55f;
        private const float FieldOfView = 20f;
        private const int TextureScale = 2;

        private static readonly Color CardColor = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color HoveredCardColor = new Color(1f, 1f, 1f, 0.1f);
        private static readonly Color SelectedCardColor = new Color(1f, 0.8f, 0.42f, 0.14f);
        private static readonly Color DimmedModelColor = new Color(0.55f, 0.55f, 0.6f, 1f);
        private static readonly Color HoveredModelColor = new Color(0.85f, 0.85f, 0.88f, 1f);

        private GameObject _stage;
        private RenderTexture _texture;
        private Transform[] _models;
        private Vector3[] _slots;
        private float _modelHeight;
        private float _hopStartTime;
        private GUIStyle _titleStyle;
        private GUIStyle _nameStyle;
        private GUIStyle _selectedNameStyle;

        public void Draw(PlayerCharacter character)
        {
            if (_stage == null)
                Open(character);
            Event current = Event.current;
            if (current.type == EventType.Repaint)
                Animate();

            _titleStyle ??= new GUIStyle(HudStyle.TitleCenterStyle) { fontSize = 30 };
            _nameStyle ??= new GUIStyle(HudStyle.BodyCenterStyle)
            {
                fontSize = 24,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1f, 1f, 1f, 0.7f) },
            };
            _selectedNameStyle ??= new GUIStyle(_nameStyle) { normal = { textColor = HudStyle.Accent } };

            int count = character.Count;
            float width = Padding * 2f + count * CardWidth + (count - 1) * CardGap;
            float height = Padding * 2f + TitleHeight + TitleGap + CardHeight;
            float left = (Screen.width - width) * 0.5f;
            float top = (Screen.height - height) * 0.5f;
            HudStyle.Panel(new Rect(left, top, width, height));
            GUI.Label(new Rect(left, top + Padding, width, TitleHeight), "캐릭터 선택", _titleStyle);

            float cardTop = top + Padding + TitleHeight + TitleGap;
            for (int index = 0; index < count; index++)
            {
                Rect card = new Rect(left + Padding + index * (CardWidth + CardGap), cardTop, CardWidth, CardHeight);
                bool isSelected = index == PlayerCharacter.LocalIndex;
                bool isHovered = card.Contains(current.mousePosition);
                DrawRounded(card, isSelected ? SelectedCardColor : isHovered ? HoveredCardColor : CardColor, 0f);
                if (isSelected)
                    DrawRounded(card, HudStyle.Accent, OutlineWidth);

                Color previous = GUI.color;
                GUI.color = isSelected ? Color.white : isHovered ? HoveredModelColor : DimmedModelColor;
                GUI.DrawTextureWithTexCoords(new Rect(card.x, card.y + ImageInset, card.width, ImageHeight),
                    _texture, new Rect((float)index / count, 0f, 1f / count, 1f));
                GUI.color = previous;

                float nameTop = card.y + ImageInset + ImageHeight;
                GUI.Label(new Rect(card.x, nameTop, card.width, card.yMax - nameTop), character.GetName(index),
                    isSelected ? _selectedNameStyle : _nameStyle);

                if (GUI.Button(card, GUIContent.none, GUIStyle.none) && !isSelected)
                {
                    PlayerCharacter.LocalIndex = index;
                    _hopStartTime = Time.unscaledTime;
                }
            }
        }

        public void Close()
        {
            if (_stage == null)
                return;
            Object.Destroy(_stage);
            _texture.Release();
            Object.Destroy(_texture);
            _stage = null;
        }

        private void Open(PlayerCharacter character)
        {
            int count = character.Count;
            _stage = new GameObject("Character Select Stage");
            _stage.transform.position = StagePosition;
            _models = new Transform[count];
            _slots = new Vector3[count];
            _modelHeight = 0f;
            for (int index = 0; index < count; index++)
            {
                GameObject model = Object.Instantiate(character.GetModel(index), _stage.transform);
                model.SetActive(true);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.Euler(0f, RestYaw, 0f);
                model.transform.localScale = Vector3.one;
                _models[index] = model.transform;
                foreach (Renderer modelRenderer in model.GetComponentsInChildren<Renderer>())
                    _modelHeight = Mathf.Max(_modelHeight, modelRenderer.bounds.max.y - StagePosition.y);
            }

            // 한 칸이 카드 그림과 같은 비율이 되도록 칸 사이를 띄운다. 카메라가 뒤(-Z)를 보므로 화면 왼쪽이 +X다.
            float slotAspect = CardWidth / ImageHeight;
            float frameHeight = _modelHeight * FrameHeight;
            float spacing = frameHeight * slotAspect;
            for (int index = 0; index < count; index++)
            {
                _slots[index] = new Vector3(((count - 1) * 0.5f - index) * spacing, 0f, 0f);
                _models[index].localPosition = _slots[index];
            }

            _texture = new RenderTexture((int)CardWidth * count * TextureScale, (int)ImageHeight * TextureScale, 24)
            {
                name = "Character Select",
                antiAliasing = 4,
            };

            // 모델이 앞(+Z)을 보므로 카메라는 앞에서 뒤를 본다.
            GameObject cameraObject = new GameObject("Camera", typeof(Camera));
            cameraObject.transform.SetParent(_stage.transform, false);
            float distance = frameHeight * 0.5f / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            cameraObject.transform.localPosition = new Vector3(0f, _modelHeight * FrameCenter, distance);
            cameraObject.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            Camera previewCamera = cameraObject.GetComponent<Camera>();
            previewCamera.fieldOfView = FieldOfView;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = Color.clear;
            previewCamera.targetTexture = _texture;
            // 마을 아래라 위의 건물이 그림자를 드리울 수 있다.
            previewCamera.GetUniversalAdditionalCameraData().renderShadows = false;

            _hopStartTime = Time.unscaledTime;
        }

        private void Animate()
        {
            float blend = 1f - Mathf.Exp(-TurnSharpness * Time.unscaledDeltaTime);
            float elapsed = Time.unscaledTime - _hopStartTime;
            for (int index = 0; index < _models.Length; index++)
            {
                bool isSelected = index == PlayerCharacter.LocalIndex;
                float yaw = RestYaw + (isSelected ? Mathf.Sin(Time.unscaledTime * SwaySpeed) * SwayAngle : 0f);
                _models[index].localRotation = Quaternion.Slerp(_models[index].localRotation,
                    Quaternion.Euler(0f, yaw, 0f), blend);

                float hop = isSelected && elapsed < HopDuration
                    ? Mathf.Sin(Mathf.PI * elapsed / HopDuration) * HopHeight * _modelHeight
                    : 0f;
                _models[index].localPosition = _slots[index] + Vector3.up * hop;
            }
        }

        /// <summary>둥근 판을 칠한다. 두께를 주면 테두리만 그린다.</summary>
        private static void DrawRounded(Rect rect, Color color, float outlineWidth)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color,
                Vector4.one * outlineWidth, CornerRadius);
        }
    }
}
