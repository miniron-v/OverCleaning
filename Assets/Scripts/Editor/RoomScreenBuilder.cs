using OverCleaning.Network;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 대기방 UI를 현재 열린 씬에 오브젝트로 생성한다.
    /// </summary>
    public static class RoomScreenBuilder
    {
        private const float PanelMargin = 40f;
        private const float PanelScale = 0.7f;

        [MenuItem("OverCleaning/Build Room Screen UI")]
        public static void Build()
        {
            if (!UIBuilder.TryRemoveExistingUI())
                return;

            // 시작 화면과 달리 룸은 씬에 미리 둘 것이 없어 진입점까지 여기서 만든다.
            RoomScreen roomScreen = Object.FindFirstObjectByType<RoomScreen>();
            if (roomScreen == null)
                roomScreen = new GameObject("RoomScreen", typeof(RoomScreen)).GetComponent<RoomScreen>();

            Canvas canvas = UIBuilder.CreateCanvas();
            RectTransform panel = UIBuilder.CreatePanel(canvas.transform, "RoomPanel", 760f,
                UIBuilder.PanelBackground);
            PlaceTopLeft(panel);

            // 코드와 복사 버튼을 한 줄에 나란히 둔다.
            RectTransform codeRow = UIBuilder.CreateRow(panel, "RoomCodeRow", 72f);
            TMP_Text roomCode = UIBuilder.CreateLabel(codeRow, "RoomCode", "방 코드: ------", 52f, 72f);
            Button copyButton = UIBuilder.CreateButton(codeRow, "CopyCodeButton", "복사");
            // 라벨이 남는 폭을 모두 쓰고, 버튼은 제 크기만 차지하게 한다.
            roomCode.GetComponent<LayoutElement>().flexibleWidth = 1f;
            LayoutElement copyLayout = copyButton.GetComponent<LayoutElement>();
            copyLayout.flexibleWidth = 0f;
            copyLayout.preferredWidth = 140f;

            TMP_Text playerList = UIBuilder.CreateLabel(panel, "PlayerList", "참가자를 불러오는 중...", 32f, 220f);
            playerList.alignment = TextAlignmentOptions.TopLeft;

            Button leaveButton = UIBuilder.CreateButton(panel, "LeaveButton", "나가기");

            // 룸 패널보다 나중에 만들어야 모달들이 그 위에 그려진다.
            StageSelectBuilder.Build(canvas);
            CharacterSelectBuilder.Build(canvas);
            ElevatorPanelBuilder.Build(canvas);
            // 졸아서 검어지는 화면은 모든 UI를 덮는다.
            DozeOverlayBuilder.Build(canvas);

            UIBuilder.CreateEventSystem();
            SpawnerBuilder.CreateIfMissing();
            AssignReferences(roomScreen, panel.gameObject, roomCode, copyButton, playerList, leaveButton);

            Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Build Room Screen UI");
            EditorSceneManager.MarkSceneDirty(roomScreen.gameObject.scene);
            Selection.activeGameObject = canvas.gameObject;
            Debug.Log("룸 UI를 생성했습니다. 씬을 저장하세요.");
        }

        /// <summary>대기방에서는 마을을 가리지 않도록 왼쪽 위에 작게 둔다.</summary>
        private static void PlaceTopLeft(RectTransform panel)
        {
            panel.anchorMin = new Vector2(0f, 1f);
            panel.anchorMax = new Vector2(0f, 1f);
            panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(PanelMargin, -PanelMargin);
            panel.localScale = Vector3.one * PanelScale;
        }

        private static void AssignReferences(RoomScreen roomScreen, GameObject panel, TMP_Text roomCode,
            Button copyButton, TMP_Text playerList, Button leaveButton)
        {
            SerializedObject serialized = new SerializedObject(roomScreen);
            serialized.FindProperty("_panel").objectReferenceValue = panel;
            serialized.FindProperty("_roomCodeText").objectReferenceValue = roomCode;
            serialized.FindProperty("_copyCodeButton").objectReferenceValue = copyButton;
            serialized.FindProperty("_playerListText").objectReferenceValue = playerList;
            serialized.FindProperty("_leaveButton").objectReferenceValue = leaveButton;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
