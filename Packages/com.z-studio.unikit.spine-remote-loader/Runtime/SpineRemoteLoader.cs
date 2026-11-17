using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>
    /// 入口：下载资源 → 复用内存缓存 → 创建并播放。
    /// 简单用法用 Shared；需要独立缓存或下载器时再 new。所有方法在 Unity 主线程调用。
    /// </summary>
    public sealed class SpineRemoteLoader : ISpineRemoteLoader {
        private static SpineRemoteLoader s_Shared;

        public static SpineRemoteLoader Shared {
            get => s_Shared ??= new SpineRemoteLoader();
            set => s_Shared = value;
        }

        private readonly SpineRemoteCache m_Cache = new();
        private readonly Dictionary<string, PendingDownload> m_Downloads = new();
        private ISpineDownloader m_Downloader;
        private SpineRemoteFetcher m_Fetcher;

        public SpineRemoteLoader() : this(null) {
        }

        public SpineRemoteLoader(ISpineDownloader downloader) {
            Downloader = downloader;
        }

        /// <summary>高级用法：替换下载器。设为 null 恢复 UnityWebRequest。</summary>
        public ISpineDownloader Downloader {
            get => m_Downloader;
            set {
                m_Downloader = value ?? new UnityWebRequestSpineDownloader();
                m_Fetcher = new SpineRemoteFetcher(m_Downloader);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedOnEnterPlayMode() {
            s_Shared?.ReleaseAll();
            s_Shared = null;
        }

        /// <summary>最简入口：传地址和父节点即可。动画名留空时播放第一个动画。</summary>
        public Awaitable<SpineRemoteLoadResult> LoadAndPlayAsync(string url,
            Transform parent,
            string animationName = null,
            CancellationToken cancellationToken = default) {
            return LoadAndPlayAsync(new SpineRemoteLoadOptions {
                url = url, parent = parent, animationName = animationName, cancellationToken = cancellationToken
            });
        }

        public async Awaitable<SpineRemoteLoadResult> LoadAndPlayAsync(SpineRemoteLoadOptions options) {
            options = options?.Snapshot();
            var error = Validate(options, requireParent: true);

            if (error != null) {
                return SpineRemoteLoadResult.Fail(error);
            }

            var cacheKey = GetCacheKey(options);
            SpineRemoteCacheEntry entry = null;

            try {
                // 本次调用也持有一份引用，确保下载完成到创建实例之间，资源不会被清理。
                entry = await GetEntryAsync(options, cacheKey);
                options.cancellationToken.ThrowIfCancellationRequested();

                // 下载期间父节点可能已被销毁。
                if (options.parent == null) {
                    return SpineRemoteLoadResult.Fail("父节点已被销毁，无法创建 Spine。", cacheKey);
                }

                return SpineAssetFactory.CreateInstance(entry, options, cacheKey);
            } catch (OperationCanceledException) {
                return SpineRemoteLoadResult.Canceled(cacheKey);
            } catch (Exception e) {
                return SpineRemoteLoadResult.Fail(e.Message, cacheKey);
            } finally {
                entry?.Release();
            }
        }

        public async Awaitable<bool> PrewarmAsync(SpineRemoteLoadOptions options) {
            options = options?.Snapshot();
            var error = Validate(options, requireParent: false);

            if (error != null) {
                SpineRemoteLog.Error(error);
                return false;
            }

            // 预热的目的就是保留缓存，即使原配置关闭了缓存也应写入。
            options.useMemoryCache = true;
            SpineRemoteCacheEntry entry = null;

            try {
                entry = await GetEntryAsync(options, GetCacheKey(options));
                return true;
            } catch (OperationCanceledException) {
                return false;
            } catch (Exception e) {
                SpineRemoteLog.Error($"预热失败：{e.Message}");
                return false;
            } finally {
                entry?.Release();
            }
        }

        public SpineRemoteLoadResult CreateInstance(string cacheKey, SpineRemoteLoadOptions options) {
            options = options?.Snapshot();
            var error = Validate(options, requireParent: true, requireUrl: false);

            if (error != null) {
                return SpineRemoteLoadResult.Fail(error, cacheKey);
            }

            if (options.cancellationToken.IsCancellationRequested) {
                return SpineRemoteLoadResult.Canceled(cacheKey);
            }

            if (!m_Cache.TryGet(cacheKey, out var entry)) {
                return SpineRemoteLoadResult.Fail("缓存不存在，请先加载或预热该资源。", cacheKey);
            }

            return SpineAssetFactory.CreateInstance(entry, options, cacheKey);
        }

        /// <summary>取得缓存键。可用于预热后创建实例、查询或清理指定缓存。</summary>
        public static string GetCacheKey(SpineRemoteLoadOptions options) {
            options = options?.Snapshot();

            if (options == null || string.IsNullOrWhiteSpace(options.url)) {
                throw new ArgumentException("请填写 Spine 资源地址。", nameof(options));
            }

            // 用长度前缀区分字段，避免 URL 中的逗号或竖线造成键冲突。
            var key = new StringBuilder();
            AppendKeyPart(key, options.url);
            key.Append((int)options.format).Append('|').Append((int)options.pmaMode).Append('|');

            if (options.pageImageUrls != null) {
                foreach (var url in options.pageImageUrls) {
                    AppendKeyPart(key, url?.Trim());
                }
            }

            return key.ToString();
        }

        public bool IsCached(string cacheKey) => m_Cache.Contains(cacheKey);

        /// <summary>与 result.Dispose() 等效；重复释放安全。</summary>
        public void Release(SpineRemoteLoadResult result) => result?.Dispose();

        public void ReleaseCache(string cacheKey) => m_Cache.Remove(cacheKey);

        /// <summary>清空已完成的缓存；现有播放实例和进行中的下载不受影响。</summary>
        public void ReleaseAll() => m_Cache.Clear();

        private async Awaitable<SpineRemoteCacheEntry> GetEntryAsync(SpineRemoteLoadOptions options, string cacheKey) {
            var token = options.cancellationToken;
            token.ThrowIfCancellationRequested();

            if (options.useMemoryCache && m_Cache.TryGet(cacheKey, out var cached)) {
                cached.Retain();

                try {
                    options.progress?.Report(1f);
                    token.ThrowIfCancellationRequested();
                    return cached;
                } catch {
                    cached.Release();
                    throw;
                }
            }

            if (!m_Downloads.TryGetValue(cacheKey, out var download)) {
                download = new PendingDownload { users = 1 };
                m_Downloads.Add(cacheKey, download);
                download.task = DownloadEntryAsync(download, options, cacheKey);
                // 所有调用者都取消后，下载器仍可能报告异常。此处只观察异常，不接触 Unity 对象。
                _ = download.task.ContinueWith(task => { _ = task.Exception; },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            } else {
                download.users++;
            }

            try {
                // Task 可以供多个调用等待；Unity 的 Awaitable 不能重复 await。
                // 每个调用只取消自己的等待，最后一个等待者离开时才取消实际下载。
                var lastProgress = -1f;

                while (!download.task.IsCompleted) {
                    token.ThrowIfCancellationRequested();

                    if (download.progress != lastProgress) {
                        lastProgress = download.progress;
                        options.progress?.Report(lastProgress);
                    }

                    await Awaitable.NextFrameAsync(token);
                }

                var entry = await download.task;
                token.ThrowIfCancellationRequested();
                options.progress?.Report(1f);
                token.ThrowIfCancellationRequested();

                if (options.useMemoryCache) {
                    m_Cache.Add(entry);
                }

                entry.Retain();
                return entry;
            } finally {
                download.users--;

                if (download.users == 0) {
                    m_Downloads.Remove(cacheKey);

                    if (download.finished) {
                        download.Dispose();
                    } else {
                        download.cancellation.Cancel();
                    }
                }
            }
        }

        private async Task<SpineRemoteCacheEntry> DownloadEntryAsync(PendingDownload download,
            SpineRemoteLoadOptions options,
            string cacheKey) {
            try {
                var downloadOptions = options.Snapshot();
                downloadOptions.cancellationToken = download.cancellation.Token;
                downloadOptions.progress = download;
                var raw = await m_Fetcher.FetchAsync(downloadOptions);
                downloadOptions.cancellationToken.ThrowIfCancellationRequested();
                download.entry = SpineAssetFactory.BuildEntry(raw, downloadOptions, cacheKey);
                
                // 下载任务持有一份引用，等所有等待者取走结果后再释放。
                download.entry.Retain();
                return download.entry;
            } finally {
                download.finished = true;

                if (download.users == 0) {
                    download.Dispose();
                }
            }
        }

        private static void AppendKeyPart(StringBuilder key, string value) {
            value ??= string.Empty;
            key.Append(value.Length).Append(':').Append(value).Append('|');
        }

        private static string Validate(SpineRemoteLoadOptions options, bool requireParent, bool requireUrl = true) {
            if (options == null) {
                return "加载配置不能为空。通常只需要设置 url 和 parent。";
            }

            if (requireUrl && string.IsNullOrWhiteSpace(options.url)) {
                return "请填写 Spine 资源地址，例如 https://example.com/spine/hero.skel。";
            }

            if (requireUrl) {
                var path = SpineRemoteFetcher.WithoutUrlSuffix(options.url);

                if (path.EndsWith("/") || path.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase)
                                       || path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) {
                    return "请填写骨骼文件地址（.skel / .json）或不含扩展名的基础地址，不能填写目录、atlas 或 png 地址。";
                }
            }

            if (requireParent && options.parent == null) {
                return "请指定父节点 parent。组件方式可直接使用挂载它的物体。";
            }

            if (requireParent && options.renderMode == SpineRenderMode.Graphic
                              && options.parent.GetComponentInParent<Canvas>(true) == null) {
                return "UI 模式需要放在 Canvas 下。请调整父节点，或将渲染模式设为自动/场景。";
            }

            if (options.timeoutSeconds <= 0 || options.retryCount < 0 || options.retryIntervalSeconds < 0f
                || float.IsNaN(options.retryIntervalSeconds) || float.IsInfinity(options.retryIntervalSeconds)) {
                return "超时秒数必须大于 0，重试次数和重试间隔不能小于 0。";
            }

            if (options.scale < 0f || float.IsNaN(options.scale) || float.IsInfinity(options.scale)) {
                return "骨骼缩放必须是有限的非负数；填 0 使用 Spine 默认值 0.01。";
            }

            return null;
        }

        // 只负责一次共享下载的状态。调用者不需要接触引用计数或下载任务。
        private sealed class PendingDownload : IProgress<float>, IDisposable {
            public readonly CancellationTokenSource cancellation = new();
            public Task<SpineRemoteCacheEntry> task;
            public SpineRemoteCacheEntry entry;
            public int users;
            public float progress;
            public bool finished;

            public void Report(float value) => progress = value;

            public void Dispose() {
                entry?.Release();
                cancellation.Dispose();
            }
        }
    }
}