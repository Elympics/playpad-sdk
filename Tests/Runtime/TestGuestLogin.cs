#nullable enable
using System;
using System.Collections;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.Auth;
using ElympicsPlayPad.Auth.Models;
using ElympicsPlayPad.Tests.Lobby.Common;
using ElympicsPlayPad.Tests.Lobby.Common.MockSetup;
using ElympicsPlayPad.Wrappers;
using ElympicsPlayPad.Wrappers.Connection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests
{
    public class TestGuestLogin
    {
        private static readonly Guid UserId = new("00000000-0000-0000-0000-000000000042");

        private GuestLoginTestScope _scope = null!;

        private FakeGuestAuthClient Client => _scope.Client;

        [SetUp]
        public void SetUp() => _scope = new GuestLoginTestScope(UserId);

        [TearDown]
        public void TearDown() => _scope.Dispose();

        private static UniTask<ElympicsException> AssertLoginThrowsAsync() =>
            AsyncAsserts.AssertThrowsAsync<ElympicsException>(async () => _ = await GuestLogin.GetAuthDataAsync());

        [UnityTest]
        public IEnumerator UseAValidStoredTokenWithoutAnyRequest() => UniTask.ToCoroutine(async () =>
        {
            var token = Client.CreateAccessToken(TimeSpan.FromHours(1));
            _scope.SaveTokens(token, "stored-refresh");

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(authData.UserId, Is.EqualTo(UserId));
            Assert.That(authData.JwtToken, Is.EqualTo(token));
            Assert.That(authData.AuthType, Is.EqualTo(AuthType.ClientSecret));
            Assert.That(Client.CreateCalls, Is.Zero);
            Assert.That(Client.RefreshCalls, Is.Zero);
        });

        [UnityTest]
        public IEnumerator RefreshAnExpiredStoredToken() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(-1)), "stored-refresh");

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.RefreshedWith, Is.EqualTo(new[] { "stored-refresh" }));
            Assert.That(Client.CreateCalls, Is.Zero);
            Assert.That(authData.UserId, Is.EqualTo(UserId));
            Assert.That(JwtTokenUtil.IsJwtExpired(authData.JwtToken), Is.False);
        });

        [UnityTest]
        public IEnumerator ShareOneRefreshBetweenConcurrentLogins() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(-1)), "stored-refresh");
            Client.Gate = new UniTaskCompletionSource();

            var first = GuestLogin.GetAuthDataAsync();
            var second = GuestLogin.GetAuthDataAsync();
            _ = Client.Gate.TrySetResult();
            var results = await UniTask.WhenAll(first, second);

            Assert.That(Client.RefreshCalls, Is.EqualTo(1));
            Assert.That(Client.CreateCalls, Is.Zero);
            Assert.That(results.Item2.JwtToken, Is.EqualTo(results.Item1.JwtToken));
        });

        [UnityTest]
        public IEnumerator CreateOneGuestForConcurrentLoginsWithNothingStored() => UniTask.ToCoroutine(async () =>
        {
            Client.Gate = new UniTaskCompletionSource();

            var first = GuestLogin.GetAuthDataAsync();
            var second = GuestLogin.GetAuthDataAsync();
            _ = Client.Gate.TrySetResult();
            var results = await UniTask.WhenAll(first, second);

            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(results.Item2.JwtToken, Is.EqualTo(results.Item1.JwtToken));
        });

        [UnityTest]
        public IEnumerator KeepTheSharedLoginRunningWhenACallerCancels() => UniTask.ToCoroutine(async () =>
        {
            Client.Gate = new UniTaskCompletionSource();
            using var cts = new System.Threading.CancellationTokenSource();

            var cancelled = GuestLogin.GetAuthDataAsync(cts.Token);
            var other = GuestLogin.GetAuthDataAsync();
            cts.Cancel();
            _ = Client.Gate.TrySetResult();

            var authData = await other;

            Assert.That(authData.UserId, Is.EqualTo(UserId));
            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            _ = await AsyncAsserts.AssertThrowsAsync<OperationCanceledException>(async () => _ = await cancelled);
        });

        [UnityTest]
        public IEnumerator RefreshATokenWithLessThanFiveMinutesLeft() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(4)), "stored-refresh");

            _ = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.RefreshCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator SaveRotatedTokensAtOnce() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(-1)), "stored-refresh");

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(authData.JwtToken));
            Assert.That(PlayerPrefs.GetString(_scope.GetRefreshTokenKey()), Is.EqualTo("refresh-rotated-2"));
        });

        [UnityTest]
        public IEnumerator CreateANewGuestWhenTheRefreshIsRejected() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(-1)), "used-refresh");
            Client.RefreshFailure = GuestAuthFailure.Rejected;

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.RefreshCalls, Is.EqualTo(1));
            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(authData.JwtToken));
            Assert.That(PlayerPrefs.GetString(_scope.GetRefreshTokenKey()), Does.StartWith("refresh-created-"));
        });

        [UnityTest]
        public IEnumerator CreateANewGuestWithoutARefreshToken() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens(Client.CreateAccessToken(TimeSpan.FromMinutes(-1)), string.Empty);

            _ = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.RefreshCalls, Is.Zero);
            Assert.That(Client.CreateCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator CreateAndSaveAGuestWhenNothingIsStored() => UniTask.ToCoroutine(async () =>
        {
            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(authData.JwtToken));
            Assert.That(PlayerPrefs.HasKey(_scope.GetRefreshTokenKey()), Is.True);
        });

        [UnityTest]
        public IEnumerator ReplaceAMalformedStoredToken() => UniTask.ToCoroutine(async () =>
        {
            _scope.SaveTokens("not-a-jwt", string.Empty);

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(authData.UserId, Is.EqualTo(UserId));
        });

        [UnityTest]
        public IEnumerator ClearAndReplaceAnUnreadableStoredTokenWithLifetimeLeft() => UniTask.ToCoroutine(async () =>
        {
            var unreadable = GuestTokenFactory.CreateAccessToken(UserId, TimeSpan.FromHours(1), authType: "unknown-auth-type");
            _scope.SaveTokens(unreadable, "stored-refresh");

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(Client.RefreshCalls, Is.Zero);
            Assert.That(authData.JwtToken, Is.Not.EqualTo(unreadable));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(authData.JwtToken));
        });

        [UnityTest]
        public IEnumerator ThrowWithoutCreatingAGuestWhenAnExpiredTokenCannotBeRefreshed() => UniTask.ToCoroutine(async () =>
        {
            var expired = Client.CreateAccessToken(TimeSpan.FromMinutes(-1));
            _scope.SaveTokens(expired, "stored-refresh");
            Client.RefreshFailure = GuestAuthFailure.Unavailable;

            var exception = await AssertLoginThrowsAsync();

            Assert.That(exception.Message, Is.EqualTo(
                "Guest login failed: platform-a.test unreachable or failed (Unavailable). Fix: check the network or Preferences → Elympics / ELYMPICS_PLATFORM."));
            Assert.That(Client.CreateCalls, Is.Zero);
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(expired));
            Assert.That(PlayerPrefs.GetString(_scope.GetRefreshTokenKey()), Is.EqualTo("stored-refresh"));
        });

        [UnityTest]
        public IEnumerator UseTheStoredTokenUntilItExpiresWhenTheRefreshIsUnavailable() => UniTask.ToCoroutine(async () =>
        {
            var stored = Client.CreateAccessToken(TimeSpan.FromMinutes(4));
            _scope.SaveTokens(stored, "stored-refresh");
            Client.RefreshFailure = GuestAuthFailure.Unavailable;

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(authData.JwtToken, Is.EqualTo(stored));
            Assert.That(Client.RefreshCalls, Is.EqualTo(1));
            Assert.That(Client.CreateCalls, Is.Zero);
            Assert.That(PlayerPrefs.GetString(_scope.GetRefreshTokenKey()), Is.EqualTo("stored-refresh"));
        });

        [UnityTest]
        public IEnumerator ThrowTheReasonAndSaveNothingWhenCreateIsRejected() => UniTask.ToCoroutine(async () =>
        {
            Client.CreateFailure = GuestAuthFailure.Rejected;

            var exception = await AssertLoginThrowsAsync();

            StringAssert.Contains("rejected the request (Rejected)", exception.Message);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
        });

        [UnityTest]
        public IEnumerator ThrowAndSaveNothingWhenCreateIsUnavailable() => UniTask.ToCoroutine(async () =>
        {
            Client.CreateFailure = GuestAuthFailure.Unavailable;

            var exception = await AssertLoginThrowsAsync();

            StringAssert.Contains("unreachable", exception.Message);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
        });

        [UnityTest]
        public IEnumerator ThrowAndSaveNothingForATokenWithAnUnexpectedAuthType() => UniTask.ToCoroutine(async () =>
        {
            Client.AuthTypeClaim = "guest";

            var exception = await AssertLoginThrowsAsync();

            StringAssert.Contains("Guest login failed: the access token has no valid auth-type claim. Fix:", exception.Message);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
            Assert.That(PlayerPrefs.HasKey(_scope.GetRefreshTokenKey()), Is.False);
        });

        [UnityTest]
        public IEnumerator ThrowTheInvalidClaimErrorAndSaveNothingForAMalformedToken() => UniTask.ToCoroutine(async () =>
        {
            Client.AccessTokenOverride = "not-a-jwt";

            var exception = await AssertLoginThrowsAsync();

            StringAssert.Contains("Guest login failed: the access token has no valid nameid claim. Fix:", exception.Message);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
        });

        [UnityTest]
        public IEnumerator ThrowAndSaveNothingForATokenWithoutAUserId() => UniTask.ToCoroutine(async () =>
        {
            Client.IncludeUserId = false;

            var exception = await AssertLoginThrowsAsync();

            StringAssert.Contains("Guest login failed: the access token has no valid nameid claim. Fix:", exception.Message);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
            Assert.That(PlayerPrefs.HasKey(_scope.GetRefreshTokenKey()), Is.False);
        });

        [UnityTest]
        public IEnumerator SeparateTokensByPlatformHostAndPort() => UniTask.ToCoroutine(async () =>
        {
            var first = await GuestLogin.GetAuthDataAsync();

            ElympicsEndpoints.SetTestOverride(platform: "https://platform-a.test:9443/api");
            var otherPort = await GuestLogin.GetAuthDataAsync();
            ElympicsEndpoints.SetTestOverride(platform: "https://platform-b.test/api");
            var otherHost = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.CreateCalls, Is.EqualTo(3));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(first.JwtToken));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey("platform-a.test:9443", GuestLogin.DefaultSlot)), Is.EqualTo(otherPort.JwtToken));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey("platform-b.test:443", GuestLogin.DefaultSlot)), Is.EqualTo(otherHost.JwtToken));
        });

        [UnityTest]
        public IEnumerator SeparateTokensBySlot() => UniTask.ToCoroutine(async () =>
        {
            var defaultGuest = await GuestLogin.GetAuthDataAsync();
            _scope.SetSlot("3");
            var slotGuest = await GuestLogin.GetAuthDataAsync();

            Assert.That(Client.CreateCalls, Is.EqualTo(2));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey()), Is.EqualTo(defaultGuest.JwtToken));
            Assert.That(PlayerPrefs.GetString(_scope.GetAccessTokenKey("3")), Is.EqualTo(slotGuest.JwtToken));
        });

        [UnityTest]
        public IEnumerator SaveNothingForTheNewSlot() => UniTask.ToCoroutine(async () =>
        {
            _scope.SetSlot(GuestLogin.NewSlot);

            var authData = await GuestLogin.GetAuthDataAsync();

            Assert.That(authData.UserId, Is.EqualTo(UserId));
            Assert.That(Client.CreateCalls, Is.EqualTo(1));
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey()), Is.False);
            Assert.That(PlayerPrefs.HasKey(_scope.GetRefreshTokenKey()), Is.False);
            Assert.That(PlayerPrefs.HasKey(_scope.GetAccessTokenKey(GuestLogin.NewSlot)), Is.False);
            Assert.That(PlayerPrefs.HasKey(_scope.GetRefreshTokenKey(GuestLogin.NewSlot)), Is.False);
        });

        [UnityTest]
        public IEnumerator KeepOneGuestForTheSessionInTheNewSlot() => UniTask.ToCoroutine(async () =>
        {
            _scope.SetSlot(GuestLogin.NewSlot);

            var first = await GuestLogin.GetAuthDataAsync();
            var second = await GuestLogin.GetAuthDataAsync();

            Assert.That(second.JwtToken, Is.EqualTo(first.JwtToken));
            Assert.That(Client.CreateCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator DeleteTheLegacyClientSecretKey() => UniTask.ToCoroutine(async () =>
        {
            PlayerPrefs.SetString("Elympics/AuthToken", Guid.NewGuid().ToString());

            _ = await GuestLogin.GetAuthDataAsync();

            Assert.That(PlayerPrefs.HasKey("Elympics/AuthToken"), Is.False);
        });

        private static ConnectionData CreateCachedLogin(AuthData cached) => new() { AuthFromCacheData = new CachedAuthData(cached, autoRetryIfExpired: true) };

        [UnityTest]
        public IEnumerator RenewTheSavedGuestsExpiredLoginAfterARestart() => UniTask.ToCoroutine(async () =>
        {
            Client.AccessLifetime = TimeSpan.FromMinutes(-1);
            var expired = await GuestLogin.GetAuthDataAsync();
            GuestLogin.ResetState();
            GuestLogin.Client = Client;
            Client.AccessLifetime = TimeSpan.FromHours(24);

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(expired));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.UserId, Is.EqualTo(UserId));
            Assert.That(result.Value.JwtToken, Is.Not.EqualTo(expired.JwtToken));
            Assert.That(Client.RefreshCalls, Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator RefuseToRenewAnotherUsersExpiredLoginAfterARestart() => UniTask.ToCoroutine(async () =>
        {
            _ = await GuestLogin.GetAuthDataAsync();
            GuestLogin.ResetState();
            GuestLogin.Client = Client;
            var otherToken = GuestTokenFactory.CreateAccessToken(Guid.NewGuid(), TimeSpan.FromMinutes(-1));
            var other = new AuthData(Guid.NewGuid(), otherToken, AuthType.ClientSecret);

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(other));

            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo("JWT Token has expired."));
            Assert.That(Client.RefreshCalls, Is.Zero);
        });

        [UnityTest]
        public IEnumerator RejectARenewalThatSwitchesToAnotherUser() => UniTask.ToCoroutine(async () =>
        {
            Client.AccessLifetime = TimeSpan.FromMinutes(-1);
            var expired = await GuestLogin.GetAuthDataAsync();
            GuestLogin.ResetState();
            GuestLogin.Client = new FakeGuestAuthClient(Guid.NewGuid());

            var result = await new UnauthorizedStrategy().Authorize(CreateCachedLogin(expired));

            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo("JWT token has expired and the saved guest is a different user; sign in again."));
        });

        [UnityTest]
        public IEnumerator RecognizeTheLastIssuedAndSavedGuestTokensInHasIssued() => UniTask.ToCoroutine(async () =>
        {
            var foreign = new AuthData(UserId, GuestTokenFactory.NonExpiringToken, AuthType.ClientSecret);
            Assert.That(GuestLogin.HasIssued(foreign), Is.False);

            var issued = await GuestLogin.GetAuthDataAsync();

            Assert.That(GuestLogin.HasIssued(issued), Is.True);
            Assert.That(GuestLogin.HasIssued(foreign), Is.False);

            var sameUser = new AuthData(issued.UserId, GuestTokenFactory.CreateAccessToken(issued.UserId, TimeSpan.FromHours(1), issuedAt: 99), AuthType.ClientSecret);
            var otherUserId = Guid.NewGuid();
            var otherUser = new AuthData(otherUserId, GuestTokenFactory.CreateAccessToken(otherUserId, TimeSpan.FromHours(1), issuedAt: 99), AuthType.ClientSecret);
            Assert.That(GuestLogin.HasIssued(sameUser), Is.True);
            Assert.That(GuestLogin.HasIssued(otherUser), Is.False);
        });
    }
}
