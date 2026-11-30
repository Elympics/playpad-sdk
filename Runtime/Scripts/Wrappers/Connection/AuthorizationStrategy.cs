#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
#nullable enable

using System;
using Elympics;
using Elympics.Core.Logger;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.Auth;
using ElympicsPlayPad.Auth.Models;

namespace ElympicsPlayPad.Wrappers.Connection
{
    internal abstract class AuthorizationStrategy
    {
        public abstract UniTask<Result<AuthData?, string>> Authorize(ConnectionData data);

        protected async UniTask<Result<AuthData?, string>> AuthenticateWithCachedData(CachedAuthData data)
        {
            var cachedData = data.CachedData;
            ElympicsLogger.LogInfo($"Starting cached {cachedData.AuthType} authentication...");

            try
            {
                if (!JwtTokenUtil.IsJwtExpired(cachedData.JwtToken))
                    return Result<AuthData?, string>.Success(cachedData);
                if (data.AutoRetryIfExpired && GuestLogin.HasIssued(cachedData))
                {
                    var renewed = await AuthenticateWithAsync(cachedData.AuthType);
                    if (renewed.IsSuccess && renewed.Value is { } renewedData && renewedData.UserId != cachedData.UserId)
                        return Result<AuthData?, string>.Failure("JWT token has expired and the saved guest is a different user; sign in again.");
                    return renewed;
                }

                return Result<AuthData?, string>.Failure("JWT Token has expired.");
            }
            catch (Exception e)
            {
                throw new ElympicsException("Authentication failed. Reason:" + Environment.NewLine + e);
            }
        }

        protected async UniTask<Result<AuthData?, string>> AuthenticateWithAsync(AuthType authType)
        {
            try
            {
                return authType switch
                {
                    AuthType.ClientSecret => Result<AuthData?, string>.Success(await GuestLogin.GetAuthDataAsync()),
                    AuthType.None => Result<AuthData?, string>.Success(null),
                    _ => Result<AuthData?, string>.Failure($"Implicit authorization is not supported for the specified authentication type: {authType}."),
                };
            }
            catch (Exception e)
            {
                throw new ElympicsException("Authentication failed. Reason:" + Environment.NewLine + e);
            }
        }
    }

    internal class AuthorizedStrategy : AuthorizationStrategy
    {
        private readonly AuthData _currentAuthData;

        public AuthorizedStrategy(AuthData currentAuthData) => _currentAuthData = currentAuthData;

        public override UniTask<Result<AuthData?, string>> Authorize(ConnectionData data)
        {
            ElympicsLogger.LogWarning("Already authorized. Using existing AuthData. To change your authorization data, sign out first.");
            return UniTask.FromResult(Result<AuthData?, string>.Success(_currentAuthData));
        }
    }

    internal class UnauthorizedStrategy : AuthorizationStrategy
    {
        public override async UniTask<Result<AuthData?, string>> Authorize(ConnectionData data)
        {
            if (data.AuthFromCacheData.HasValue)
                return await AuthenticateWithCachedData(data.AuthFromCacheData.Value);
            if (data.AuthType.HasValue)
                return await AuthenticateWithAsync(data.AuthType.Value);

            return Result<AuthData?, string>.Failure("No data for authentication");
        }
    }
}
#endif
