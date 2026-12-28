using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 카메라가 물체(화분, 기둥, 소파 등) 안에 들어가면 그 물체를 통째로 숨긴다.
    /// 그대로 두면 카메라에 가까운 부분만 잘려 물체가 깨진 듯 보인다.
    /// 바로 아래 자식 하나를 물체 하나로 본다. 물체들을 묶은 부모에 붙인다.
    /// InteriorSurface처럼 카메라마다 따로 정하고, 층 숨기기가 쓰는 enabled와 겹치지 않게 forceRenderingOff를 쓴다.
    /// </summary>
    [ExecuteAlways]
    public sealed class CameraOverlapHider : MonoBehaviour
    {
        private readonly List<Renderer[]> _objects = new List<Renderer[]>();

        private void OnEnable()
        {
            _objects.Clear();
            foreach (Transform child in transform)
                _objects.Add(child.GetComponentsInChildren<Renderer>(true));
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            foreach (Renderer[] renderers in _objects)
                SetRenderingOff(renderers, false);
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            Bounds clipped = GetClippedBounds(camera);
            foreach (Renderer[] renderers in _objects)
                SetRenderingOff(renderers, Overlaps(renderers, clipped));
        }

        /// <summary>카메라와 가까운 클립면 사이의 공간. 여기 걸친 면은 잘려서 그려지지 않는다.</summary>
        private static Bounds GetClippedBounds(Camera camera)
        {
            var bounds = new Bounds(camera.transform.position, Vector3.zero);
            for (int corner = 0; corner < 4; corner++)
                bounds.Encapsulate(camera.ViewportToWorldPoint(new Vector3(corner & 1, corner >> 1, camera.nearClipPlane)));
            return bounds;
        }

        private static bool Overlaps(Renderer[] renderers, Bounds bounds)
        {
            foreach (Renderer objectRenderer in renderers)
            {
                if (objectRenderer != null && objectRenderer.bounds.Intersects(bounds))
                    return true;
            }
            return false;
        }

        private static void SetRenderingOff(Renderer[] renderers, bool isOff)
        {
            foreach (Renderer objectRenderer in renderers)
            {
                if (objectRenderer != null)
                    objectRenderer.forceRenderingOff = isOff;
            }
        }
    }
}
