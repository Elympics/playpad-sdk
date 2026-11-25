#nullable enable
using System;
using System.Collections;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.Auth.Models;
using ElympicsPlayPad.Tests.Lobby.Common.MockSetup;
using ElympicsPlayPad.Wrappers;
using ElympicsPlayPad.Wrappers.Connection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests
{
    public class TestAuthorizationStrategy
    {
        private static readonly Guid UserId = new("00000000-0000-0000-0000-000000000042");

        private GuestLoginTestScope _scope = null!;

        [SetUp]
        public void SetUp() => _scope = new GuestLoginTestScope(UserId, GuestLogin.NewSlot);

        [TearDown]
        public void TearDown() => _scope.Dispose();

        private static ConnectionData CreateCachedLogin(AuthData cached, bool autoRetry) => new() { AuthFromCacheData = new CachedAuthData(cached, autoRetry) };

        [UnityTest]
        public IEnumerator ExpiredTokenIssuedByGuestLoginIsRefreshedWithAutoRetry() => UniTask.ToCoroutine(async () =>
        {
            _scope.Client.AccessLifetime = TimeSpan.FromMinutes(-1);
            var expired = await GuestLogin.GetAuthDataAsync();
            _scope.Client.AccessLifetime = TimeSpan.FromHours(24);

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(expired, autoRetry: true));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.JwtToken, Is.Not.EqualTo(expired.JwtToken));
            Assert.That(_scope.Client.RefreshCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator ExpiredTokenIssuedByGuestLoginFailsWithoutAutoRetry() => UniTask.ToCoroutine(async () =>
        {
            _scope.Client.AccessLifetime = TimeSpan.FromMinutes(-1);
            var expired = await GuestLogin.GetAuthDataAsync();

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(expired, autoRetry: false));

            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo("JWT Token has expired."));
            Assert.That(_scope.Client.RefreshCalls, Is.Zero);
        });

        [UnityTest]
        public IEnumerator ExpiredTokenFromElsewhereFailsEvenWithAutoRetry() => UniTask.ToCoroutine(async () =>
        {
            _ = await GuestLogin.GetAuthDataAsync();
            var foreign = new AuthData(UserId, GuestTokenFactory.ExpiredToken, AuthType.ClientSecret);

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(foreign, autoRetry: true));

            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo("JWT Token has expired."));
            Assert.That(_scope.Client.RefreshCalls, Is.Zero);
            Assert.That(_scope.Client.CreateCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator ClientSecretAuthTypeLogsInAsAPlatformGuest() => UniTask.ToCoroutine(async () =>
        {
            var result = await new UnauthorizedStrategy().Authorize(new ConnectionData { AuthType = AuthType.ClientSecret });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.UserId, Is.EqualTo(UserId));
            Assert.That(_scope.Client.CreateCalls, Is.EqualTo(1));
        });
    }
}
