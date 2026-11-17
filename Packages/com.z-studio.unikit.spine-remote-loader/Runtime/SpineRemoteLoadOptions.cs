using System;
using System.Threading;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    public sealed class SpineRemoteLoadOptions {
        // 常用配置：通常只需要填写 url 和 parent。
        
        /// <summary>资源基础地址，或完整的 .skel / .json 地址。带扩展名时自动识别格式。</summary>
        public string url;

        /// <summary>实例挂载父节点</summary>
        public Transform parent;

        /// <summary>要播放的动画名。为空时播放第一个动画。</summary>
        public string animationName;

        /// <summary>是否循环播放</summary>
        public bool loop = true;

        /// <summary>默认自动判断：父节点位于 Canvas 下时使用 UI，否则使用场景模式。</summary>
        public SpineRenderMode renderMode = SpineRenderMode.Auto;

        /// <summary>骨骼数据格式，默认二进制 .skel</summary>
        public SpineSkeletonFormat format = SpineSkeletonFormat.Binary;

        // 高级配置：没有特殊需求时保持默认值。

        /// <summary>自定义 Spine Shader。留空使用包内默认材质，自动保留构建所需变体；自定义 Shader 需自行保留。</summary>
        public Shader spineShader;

        /// <summary>骨骼缩放。0 使用 Spine 原生默认值 0.01；UI 会再应用 Canvas 的像素比例。</summary>
        public float scale = 0f;

        /// <summary>预乘 Alpha 处理模式</summary>
        public SpinePmaMode pmaMode = SpinePmaMode.Auto;

        /// <summary>
        /// 自定义图片地址，按 atlas 页的顺序填写。某项留空时使用 atlas 原样声明的图片路径。
        /// 只改变下载地址，不改变 atlas 中的图片名称。通常无需设置。
        /// </summary>
        public string[] pageImageUrls;

        /// <summary>下载超时（秒）</summary>
        public int timeoutSeconds = 30;

        /// <summary>失败重试次数（不含首次）</summary>
        public int retryCount = 2;

        /// <summary>每次重试的间隔（真实时间秒数，不受游戏暂停影响）</summary>
        public float retryIntervalSeconds = 1f;

        /// <summary>是否使用内存缓存，避免重复下载和图片解码</summary>
        public bool useMemoryCache = true;

        /// <summary>下载进度回调（0~1），可选</summary>
        public IProgress<float> progress;

        /// <summary>取消令牌，可选</summary>
        public CancellationToken cancellationToken = default;

        // 保存本次调用的配置，避免调用方在下载期间修改 URL 或图片数组。
        // 只调整副本，不修改调用方传入的 options。
        internal SpineRemoteLoadOptions Snapshot() {
            var copy = (SpineRemoteLoadOptions)MemberwiseClone();
            copy.url = url?.Trim();
            copy.pageImageUrls = (string[])pageImageUrls?.Clone();

            if (!string.IsNullOrEmpty(copy.url)) {
                var suffixIndex = copy.url.IndexOfAny(new[] { '?', '#' });
                var path = suffixIndex < 0 ? copy.url : copy.url.Substring(0, suffixIndex);
                var suffix = suffixIndex < 0 ? string.Empty : copy.url.Substring(suffixIndex);

                if (path.EndsWith(".skel", StringComparison.OrdinalIgnoreCase)) {
                    copy.format = SpineSkeletonFormat.Binary;
                    copy.url = path.Substring(0, path.Length - 5) + suffix;
                } else if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
                    copy.format = SpineSkeletonFormat.Json;
                    copy.url = path.Substring(0, path.Length - 5) + suffix;
                }
            }

            if (copy.renderMode == SpineRenderMode.Auto) {
                copy.renderMode = copy.parent != null && copy.parent.GetComponentInParent<Canvas>(true) != null
                    ? SpineRenderMode.Graphic
                    : SpineRenderMode.Animation;
            }

            return copy;
        }
    }
}
