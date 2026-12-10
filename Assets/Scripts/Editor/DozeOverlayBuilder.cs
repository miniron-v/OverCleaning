using OverCleaning.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 소파에서 졸 때 화면을 어둡게 덮는 가장자리 그림과 검은 판을 룸 Canvas 맨 위에 만든다.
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

            Image vignette = CreateLayer(overlayObject.transform, "Vignette");
            vignette.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(VignetteSpritePath);
            Image blackout = CreateLayer(overlayObject.transform, "Blackout");

            SerializedObject serialized = new SerializedObject(overlayObject.GetComponent<DozeOverlay>());
            serialized.FindProperty("_vignette").objectReferenceValue = vignette;
            serialized.FindProperty("_blackout").objectReferenceValue = blackout;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Undo.RegisterCreatedObjectUndo(overlayObject, "Build Doze Overlay UI");
        }

        /// <summary>화면을 다 덮는 검은 그림. 처음엔 투명하고 클릭을 막지 않는다.</summary>
        private static Image CreateLayer(Transform parent, string name)
        {
            GameObject layerObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            layerObject.transform.SetParent(parent, false);
            UIBuilder.Stretch(layerObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
            Image image = layerObject.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }
    }
}
