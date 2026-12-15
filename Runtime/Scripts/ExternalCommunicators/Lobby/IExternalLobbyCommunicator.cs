#nullable enable
using System;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.Lobby.Models;

namespace ElympicsPlayPad.ExternalCommunicators.Lobby
{
    public interface IExternalLobbyCommunicator
    {
        event Action<LobbyInfo>? OnLobbyInfoUpdated;
        LobbyInfo Lobby { get; }
        UniTask<LobbyInfo> GetLobbyStatus(CancellationToken ct = default);

        /// <remarks>
        /// The built-in communicators ignore this call while an Elympics replay is playing.
        /// A <see cref="CustomLobbyExternalCommunicator"/> still receives it.
        /// </remarks>
        void Quit(QuitArgs endGame);
        void PlayMatch();
    }
}
