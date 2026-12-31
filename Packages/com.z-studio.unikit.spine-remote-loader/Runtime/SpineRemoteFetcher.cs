using System;
using System.Text;
using System.Threading;
using UnityEngine;

namespace ZStudio.UniKit.Spine {
    /// <summary>
    /// 负责按约定的 URL 规则下载 Spine 原始字节（骨骼 / 图集 / 各图集页）并解析图集页名。
    /// 产物 <see cref="SpineRemoteRawData"/> 渲染无关。仅在主线程调用。
    /// </summary>
    internal sealed class SpineRemoteFetcher {
        private readonly ISpineDownloader m_Downloader;

        public SpineRemoteFetcher(ISpineDownloader downloader) {
            m_Downloader = downloader;
        }

        public async Awaitable<SpineRemoteRawData> FetchAsync(SpineRemoteLoadOptions options) {
            options.Progress?.Report(0f);

            var token = options.CancellationToken;
            var skeletonExtension = options.Format == SpineSkeletonFormat.Binary ? "skel" : "json";
            var baseDir = GetBaseDirectory(options.Url);

            var skeletonBytes = await Download(WithExtension(options.Url, skeletonExtension), options, token);

            options.Progress?.Report(0.15f);

            var atlasUrl = WithExtension(options.Url, "atlas");
            var atlasBytes = await Download(atlasUrl, options, token);

            options.Progress?.Report(0.3f);

            var atlasText = Encoding.UTF8.GetString(atlasBytes).TrimStart('\uFEFF');
            System.Collections.Generic.List<string> pageNames;
            try {
                pageNames = SpineAtlasPageParser.GetPageFileNames(atlasText);
            } catch (Exception e) {
                throw new FormatException($"atlas 解析失败：{atlasUrl}\n原因：{e.Message}", e);
            }

            if (pageNames.Count == 0) {
                throw new InvalidOperationException($"atlas 中没有找到 PNG 图集页：{atlasUrl}。请检查文件内容以及是否返回了网页或错误信息。");
            }

            var raw = new SpineRemoteRawData {
                SkeletonExtension = skeletonExtension,
                SkeletonBytes = skeletonBytes,
                AtlasText = atlasText
            };

            for (var i = 0; i < pageNames.Count; i++) {
                var pageName = pageNames[i];
                var pageUrl = ResolvePageUrl(options, baseDir, pageName, i);
                var pageBytes = await Download(pageUrl, options, token);

                raw.Pages.Add(new SpineRemoteRawData.SpineRemotePage(pageName.Substring(0, pageName.Length - 4), pageBytes));
                options.Progress?.Report(0.3f + 0.7f * (i + 1) / pageNames.Count);
            }

            options.Progress?.Report(1f);
            return raw;
        }

        private Awaitable<byte[]> Download(string url, SpineRemoteLoadOptions options, CancellationToken token) {
            return SpineRemoteDownloader.DownloadBytesAsync(
                m_Downloader,
                url,
                options.TimeoutSeconds,
                options.RetryCount,
                options.RetryIntervalSeconds,
                token
            );
        }

        internal static string GetBaseDirectory(string url) {
            var path = WithoutUrlSuffix(url);
            var lastSlash = path.LastIndexOf('/');
            return lastSlash >= 0 ? path.Substring(0, lastSlash + 1) : string.Empty;
        }

        // 把扩展名放在查询参数前，例如 hero?token=abc → hero.skel?token=abc。
        internal static string WithExtension(string url, string extension) {
            return $"{WithoutUrlSuffix(url)}.{extension}{GetUrlSuffix(url)}";
        }

        internal static string WithoutUrlSuffix(string url) {
            var index = url.IndexOfAny(new[] { '?', '#' });
            return index < 0 ? url : url.Substring(0, index);
        }

        private static string GetUrlSuffix(string url) {
            return url.Substring(WithoutUrlSuffix(url).Length);
        }

        // 传入 pageImageUrls 时优先使用，否则使用 atlas 原样声明的文件名。
        internal static string ResolvePageUrl(SpineRemoteLoadOptions options, string baseDir, string pageName, int index) {
            var custom = options.PageImageUrls;

            if (custom != null && index < custom.Length && !string.IsNullOrWhiteSpace(custom[index])) {
                return custom[index].Trim();
            }

            return $"{baseDir}{pageName}{GetUrlSuffix(options.Url)}";
        }
    }
}
