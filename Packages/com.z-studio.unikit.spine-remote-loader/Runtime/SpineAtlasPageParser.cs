using System;
using System.Collections.Generic;
using System.IO;
using Spine;
using Spine.Unity;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>使用 Spine 自己的 atlas 解析器读取页名，避免把带 .png 的区域名当成图片页。</summary>
    public static class SpineAtlasPageParser {
        /// <summary>返回不含扩展名的页名，保持原来的公开接口。</summary>
        public static List<string> GetPageNames(string atlasText) {
            var names = GetPageFileNames(atlasText);

            for (var i = 0; i < names.Count; i++) {
                names[i] = names[i].Substring(0, names[i].Length - 4);
            }

            return names;
        }

        // 下载时保留完整文件名，包括目录和扩展名的大小写。
        internal static List<string> GetPageFileNames(string atlasText) {
            var atlas = ReadAtlas(atlasText);
            var names = new List<string>();

            foreach (var page in atlas.Pages) {
                if (!page.name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) {
                    throw new FormatException($"图集页“{page.name}”不是 PNG，本库只支持 PNG 图集页。");
                }

                names.Add(page.name);
            }

            return names;
        }

        /// <summary>探测 atlas 是否声明了预乘 Alpha（pma: true）。</summary>
        public static bool DetectPremultiplyAlpha(string atlasText) {
            var atlas = ReadAtlas(atlasText);

            foreach (var page in atlas.Pages) {
                if (page.pma) {
                    return true;
                }
            }

            return false;
        }

        private static Atlas ReadAtlas(string text) {
            using var reader = new StringReader((text ?? string.Empty).TrimStart('\uFEFF'));
            
            // 这里只读元数据，无需创建或加载任何 Unity 纹理。
            return new Atlas(reader, string.Empty, new NoOpTextureLoader());
        }
    }
}