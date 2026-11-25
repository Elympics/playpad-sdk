#nullable enable
#pragma warning disable 67
using System;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.Lobby.Models;

namespace ElympicsPlayPad.Tests.Runtime.Mocks
{
    public class StubLobbyCommunicator : CustomLobbyExternalCommunicator
    {
        public override event Action<LobbyInfo>? OnLobbyInfoUpdated;
        public override LobbyInfo Lobby => default;
        public override UniTask<LobbyInfo> GetLobbyStatus(CancellationToken ct = default) => UniTask.FromResult(default(LobbyInfo));
        public override void Quit(QuitArgs endGame) { }
        public override void PlayMatch() { }
    }
}
