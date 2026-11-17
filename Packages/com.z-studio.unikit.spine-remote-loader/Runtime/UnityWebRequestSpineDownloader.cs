using System;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>
    /// 基于 <see cref="UnityWebRequest"/> 的默认下载实现。
    /// </summary>
    public sealed class UnityWebRequestSpineDownloader : ISpineDownloader {
        public async Awaitable<byte[]> GetBytesAsync(string url, int timeoutSeconds, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            using var request = UnityWebRequest.Get(url);
            request.timeout = timeoutSeconds;

            try {
                await Awaitable.FromAsyncOperation(request.SendWebRequest(), cancellationToken);
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception e) {
                throw new InvalidOperationException($"请求失败（HTTP {request.responseCode}）：{request.error ?? e.Message}", e);
            }

            cancellationToken.ThrowIfCancellationRequested();
            
            if (request.result != UnityWebRequest.Result.Success) {
                throw new InvalidOperationException($"请求失败（HTTP {request.responseCode}）：{request.error}");
            }

            return request.downloadHandler.data;
        }
    }
}
