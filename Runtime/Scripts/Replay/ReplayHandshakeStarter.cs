#nullable enable
using System;
using System.Globalization;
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
        /// <param name="shownUserId">The player to watch by user ID, if any.</param>
        /// <param name="shownPlayerIndex">The player to watch by index, when the user ID doesn't pick one.</param>
        UniTask<string?> LaunchAsync(byte[] fileBytes, Guid? shownUserId, int? shownPlayerIndex, CancellationToken ct);
    }

    /// <summary>
    /// Starts the replay a host asks for in the handshake (<c>gameMode: "replay"</c>) without the game: gets the files, loads, launches.
    /// Any failure ends the run with <c>gave-up</c> and its reason. The launched replay reports itself through <see cref="ReplayProtocolHost"/>.
    /// </summary>
    internal sealed class ReplayHandshakeStarter : IReplayStarter
    {
        /// <summary>The host waits 20 s for the files request, so it goes out at once, and its answer gets 30 s.</summary>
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
            if (files.protocolVersions == null || Array.IndexOf(files.protocolVersions, ReplayReportWriter.ProtocolVersion) < 0)
                return $"The host doesn't speak replay control protocol {ReplayReportWriter.ProtocolVersion}.";
            var shownUserId = ParseShownUserId(files.shownUserId);
            var shownPlayerIndex = ParseShownPlayerIndex(files.shownPlayerIndex);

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

            return await _launcher.LaunchAsync(bytes, shownUserId, shownPlayerIndex, ct);
        }

        /// <summary>A missing or blank value is no user ID. Anything but a GUID is too, with a warning: it is never read as a player index.</summary>
        private Guid? ParseShownUserId(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (Guid.TryParse(value!.Trim(), out var userId))
                return userId;
            _logger.WithMethodName().LogWarning($"The shownUserId \"{value}\" is not a user ID (a GUID), so it is ignored. Send shownPlayerIndex to pick a player by number.");
            return null;
        }

        /// <summary>A missing, blank or negative value is no index. Anything but an integer is too, with a warning.</summary>
        private int? ParseShownPlayerIndex(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (int.TryParse(value!.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                return index >= 0 ? index : null;
            _logger.WithMethodName().LogWarning($"The shownPlayerIndex \"{value}\" is not a player index (an integer), so it is ignored.");
            return null;
        }
    }
}
