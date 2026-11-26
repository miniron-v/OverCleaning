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
    /// 화면을 어둡게 덮고, 위에 제목, 가운데에 캐릭터 라인업, 아래에 결정 버튼을 둔다.
    /// 자리 수는 플레이어 프리팹의 캐릭터 수를 따른다.
    /// </summary>
    internal static class CharacterSelectBuilder
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        private const string RoundedSpritePath = "Assets/Textures/UI/RoundedBar.png";

        private const float SlotWidth = 400f;
        private const float SlotGap = 40f;
        private const float LineupHeight = 560f;
        private const float PlateWidth = 280f;
        private const float PlateHeight = 76f;
        /// <summary>모델 그림 아래에 이름판이 차지하는 높이.</summary>
        private const float PlateArea = 100f;
        /// <summary>모델 그림 높이에 대한 발의 높이 비율. CharacterSelectPanel의 카메라 구도와 맞춘다.</summary>
        private const float FeetRatio = 0.06f;

        /// <summary>반투명이면 Linear 색 공간에서 마을이 생각보다 훤히 비쳐 모델 뒤가 어지러우므로 완전히 가린다.</summary>
        private static readonly Color ModalBackground = new Color(0.07f, 0.06f, 0.05f, 1f);
        private static readonly Color Accent = new Color(1f, 0.8f, 0.42f, 1f);
        private static readonly Color Ivory = new Color(0.95f, 0.91f, 0.84f, 1f);
        private static readonly Color Ink = new Color(0.13f, 0.1f, 0.07f, 1f);
        private static readonly Color HoverCard = new Color(1f, 1f, 1f, 0.06f);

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

            // 화면 전체를 덮어 마을과 뒤의 룸 UI를 가린다.
            GameObject modal = new GameObject("Modal", typeof(Image), typeof(CanvasGroup));
            modal.transform.SetParent(screenObject.transform, false);
            modal.GetComponent<Image>().color = ModalBackground;
            UIBuilder.Stretch(modal.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

            CreateHeader(modal.transform);
            Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
            RectTransform lineup = CreateLineup(modal.transform, GetCharacterCount());
            SerializedObject serialized = new SerializedObject(screenObject.GetComponent<CharacterSelectPanel>());
            SerializedProperty slots = serialized.FindProperty("_slots");
            slots.arraySize = lineup.childCount;
            for (int index = 0; index < lineup.childCount; index++)
                CreateSlot(lineup.GetChild(index), rounded, slots.GetArrayElementAtIndex(index));

            Button confirmButton = CreateConfirmButton(modal.transform, rounded);
            serialized.FindProperty("_modalRoot").objectReferenceValue = modal.GetComponent<CanvasGroup>();
            serialized.FindProperty("_confirmButton").objectReferenceValue = confirmButton;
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

        /// <summary>위 가운데의 작은 영문 머리글, 큰 제목, 짧은 금색 줄.</summary>
        private static void CreateHeader(Transform parent)
        {
            GameObject headerObject = new GameObject("Header", typeof(VerticalLayoutGroup));
            headerObject.transform.SetParent(parent, false);
            RectTransform header = headerObject.GetComponent<RectTransform>();
            header.anchorMin = new Vector2(0.5f, 1f);
            header.anchorMax = new Vector2(0.5f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(1200f, 180f);
            header.anchoredPosition = new Vector2(0f, -56f);

            VerticalLayoutGroup layout = headerObject.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            TMP_Text eyebrow = UIBuilder.CreateLabel(header, "Eyebrow", "CHECK-IN  ·  STAFF", 26f, 36f);
            eyebrow.color = Accent;
            eyebrow.characterSpacing = 24f;
            eyebrow.GetComponent<LayoutElement>().flexibleWidth = 1f;

            TMP_Text title = UIBuilder.CreateLabel(header, "Title", "오늘의 근무자", 72f, 96f);
            title.color = Ivory;
            title.GetComponent<LayoutElement>().flexibleWidth = 1f;

            GameObject divider = new GameObject("Divider", typeof(Image));
            divider.transform.SetParent(header, false);
            divider.GetComponent<Image>().color = Accent;
            UIBuilder.AddLayoutHeight(divider, 4f);
            divider.GetComponent<LayoutElement>().preferredWidth = 120f;
        }

        /// <summary>가운데에 캐릭터 자리를 가로로 늘어놓는다. 자리는 아직 비어 있다.</summary>
        private static RectTransform CreateLineup(Transform parent, int count)
        {
            GameObject lineupObject = new GameObject("Lineup", typeof(HorizontalLayoutGroup));
            lineupObject.transform.SetParent(parent, false);
            RectTransform lineup = lineupObject.GetComponent<RectTransform>();
            lineup.anchorMin = new Vector2(0.5f, 0.5f);
            lineup.anchorMax = new Vector2(0.5f, 0.5f);
            lineup.pivot = new Vector2(0.5f, 0.5f);
            lineup.sizeDelta = new Vector2(count * SlotWidth + (count - 1) * SlotGap, LineupHeight);
            lineup.anchoredPosition = new Vector2(0f, 10f);

            HorizontalLayoutGroup layout = lineupObject.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = SlotGap;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            for (int index = 0; index < count; index++)
            {
                GameObject slot = new GameObject($"Slot {index + 1}", typeof(Image), typeof(Button));
                slot.transform.SetParent(lineup, false);
            }

            return lineup;
        }

        /// <summary>
        /// 캐릭터 한 자리. 바닥 그림자 위에 모델 그림이 서고, 아래에 이름판이 있다.
        /// 자리 전체가 버튼이고, 마우스를 올리면 뒤에 옅은 카드가 나타난다.
        /// </summary>
        private static void CreateSlot(Transform slot, Sprite rounded, SerializedProperty property)
        {
            Image backdrop = slot.GetComponent<Image>();
            backdrop.sprite = rounded;
            backdrop.type = Image.Type.Sliced;
            backdrop.color = HoverCard;

            Button button = slot.GetComponent<Button>();
            button.targetGraphic = backdrop;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.selectedColor = new Color(1f, 1f, 1f, 0f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0f);
            button.colors = colors;

            float modelHeight = LineupHeight - PlateArea;
            GameObject shadowObject = new GameObject("Shadow", typeof(Image));
            shadowObject.transform.SetParent(slot, false);
            Image shadow = shadowObject.GetComponent<Image>();
            shadow.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            shadow.raycastTarget = false;
            RectTransform shadowRect = shadow.rectTransform;
            shadowRect.anchorMin = new Vector2(0.5f, 0f);
            shadowRect.anchorMax = new Vector2(0.5f, 0f);
            shadowRect.sizeDelta = new Vector2(220f, 44f);
            shadowRect.anchoredPosition = new Vector2(0f, PlateArea + modelHeight * FeetRatio);

            // 아래를 기준으로 커지고 작아져야 발이 그림자 위에 머문다.
            GameObject modelObject = new GameObject("Model", typeof(RawImage));
            modelObject.transform.SetParent(slot, false);
            RawImage model = modelObject.GetComponent<RawImage>();
            model.raycastTarget = false;
            UIBuilder.Stretch(model.rectTransform, new Vector2(0f, PlateArea), Vector2.zero);
            model.rectTransform.pivot = new Vector2(0.5f, FeetRatio);
            model.rectTransform.offsetMin = new Vector2(0f, PlateArea);
            model.rectTransform.offsetMax = Vector2.zero;

            GameObject plateObject = new GameObject("Plate", typeof(Image));
            plateObject.transform.SetParent(slot, false);
            Image plate = plateObject.GetComponent<Image>();
            plate.sprite = rounded;
            plate.type = Image.Type.Sliced;
            plate.raycastTarget = false;
            RectTransform plateRect = plate.rectTransform;
            plateRect.anchorMin = new Vector2(0.5f, 0f);
            plateRect.anchorMax = new Vector2(0.5f, 0f);
            plateRect.pivot = new Vector2(0.5f, 0f);
            plateRect.sizeDelta = new Vector2(PlateWidth, PlateHeight);
            plateRect.anchoredPosition = Vector2.zero;

            TMP_Text name = UIBuilder.CreateLabel(plateRect, "Name", "캐릭터", 36f, PlateHeight);
            name.raycastTarget = false;
            UIBuilder.Stretch(name.rectTransform, Vector2.zero, Vector2.zero);

            property.FindPropertyRelative("Button").objectReferenceValue = button;
            property.FindPropertyRelative("Model").objectReferenceValue = model;
            property.FindPropertyRelative("Shadow").objectReferenceValue = shadow;
            property.FindPropertyRelative("Plate").objectReferenceValue = plate;
            property.FindPropertyRelative("Name").objectReferenceValue = name;
        }

        /// <summary>아래 가운데의 결정 버튼. 누르면 의자에서 일어나 화면을 닫는다.</summary>
        private static Button CreateConfirmButton(Transform parent, Sprite rounded)
        {
            GameObject buttonObject = new GameObject("ConfirmButton", typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Image background = buttonObject.GetComponent<Image>();
            background.sprite = rounded;
            background.type = Image.Type.Sliced;
            background.color = Ivory;

            RectTransform rect = background.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(360f, 84f);
            // 아래의 상호작용 안내(IMGUI)는 화면 크기와 상관없이 같은 픽셀 크기라, 작은 화면에서도 겹치지 않게 띄운다.
            rect.anchoredPosition = new Vector2(0f, 150f);

            TMP_Text label = UIBuilder.CreateLabel(rect, "Text", "결정", 34f, 84f);
            label.color = Ink;
            UIBuilder.Stretch(label.rectTransform, Vector2.zero, Vector2.zero);

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = background;
            return button;
        }
    }
}
