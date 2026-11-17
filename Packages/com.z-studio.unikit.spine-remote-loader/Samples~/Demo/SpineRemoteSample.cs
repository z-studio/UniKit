using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader.Samples {
    /// <summary>完整示例：填写 URL，运行后加载并播放，销毁时释放实例和下载缓存。</summary>
    public sealed class SpineRemoteSample : MonoBehaviour {
        [SerializeField, InspectorName("资源 URL"), Tooltip("填写你自己的完整 .skel 或 .json 地址。")]
        private string m_Url;

        [SerializeField, InspectorName("动画名"), Tooltip("留空播放第一个动画，也可以填写资源中存在的动画名。")]
        private string m_AnimationName;

        private SpineRemoteLoader m_Loader;
        private SpineRemoteLoadResult m_Result;

        private async void Start() {
            m_Loader = SpineRemoteLoader.Shared;

            // 下载资源，创建在当前物体下面，并自动循环播放。
            // 当前物体销毁时，会取消尚未完成的加载。
            m_Result = await m_Loader.LoadAndPlayAsync(
                m_Url,
                transform,
                m_AnimationName,
                destroyCancellationToken
            );

            if (!m_Result.success && !m_Result.canceled) {
                Debug.LogError("Spine 加载失败：" + m_Result.error, this);
            }
        }

        private void OnDestroy() {
            if (m_Result == null) {
                return;
            }

            // 停止播放，销毁动画物体及其材质等实例资源。
            m_Result.Dispose();

            // 同时清理这一组下载缓存。
            m_Loader.ReleaseCache(m_Result.cacheKey);
        }
    }
}
