using OverCleaning.Lobby;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 엘리베이터 칸 안에서 뜨는 조작반을 룸 Canvas에 만든다.
    /// 실제 엘리베이터 조작반처럼 세로 판 위에 층 표시창, 그 아래로 위층부터 둥근 층 버튼, 맨 아래에 열림·닫힘 기호 버튼을 둔다.
    /// 층 수는 씬의 엘리베이터를 따른다.
    /// </summary>
    internal static class ElevatorPanelBuilder
    {
        private const string RoundedSpritePath = "Assets/Textures/UI/RoundedBar.png";
        /// <summary>둥근 스프라이트의 모서리 폭(픽셀). 원하는 반지름으로 줄일 때 기준이 된다.</summary>
        private const float RoundedSpriteBorder = 31f;

        private const float ScreenMargin = 64f;
        private const float PanelWidth = 200f;
        private const float ButtonSize = 104f;
        private const float DoorButtonHeight = 56f;

        // 룸을 플레이 화면에서 찍어 잰 색이다.
        private static readonly Color CarpetEspresso = new Color32(0x3D, 0x30, 0x29, 0xFF);
        private static readonly Color DisplayBlack = new Color32(0x2A, 0x25, 0x22, 0xFF);
        private static readonly Color LitWall = new Color32(0xE1, 0xD0, 0xB4, 0xFF);
        /// <summary>호텔 조명 색. 표시창 글씨에 쓴다.</summary>
        private static readonly Color LampGlow = new Color32(0xFF, 0xC9, 0x7E, 0xFF);

        [MenuItem("OverCleaning/Build Elevator Panel UI")]
        public static void Rebuild()
        {
            StageSelectPanel stageSelect = Object.FindAnyObjectByType<StageSelectPanel>(FindObjectsInactive.Include);
            if (stageSelect == null)
            {
                Debug.LogWarning("룸 UI를 찾지 못했습니다. 먼저 OverCleaning/Build Room Screen UI를 실행하세요.");
                return;
            }

            ElevatorControlPanel existing = Object.FindAnyObjectByType<ElevatorControlPanel>(FindObjectsInactive.Include);
            if (existing != null)
                Undo.DestroyObjectImmediate(existing.gameObject);

            Build(stageSelect.GetComponentInParent<Canvas>());
            EditorSceneManager.MarkSceneDirty(stageSelect.gameObject.scene);
            Debug.Log("엘리베이터 조작반을 만들었습니다. 씬을 저장하세요.");
        }

        internal static void Build(Canvas canvas)
        {
            Elevator elevator = Object.FindAnyObjectByType<Elevator>();
            if (elevator == null)
            {
                Debug.LogWarning("씬에 엘리베이터가 없어 조작반을 만들지 않았습니다.");
                return;
            }

            // 조작반이 꺼져 있어도 칸 안인지 살펴야 하므로, 켜고 끄는 부분과 컴포넌트를 나눈다.
            GameObject screenObject = new GameObject("ElevatorControlScreen", typeof(RectTransform),
                typeof(ElevatorControlPanel));
            screenObject.transform.SetParent(canvas.transform, false);
            UIBuilder.Stretch(screenObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Undo.RegisterCreatedObjectUndo(screenObject, "Build Elevator Panel UI");
            // 다른 모달이 덮을 수 있게 가장 아래에 그린다.
            screenObject.transform.SetAsFirstSibling();

            Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedSpritePath);
            RectTransform panel = UIBuilder.CreatePanel(screenObject.transform, "Panel", PanelWidth, CarpetEspresso);
            SetRounded(panel.GetComponent<Image>(), rounded, 16f);
            panel.anchorMin = new Vector2(1f, 0.5f);
            panel.anchorMax = new Vector2(1f, 0.5f);
            panel.pivot = new Vector2(1f, 0.5f);
            panel.anchoredPosition = new Vector2(-ScreenMargin, 0f);
            VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 24, 24);
            layout.childControlWidth = false;
            layout.childForceExpandWidth = false;

            TMP_Text display = CreateDisplay(panel, rounded);

            int count = new SerializedObject(elevator).FindProperty("_floors").arraySize;
            var buttons = new Button[count];
            // 위층이 위에 오도록 맨 위층부터 쌓는다.
            for (int floor = count - 1; floor >= 0; floor--)
                buttons[floor] = CreateFloorButton(panel, floor);

            RectTransform doorRow = UIBuilder.CreateRow(panel, "Door Buttons", DoorButtonHeight);
            doorRow.sizeDelta = new Vector2(PanelWidth - 48f, DoorButtonHeight);
            doorRow.GetComponent<HorizontalLayoutGroup>().spacing = 12f;
            Button openButton = CreateDoorButton(doorRow, "Open", "◀|▶", rounded);
            Button closeButton = CreateDoorButton(doorRow, "Close", "▶|◀", rounded);

            var serialized = new SerializedObject(screenObject.GetComponent<ElevatorControlPanel>());
            serialized.FindProperty("_openButton").objectReferenceValue = openButton;
            serialized.FindProperty("_closeButton").objectReferenceValue = closeButton;
            serialized.FindProperty("_elevator").objectReferenceValue = elevator;
            serialized.FindProperty("_panelRoot").objectReferenceValue = panel.gameObject;
            serialized.FindProperty("_display").objectReferenceValue = display;
            SerializedProperty buttonsProperty = serialized.FindProperty("_floorButtons");
            buttonsProperty.arraySize = count;
            for (int floor = 0; floor < count; floor++)
                buttonsProperty.GetArrayElementAtIndex(floor).objectReferenceValue = buttons[floor];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>엘리베이터가 지금 있는 층을 조명 색 글씨로 띄우는 검은 표시창.</summary>
        private static TMP_Text CreateDisplay(RectTransform parent, Sprite rounded)
        {
            GameObject displayObject = new GameObject("Display", typeof(Image));
            displayObject.transform.SetParent(parent, false);
            Image background = displayObject.GetComponent<Image>();
            SetRounded(background, rounded, 8f);
            background.color = DisplayBlack;
            background.rectTransform.sizeDelta = new Vector2(PanelWidth - 48f, 88f);
            UIBuilder.AddLayoutHeight(displayObject, 88f);

            TMP_Text text = CreateText(background.rectTransform, "Text", "1F", 56f, LampGlow);
            UIBuilder.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            return text;
        }

        /// <summary>층 번호가 적힌 둥근 버튼. 번호는 그 층을 고르는 숫자 키와 같다.</summary>
        private static Button CreateFloorButton(RectTransform parent, int floor)
        {
            GameObject buttonObject = new GameObject($"Floor {floor + 1}", typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Image circle = buttonObject.GetComponent<Image>();
            circle.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            circle.color = LitWall;
            circle.rectTransform.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            UIBuilder.AddLayoutHeight(buttonObject, ButtonSize);

            TMP_Text number = CreateText(circle.rectTransform, "Text", (floor + 1).ToString(), 48f, CarpetEspresso);
            UIBuilder.Stretch(number.rectTransform, Vector2.zero, Vector2.zero);

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = circle;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        /// <summary>실제 엘리베이터처럼 ◀|▶(열림)·▶|◀(닫힘) 기호를 쓴 문 버튼. 층 버튼과 헷갈리지 않게 둥근 네모로 만든다.</summary>
        private static Button CreateDoorButton(RectTransform parent, string name, string label, Sprite rounded)
        {
            GameObject buttonObject = new GameObject(name, typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(parent, false);
            Image background = buttonObject.GetComponent<Image>();
            SetRounded(background, rounded, 8f);
            background.color = LitWall;
            LayoutElement element = buttonObject.GetComponent<LayoutElement>();
            element.preferredWidth = (PanelWidth - 48f - 12f) * 0.5f;
            element.preferredHeight = DoorButtonHeight;

            TMP_Text text = CreateText(background.rectTransform, "Text", label, 24f, CarpetEspresso);
            UIBuilder.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = background;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private static TMP_Text CreateText(RectTransform parent, string name, string content, float size, Color color)
        {
            TMP_Text text = UIBuilder.CreateLabel(parent, name, content, size, size * 1.4f);
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.raycastTarget = false;
            return text;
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
