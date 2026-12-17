#nullable enable
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;

namespace ElympicsPlayPad.Replay
{
    /// <summary>Starts the replay a host asked for in the handshake, without the game.</summary>
    internal interface IReplayStarter
    {
        /// <summary>Gets the files, loads the replay and launches it. A failure ends the run as gave-up; it doesn't throw.</summary>
        UniTask StartReplayAsync(CancellationToken ct);
    }
}
