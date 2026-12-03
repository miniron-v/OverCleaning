using OverCleaning.Lobby;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 체크인 의자에 앉으면 뜨는 캐릭터 선택 화면을 룸 Canvas에 만든다.
    /// 룸의 벽과 바닥을 같은 재질 색으로 옮겨 깔고, 바닥 위에 캐릭터를 세운다.
    /// 왼쪽 위에 제목 띠, 가운데 캐릭터 양옆에 화살표, 발밑에 이름표, 왼쪽 아래에 키 안내 띠를 둔다.
    /// 자리 수는 플레이어 프리팹의 캐릭터 수를 따른다.
    /// </summary>
    internal static class CharacterSelectBuilder
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        private const string RoundedSpritePath = "Assets/Textures/UI/RoundedBar.png";
        private const string ActorControllerPath = "Assets/Models/Characters/CharacterSelect/CharacterSelect.controller";

        /// <summary>둥근 스프라이트의 모서리 폭(픽셀). 원하는 반지름으로 줄일 때 기준이 된다.</summary>
        private const float RoundedSpriteBorder = 31f;

        private const float ScreenMargin = 56f;
        /// <summary>띠를 화면 왼쪽 끝 너머에서 시작해 기울여도 끝이 보이지 않게 한다.</summary>
        private const float BleedWidth = 40f;
        private const float FloorHeight = 360f;
        private const float WainscotHeight = 200f;
        /// <summary>화면 아래에서 캐릭터 발까지의 높이. 바닥 위쪽에 서게 한다.</summary>
        private const float FeetHeight = 230f;
        private const float SlotWidth = 520f;
        private const float SlotHeight = 680f;
        /// <summary>모델 그림 높이에 대한 발의 높이 비율. CharacterSelectPanel의 카메라 구도와 맞춘다.</summary>
        private const float FeetRatio = 0.06f;
        private const float ArrowOffset = 340f;
        private const float KeycapSize = 48f;

        // 룸을 플레이 화면에서 찍어 잰 색이다. 조명을 받은 뒤의 색이라 재질 기본색보다 따뜻하고 어둡다.
        // 이름은 해당 재질 이름을 따른다.
        private static readonly Color WallIvory = new Color32(0xCE, 0xB7, 0x96, 0xFF);
        private static readonly Color TrimIvory = new Color32(0xB3, 0x97, 0x7A, 0xFF);
        private static readonly Color Walnut = new Color32(0x77, 0x49, 0x2D, 0xFF);
        private static readonly Color LobbyFloor = new Color32(0xDF, 0xCD, 0xAF, 0xFF);
        private static readonly Color CarpetEspresso = new Color32(0x3D, 0x30, 0x29, 0xFF);
        /// <summary>어두운 띠 위의 글씨와 키캡. 화면에서 가장 밝게 찍힌 옆벽 색이다.</summary>
        private static readonly Color LitWall = new Color32(0xE1, 0xD0, 0xB4, 0xFF);
        /// <summary>직원 작업복 텍스처의 주된 색.</summary>
        private static readonly Color Uniform = new Color32(0x48, 0x48, 0xA8, 0xFF);

        [MenuItem("OverCleaning/Build Character Select UI")]
        public static void Rebuild()
        {
            StageSelectPanel stageSelect = Object.FindAnyObjectByType<StageSelectPanel>(FindObjectsInactive.Include);
            if (stageSelect == null)
            {
                Debug.LogWarning("룸 UI를 찾지 못했습니다. 먼저 OverCleaning/Build Room Screen UI를 실행하세요.");
                return;
            }

            CharacterSelectPanel existing = Object.FindAnyObjectByType<CharacterSelectPanel>(FindObjectsInactive.Include);
            if (existing != null)
                Undo.DestroyObjectImmediate(existing.gameObject);

            Build(stageSelect.GetComponentInParent<Canvas>());
            EditorSceneManager.MarkSceneDirty(stageSelect.gameObject.scene);
            Debug.Log("캐릭터 선택 화면을 만들었습니다. 씬을 저장하세요.");
        }

        internal static void Build(Canvas canvas)
        {
            // 모달이 꺼져 있어도 앉았는지 살펴야 하므로, 켜고 끄는 부분과 컴포넌트를 나눈다.
            GameObject screenObject = new GameObject("CharacterSelectScreen", typeof(RectTransform),
                typeof(CharacterSelectPanel));
            screenObject.transform.SetParent(canvas.transform, false);
            UIBuilder.Stretch(screenObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Undo.RegisterCreatedObjectUndo(screenObject, "Build Character Select UI");

            // 벽이 화면 전체를 덮어 마을과 뒤의 룸 UI를 가린다.
            GameObject modal = new GameObject("Modal", typeof(Image), typeof(CanvasGroup));
            modal.transform.SetParent(screenObject.transform, false);
            modal.GetComponent<Image>().color = WallIvory;
            UIBuilder.Stretch(modal.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            RectTransform modalRect = modal.GetComponent<RectTransform>();

            Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
            CreateRoom(modalRect);
            CreateTitle(modalRect);

            SerializedObject serialized = new SerializedObject(screenObject.GetComponent<CharacterSelectPanel>());
            RectTransform stage = CreateBlock(modalRect, "Stage", null, new Vector2(0.5f, 0f), Vector2.zero,
                new Vector2(0f, FeetHeight), 0f).GetComponent<RectTransform>();
            int count = GetCharacterCount();
            SerializedProperty slots = serialized.FindProperty("_slots");
            slots.arraySize = count;
            for (int index = 0; index < count; index++)
                CreateSlot(stage, index, slots.GetArrayElementAtIndex(index));

            serialized.FindProperty("_previousButton").objectReferenceValue = CreateArrow(modalRect, -1);
            serialized.FindProperty("_nextButton").objectReferenceValue = CreateArrow(modalRect, 1);
            serialized.FindProperty("_nameText").objectReferenceValue = CreateNameTag(modalRect, rounded);
            serialized.FindProperty("_confirmButton").objectReferenceValue = CreateControls(modalRect, rounded);
            serialized.FindProperty("_modalRoot").objectReferenceValue = modal.GetComponent<CanvasGroup>();
            serialized.FindProperty("_actorController").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ActorControllerPath);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // 다른 모달보다 위에 그리고, 편집 중에는 가려지지 않게 꺼 둔다. 고칠 때만 켜서 본다.
            screenObject.transform.SetAsLastSibling();
            modal.SetActive(false);
        }

        private static int GetCharacterCount()
        {
            GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var character = player.GetComponent<OverCleaning.InGame.PlayerCharacter>();
            return new SerializedObject(character).FindProperty("_characters").arraySize;
        }

        /// <summary>룸의 벽 단면. 벽 위로는 아이보리 벽이 보이고, 아래로 월넛 판벽과 몰딩, 그 앞에 로비 바닥이 있다.</summary>
        private static void CreateRoom(RectTransform parent)
        {
            CreateBand(parent, "Floor", LobbyFloor, 0f, FloorHeight);
            CreateBand(parent, "Wainscot", Walnut, FloorHeight, WainscotHeight);
            CreateBand(parent, "Rail", TrimIvory, FloorHeight + WainscotHeight, 16f);
        }

        /// <summary>화면 아래에서 bottom만큼 떨어져 가로로 꽉 차는 띠.</summary>
        private static void CreateBand(RectTransform parent, string name, Color color, float bottom, float height)
        {
            GameObject bandObject = new GameObject(name, typeof(Image));
            bandObject.transform.SetParent(parent, false);
            Image band = bandObject.GetComponent<Image>();
            band.color = color;
            band.raycastTarget = false;
            RectTransform rect = band.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(0f, height);
            rect.anchoredPosition = new Vector2(0f, bottom);
        }

        /// <summary>왼쪽 위 화면 끝에서 살짝 기울어 나오는 제목 띠.</summary>
        private static void CreateTitle(RectTransform parent)
        {
            RectTransform banner = CreateBlock(parent, "Title", CarpetEspresso, new Vector2(0f, 1f),
                new Vector2(620f, 96f), new Vector2(-BleedWidth, -ScreenMargin), 2f);
            TMP_Text title = CreateText(banner, "Text", "캐릭터 선택", 52f, LitWall);
            title.alignment = TextAlignmentOptions.Left;
            UIBuilder.Stretch(title.rectTransform, new Vector2(BleedWidth + ScreenMargin, 0f), Vector2.zero);
        }

        /// <summary>
        /// 캐릭터 한 자리. 발이 자리의 기준점이라, 커지고 작아져도 발이 바닥 그림자 위에 머문다.
        /// 자리 전체가 버튼이라 옆 캐릭터를 눌러도 고를 수 있다.
        /// </summary>
        private static void CreateSlot(RectTransform stage, int index, SerializedProperty property)
        {
            GameObject slotObject = new GameObject($"Slot {index + 1}", typeof(Image), typeof(Button));
            slotObject.transform.SetParent(stage, false);
            RectTransform slot = slotObject.GetComponent<RectTransform>();
            slot.sizeDelta = new Vector2(SlotWidth, SlotHeight);
            slot.pivot = new Vector2(0.5f, FeetRatio);

            // 보이지 않는 판. 버튼이 누를 자리를 알게 하는 용도다.
            Image hitArea = slotObject.GetComponent<Image>();
            hitArea.color = Color.clear;
            Button button = slotObject.GetComponent<Button>();
            button.targetGraphic = hitArea;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            GameObject shadowObject = new GameObject("Shadow", typeof(Image));
            shadowObject.transform.SetParent(slot, false);
            Image shadow = shadowObject.GetComponent<Image>();
            shadow.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            shadow.raycastTarget = false;
            RectTransform shadowRect = shadow.rectTransform;
            shadowRect.anchorMin = new Vector2(0.5f, FeetRatio);
            shadowRect.anchorMax = new Vector2(0.5f, FeetRatio);
            shadowRect.sizeDelta = new Vector2(300f, 60f);

            GameObject modelObject = new GameObject("Model", typeof(RawImage));
            modelObject.transform.SetParent(slot, false);
            RawImage model = modelObject.GetComponent<RawImage>();
            model.raycastTarget = false;
            UIBuilder.Stretch(model.rectTransform, Vector2.zero, Vector2.zero);

            property.FindPropertyRelative("Button").objectReferenceValue = button;
            property.FindPropertyRelative("Model").objectReferenceValue = model;
            property.FindPropertyRelative("Shadow").objectReferenceValue = shadow;
        }

        /// <summary>가운데 캐릭터 옆의 큰 화살표. direction이 -1이면 왼쪽, 1이면 오른쪽을 가리킨다.</summary>
        private static Button CreateArrow(RectTransform parent, int direction)
        {
            RectTransform arrow = CreateBlock(parent, direction < 0 ? "PreviousButton" : "NextButton", null,
                new Vector2(0.5f, 0f), new Vector2(120f, 160f),
                new Vector2(direction * ArrowOffset, FeetHeight + 300f), 0f);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            // 글꼴에 왼쪽 삼각형이 없어 오른쪽 삼각형을 뒤집어 쓴다.
            arrow.localScale = new Vector3(direction, 1f, 1f);

            TMP_Text glyph = CreateText(arrow, "Glyph", "▶", 120f, Uniform);
            glyph.raycastTarget = true;
            UIBuilder.Stretch(glyph.rectTransform, Vector2.zero, Vector2.zero);

            Button button = arrow.gameObject.AddComponent<Button>();
            button.targetGraphic = glyph;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        /// <summary>가운데 캐릭터 발밑의 기울어진 이름표.</summary>
        private static TMP_Text CreateNameTag(RectTransform parent, Sprite rounded)
        {
            RectTransform tag = CreateBlock(parent, "NameTag", CarpetEspresso, new Vector2(0.5f, 0f),
                new Vector2(360f, 80f), new Vector2(0f, 136f), -2f);
            tag.pivot = new Vector2(0.5f, 0.5f);
            SetRounded(tag.GetComponent<Image>(), rounded, 8f);
            TMP_Text name = CreateText(tag, "Text", "캐릭터", 44f, LitWall);
            UIBuilder.Stretch(name.rectTransform, Vector2.zero, Vector2.zero);
            return name;
        }

        /// <summary>
        /// 왼쪽 아래 화면 끝에서 나오는 키 안내 띠. 고르는 키와 결정 키를 알려준다.
        /// 결정은 눌러도 되며, 누르면 의자에서 일어나 화면을 닫는다. 상호작용 키도 같은 일을 한다.
        /// </summary>
        private static Button CreateControls(RectTransform parent, Sprite rounded)
        {
            RectTransform bar = CreateBlock(parent, "Controls", CarpetEspresso, Vector2.zero,
                new Vector2(0f, 80f), new Vector2(-BleedWidth, ScreenMargin), 0f);
            HorizontalLayoutGroup barLayout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            SetRowLayout(barLayout, 12f);
            barLayout.padding = new RectOffset((int)(BleedWidth + ScreenMargin), 40, 0, 0);
            ContentSizeFitter fitter = bar.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            CreateKeycap(bar, "←", rounded);
            CreateKeycap(bar, "→", rounded);
            CreateText(bar, "SelectLabel", "고르기", 34f, LitWall);

            GameObject spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(bar, false);
            spacer.GetComponent<LayoutElement>().minWidth = 28f;

            // 키캡과 글자를 함께 누를 수 있게 보이지 않는 판으로 묶는다.
            GameObject buttonObject = new GameObject("ConfirmButton", typeof(Image), typeof(Button),
                typeof(HorizontalLayoutGroup));
            buttonObject.transform.SetParent(bar, false);
            Image hitArea = buttonObject.GetComponent<Image>();
            hitArea.color = Color.clear;
            SetRowLayout(buttonObject.GetComponent<HorizontalLayoutGroup>(), 12f);
            RectTransform buttonRect = hitArea.rectTransform;
            CreateKeycap(buttonRect, "E", rounded);
            CreateText(buttonRect, "Label", "결정", 34f, LitWall);

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = hitArea;
            return button;
        }

        /// <summary>키 하나를 그린 크림색 네모. 글자가 든 키 모양으로 조작을 알려준다.</summary>
        private static void CreateKeycap(RectTransform parent, string key, Sprite rounded)
        {
            GameObject keycapObject = new GameObject($"Key {key}", typeof(Image));
            keycapObject.transform.SetParent(parent, false);
            Image image = keycapObject.GetComponent<Image>();
            SetRounded(image, rounded, 8f);
            image.color = LitWall;
            image.raycastTarget = false;
            UIBuilder.AddLayoutHeight(keycapObject, KeycapSize);
            // 너비를 정하지 않으면 레이아웃이 스프라이트 크기를 쓴다.
            LayoutElement element = keycapObject.GetComponent<LayoutElement>();
            element.minWidth = KeycapSize;
            element.preferredWidth = KeycapSize;

            TMP_Text text = CreateText(image.rectTransform, "Text", key, 28f, CarpetEspresso);
            UIBuilder.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
        }

        /// <summary>굵은 글씨. 이 화면의 글씨는 모두 굵게 쓴다.</summary>
        private static TMP_Text CreateText(RectTransform parent, string name, string content, float size, Color color)
        {
            TMP_Text text = UIBuilder.CreateLabel(parent, name, content, size, size * 1.4f);
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>
        /// anchor 한 점에 붙는 판. color가 null이면 그림 없이 자리만 만든다.
        /// angle만큼 기울여 손으로 붙인 듯한 느낌을 낸다.
        /// </summary>
        private static RectTransform CreateBlock(RectTransform parent, string name, Color? color, Vector2 anchor,
            Vector2 size, Vector2 position, float angle)
        {
            GameObject blockObject = color.HasValue
                ? new GameObject(name, typeof(Image))
                : new GameObject(name, typeof(RectTransform));
            blockObject.transform.SetParent(parent, false);
            if (color.HasValue)
                blockObject.GetComponent<Image>().color = color.Value;

            RectTransform block = blockObject.GetComponent<RectTransform>();
            block.anchorMin = anchor;
            block.anchorMax = anchor;
            block.pivot = anchor;
            block.sizeDelta = size;
            block.anchoredPosition = position;
            block.localRotation = Quaternion.Euler(0f, 0f, angle);
            return block;
        }

        /// <summary>자식을 가로로 늘어놓되 각자 정한 크기를 지키고, 세로로는 가운데에 맞춘다.</summary>
        private static void SetRowLayout(HorizontalLayoutGroup layout, float spacing)
        {
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        /// <summary>둥근 스프라이트를 늘려 쓰며 모서리를 radius 픽셀로 맞춘다.</summary>
        private static void SetRounded(Image image, Sprite rounded, float radius)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = RoundedSpriteBorder / radius;
        }
    }
}
