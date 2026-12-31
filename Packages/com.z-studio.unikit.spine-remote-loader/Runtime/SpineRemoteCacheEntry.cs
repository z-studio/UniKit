using UnityEngine;

namespace ZStudio.UniKit.Spine {
    /// <summary>
    /// 内存缓存条目：持有可在多个实例间共享的资源（骨骼/图集文本与纹理），并以引用计数管理生命周期。
    /// 缓存、下载任务、正在创建的调用、播放实例各持有一份引用，全部释放后销毁共享资源。
    /// 每个播放实例会基于这些共享资源各自构建 SkeletonDataAsset / SpineAtlasAsset / Material。
    /// 仅在主线程访问。
    /// </summary>
    public sealed class SpineRemoteCacheEntry {
        public readonly string CacheKey;
        public readonly TextAsset SkeletonData;
        public readonly TextAsset AtlasText;
        public readonly Texture2D[] Textures;
        public readonly bool PremultiplyAlpha;

        private bool m_Destroyed;

        // 仅供错误诊断使用，预热后创建实例也能追溯到原始文件。
        internal string sourceUrl;

        public int RefCount { get; private set; }

        public SpineRemoteCacheEntry(
            string cacheKey,
            TextAsset skeletonData,
            TextAsset atlasText,
            Texture2D[] textures,
            bool premultiplyAlpha
        ) {
            CacheKey = cacheKey;
            SkeletonData = skeletonData;
            AtlasText = atlasText;
            Textures = textures;
            PremultiplyAlpha = premultiplyAlpha;
        }

        internal void Retain() {
            RefCount++;
        }

        /// <summary>递减引用计数；归零时销毁共享资源并返回 true。</summary>
        internal bool Release() {
            if (RefCount > 0) {
                RefCount--;
            }

            if (RefCount == 0) {
                DestroyShared();
                return true;
            }

            return false;
        }

        internal void DestroyShared() {
            if (m_Destroyed) {
                return;
            }

            m_Destroyed = true;

            if (SkeletonData != null) {
                Object.Destroy(SkeletonData);
            }

            if (AtlasText != null) {
                Object.Destroy(AtlasText);
            }

            if (Textures != null) {
                foreach (var texture in Textures) {
                    if (texture != null) {
                        Object.Destroy(texture);
                    }
                }
            }
        }
    }
}
