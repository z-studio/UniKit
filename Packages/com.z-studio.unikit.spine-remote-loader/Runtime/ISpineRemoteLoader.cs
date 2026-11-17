using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>
    /// Spine 远程加载器接口。所有方法仅应在主线程调用。
    /// </summary>
    public interface ISpineRemoteLoader {
        /// <summary>下载（或命中缓存）并创建一个播放实例。</summary>
        Awaitable<SpineRemoteLoadResult> LoadAndPlayAsync(SpineRemoteLoadOptions options);

        /// <summary>仅下载并写入缓存，不创建实例。预热始终保留缓存。</summary>
        Awaitable<bool> PrewarmAsync(SpineRemoteLoadOptions options);

        /// <summary>基于已缓存资源同步创建一个新实例（不触发网络）。缓存不存在时返回失败结果。</summary>
        SpineRemoteLoadResult CreateInstance(string cacheKey, SpineRemoteLoadOptions options);

        /// <summary>指定 cacheKey 是否已在内存缓存中。</summary>
        bool IsCached(string cacheKey);

        /// <summary>与 result.Dispose() 等效。销毁播放实例，重复调用安全。</summary>
        void Release(SpineRemoteLoadResult result);

        /// <summary>从缓存移除条目并释放其缓存引用；仍有实例引用时会延迟到引用归零后销毁共享资源。</summary>
        void ReleaseCache(string cacheKey);

        /// <summary>清空已完成的缓存，不影响正在播放的实例和进行中的下载。</summary>
        void ReleaseAll();
    }
}
