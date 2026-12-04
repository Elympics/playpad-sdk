#nullable enable
#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
using System;
using System.Collections.Generic;
using System.Threading;
using Elympics;
using Elympics.Core.Logger;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.Auth;
using ElympicsPlayPad.Auth.Models;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Utility;
using ElympicsPlayPad.JWT.Extensions;
using UnityEngine;

namespace ElympicsPlayPad.Wrappers
{
    /// <summary>
    /// The platform guest login shared by <see cref="DefaultElympicsLobbyWrapper"/> and the standalone authenticator, so both log in as the same user.
    /// Tokens are kept in PlayerPrefs per platform host, port and slot (<c>ELYMPICS_GUEST_SLOT</c>, the Multiplayer Play Mode player name, or <c>default</c>).
    /// </summary>
    internal static class GuestLogin
    {
        /// <summary>Slot value that logs in as a fresh guest on every process start and saves nothing.</summary>
        internal const string NewSlot = "new";
        internal const string DefaultSlot = "default";
        internal const string KeyPrefix = "Elympics/Guest/";
        internal const string OtherUserRenewalError = "JWT token has expired and the saved guest is a different user; sign in again.";

        private const string LegacyKeyBase = "Elympics/AuthToken";
        private const string AccessTokenKeySuffix = "AccessToken";
        private const string RefreshTokenKeySuffix = "RefreshToken";

        private static readonly TimeSpan MinimumRemainingLifetime = TimeSpan.FromMinutes(5);

        /// <summary>Replaced by tests. When null, the client for <see cref="ElympicsEndpoints.Platform"/> is used.</summary>
        internal static IGuestAuthClient? Client { get; set; }

        private static string? lastIssuedJwt;
        private static GuestTokens? sessionTokens;
        private static bool legacyKeysDeleted;
        private static readonly Dictionary<string, UniTaskCompletionSource<AuthData>> InFlightLogins = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetState()
        {
            Client = null;
            lastIssuedJwt = null;
            sessionTokens = null;
            legacyKeysDeleted = false;
            InFlightLogins.Clear();
        }

        /// <summary>True if <paramref name="authData"/> holds the JWT this class issued last, or belongs to the guest saved for the current platform and slot.</summary>
        internal static bool HasIssued(AuthData authData)
        {
            if (lastIssuedJwt != null && authData.JwtToken == lastIssuedJwt)
                return true;
#if !UNITY_WEBGL || UNITY_EDITOR
            return IsSavedGuest(authData.JwtToken);
#else
            return false;
#endif
        }

