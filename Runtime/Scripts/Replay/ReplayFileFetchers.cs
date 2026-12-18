#nullable enable
using System;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using UnityEngine.Networking;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AOT;
#endif

namespace ElympicsPlayPad.Replay
{
    internal static class ReplayFileFetchers
    {
        internal const string GzippedMessage = "The replay file is gzipped, and this platform can't decompress it.";

        internal static IReplayFileFetcher CreateDefault() =>
#if UNITY_WEBGL && !UNITY_EDITOR
            new WebGlReplayFileFetcher();
#else
            new WebRequestReplayFileFetcher();
#endif

        internal static bool IsGzipped(byte[] bytes) => bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B;
    }

    /// <summary>The Editor and standalone players: an http(s) download. A gzipped file is refused, since the SDK doesn't read it.</summary>
    internal sealed class WebRequestReplayFileFetcher : IReplayFileFetcher
    {
        public async UniTask<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{url} is not an http(s) URL.");
            using var request = UnityWebRequest.Get(url);
            _ = await request.SendWebRequest().WithCancellation(ct);
            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidOperationException($"{request.error} ({url})");
            var bytes = request.downloadHandler.data ?? Array.Empty<byte>();
            if (ReplayFileFetchers.IsGzipped(bytes))
                throw new InvalidOperationException(ReplayFileFetchers.GzippedMessage);
            return bytes;
        }
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    /// <summary>WebGL: the page's <c>fetch</c> reads an http(s) or blob: URL and decompresses gzip (see PlayPadReplayFiles.jslib).</summary>
    internal sealed class WebGlReplayFileFetcher : IReplayFileFetcher
    {
        private delegate void FetchCallback(int requestId, IntPtr data, int length, IntPtr error);

        private static readonly Dictionary<int, UniTaskCompletionSource<byte[]>> Pending = new();
        private static int _nextRequestId;

        [DllImport("__Internal")]
        private static extern void ElympicsPlayPadFetchReplayFile(string url, int requestId, FetchCallback callback);

        public async UniTask<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            var requestId = ++_nextRequestId;
            var completion = new UniTaskCompletionSource<byte[]>();
            Pending.Add(requestId, completion);
            try
            {
                ElympicsPlayPadFetchReplayFile(url, requestId, OnFetched);
                return await completion.Task.AttachExternalCancellation(ct);
            }
            finally
            {
                _ = Pending.Remove(requestId);
            }
        }

        [MonoPInvokeCallback(typeof(FetchCallback))]
        private static void OnFetched(int requestId, IntPtr data, int length, IntPtr error)
        {
            if (!Pending.TryGetValue(requestId, out var completion))
                return;
            if (data == IntPtr.Zero)
            {
                _ = completion.TrySetException(new InvalidOperationException(Marshal.PtrToStringUTF8(error) ?? "The download failed."));
                return;
            }
            var bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, length);
            _ = completion.TrySetResult(bytes);
        }
    }
#endif
}
