using System;
using UnityEngine;

namespace ZStudio.UniKit.AutoNineSlicer.Editor {
    public readonly struct SliceOptions {
        public static SliceOptions Default => new(2, 1, 2);

        public readonly int Tolerance;
        public readonly int Margin;
        public readonly int CenterSize;

        public SliceOptions(int tolerance, int margin, int centerSize) {
            Tolerance = Mathf.Clamp(tolerance, 0, 20);
            Margin = Mathf.Clamp(margin, 0, 10);
            CenterSize = Mathf.Clamp(centerSize, 1, 5);
        }
    }

    public static class Slicer {
        /// <summary>
        /// 从可读纹理生成九宫贴图和左、下、右、上边距。无可压缩区时 Texture 为 null。
        /// 调用方负责释放返回的新纹理。此方法只处理内存中的像素。
        /// </summary>
        public static (Texture2D Texture, Vector4 Border) Slice(Texture2D source, SliceOptions options) {
            if (source == null) {
                throw new ArgumentNullException(nameof(source));
            }

            if (!source.isReadable) {
                throw new ArgumentException("请传入可读取像素的纹理副本。", nameof(source));
            }

            var pixels = source.GetPixels32();

            if (options.CenterSize == 0) {
                options = SliceOptions.Default;
            }

            if (!NineSliceLayout.TryFind(pixels, source.width, source.height, options, out var layout, out _)) {
                return (null, Vector4.zero);
            }

            return (layout.CreateTexture(pixels, !source.isDataSRGB), layout.Border);
        }
    }
}
