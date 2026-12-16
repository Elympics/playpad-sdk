#nullable enable
using System;
using System.Threading;
using Elympics.Core.Logger;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.Responses;

namespace ElympicsPlayPad.Replay
{
    /// <summary>Downloads a replay file. A gzipped file is decompressed where the platform can, and fails otherwise.</summary>
    internal interface IReplayFileFetcher
    {
        UniTask<byte[]> FetchAsync(string url, CancellationToken ct);
    }

    /// <summary>Loads replay file bytes into the SDK and launches the replay.</summary>
    internal interface IReplayLauncher
    {
        /// <returns>Null when the replay was launched, else why it wasn't.</returns>
        UniTask<string?> LaunchAsync(byte[] fileBytes, Guid shownUserId, CancellationToken ct);
    }

    /// <summary>
    /// Starts the replay a host asks for in the handshake (<c>gameMode: "replay"</c>) without the game: gets the files, loads, launches.
    /// Any failure ends the run with <c>gave-up</c> and its reason. The launched replay reports itself through <see cref="ReplayProtocolHost"/>.
    /// </summary>
    internal sealed class ReplayHandshakeStarter : IReplayStarter
    {
        /// <summary>The host waits 20 s for the files request, so it goes out at once, and its answer gets a similar window.</summary>
        internal static readonly TimeSpan FilesTimeout = TimeSpan.FromSeconds(30);

        internal static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(60);

        private readonly IPlayPadMessagingSystem _messaging;
        private readonly IReplayFileFetcher _fetcher;
        private readonly IReplayLauncher _launcher;
        private readonly ReplayProtocolHost _host;
        private readonly TimeSpan _downloadTimeout;
        private readonly LoggerConfig _logger = ElympicsLogger.WithPlayPadSdkService().WithClass(typeof(ReplayHandshakeStarter));

        public ReplayHandshakeStarter(IPlayPadMessagingSystem messaging, IReplayFileFetcher fetcher, IReplayLauncher launcher, ReplayProtocolHost host, TimeSpan? downloadTimeout = null)
        {
            _downloadTimeout = downloadTimeout ?? DownloadTimeout;
            _messaging = messaging;
            _fetcher = fetcher;
            _launcher = launcher;
            _host = host;
        }

        /// <summary>Gets the files, loads the replay and launches it. Never throws but for cancellation.</summary>
        public async UniTask StartReplayAsync(CancellationToken ct)
        {
            try
            {
                var reason = await TryStartAsync(ct);
                if (reason != null)
                    _host.GiveUp(reason);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                _logger.WithMethodName().LogException(e);
                _host.GiveUp($"Could not start the replay: {e.Message}");
            }
        }

        /// <returns>Null when the replay was launched, else why it wasn't.</returns>
        private async UniTask<string?> TryStartAsync(CancellationToken ct)
        {
            GetReplayFilesResponse files;
            try
            {
                files = await _messaging.SendRequestMessage<EmptyPayload, GetReplayFilesResponse>(RequestResponseMessageTypes.GetReplayFiles, null, ct, FilesTimeout);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return $"The host gave no replay files: {e.Message}";
            }

            if (string.IsNullOrWhiteSpace(files.framesFile))
                return "The host sent no framesFile.";
            if (string.IsNullOrWhiteSpace(files.shownUserId))
                return "The host sent no shownUserId.";
            if (files.protocolVersions == null || Array.IndexOf(files.protocolVersions, ReplayReportWriter.ProtocolVersion) < 0)
                return $"The host doesn't speak replay control protocol {ReplayReportWriter.ProtocolVersion}.";
            if (!Guid.TryParse(files.shownUserId, out var shownUserId))
                return $"The shownUserId \"{files.shownUserId}\" is not a user ID.";

            byte[] bytes;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            using var timer = timeout.CancelAfterSlim(_downloadTimeout, DelayType.Realtime);
            try
            {
                bytes = await _fetcher.FetchAsync(files.framesFile, timeout.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return "Downloading the frames file timed out";
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return $"Could not download the replay file: {e.Message}";
            }

            return await _launcher.LaunchAsync(bytes, shownUserId, ct);
        }
    }
}
