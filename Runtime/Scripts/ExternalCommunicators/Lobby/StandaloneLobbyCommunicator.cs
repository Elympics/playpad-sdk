#nullable enable
#pragma warning disable 67 // OnLobbyInfoUpdated: a lobby that stands alone never changes.
using System;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.ExternalCommunicators.Lobby.Models;
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.Lobby
{
    /// <summary>Stands in for the PlayPad website when the game runs on its own: an empty lobby that never offers a match.</summary>
    /// <remarks>Used in the Editor and in players with ELYMPICS_DISABLE_PLAYPAD when no <see cref="PlayPadMockConfiguration"/> provides a lobby communicator.</remarks>
    public class StandaloneLobbyCommunicator : CustomLobbyExternalCommunicator
    {
        public override event Action<LobbyInfo>? OnLobbyInfoUpdated;

        public override LobbyInfo Lobby => default;

        public override UniTask<LobbyInfo> GetLobbyStatus(CancellationToken ct = default) => UniTask.FromResult(default(LobbyInfo));

        public override void Quit(QuitArgs endGame)
        {
            if (ReplayPlayback.IsActive)
            {
                Debug.Log("PlayPad quit ignored: a replay is playing.");
                return;
            }
            Debug.Log($"PlayPad quit requested (score: {endGame.Score?.ToString() ?? "none"}).");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public override void PlayMatch() => Debug.Log("PlayPad lobby has no match to play.");
    }
}
