using System;
using System.Collections;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth.Models;
using ElympicsPlayPad.ExternalCommunicators.Authentication;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Models;
using ElympicsPlayPad.Tests.Lobby.Common;
using ElympicsPlayPad.Tests.Lobby.Common.MockSetup;
using ElympicsPlayPad.Wrappers;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ElympicsPlayPad.Tests
{
    public class TestStandaloneAuthenticationCommunicator
    {
        private static readonly Guid UserId = new("00000000-0000-0000-0000-000000000042");

        private GameObject _gameObject;
        private StandaloneAuthenticationCommunicator _sut;
        private GuestLoginTestScope _guestScope;

        [SetUp]
        public void SetUp()
        {
            _guestScope = new GuestLoginTestScope(UserId, GuestLogin.NewSlot);
            _gameObject = new GameObject(nameof(TestStandaloneAuthenticationCommunicator));
            _sut = _gameObject.AddComponent<StandaloneAuthenticationCommunicator>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_gameObject);
            _guestScope.Dispose();
        }

        [UnityTest]
        public IEnumerator HandshakeStartsAGuestInLobbyMode() => UniTask.ToCoroutine(async () =>
        {
            var handshake = await _sut.InitializationMessage("gameId", "gameName", "version", "sdk", "playpad");

            Assert.That(handshake.LaunchMode, Is.EqualTo(LaunchMode.Lobby | LaunchMode.Gameplay));
            Assert.That(handshake.Capabilities, Is.EqualTo(Capabilities.Guest));
            Assert.That(handshake.ClosestRegion, Is.Empty);
        });

        [UnityTest]
        public IEnumerator AuthenticateLogsInAsAPlatformGuest() => UniTask.ToCoroutine(async () =>
        {
            var authData = await _sut.Authenticate();

            Assert.That(authData.UserId, Is.EqualTo(UserId));
            Assert.That(_guestScope.Client.CreateCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator AuthenticateThrowsWhenThePlatformIsUnreachable() => UniTask.ToCoroutine(async () =>
        {
            _guestScope.Client.CreateFailure = GuestAuthFailure.Unavailable;

            var exception = await AsyncAsserts.AssertThrowsAsync<ElympicsException>(async () => _ = await _sut.Authenticate());

            StringAssert.Contains("unreachable", exception.Message);
        });

        [UnityTest]
        public IEnumerator ChangeRegionRaisesRegionUpdated() => UniTask.ToCoroutine(async () =>
        {
            string updatedRegion = null;
            _sut.RegionUpdated += region => updatedRegion = region;

            await _sut.ChangeRegion("warsaw");

            Assert.That(updatedRegion, Is.EqualTo("warsaw"));
        });
    }
}
