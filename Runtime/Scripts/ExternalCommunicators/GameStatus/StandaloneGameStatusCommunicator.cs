#nullable enable
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.GameStatus.Models;
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.GameStatus
{
    /// <summary>Stands in for the PlayPad website when the game runs on its own: the game is always playable.</summary>
    /// <remarks>Used in the Editor and in players with ELYMPICS_DISABLE_PLAYPAD when no <see cref="PlayPadMockConfiguration"/> provides a game status communicator.</remarks>
    public class StandaloneGameStatusCommunicator : CustomStandaloneGameStatusCommunicatorBase
    {
        private static readonly PlayStatusInfo PlayableStatus = new()
        {
            PlayStatus = PlayStatus.Play,
            LabelInfo = string.Empty,
            IsHintAvailable = false,
        };

        public override PlayStatusInfo CurrentPlayStatus => PlayableStatus;

        public override UniTask<PlayStatusInfo> CanPlayGame(bool autoResolve, CancellationToken ct = default) => UniTask.FromResult(PlayableStatus);

        public override void HideSplashScreen() => Debug.Log("Hide PlayPad splash screen");

        public override void ShowReconnectingScreen() => Debug.Log("Show PlayPad reconnecting screen");

        public override void HideReconnectingScreen() => Debug.Log("Hide PlayPad reconnecting screen");

        public override void Dispose()
        { }
    }
}
