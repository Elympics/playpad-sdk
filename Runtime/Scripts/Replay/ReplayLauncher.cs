#nullable enable
using System;
using System.IO;
using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.SnapshotAnalysis.Retrievers;
using Elympics.SnapshotAnalysis.Serialization;

namespace ElympicsPlayPad.Replay
{
    /// <summary>Launches a replay from file bytes through the SDK's match launcher, paused at the game's start mark.</summary>
    internal sealed class ReplayLauncher : IReplayLauncher
    {
        private readonly ElympicsMatchLauncher _launcher;
        private readonly string _gameId;

        public ReplayLauncher(ElympicsMatchLauncher launcher, string gameId)
        {
            _launcher = launcher;
            _gameId = gameId;
        }

        public async UniTask<string?> LaunchAsync(byte[] fileBytes, Guid? shownUserId, int? shownPlayerIndex, CancellationToken ct)
        {
            SnapshotAnalysisRetriever retriever;
            try
            {
                retriever = new InMemorySnapshotAnalysisRetriever(SnapshotDeserializer.DeserializeSnapshots(new MemoryStream(fileBytes, 0, fileBytes.Length, false, true)));
            }
            catch (Exception e)
            {
                return $"Could not read the replay file: {e.Message}";
            }

            var data = new SnapshotReplayLaunchData(retriever, shownUserId, shownPlayerIndex, startPaused: true);
            var result = await _launcher.LaunchSnapshotReplayAsync(_gameId, data, ct: ct);
            return result.Success ? null : result.Message;
        }
    }
}
