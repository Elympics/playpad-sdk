#nullable enable
using System;
using System.Collections;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.GameStatus.Models;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.Lobby.Models;
using ElympicsPlayPad.ExternalCommunicators.Web;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ElympicsPlayPad.Tests
{
    public class TestStandaloneStandIns
    {
        private GameObject _gameObject = null!;

        [SetUp]
        public void SetUp() => _gameObject = new GameObject(nameof(TestStandaloneStandIns));

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_gameObject);

        [UnityTest]
        public IEnumerator ReportTheGameStatusAsAlwaysPlayable() => UniTask.ToCoroutine(async () =>
        {
            var sut = _gameObject.AddComponent<StandaloneGameStatusCommunicator>();

            var checkedStatus = await sut.CanPlayGame(autoResolve: true);

            Assert.That(sut.CurrentPlayStatus.PlayStatus, Is.EqualTo(PlayStatus.Play));
            Assert.That(checkedStatus.PlayStatus, Is.EqualTo(PlayStatus.Play));
            Assert.That(checkedStatus.IsHintAvailable, Is.False);
        });

        [Test]
        public void RaiseNoPlayStatusUpdatedFromTheGameStatus()
        {
            var sut = _gameObject.AddComponent<StandaloneGameStatusCommunicator>();
            var raised = false;
            sut.PlayStatusUpdated += _ => raised = true;

            LogAssert.Expect(LogType.Log, "Hide PlayPad splash screen");
            sut.HideSplashScreen();
            LogAssert.Expect(LogType.Log, "Show PlayPad reconnecting screen");
            sut.ShowReconnectingScreen();
            LogAssert.Expect(LogType.Log, "Hide PlayPad reconnecting screen");
            sut.HideReconnectingScreen();
            sut.Dispose();

            Assert.That(raised, Is.False);
        }

        [UnityTest]
        public IEnumerator OfferNoMatchFromTheLobby() => UniTask.ToCoroutine(async () =>
        {
            var sut = _gameObject.AddComponent<StandaloneLobbyCommunicator>();
            var raised = false;
            sut.OnLobbyInfoUpdated += _ => raised = true;

            var status = await sut.GetLobbyStatus();

            Assert.That(sut.Lobby.IsMatchReady, Is.False);
            Assert.That(status.IsMatchReady, Is.False);
            Assert.That(raised, Is.False);
        });

        [Test]
        public void LogOnlyFromLobbyPlayMatch()
        {
            var sut = _gameObject.AddComponent<StandaloneLobbyCommunicator>();

            LogAssert.Expect(LogType.Log, "PlayPad lobby has no match to play.");
            Assert.DoesNotThrow(sut.PlayMatch);
        }

        [Test]
        public void IgnoreLobbyQuitWhileAReplayIsPlaying()
        {
            var sut = _gameObject.AddComponent<StandaloneLobbyCommunicator>();
            ReplayPlayback.IsActive = true;
            try
            {
                LogAssert.Expect(LogType.Log, "PlayPad quit ignored: a replay is playing.");
                sut.Quit(new QuitArgs { Score = 5 });
            }
            finally
            {
                ReplayPlayback.IsActive = false;
            }
        }

        [Test]
        public void RejectNullAndRelativeUrlsInTheWebCommunicator()
        {
            var sut = new StandaloneWebCommunicator();

            _ = Assert.Throws<ArgumentNullException>(() => sut.OpenUrl(null!));
            _ = Assert.Throws<ArgumentException>(() => sut.OpenUrl(new Uri("/relative", UriKind.Relative)));
        }
    }
}
