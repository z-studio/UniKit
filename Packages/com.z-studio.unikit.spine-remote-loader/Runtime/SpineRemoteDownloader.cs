using System;
using System.Threading;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>
    /// 在 <see cref="ISpineDownloader"/> 之上提供统一的重试逻辑。
    /// </summary>
    internal static class SpineRemoteDownloader {
        public static async Awaitable<byte[]> DownloadBytesAsync(
            ISpineDownloader downloader,
            string url,
            int timeoutSeconds,
            int retryCount,
            float retryIntervalSeconds,
            CancellationToken cancellationToken
        ) {
            var attempt = 0;
            string lastError = null;

            while (true) {
                cancellationToken.ThrowIfCancellationRequested();

                byte[] data = null;

                try {
                    data = await downloader.GetBytesAsync(url, timeoutSeconds, cancellationToken);
                } catch (OperationCanceledException) {
                    throw;
                } catch (Exception e) {
                    lastError = e.Message;
                    SpineRemoteLog.Verbose($"下载失败（第 {attempt + 1} 次）：{e.Message}");
                }

                cancellationToken.ThrowIfCancellationRequested();
                
                if (data is { Length: > 0 }) {
                    return data;
                }

                if (attempt >= retryCount) {
                    throw new InvalidOperationException($"下载失败（共尝试 {attempt + 1} 次）：{url}\n{lastError ?? "服务器未返回有效数据，请检查地址和网络。"}");
                }

                attempt++;

                // 网络重试按真实时间等待，暂停游戏（timeScale = 0）时也能继续。
                var retryAt = Time.realtimeSinceStartupAsDouble + retryIntervalSeconds;
                
                while (Time.realtimeSinceStartupAsDouble < retryAt) {
                    await Awaitable.NextFrameAsync(cancellationToken);
                }
            }
        }
    }
}
