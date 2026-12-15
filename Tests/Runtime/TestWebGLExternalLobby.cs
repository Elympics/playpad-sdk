#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.Lobby.Models;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.Responses;
using ElympicsPlayPad.Protocol.VoidMessages;
using ElympicsPlayPad.Protocol.WebMessages;
using ElympicsPlayPad.Tests.Lobby.Common.MockSetup;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;

namespace ElympicsPlayPad.Tests
{
    [Category("WebLobby")]
    public class TestWebGLExternalLobby
    {
        private const string GameId = "a1b2c3d4-0000-0000-0000-000000000001";
        private static readonly Guid UserId = new("10000000-0000-0000-0000-000000000001");
        private static readonly Guid MatchId = new("20000000-0000-0000-0000-000000000001");
        private static readonly Guid OtherMatchId = new("20000000-0000-0000-0000-000000000002");

        private ElympicsMatchLauncher _launcher = null!;
        private IPlayPadMessagingSystem _messaging = null!;
        private WebGLExternalLobby _sut = null!;
        private List<LobbyInfo> _updates = null!;

        [SetUp]
        protected void SetUp()
        {
            _launcher = Substitute.For<ElympicsMatchLauncher>()
                .SetupLaunch<OnlineLaunchData>(_ => UniTask.FromResult(ElympicsLaunchResult.Succeeded("launch", GameId, MatchId.ToString())));

            var communicatorInternal = new PlayPadCommunicatorInternal(GameId, _launcher);
            communicatorInternal.Authenticate(new AuthData(UserId, "jwt", AuthType.ClientSecret), "warsaw", false).Forget();
            _messaging = Substitute.For<IPlayPadMessagingSystem>();
            _sut = new WebGLExternalLobby(_messaging, communicatorInternal);
            _updates = new List<LobbyInfo>();
            _sut.OnLobbyInfoUpdated += _updates.Add;
        }

        private void ReceiveReadyMatch(Guid matchId) =>
            _sut.OnWebMessage(new WebMessage
            {
                type = WebMessageTypes.LobbyStatusUpdated,
                message = JsonUtility.ToJson(new LobbyStatusResponse
                {
                    matchId = matchId.ToString(),
                    userSecret = "user-secret",
                    queueName = "queue",
                    regionName = "warsaw",
                    gameEngineData = new byte[] { 1 },
                    matchmakerData = new[] { 0.5f },
                    webServerAddress = "https://gs.example/match",
                    matchedPlayers = new[] { UserId.ToString() },
                }),
            });

        private void EndMatch(Guid matchId) =>
            _launcher.MatchEnded += Raise.Event<Action<ElympicsMatchEndedInfo>>(new ElympicsMatchEndedInfo { matchId = matchId.ToString() });

        [Test]
        public void FinishedMatchCannotBePlayedAgain()
        {
            ReceiveReadyMatch(MatchId);
            _sut.PlayMatch();

            EndMatch(MatchId);

            Assert.That(_sut.Lobby.IsMatchReady, Is.False);
            Assert.That(_updates[^1].IsMatchReady, Is.False);
            _ = Assert.Throws<InvalidOperationException>(() => _sut.PlayMatch());
        }

        [Test]
        public void MatchCanBePlayedAgainBeforeItFinishes()
        {
            ReceiveReadyMatch(MatchId);
            _sut.PlayMatch();

            _sut.PlayMatch();

            Assert.That(_sut.Lobby.IsMatchReady, Is.True);
            _launcher.ReceivedLaunch<OnlineLaunchData>(2, GameId, data => data.MatchId == MatchId);
        }

        [Test]
        public void EndOfAnotherMatchKeepsTheLobbyMatch()
        {
            ReceiveReadyMatch(MatchId);
            _sut.PlayMatch();

            EndMatch(OtherMatchId);

            Assert.That(_sut.Lobby.IsMatchReady, Is.True);
        }

        [Test]
        public void QuitIsSentWithTheScore()
        {
            _sut.Quit(new QuitArgs { Score = 5 });

            _messaging.Received(1).SendVoidMessage(VoidMessageTypes.Quit, Arg.Is<QuitMessage?>(m => m.HasValue && m.Value.score == 5));
        }

        [Test]
        public void QuitIsIgnoredWhileAReplayIsPlaying()
        {
            ReplayPlayback.IsActive = true;
            try
            {
                _sut.Quit(new QuitArgs { Score = 5 });
            }
            finally
            {
                ReplayPlayback.IsActive = false;
            }

            _messaging.DidNotReceiveWithAnyArgs().SendVoidMessage<QuitMessage>(default!, default);
        }

        [Test]
        public void NewLobbyMatchCanBePlayedAfterTheLastOneFinished()
        {
            ReceiveReadyMatch(MatchId);
            _sut.PlayMatch();
            EndMatch(MatchId);

            ReceiveReadyMatch(OtherMatchId);
            _sut.PlayMatch();

            _launcher.ReceivedLaunch<OnlineLaunchData>(1, GameId, data => data.MatchId == OtherMatchId);
        }

        [Test]
        public void JoinTokenAndIceServersFromTheLobbyStatusReachTheLaunchData()
        {
            _sut.OnWebMessage(new WebMessage
            {
                type = WebMessageTypes.LobbyStatusUpdated,
                message = "{\"matchId\":\"" + MatchId + "\",\"userSecret\":\"\",\"webServerAddress\":\"https://gs.example/match\","
                    + "\"matchedPlayers\":[\"" + UserId + "\"],\"joinToken\":\"join-token\","
                    + "\"iceServers\":[{\"urls\":[\"turn:turn.example:3478\"],\"username\":\"u\",\"credential\":\"c\"}]}",
            });

            _sut.PlayMatch();

            _launcher.ReceivedLaunch<OnlineLaunchData>(1, GameId, data => data.JoinToken == "join-token"
                && data.IceServers is { Count: 1 } servers
                && servers[0].urls.SequenceEqual(new[] { "turn:turn.example:3478" })
                && servers[0].username == "u"
                && servers[0].credential == "c");
        }
    }
}
