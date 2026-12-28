using OverCleaning.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 소파에서 졸 때 화면을 어둡게 덮는 가장자리 그림을 룸 Canvas 맨 위에 만든다.
    /// </summary>
    internal static class DozeOverlayBuilder
    {
        private const string VignetteSpritePath = "Assets/Textures/UI/Vignette.png";

        [MenuItem("OverCleaning/Build Doze Overlay UI")]
        public static void Rebuild()
        {
            StageSelectPanel stageSelect = Object.FindAnyObjectByType<StageSelectPanel>(FindObjectsInactive.Include);
            if (stageSelect == null)
            {
                Debug.LogWarning("룸 UI를 찾지 못했습니다. 먼저 OverCleaning/Build Room Screen UI를 실행하세요.");
                return;
            }

            DozeOverlay existing = Object.FindAnyObjectByType<DozeOverlay>(FindObjectsInactive.Include);
            if (existing != null)
                Undo.DestroyObjectImmediate(existing.gameObject);

            Build(stageSelect.GetComponentInParent<Canvas>());
            EditorSceneManager.MarkSceneDirty(stageSelect.gameObject.scene);
            Debug.Log("졸음 화면을 만들었습니다. 씬을 저장하세요.");
        }

        internal static void Build(Canvas canvas)
        {
            GameObject overlayObject = new GameObject("DozeOverlay", typeof(RectTransform), typeof(DozeOverlay));
            overlayObject.transform.SetParent(canvas.transform, false);
            UIBuilder.Stretch(overlayObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);

            GameObject layer = new GameObject("Vignette", typeof(RectTransform), typeof(Image));
            layer.transform.SetParent(overlayObject.transform, false);
            RectTransform rectangle = layer.GetComponent<RectTransform>();
            UIBuilder.Stretch(rectangle, Vector2.zero, Vector2.zero);
            // 중앙의 투명 영역을 넓히고 짙은 가장자리는 화면 밖으로 보낸다.
            rectangle.localScale = new Vector3(1.25f, 1.25f, 1f);
            Image vignette = layer.GetComponent<Image>();
            vignette.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(VignetteSpritePath);
            vignette.color = new Color(0f, 0f, 0f, 0f);
            vignette.raycastTarget = false;
            vignette.enabled = false;

            SerializedObject serialized = new SerializedObject(overlayObject.GetComponent<DozeOverlay>());
            serialized.FindProperty("_vignette").objectReferenceValue = vignette;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Undo.RegisterCreatedObjectUndo(overlayObject, "Build Doze Overlay UI");
        }
    }
}
