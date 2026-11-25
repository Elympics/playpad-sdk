#nullable enable
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.GameStatus.Models;

namespace ElympicsPlayPad.Tests.Runtime.Mocks
{
    public class StubGameStatusCommunicator : CustomStandaloneGameStatusCommunicatorBase
    {
        public override PlayStatusInfo CurrentPlayStatus => new() { PlayStatus = PlayStatus.Blocked, LabelInfo = "stub" };
        public override void Dispose() { }
        public override void HideSplashScreen() { }
        public override void ShowReconnectingScreen() { }
        public override void HideReconnectingScreen() { }
        public override UniTask<PlayStatusInfo> CanPlayGame(bool autoResolve, CancellationToken ct = default) => UniTask.FromResult(CurrentPlayStatus);
    }
}