        internal static UniTask<AuthData> GetAuthDataAsync(CancellationToken ct = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return UniTask.FromException<AuthData>(new ElympicsException(ExternalCommunicators.Authentication.StandaloneAuthenticationCommunicator.WebGLUnavailableMessage));
#else
            return LogInAsync(ct);
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private static async UniTask<AuthData> LogInAsync(CancellationToken ct)
        {
            DeleteLegacyKeys();

            var platformUri = new Uri(ElympicsEndpoints.Platform);
            var slot = ResolveSlot();
            var keyBase = CreateKeyBase(platformUri, slot);

            if (!InFlightLogins.TryGetValue(keyBase, out var login))
            {
                login = new UniTaskCompletionSource<AuthData>();
                InFlightLogins[keyBase] = login;
                RunLoginAsync(login, platformUri, keyBase, slot != NewSlot).Forget();
            }

            return await login.Task.AttachExternalCancellation(ct);
        }

        private static async UniTaskVoid RunLoginAsync(UniTaskCompletionSource<AuthData> login, Uri platformUri, string keyBase, bool isSaved)
        {
            try
            {
                _ = login.TrySetResult(await ExecuteLoginAsync(platformUri, keyBase, isSaved));
            }
            catch (Exception e)
            {
                _ = login.TrySetException(e);
            }
            finally
            {
                if (InFlightLogins.TryGetValue(keyBase, out var current) && current == login)
                    _ = InFlightLogins.Remove(keyBase);
            }
        }

        private static async UniTask<AuthData> ExecuteLoginAsync(Uri platformUri, string keyBase, bool isSaved)
        {
            var ct = CancellationToken.None;
            var client = Client ?? new PlatformGuestAuthClient(ElympicsEndpoints.Platform);

            var stored = isSaved ? LoadTokens(keyBase) : sessionTokens;
            if (stored is { } current)
            {
                if (HasEnoughLifetime(current.AccessToken))
                {
                    if (TryCreateAuthData(current.AccessToken, out var storedAuthData))
                        return storedAuthData;
                    ClearTokens(keyBase, isSaved);
                }
                else if (!string.IsNullOrEmpty(current.RefreshToken))
                {
                    var refreshed = await client.RefreshAsync(current.RefreshToken, ct);
                    if (refreshed.IsSuccess)
                        return SaveAndCreateAuthData(refreshed.Value, keyBase, isSaved);
                    if (refreshed.Error.Failure == GuestAuthFailure.Unavailable)
                    {
                        if (!IsExpired(current.AccessToken) && TryCreateAuthData(current.AccessToken, out var stillValid))
                        {
                            ElympicsLogger.LogWarning($"Guest token refresh failed ({refreshed.Error.Reason}); using the stored token until it expires.");
                            return stillValid;
                        }
                        throw CreateUnreachableException(platformUri, refreshed.Error.Reason);
                    }
                    ElympicsLogger.LogWarning($"{platformUri.Host} refused the saved guest's refresh token ({refreshed.Error.Reason}); logging in as a new guest.");
                }
            }

            var created = await client.CreateGuestAsync(ct);
            if (created.IsSuccess)
                return SaveAndCreateAuthData(created.Value, keyBase, isSaved);
            throw created.Error.Failure == GuestAuthFailure.Unavailable
                ? CreateUnreachableException(platformUri, created.Error.Reason)
                : new ElympicsException($"Guest login failed: {platformUri.Host} rejected the request ({created.Error.Reason}). Fix: check Preferences → Elympics / ELYMPICS_PLATFORM.");
        }

        private static string CreateKeyBase(Uri platformUri, string slot) => $"{KeyPrefix}{platformUri.Host}:{platformUri.Port}/{slot}/";

        private static bool IsSavedGuest(string jwt)
        {
            try
            {
                var slot = ResolveSlot();
                var saved = slot == NewSlot ? sessionTokens : LoadTokens(CreateKeyBase(new Uri(ElympicsEndpoints.Platform), slot));
                if (saved is not { } tokens || tokens.AccessToken.Length == 0)
                    return false;
                var userId = JwtTokenUtil.ReadPayload(jwt).nameid;
                return !string.IsNullOrEmpty(userId) && userId == JwtTokenUtil.ReadPayload(tokens.AccessToken).nameid;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string ResolveSlot()
        {
            var parameterValue = ApplicationParameters.Parameters.GuestSlot.GetValue();
            if (!string.IsNullOrEmpty(parameterValue))
                return parameterValue!;
            return PlayModeInstance.PlayerName ?? DefaultSlot;
        }

        private static GuestTokens? LoadTokens(string keyBase)
        {
            var accessToken = PlayerPrefs.GetString(keyBase + AccessTokenKeySuffix, string.Empty);
            var refreshToken = PlayerPrefs.GetString(keyBase + RefreshTokenKeySuffix, string.Empty);
            return accessToken.Length == 0 && refreshToken.Length == 0 ? null : new GuestTokens(accessToken, refreshToken);
        }

        private static void ClearTokens(string keyBase, bool isSaved)
        {
            if (isSaved)
            {
                PlayerPrefs.DeleteKey(keyBase + AccessTokenKeySuffix);
                PlayerPrefs.DeleteKey(keyBase + RefreshTokenKeySuffix);
                PlayerPrefs.Save();
            }
            else
                sessionTokens = null;
        }

        private static bool TryCreateAuthData(string accessToken, out AuthData authData)
        {
            try
            {
                authData = CreateAuthData(accessToken);
                return true;
            }
            catch (Exception)
            {
                authData = default!;
                return false;
            }
        }

        private static AuthData SaveAndCreateAuthData(GuestTokens tokens, string keyBase, bool isSaved)
        {
            var authData = CreateAuthData(tokens.AccessToken);
            if (isSaved)
            {
                PlayerPrefs.SetString(keyBase + AccessTokenKeySuffix, tokens.AccessToken);
                PlayerPrefs.SetString(keyBase + RefreshTokenKeySuffix, tokens.RefreshToken);
                PlayerPrefs.Save();
            }
            else
                sessionTokens = tokens;
            return authData;
        }

        private static bool HasEnoughLifetime(string accessToken)
        {
            try
            {
                return JwtTokenUtil.GetTimeLeft(accessToken) > MinimumRemainingLifetime;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsExpired(string accessToken)
        {
            try
            {
                return JwtTokenUtil.IsJwtExpired(accessToken);
            }
            catch (Exception)
            {
                return true;
            }
        }

        private static AuthData CreateAuthData(string accessToken)
        {
            Guid userId;
            try
            {
                userId = new Guid(JwtTokenUtil.ReadPayload(accessToken).nameid);
            }
            catch (Exception e)
            {
                throw CreateInvalidClaimException("nameid", e);
            }

            AuthType authType;
            try
            {
                authType = AuthTypeRawUtility.ConvertToAuthType(accessToken.ExtractUnityPayloadFromJwt().authType!);
            }
            catch (Exception e)
            {
                throw CreateInvalidClaimException("auth-type", e);
            }

            lastIssuedJwt = accessToken;
            return new AuthData(userId, accessToken, authType);
        }

        private static ElympicsException CreateInvalidClaimException(string claim, Exception inner) =>
            new($"Guest login failed: the access token has no valid {claim} claim. Fix: check that ELYMPICS_PLATFORM points at the JoyFlick platform API.", inner);

        private static ElympicsException CreateUnreachableException(Uri platformUri, string reason) =>
            new($"Guest login failed: {platformUri.Host} unreachable or failed ({reason}). Fix: check the network or Preferences → Elympics / ELYMPICS_PLATFORM.");

        private static void DeleteLegacyKeys()
        {
            if (legacyKeysDeleted)
                return;
            legacyKeysDeleted = true;
            DeleteKeyIfPresent(LegacyKeyBase);
            if (PlayModeInstance.PlayerName is { } playerName)
                DeleteKeyIfPresent($"{LegacyKeyBase}_{playerName}");
        }

        private static void DeleteKeyIfPresent(string key)
        {
            if (PlayerPrefs.HasKey(key))
                PlayerPrefs.DeleteKey(key);
        }
#endif
    }
}
#endif
