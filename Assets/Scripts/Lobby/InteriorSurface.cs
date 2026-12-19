using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverCleaning.Lobby
{
    /// <summary>
    /// 방 안에서 볼 때만 보이는 천장이나 벽. 이 오브젝트의 앞(+Z)이 방 안쪽을 향하게 두면,
    /// 카메라가 이 면보다 안쪽에 있을 때만 자식들(면과 거기 붙은 장식)을 그린다. 밖이나 위에서 보면 투명하다.
    /// 위에서 내려다보는 평소 화면은 가리지 않고, 소파에 앉아 낮게 볼 때만 방이 막혀 보인다.
    /// 카메라마다 따로 정하므로 씬 뷰에서도 같다. 층 숨기기가 쓰는 enabled와 겹치지 않게 forceRenderingOff를 쓴다.
    /// </summary>
    [ExecuteAlways]
    public sealed class InteriorSurface : MonoBehaviour
    {
        private readonly List<Renderer> _renderers = new List<Renderer>();

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            SetRenderingOff(false);
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            bool isInside = Vector3.Dot(camera.transform.position - transform.position, transform.forward) > 0f;
            SetRenderingOff(!isInside);
        }

        /// <summary>
        /// 그릴 때마다 렌더러를 새로 모은다. 붙은 글자가 다른 폰트 아틀라스에 있으면
        /// TMP가 실행 중에 SubMesh 렌더러를 만들어, 처음에 모은 목록으로는 숨겨지지 않는다.
        /// </summary>
        private void SetRenderingOff(bool isOff)
        {
            GetComponentsInChildren(true, _renderers);
            foreach (Renderer surfaceRenderer in _renderers)
                surfaceRenderer.forceRenderingOff = isOff;
        }
    }
}
