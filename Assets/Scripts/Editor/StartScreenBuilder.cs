using OverCleaning.Network;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 시작 화면 UI를 현재 열린 씬에 오브젝트로 생성한다.
    /// 런타임 생성이 아니라 에디터에서 한 번 실행해 하이어라키에 남기는 용도다.
    /// </summary>
    public static class StartScreenBuilder
    {
        private static readonly Color Ink = new Color(0.13f, 0.11f, 0.09f, 1f);
        private static readonly Color PaperColor = new Color(0.97f, 0.94f, 0.86f, 1f);
        private static readonly Color FadedInk = new Color(0.13f, 0.11f, 0.09f, 0.35f);

        [MenuItem("OverCleaning/Build Start Screen UI")]
        public static void Build()
        {
            StartScreen startScreen = Object.FindFirstObjectByType<StartScreen>();
            if (startScreen == null)
            {
                EditorUtility.DisplayDialog("시작 화면 UI",
                    "씬에서 StartScreen 컴포넌트를 찾지 못했습니다. Start 씬을 열고 다시 실행하세요.", "확인");
                return;
            }

            if (!UIBuilder.TryRemoveExistingUI())
                return;

            Canvas canvas = UIBuilder.CreateCanvas();
            // 어떤 비율에서도 1920x1080 영역이 모두 보이게 한다. 남는 쪽은 배경 그림과 종이가 채운다.
            canvas.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            CreateScreen(canvas.transform, startScreen);
            UIBuilder.CreateEventSystem();
            CreateNetworkManager();

            Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Build Start Screen UI");
            EditorSceneManager.MarkSceneDirty(startScreen.gameObject.scene);
            Selection.activeGameObject = canvas.gameObject;
            Debug.Log("시작 화면 UI를 생성했습니다. 씬을 저장하세요.");
        }

        private static void CreateScreen(Transform canvas, StartScreen startScreen)
        {
            CreateTitleArt(canvas);
            CreateContract(canvas, startScreen);
        }

        /// <summary>
        /// 뒤에서부터 배경, 햄스터, 엘리베이터 문 순서로 겹친다.
        /// </summary>
        private static void CreateTitleArt(Transform parent)
        {
            GameObject art = CreateCover(parent, "TitleArt", typeof(TitleAnimation));

            Sprite[] hamsterFrames = LoadTitleFrames("Hamster", 2);
            Sprite[] elevatorFrames = LoadTitleFrames("Elevator", 7);
            CreateArtLayer(art.transform, "Background", LoadSprite("Title_Background"));
            Image hamster = CreateArtLayer(art.transform, "Hamster", hamsterFrames[0]);
            Image elevator = CreateArtLayer(art.transform, "Elevator", elevatorFrames[0]);

            SerializedObject serialized = new SerializedObject(art.GetComponent<TitleAnimation>());
            serialized.FindProperty("_hamster").objectReferenceValue = hamster;
            serialized.FindProperty("_elevator").objectReferenceValue = elevator;
            AssignFrames(serialized.FindProperty("_hamsterFrames"), hamsterFrames);
            AssignFrames(serialized.FindProperty("_elevatorFrames"), elevatorFrames);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 화면이 잘려도 메뉴는 잘리지 않도록 그림이 아니라 화면 왼쪽 아래에 붙인다.
        /// </summary>
        private static void CreateTitleMenu(Transform parent, GameObject startPanel,
            TMP_InputField nicknameField, Button backButton)
        {
            GameObject menu = new GameObject("TitleMenu", typeof(RectTransform), typeof(TitleMenu));
            menu.transform.SetParent(parent, false);
            menu.transform.SetSiblingIndex(startPanel.transform.GetSiblingIndex());
            UIBuilder.Stretch(menu.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

            GameObject buttonRoot = new GameObject("Buttons", typeof(RectTransform));
            buttonRoot.transform.SetParent(menu.transform, false);
            UIBuilder.Stretch(buttonRoot.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

            SerializedObject serialized = new SerializedObject(menu.GetComponent<TitleMenu>());
            serialized.FindProperty("_buttonRoot").objectReferenceValue = buttonRoot;
            serialized.FindProperty("_startButton").objectReferenceValue =
                CreateMenuButton(buttonRoot.transform, "Start", new Vector2(30f, 386f));
            serialized.FindProperty("_optionButton").objectReferenceValue =
                CreateMenuButton(buttonRoot.transform, "Option", new Vector2(49f, 255f));
            serialized.FindProperty("_exitButton").objectReferenceValue =
                CreateMenuButton(buttonRoot.transform, "Exit", new Vector2(70f, 106f));
            serialized.FindProperty("_startPanel").objectReferenceValue = startPanel;
            serialized.FindProperty("_nicknameField").objectReferenceValue = nicknameField;
            serialized.FindProperty("_backButton").objectReferenceValue = backButton;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Button CreateMenuButton(Transform parent, string name, Vector2 position)
        {
            GameObject buttonObject = new GameObject(name, typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Image image = buttonObject.GetComponent<Image>();
            image.sprite = LoadSprite($"Title_Menu_{name}");
            image.SetNativeSize();

            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = position;

            // 키 입력은 TitleMenu가 직접 읽으므로, 엔터가 두 번 처리되지 않게 기본 이동을 끈다.
            Button button = buttonObject.GetComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        /// <summary>
        /// 화면 비율이 달라도 그림이 찌그러지거나 빈 곳이 생기지 않게, 16:9를 지킨 채 화면을 덮는다.
        /// </summary>
        private static GameObject CreateCover(Transform parent, string name, System.Type component)
        {
            GameObject cover = new GameObject(name, typeof(RectTransform), typeof(AspectRatioFitter), component);
            cover.transform.SetParent(parent, false);
            AspectRatioFitter fitter = cover.GetComponent<AspectRatioFitter>();
            // 모드가 없을 때 넣은 비율은 에디터가 덮어쓰므로 모드를 먼저 정한다.
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;
            return cover;
        }

        private static Image CreateArtLayer(Transform parent, string name, Sprite sprite)
        {
            GameObject layer = new GameObject(name, typeof(Image));
            layer.transform.SetParent(parent, false);
            UIBuilder.Stretch(layer.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Image image = layer.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite[] LoadTitleFrames(string name, int count)
        {
            Sprite[] frames = new Sprite[count];
            for (int index = 0; index < count; index++)
                frames[index] = LoadSprite($"Title_{name}_{index + 1}");
            return frames;
        }

        private static Sprite LoadSprite(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Sprites/{name}.png");
        }

        private static void AssignFrames(SerializedProperty property, Sprite[] frames)
        {
            property.arraySize = frames.Length;
            for (int index = 0; index < frames.Length; index++)
                property.GetArrayElementAtIndex(index).objectReferenceValue = frames[index];
        }

        /// <summary>
        /// 계약서 우측 하단의 서명란을 확대한 창. 화면 가운데 밑줄이 서명(닉네임), 그 위 밑줄이 소속(팀 코드)이다.
        /// </summary>
        private static void CreateContract(Transform canvas, StartScreen startScreen)
        {
            RectTransform panel = CreateRect(canvas, "StartPanel");
            UIBuilder.Stretch(panel, Vector2.zero, Vector2.zero);
            // 확대했을 때 32:9 화면까지 종이로 가득 차는 크기의 세로 A4.
            Vector2 pageSize = new Vector2(4800f, 4800f * 297f / 210f);
            RectTransform page = CreateRect(panel, "Page", typeof(ContractPage));
            page.sizeDelta = pageSize;
            // 종이와 함께 멀어지는 책상. A4(210mm)와 같은 축척의 1200x600mm이며, 다 줄어들었을 때 32:9 화면까지 채운다.
            Image desk = CreateArtLayer(page, "Desk", LoadSprite("Contract_Desk"));
            desk.rectTransform.sizeDelta = new Vector2(1200f, 600f) * (pageSize.x / 210f) - pageSize;
            Image paper = CreateArtLayer(page, "Paper", LoadSprite("Contract_Paper"));
            Shadow shadow = paper.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.4f);
            shadow.effectDistance = new Vector2(60f, -60f);
            // 서명란은 종이의 우측 하단에 두고, 처음에는 그 자리가 화면 가운데에 오도록 종이를 옮겨 둔다.
            Vector2 formPosition = new Vector2(480f, 1000f - pageSize.y / 2f);
            page.anchoredPosition = -formPosition;
            TMP_Text body = CreatePrint(page, "Body", "계약서 내용이 들어갈 자리", 200f,
                new Vector2(0f, 800f), new Vector2(3800f, 4400f));
            body.color = FadedInk;
            RectTransform form = CreateRect(page, "Form");
            form.sizeDelta = Vector2.zero;
            form.anchoredPosition = formPosition;
            RectTransform overlay = CreateRect(panel, "Overlay");
            UIBuilder.Stretch(overlay, Vector2.zero, Vector2.zero);

            // 확대한 종이로 보이도록 다음 줄이 화면 아래와 양옆에서 잘린다.
            TMP_Text nextLine = CreatePrint(form, "NextLine",
                "본 계약서는 두 부를 작성하여 갑과 을이 서명한 뒤 각각 한 부씩 보관하며, 서명한 날부터 효력이 생긴다.",
                64f, new Vector2(0f, -526f), new Vector2(3200f, 90f));
            nextLine.color = FadedInk;

            CreatePrint(form, "Agreement", "위 내용에 동의하며 아래에 서명합니다.", 48f,
                new Vector2(0f, 365f), new Vector2(1200f, 80f));
            TMP_InputField roomCodeField = CreateSignatureLine(form, "RoomCodeField", "소속", "팀 코드", 8, 170f);
            // 팀 코드는 영문과 숫자로만 이루어진다. 대소문자는 참가할 때 맞춘다.
            roomCodeField.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
            roomCodeField.textComponent.fontStyle = FontStyles.UpperCase;
            TMP_InputField nicknameField = CreateSignatureLine(form, "NicknameField", "이름", "닉네임", 12, 0f);
            // 버튼과 (서명) 칸은 같은 자리에 있고, 서명하기를 누르면 서로 바뀐다.
            Vector2 signPosition = new Vector2(570f, 40f);
            Button signButton = CreateSignButton(form, signPosition);
            TMP_Text seal = CreatePrint(form, "Seal", "(서명)", 44f, signPosition, new Vector2(240f, 84f));
            seal.color = FadedInk;
            seal.gameObject.SetActive(false);

            SignatureWriter signature = CreateSignature(form, signPosition);

            ToggleGroup choices = CreateRect(form, "Choices", typeof(ToggleGroup)).GetComponent<ToggleGroup>();
            choices.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -130f);
            // 처음에는 아무것도 고르지 않은 상태로 둔다.
            choices.allowSwitchOff = true;
            Toggle createToggle = CreateChoice(choices, "CreateRoom", "팀 생성", -200f);
            Toggle joinToggle = CreateChoice(choices, "JoinRoom", "팀 참가", 200f);
            Button backButton = CreateBackButton(overlay);
            ContractToast toast = CreateToast(overlay);
            CreateTitleMenu(canvas, panel.gameObject, nicknameField, backButton);
            panel.gameObject.SetActive(false);

            SerializedObject serializedPage = new SerializedObject(page.GetComponent<ContractPage>());
            serializedPage.FindProperty("_overlay").objectReferenceValue = overlay.gameObject;
            serializedPage.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject serialized = new SerializedObject(startScreen);
            serialized.FindProperty("_nicknameField").objectReferenceValue = nicknameField;
            serialized.FindProperty("_roomCodeField").objectReferenceValue = roomCodeField;
            serialized.FindProperty("_createRoomToggle").objectReferenceValue = createToggle;
            serialized.FindProperty("_joinRoomToggle").objectReferenceValue = joinToggle;
            serialized.FindProperty("_signButton").objectReferenceValue = signButton;
            serialized.FindProperty("_seal").objectReferenceValue = seal.gameObject;
            serialized.FindProperty("_backButton").objectReferenceValue = backButton;
            serialized.FindProperty("_toast").objectReferenceValue = toast;
            serialized.FindProperty("_signature").objectReferenceValue = signature;
            serialized.FindProperty("_page").objectReferenceValue = page.GetComponent<ContractPage>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static TMP_FontAsset LoadPrintFont()
        {
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/NanumGothicBold SDF.asset");
        }

        private static RectTransform CreateRect(Transform parent, string name, params System.Type[] components)
        {
            GameObject target = new GameObject(name, typeof(RectTransform));
            foreach (System.Type component in components)
                target.AddComponent(component);
            target.transform.SetParent(parent, false);
            return target.GetComponent<RectTransform>();
        }

        /// <summary>계약서에 인쇄된 글자.</summary>
        private static TMP_Text CreatePrint(RectTransform parent, string name, string content, float fontSize,
            Vector2 position, Vector2 size)
        {
            TMP_Text text = UIBuilder.CreateLabel(parent, name, content, fontSize, size.y);
            text.font = LoadPrintFont();
            text.color = Ink;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.anchoredPosition = position;
            text.rectTransform.sizeDelta = size;
            return text;
        }

        /// <summary>왼쪽에 항목 이름이 있고 밑줄 위에 글자를 적는 칸. 밑줄의 높이를 받는다.</summary>
        private static TMP_InputField CreateSignatureLine(RectTransform panel, string name, string label,
            string placeholder, int characterLimit, float lineHeight)
        {
            const float lineWidth = 840f;
            CreatePrint(panel, name + "Label", label, 48f, new Vector2(-520f, lineHeight + 40f), new Vector2(160f, 70f));

            RectTransform line = CreateRect(panel, name + "Line", typeof(Image));
            line.anchoredPosition = new Vector2(0f, lineHeight);
            line.sizeDelta = new Vector2(lineWidth, 5f);
            line.GetComponent<Image>().color = Ink;
            line.GetComponent<Image>().raycastTarget = false;

            TMP_InputField field = UIBuilder.CreateInputField(panel, name, placeholder, characterLimit);
            RectTransform rect = field.GetComponent<RectTransform>();
            rect.anchoredPosition = new Vector2(0f, lineHeight + 52f);
            rect.sizeDelta = new Vector2(lineWidth, 100f);
            // 종이가 그대로 비치되 클릭은 받는다.
            field.image.color = Color.clear;
            field.transition = Selectable.Transition.None;
            // ESC는 설정 창을 여는 키이므로, 누르면 입력을 되돌리는 기본 동작을 끈다.
            field.restoreOriginalTextOnEscape = false;
            field.customCaretColor = true;
            field.caretColor = Ink;
            field.caretWidth = 1;
            field.selectionColor = new Color(0.55f, 0.40f, 0.22f, 0.35f);
            field.fontAsset = LoadPrintFont();
            field.pointSize = 64f;
            foreach (TMP_Text text in new[] { field.textComponent, (TMP_Text)field.placeholder })
            {
                text.font = LoadPrintFont();
                text.fontSize = 64f;
                text.alignment = TextAlignmentOptions.Center;
                text.color = Ink;
            }

            field.placeholder.color = new Color(Ink.r, Ink.g, Ink.b, 0.28f);
            ((TMP_Text)field.placeholder).fontStyle = FontStyles.Normal;
            return field;
        }

        /// <summary>인쇄된 (서명) 위에 겹쳐 쓰는 서명.</summary>
        private static SignatureWriter CreateSignature(RectTransform panel, Vector2 position)
        {
            RectTransform rect = CreateRect(panel, "Signature", typeof(SignatureWriter));
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(336f, 88f);
            rect.localRotation = Quaternion.Euler(0f, 0f, 4f);
            SignatureWriter signature = rect.GetComponent<SignatureWriter>();
            signature.color = Ink;
            signature.raycastTarget = false;
            SerializedObject serialized = new SerializedObject(signature);
            serialized.FindProperty("_font").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NanumBrush.otf");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return signature;
        }

        /// <summary>계약서의 선택 항목. 같은 그룹에서 하나만 체크된다.</summary>
        private static Toggle CreateChoice(ToggleGroup group, string name, string label, float x)
        {
            RectTransform rect = CreateRect(group.transform, name, typeof(Image), typeof(Toggle));
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(320f, 100f);
            rect.GetComponent<Image>().color = Color.clear;

            Image box = CreateMark(rect, "CheckBox", new Vector2(-100f, 0f), new Vector2(64f, 64f));
            Image check = CreateMark(rect, "Check", new Vector2(-92f, 10f), new Vector2(84f, 84f));
            CreatePrint(rect, "Text", label, 52f, new Vector2(55f, 0f), new Vector2(200f, 80f)).alignment =
                TextAlignmentOptions.Left;

            Toggle toggle = rect.GetComponent<Toggle>();
            toggle.isOn = false;
            toggle.graphic = check;
            toggle.group = group;
            SetHoverColors(toggle, box);
            return toggle;
        }

        private static Button CreateSignButton(RectTransform panel, Vector2 position)
        {
            RectTransform rect = CreateRect(panel, "SignButton", typeof(Image), typeof(Button));
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(240f, 84f);
            Image image = rect.GetComponent<Image>();
            image.sprite = LoadSprite("Contract_SignButton");
            image.type = Image.Type.Sliced;
            image.color = Ink;
            CreatePrint(rect, "Text", "서명하기", 44f, Vector2.zero, new Vector2(220f, 70f)).color = PaperColor;

            Button button = rect.GetComponent<Button>();
            SetHoverColors(button, image);
            return button;
        }

        /// <summary>마우스를 올리면 잉크가 옅어지고, 누를 수 없으면 더 흐려진다.</summary>
        private static void SetHoverColors(Selectable selectable, Graphic target)
        {
            selectable.targetGraphic = target;
            ColorBlock colors = selectable.colors;
            colors.normalColor = Color.white;
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.7f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.4f);
            selectable.colors = colors;
            selectable.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        private static Image CreateMark(RectTransform parent, string sprite, Vector2 position, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, sprite, typeof(Image));
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = rect.GetComponent<Image>();
            image.sprite = LoadSprite($"Contract_{sprite}");
            image.color = Ink;
            image.raycastTarget = false;
            return image;
        }

        private static Button CreateBackButton(RectTransform panel)
        {
            RectTransform rect = CreateRect(panel, "BackButton", typeof(Image), typeof(Button));
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(64f, -56f);
            Image image = rect.GetComponent<Image>();
            image.sprite = LoadSprite("Contract_BackArrow");
            image.color = Ink;
            image.SetNativeSize();
            // 화살표 획만으로는 누르기 어려우므로 둘레까지 클릭을 받는다.
            image.raycastPadding = new Vector4(-24f, -24f, -24f, -24f);

            Button button = rect.GetComponent<Button>();
            SetHoverColors(button, image);
            return button;
        }

        /// <summary>글자 길이에 맞춰 늘어나는 비스듬한 도장.</summary>
        private static ContractToast CreateToast(RectTransform panel)
        {
            RectTransform rect = CreateRect(panel, "Toast", typeof(Image), typeof(CanvasGroup),
                typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(ContractToast));
            rect.anchoredPosition = new Vector2(0f, -290f);
            rect.localRotation = Quaternion.Euler(0f, 0f, 3f);
            Image border = rect.GetComponent<Image>();
            border.sprite = LoadSprite("Contract_Stamp");
            border.type = Image.Type.Sliced;
            CanvasGroup group = rect.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;

            HorizontalLayoutGroup layout = rect.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(56, 56, 30, 30);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            ContentSizeFitter fitter = rect.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            TMP_Text text = CreatePrint(rect, "Text", string.Empty, 44f, Vector2.zero, new Vector2(0f, 60f));

            ContractToast toast = rect.GetComponent<ContractToast>();
            SerializedObject serialized = new SerializedObject(toast);
            serialized.FindProperty("_group").objectReferenceValue = group;
            serialized.FindProperty("_border").objectReferenceValue = border;
            serialized.FindProperty("_text").objectReferenceValue = text;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return toast;
        }

        /// <summary>
        /// Relay 연결은 NetworkManager.Singleton을 통해 시작되므로 방을 만들기 전에 씬에 있어야 한다.
        /// 씬을 넘어가도 살아남도록 Netcode가 스스로 DontDestroyOnLoad 처리한다.
        /// </summary>
        private static void CreateNetworkManager()
        {
            // 이미 있으면 그대로 두되 설정은 다시 맞춘다. 건너뛰면 예전 값이 그대로 남는다.
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                GameObject managerObject = new GameObject("NetworkManager",
                    typeof(NetworkManager), typeof(UnityTransport));
                manager = managerObject.GetComponent<NetworkManager>();
            }

            if (manager.GetComponent<UnityTransport>() == null)
                manager.gameObject.AddComponent<UnityTransport>();

            SerializedObject serialized = new SerializedObject(manager);
            // 호스트가 씬을 바꾸면 참가자도 같은 씬으로 따라오게 한다.
            serialized.FindProperty("NetworkConfig.EnableSceneManagement").boolValue = true;
            // 접속하자마자 시작 화면에 플레이어가 생기지 않도록, 스폰은 룸에서 직접 한다.
            serialized.FindProperty("NetworkConfig.AutoSpawnPlayerPrefabClientSide").boolValue = false;
            serialized.FindProperty("NetworkConfig.NetworkTransport").objectReferenceValue =
                manager.GetComponent<UnityTransport>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(manager);
        }
    }
}
