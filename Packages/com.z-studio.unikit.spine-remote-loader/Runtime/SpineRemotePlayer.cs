using System;
using System.Threading;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>
    /// 新手入口：挂到物体上，填写 URL，运行即可。重复播放会替换旧实例，销毁组件会自动停止。
    /// Canvas 下自动使用 UI 模式，其他位置自动使用场景模式。
    /// </summary>
    [AddComponentMenu("Spine/远程动画播放器 (Spine Remote Player)")]
    [DisallowMultipleComponent]
    public sealed class SpineRemotePlayer : MonoBehaviour {
        [Header("① 资源地址（必填）")]
        [SerializeField, InspectorName("资源 URL")]
        [Tooltip("填写基础地址或完整 .skel / .json 地址，例如 https://example.com/spine/hero.skel。atlas 和图片需放在同一目录。")]
        private string m_Url;

        [Header("② 播放设置（可保持默认）")]
        [SerializeField, InspectorName("动画名")]
        [Tooltip("留空播放第一个动画；没有动画时显示初始姿势。")]
        private string m_AnimationName;

        [SerializeField, InspectorName("循环播放")]
        private bool m_Loop = true;

        [SerializeField, InspectorName("自动播放")]
        [Tooltip("进入运行模式后自动加载并播放。也可关闭后调用 Play()，或绑定到 UI 按钮。")]
        private bool m_PlayOnAwake = true;

        [SerializeField, InspectorName("父节点（可选）")]
        [Tooltip("留空使用当前物体；UI 动画请放在 Canvas 下。")]
        private Transform m_Parent;

        [SerializeField, InspectorName("渲染模式")]
        private SpineRenderMode m_RenderMode = SpineRenderMode.Auto;

        [Header("③ 高级设置（通常不用改）")]
        [SerializeField, InspectorName("骨骼格式")]
        [Tooltip("URL 带 .skel / .json 时自动识别；不带扩展名时才使用这里的选项。")]
        private SpineSkeletonFormat m_Format = SpineSkeletonFormat.Binary;

        [SerializeField, InspectorName("骨骼缩放"), Min(0f)]
        [Tooltip("0 = Spine 默认缩放 0.01。UI 会再应用 Canvas 的像素比例；填正数可指定骨骼缩放。")]
        private float m_Scale;

        [SerializeField, InspectorName("内存缓存")]
        [Tooltip("相同资源再次播放时免下载。停止播放后仍保留缓存，需要时可调用 ReleaseCache()。")]
        private bool m_UseMemoryCache = true;

        [SerializeField, InspectorName("图片 URL（可选）")]
        [Tooltip("图片地址与 atlas 声明不一致时，按 atlas 页的顺序填写。通常留空即可。")]
        private string[] m_PageImageUrls;

        [SerializeField, InspectorName("自定义 Shader（可选）")]
        [Tooltip("留空使用包内默认材质，构建会自动保留所需 Shader 变体；自定义 Shader 需自行保留。")]
        private Shader m_SpineShader;

        [SerializeField, InspectorName("透明度模式")]
        private SpinePmaMode m_PmaMode = SpinePmaMode.Auto;

        private CancellationTokenSource m_PlayCancellation;
        private SpineRemoteLoader m_CurrentLoader;
        private string m_LastCacheKey;

        public SpineRemoteLoadResult LastResult { get; private set; }
        public bool IsLoading => m_PlayCancellation != null;
        public bool IsPlaying => LastResult is { success: true, IsReleased: false };

        /// <summary>代码中切换资源后调用 Play() 即可。</summary>
        public string Url {
            get => m_Url;
            set => m_Url = value;
        }

        private void Start() {
            if (m_PlayOnAwake) {
                Play();
            }
        }

        /// <summary>可直接绑定 Unity UI Button 的 OnClick。</summary>
        [ContextMenu("播放 / 重新加载（运行时）")]
        public async void Play() {
            await PlayAsync();
        }

        public async Awaitable<SpineRemoteLoadResult> PlayAsync(IProgress<float> progress = null) {
            if (!Application.isPlaying || this == null) {
                return SpineRemoteLoadResult.Fail("请在 Unity 运行模式下播放远程动画。");
            }

            Stop();
            var loader = SpineRemoteLoader.Shared;
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            m_PlayCancellation = cancellation;

            try {
                var result = await loader.LoadAndPlayAsync(new SpineRemoteLoadOptions {
                    url = m_Url,
                    parent = m_Parent != null ? m_Parent : transform,
                    animationName = m_AnimationName,
                    loop = m_Loop,
                    renderMode = m_RenderMode,
                    format = m_Format,
                    scale = m_Scale,
                    spineShader = m_SpineShader,
                    pmaMode = m_PmaMode,
                    useMemoryCache = m_UseMemoryCache,
                    pageImageUrls = m_PageImageUrls,
                    progress = progress,
                    cancellationToken = cancellation.Token
                });

                // 旧请求比新请求更晚返回时，直接释放，不能覆盖当前实例。
                if (cancellation.IsCancellationRequested || m_PlayCancellation != cancellation || this == null) {
                    result.Dispose();
                    return SpineRemoteLoadResult.Canceled(result.cacheKey);
                }

                LastResult = result;

                if (!string.IsNullOrEmpty(result.cacheKey)) {
                    m_CurrentLoader = loader;
                    m_LastCacheKey = result.cacheKey;
                }

                if (!result.success && !result.canceled) {
                    Debug.LogError($"[SpineRemotePlayer] {result.error}", this);
                }

                return result;
            } finally {
                if (m_PlayCancellation == cancellation) {
                    m_PlayCancellation = null;
                }

                cancellation.Dispose();
            }
        }

        /// <summary>取消加载并销毁当前动画；保留内存缓存，方便下次播放。</summary>
        [ContextMenu("停止播放（运行时）")]
        public void Stop() {
            var cancellation = m_PlayCancellation;
            m_PlayCancellation = null;
            cancellation?.Cancel();
            LastResult?.Dispose();
            LastResult = null;
        }

        /// <summary>清理上次播放的资源缓存，不影响仍在使用它的播放实例。</summary>
        public void ReleaseCache() {
            m_CurrentLoader?.ReleaseCache(m_LastCacheKey);
        }

        private void OnDestroy() {
            Stop();
        }
    }
}