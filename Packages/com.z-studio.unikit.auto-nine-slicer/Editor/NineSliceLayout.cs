using System;
using UnityEngine;

namespace ZStudio.UniKit.AutoNineSlicer.Editor {
    /// <summary>中心区使用原图左下角坐标，包含最小边界，不包含最大边界。</summary>
    internal readonly struct NineSliceLayout {
        public readonly Vector2Int SourceSize;
        public readonly RectInt Center;
        private readonly Vector2Int m_RetainedSize;

        public Vector4 Border => new(Center.xMin, Center.yMin, SourceSize.x - Center.xMax, SourceSize.y - Center.yMax);
        public int OutputWidth => SourceSize.x - Center.width + m_RetainedSize.x;
        public int OutputHeight => SourceSize.y - Center.height + m_RetainedSize.y;
        public bool SlicesHorizontally => m_RetainedSize.x < SourceSize.x;
        public bool SlicesVertically => m_RetainedSize.y < SourceSize.y;

        private NineSliceLayout(int width, int height, RectInt center, Vector2Int retainedSize) {
            SourceSize = new Vector2Int(width, height);
            Center = center;
            m_RetainedSize = retainedSize;
        }

        public static bool TryFind(Color32[] pixels, int width, int height, SliceOptions options,
            out NineSliceLayout layout, out string reason, bool useSourceAlpha = true) {
            layout = default;
            var columns = FindBand(pixels, width, height, 1, width, options, useSourceAlpha);
            var rows = FindBand(pixels, height, width, width, 1, options, useSourceAlpha);
            var hasColumns = columns.length > 0;
            var hasRows = rows.length > 0;

            if (!hasColumns && !hasRows) {
                reason = "两个方向都没有足够长的稳定区。可尝试减小边缘缓冲或保留中心。";
                return false;
            }

            // 没有稳定区的方向取完整跨度，两端边距为零，裁剪时逐像素保留。
            var center = new RectInt(columns.start, rows.start,
                hasColumns ? columns.length : width, hasRows ? rows.length : height);
            var retained = new Vector2Int(hasColumns ? options.CenterSize : width, hasRows ? options.CenterSize : height);
            layout = new NineSliceLayout(width, height, center, retained);

            if (layout.Border == Vector4.zero || (width == layout.OutputWidth && height == layout.OutputHeight)) {
                reason = "没有可保留的九宫边框，或中心已是目标大小。";
                return false;
            }

            reason = null;
            return true;
        }

        // lineStep 跨到下一行或列，pixelStep 移到同一行或列的下一个像素。
        private static RangeInt FindBand(Color32[] pixels, int count, int lineLength, int lineStep, int pixelStep,
            SliceOptions options, bool useSourceAlpha) {
            var best = new RangeInt();
            var bestScore = 0.0;
            var start = 0;
            long totalChange = 0;

            bool Match(int a, int b, out long change) => LinesMatch(pixels, a * lineStep, b * lineStep, pixelStep,
                lineLength, options.Tolerance, useSourceAlpha, out change);

            // 多走到 count 一次，让最后一段也参与比较。
            for (var end = 1; end <= count; end++) {
                // 与段首复核，避免把逐步变化的长渐变当成一片纯色。
                if (end < count && Match(end, end - 1, out var change) &&
                    (options.Tolerance == 0 || end == start + 1 || Match(end, start, out _))) {
                    totalChange += change;
                    continue;
                }

                var length = end - start;
                var usableLength = length - 2 * options.Margin;

                if (length >= 2 && usableLength >= options.CenterSize &&
                    (!useSourceAlpha || HasVisiblePixel(pixels, ((start + end - 1) / 2) * lineStep, pixelStep, lineLength))) {
                    // 长度主导评分。变化小、离图心近的候选优先，避免选中外侧阴影。
                    var edgeDistance = Math.Abs((start + end) / (double)count - 1);
                    var roughness = totalChange / ((double)(length - 1) * lineLength * Math.Max(1, options.Tolerance));
                    var score = (usableLength - options.CenterSize + 1) * (1 - 0.15 * edgeDistance - 0.15 * roughness);

                    if (score > bestScore) {
                        bestScore = score;
                        best = new RangeInt(start + options.Margin, usableLength);
                    }
                }

                start = end;
                totalChange = 0;
            }

            return best;
        }

        private static bool HasVisiblePixel(Color32[] pixels, int offset, int step, int length) {
            for (var i = 0; i < length; i++, offset += step) {
                if (pixels[offset].a != 0) {
                    return true;
                }
            }

            return false;
        }

        private static bool LinesMatch(Color32[] pixels, int first, int second, int step, int length,
            int tolerance, bool useSourceAlpha, out long change) {
            change = 0;

            for (var i = 0; i < length; i++, first += step, second += step) {
                var a = pixels[first];
                var b = pixels[second];

                // 全透明像素可能带有任意 RGB。仅在比较时归零，原像素仍供裁剪。
                if (useSourceAlpha && a.a == 0) {
                    a = default;
                }

                if (useSourceAlpha && b.a == 0) {
                    b = default;
                }

                var difference = Math.Max(Math.Max(Math.Abs(a.r - b.r), Math.Abs(a.g - b.g)),
                    Math.Max(Math.Abs(a.b - b.b), Math.Abs(a.a - b.a)));

                if (difference > tolerance) {
                    return false;
                }

                change += difference;
            }

            return true;
        }

        public Color32[] Crop(Color32[] source) {
            var width = OutputWidth;
            var height = OutputHeight;
            var result = new Color32[width * height];

            for (var y = 0; y < height; y++) {
                var sourceY = y < Center.yMin ? y : y + Center.height - m_RetainedSize.y;
                var row = sourceY * SourceSize.x;
                // 左边原样复制。跳过重复列，接上中心保留列和整个右边。
                Array.Copy(source, row, result, y * width, Center.xMin);
                Array.Copy(source, row + Center.xMax - m_RetainedSize.x, result, y * width + Center.xMin, width - Center.xMin);
            }

            return result;
        }

        public Texture2D CreateTexture(Color32[] source, bool linear) {
            var texture = new Texture2D(OutputWidth, OutputHeight, TextureFormat.RGBA32, false, linear);

            try {
                texture.SetPixels32(Crop(source));
                texture.Apply(false, false);
                return texture;
            } catch {
                UnityEngine.Object.DestroyImmediate(texture);
                throw;
            }
        }
    }
}
