using System;
using Spine.Unity;
using UnityEngine;

namespace ZStudio.UniKit.Spine {
    /// <summary>加载结果。调用 Dispose() 可停止播放并释放实例；重复调用是安全的。</summary>
    public sealed class SpineRemoteLoadResult : IDisposable {
        public bool Success;
        public bool IsCanceled;
        public string Error;
        public string CacheKey;

        // 每个实例独有、需要随实例一起销毁的运行时资源。
        public SkeletonDataAsset SkeletonDataAsset;
        public SpineAtlasAsset AtlasAsset;
        public Material[] Materials;
        public GameObject GameObject;
        public Component SkeletonComponent;

        internal SpineRemoteCacheEntry entry;

        public bool IsReleased { get; private set; }

        public SkeletonGraphic SkeletonGraphic => SkeletonComponent as SkeletonGraphic;
        public SkeletonAnimation SkeletonAnimation => SkeletonComponent as SkeletonAnimation;

        /// <summary>销毁实例和它的材质等资源。共享下载缓存可继续供其他实例使用。</summary>
        public void Dispose() {
            if (IsReleased) {
                return;
            }

            IsReleased = true;
            Destroy(GameObject);
            Destroy(SkeletonDataAsset);
            Destroy(AtlasAsset);

            if (Materials != null) {
                foreach (var material in Materials) {
                    Destroy(material);
                }
            }

            entry?.Release();
            entry = null;
            GameObject = null;
            SkeletonComponent = null;
            SkeletonDataAsset = null;
            AtlasAsset = null;
            Materials = null;
        }

        private static void Destroy(UnityEngine.Object asset) {
            if (asset != null) {
                UnityEngine.Object.Destroy(asset);
            }
        }

        public static SpineRemoteLoadResult Fail(string error, string cacheKey = null) {
            return new SpineRemoteLoadResult {
                Success = false,
                Error = error,
                CacheKey = cacheKey
            };
        }

        public static SpineRemoteLoadResult Canceled(string cacheKey = null) {
            return new SpineRemoteLoadResult {
                Success = false,
                IsCanceled = true,
                Error = "已取消",
                CacheKey = cacheKey
            };
        }
    }
}
