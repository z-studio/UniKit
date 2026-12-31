using System.Collections.Generic;
using UnityEngine;

namespace ZStudio.UniKit.UI.Marquee {
    /// <summary>
    /// 跑马灯单条内容：由若干片段（文本 / 图片 / spine 等）按顺序水平排列组成，
    /// 支持「文本 + 图片 + spine」的任意组合。
    /// </summary>
    [System.Serializable]
    public class MarqueeItemData {
        [Tooltip("业务标识（可选）：用于在点击/事件回调中识别条目，例如公告 ID 或跳转链接")]
        public string id = "";

        [Tooltip("内容片段：文本 / 图片 / spine 等任意组合，按顺序水平排列、整体居中、各段垂直居中")]
        [SerializeReference]
        public List<MarqueeSegment> segments = new();

        [Tooltip("0 跳过，-1 不限次数。逐条循环时，正数限制累计展示次数。仅播放一轮时每条最多一次。连续滚动时只区分 0 和非 0。")]
        [Min(-1)]
        public int maxDisplayCount = -1;

        public MarqueeItemData() {
        }

        /// <summary>用一组片段构造条目（顺序即水平排列顺序）。</summary>
        public MarqueeItemData(params MarqueeSegment[] segments) {
            if (segments != null) {
                this.segments.AddRange(segments);
            }
        }

        /// <summary>便捷构造：单段纯文本条目。</summary>
        public static MarqueeItemData Text(string text, string id = "", int cycles = -1) {
            return new MarqueeItemData(new MarqueeTextSegment(text)) { id = id, maxDisplayCount = cycles };
        }

        /// <summary>便捷构造：单段纯图片条目。</summary>
        public static MarqueeItemData Image(Sprite sprite, string id = "", int cycles = -1) {
            return new MarqueeItemData(new MarqueeImageSegment(sprite)) { id = id, maxDisplayCount = cycles };
        }
    }
}
