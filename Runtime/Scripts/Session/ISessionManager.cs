#nullable enable
using System;
using Elympics.Cysharp.Threading.Tasks;

namespace ElympicsPlayPad.Session
{
    public interface ISessionManager
    {
        event Action? StartSessionInfoUpdate;
        event Action? FinishSessionInfoUpdate;

        /// <summary>
        /// The session, set before <see cref="FinishSessionInfoUpdate"/>, or <c>null</c> before it.
        /// In an offline game mode it isn't authenticated (see <see cref="IsOffline"/>).
        /// </summary>
        SessionInfo? CurrentSession { get; }
        bool ConnectedWithPlayPad { get; }

        /// <summary>
        /// <c>true</c> in an offline game mode, set by the host or the <c>ELYMPICS_GAME_MODE</c> override: <see cref="AuthenticateFromExternalAndConnect"/>
        /// stopped after the handshake, without authenticating (see <c>offline-game-modes.md</c>).
        /// <see cref="CurrentSession"/> then carries the handshake's data, such as the player's languages, with an empty <see cref="SessionInfo.AuthData"/>
        /// of <see cref="Elympics.Models.Authentication.AuthType.None"/>, so <see cref="SessionInfo.IsAuthorized"/> returns <c>false</c>.
        /// </summary>
        bool IsOffline => false;

        /// <summary>
        /// The offline game mode (for example <c>onboarding</c>), or <c>null</c> in the standard online flow.
        /// </summary>
        string? GameMode => null;

        UniTask AuthenticateFromExternalAndConnect();
    }
}
