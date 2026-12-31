using System.Collections.Generic;

namespace ZStudio.UniKit.Spine {
    /// <summary>
    /// 下载得到的原始 Spine 资源字节，渲染无关，可在内存缓存中复用。
    /// </summary>
    public sealed class SpineRemoteRawData {
        public string SkeletonExtension; // "skel" / "json"
        public byte[] SkeletonBytes;
        public string AtlasText;
        public List<SpineRemotePage> Pages = new();

        public sealed class SpineRemotePage {
            public readonly string Name; // 不含扩展名
            public readonly byte[] PngBytes;

            public SpineRemotePage(string name, byte[] pngBytes) {
                Name = name;
                PngBytes = pngBytes;
            }
        }

        public bool IsValid() {
            if (SkeletonBytes == null || SkeletonBytes.Length == 0) {
                return false;
            }

            if (string.IsNullOrEmpty(AtlasText)) {
                return false;
            }

            if (Pages == null || Pages.Count == 0) {
                return false;
            }

            foreach (var page in Pages) {
                if (page == null || string.IsNullOrEmpty(page.Name) || page.PngBytes == null || page.PngBytes.Length == 0) {
                    return false;
                }
            }

            return true;
        }
    }
}
