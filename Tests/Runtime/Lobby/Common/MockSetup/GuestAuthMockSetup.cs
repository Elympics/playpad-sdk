#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;
using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth;
using ElympicsPlayPad.Auth.Models;
using ElympicsPlayPad.Wrappers;
using UnityEngine;

namespace ElympicsPlayPad.Tests.Lobby.Common.MockSetup
{
    internal static class GuestTokenFactory
    {
        /// <summary>A none-alg (but valid) token with exp set to year 2288.</summary>
        public const string NonExpiringToken = "eyJhbGciOiJub25lIn0.eyJleHAiOjEwMDM5OTk5OTk5fQ.";

        /// <summary>A none-alg token with exp set to 1970.</summary>
        public const string ExpiredToken = "eyJhbGciOiJub25lIn0.eyJleHAiOjF9.";

        public static string CreateAccessToken(Guid userId, TimeSpan lifetime, long issuedAt = 0, string authType = "client-secret", bool includeUserId = true)
        {
            var expiresAt = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
            var nameId = includeUserId ? $"\"nameid\":\"{userId}\"," : string.Empty;
            var payload = $"{{{nameId}\"auth-type\":\"{authType}\",\"aud\":\"lobby\",\"iat\":{issuedAt},\"exp\":{expiresAt}}}";
            return $"{EncodeBase64Url("{\"alg\":\"none\"}")}.{EncodeBase64Url(payload)}.";
        }

        private static string EncodeBase64Url(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Plays the platform without any request. Every issued access token differs.</summary>
    internal sealed class FakeGuestAuthClient : IGuestAuthClient
    {
        private int _issuedCount;

        public FakeGuestAuthClient(Guid userId) => UserId = userId;

        public Guid UserId { get; }
        public TimeSpan AccessLifetime { get; set; } = TimeSpan.FromHours(24);
        public string AuthTypeClaim { get; set; } = "client-secret";
        public bool IncludeUserId { get; set; } = true;
        public string? AccessTokenOverride { get; set; }
        public GuestAuthFailure? CreateFailure { get; set; }
        public GuestAuthFailure? RefreshFailure { get; set; }
        public int CreateCalls { get; private set; }
        public int RefreshCalls => RefreshedWith.Count;
        public List<string> RefreshedWith { get; } = new();

        /// <summary>When set, requests complete only after it is resolved.</summary>
        public UniTaskCompletionSource? Gate { get; set; }

        public async UniTask<Result<GuestTokens, GuestAuthError>> CreateGuestAsync(CancellationToken ct = default)
        {
            CreateCalls++;
            if (Gate != null)
                await Gate.Task;
            return CreateResult(CreateFailure, "created");
        }

        public async UniTask<Result<GuestTokens, GuestAuthError>> RefreshAsync(string refreshToken, CancellationToken ct = default)
        {
            RefreshedWith.Add(refreshToken);
            if (Gate != null)
                await Gate.Task;
            return CreateResult(RefreshFailure, "rotated");
        }

        public string CreateAccessToken(TimeSpan lifetime) => GuestTokenFactory.CreateAccessToken(UserId, lifetime, ++_issuedCount, AuthTypeClaim, IncludeUserId);

        private Result<GuestTokens, GuestAuthError> CreateResult(GuestAuthFailure? failure, string refreshTokenKind)
        {
            if (failure is { } kind)
                return Result<GuestTokens, GuestAuthError>.Failure(new GuestAuthError(kind, kind.ToString()));
            return Result<GuestTokens, GuestAuthError>.Success(new GuestTokens(AccessTokenOverride ?? CreateAccessToken(AccessLifetime), $"refresh-{refreshTokenKind}-{_issuedCount}"));
        }
    }

    /// <summary>Points <see cref="GuestLogin"/> at a fake platform and deletes every PlayerPrefs key it wrote on dispose.</summary>
    internal sealed class GuestLoginTestScope : IDisposable
    {
        public const string PlatformUrl = "https://platform-a.test:8443/api";
        public const string PlatformHostPort = "platform-a.test:8443";

        private readonly List<string> _keys = new();

        public GuestLoginTestScope(Guid userId, string? slot = null)
        {
            Client = new FakeGuestAuthClient(userId);
            ElympicsEndpoints.SetTestOverride(platform: PlatformUrl);
            SetSlot(slot);
            GuestLogin.ResetState();
            GuestLogin.Client = Client;
            _ = GetAccessTokenKey(GuestLogin.DefaultSlot);
            if (slot != null)
                _ = GetAccessTokenKey(slot);
        }

        public FakeGuestAuthClient Client { get; }

        public string GetAccessTokenKey(string slot = GuestLogin.DefaultSlot) => GetAccessTokenKey(PlatformHostPort, slot);

        public string GetRefreshTokenKey(string slot = GuestLogin.DefaultSlot) => GetRefreshTokenKey(PlatformHostPort, slot);

        public string GetAccessTokenKey(string hostPort, string slot) => TrackKeys(hostPort, slot).access;

        public string GetRefreshTokenKey(string hostPort, string slot) => TrackKeys(hostPort, slot).refresh;

        public void SetSlot(string? slot)
        {
            var env = new Hashtable();
            if (slot != null)
                env["ELYMPICS_GUEST_SLOT"] = slot;
            _ = ApplicationParameters.Parameters.Initialize(env, Array.Empty<string>(), new NameValueCollection(), new NameValueCollection());
        }

        public void SaveTokens(string accessToken, string refreshToken, string slot = GuestLogin.DefaultSlot)
        {
            PlayerPrefs.SetString(GetAccessTokenKey(slot), accessToken);
            PlayerPrefs.SetString(GetRefreshTokenKey(slot), refreshToken);
        }

        public void Dispose()
        {
            foreach (var key in _keys)
                PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey("Elympics/AuthToken");
            PlayerPrefs.Save();
            GuestLogin.ResetState();
            ElympicsEndpoints.ClearTestOverride();
            _ = ApplicationParameters.InitializeParameters();
        }

        private (string access, string refresh) TrackKeys(string hostPort, string slot)
        {
            var access = $"{GuestLogin.KeyPrefix}{hostPort}/{slot}/AccessToken";
            var refresh = $"{GuestLogin.KeyPrefix}{hostPort}/{slot}/RefreshToken";
            if (!_keys.Contains(access))
                _keys.AddRange(new[] { access, refresh });
            return (access, refresh);
        }
    }
}
