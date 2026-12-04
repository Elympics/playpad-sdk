#nullable enable
using System;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.Session;
using ElympicsPlayPad.Wrappers;
using UnityEngine;

namespace ElympicsPlayPad
{
    /// <summary>Auth provider for <see cref="ExternalCommunicators.Authentication.Models.LaunchMode.Gameplay"/>: the web page matchmakes and hands the match over.</summary>
    internal class PlayPadCommunicatorInternal : ISessionManagerAuthProvider
    {
        public AuthData? AuthData { get; private set; }
        private readonly string _gameId;

        public PlayPadCommunicatorInternal(string gameId, ElympicsMatchLauncher launcher)
        {
            _gameId = gameId;
            Launcher = launcher;
        }

        public ElympicsMatchLauncher Launcher { get; }

        public UniTask<ElympicsLaunchResult> PlayMatchInternal(FoundMatch matchData)
        {
            var userId = AuthData?.UserId ?? throw new InvalidOperationException("Cannot play a match before authentication.");
            return MatchLaunching.LaunchAsync(Launcher, _gameId, matchData, userId);
        }

        public UniTask Authenticate(AuthData cachedData, string region, bool autoRetry)
        {
            Debug.Log("Authenticated with cached data.");
            AuthData = cachedData;
            return UniTask.CompletedTask;
        }

        public void SignOut() => AuthData = null;
        public bool IsAuthenticated => AuthData != null;
    }
}
