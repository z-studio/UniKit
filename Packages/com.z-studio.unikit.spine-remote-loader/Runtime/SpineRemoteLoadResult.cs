using System;
using Spine.Unity;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>加载结果。调用 Dispose() 可停止播放并释放实例；重复调用是安全的。</summary>
    public sealed class SpineRemoteLoadResult : IDisposable {
        public bool success;
        public bool canceled;
        public string error;
        public string cacheKey;

        // 每个实例独有、需要随实例一起销毁的运行时资源。
        public SkeletonDataAsset skeletonDataAsset;
        public SpineAtlasAsset atlasAsset;
        public Material[] materials;
        public GameObject gameObject;
        public Component skeletonComponent;

        internal SpineRemoteCacheEntry entry;

        public bool IsReleased { get; private set; }

        public SkeletonGraphic SkeletonGraphic => skeletonComponent as SkeletonGraphic;
        public SkeletonAnimation SkeletonAnimation => skeletonComponent as SkeletonAnimation;

        /// <summary>销毁实例和它的材质等资源。共享下载缓存可继续供其他实例使用。</summary>
        public void Dispose() {
            if (IsReleased) {
                return;
            }

            IsReleased = true;
            Destroy(gameObject);
            Destroy(skeletonDataAsset);
            Destroy(atlasAsset);

            if (materials != null) {
                foreach (var material in materials) {
                    Destroy(material);
                }
            }

            entry?.Release();
            entry = null;
            gameObject = null;
            skeletonComponent = null;
            skeletonDataAsset = null;
            atlasAsset = null;
            materials = null;
        }

        private static void Destroy(UnityEngine.Object asset) {
            if (asset != null) {
                UnityEngine.Object.Destroy(asset);
            }
        }

        public static SpineRemoteLoadResult Fail(string error, string cacheKey = null) {
            return new SpineRemoteLoadResult {
                success = false,
                error = error,
                cacheKey = cacheKey
            };
        }

        public static SpineRemoteLoadResult Canceled(string cacheKey = null) {
            return new SpineRemoteLoadResult {
                success = false,
                canceled = true,
                error = "已取消",
                cacheKey = cacheKey
            };
        }
    }
}
