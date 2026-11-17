using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    // 加载器自动添加。即使调用方直接 Destroy 播放物体，也会释放它的运行时资源。
    internal sealed class SpineRemoteInstance : MonoBehaviour {
        internal SpineRemoteLoadResult result;

        private void OnDestroy() {
            result?.Dispose();
        }
    }
}
