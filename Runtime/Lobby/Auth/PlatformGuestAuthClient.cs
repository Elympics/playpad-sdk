using System;
using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth.Models;

#nullable enable

namespace ElympicsPlayPad.Auth
{
    /// <summary>Logs in as a guest of the Joyflick demo platform (<c>POST /auth/v2/shadow</c> and <c>/auth/v2/refresh</c>).</summary>
    internal class PlatformGuestAuthClient : IGuestAuthClient
    {
        internal static TimeSpan AuthenticationTimeout = TimeSpan.FromSeconds(30);

        private const string UnauthorizedStatusCode = "401";

        private readonly string _createGuestUrl;
        private readonly string _refreshUrl;

        public PlatformGuestAuthClient(string platformUrl)
        {
            var baseUrl = platformUrl.TrimEnd('/');
            _createGuestUrl = $"{baseUrl}/auth/v2/shadow";
            _refreshUrl = $"{baseUrl}/auth/v2/refresh";
        }

        public UniTask<Result<GuestTokens, GuestAuthError>> CreateGuestAsync(CancellationToken ct = default) => PostAsync(_createGuestUrl, null, ct);

        public UniTask<Result<GuestTokens, GuestAuthError>> RefreshAsync(string refreshToken, CancellationToken ct = default) =>
            PostAsync(_refreshUrl, new RefreshRequest { refreshToken = refreshToken }, ct);

        private static async UniTask<Result<GuestTokens, GuestAuthError>> PostAsync(string url, RefreshRequest? body, CancellationToken ct)
        {
            using var delayCts = new CancellationTokenSource();
            using var timer = delayCts.CancelAfterSlim(AuthenticationTimeout, DelayType.Realtime);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, delayCts.Token);

            var tcs = new UniTaskCompletionSource<Result<TokensResponse, Exception>>();
            ElympicsWebClient.SendPostRequest<TokensResponse>(url, body, null, result => tcs.TrySetResult(result), ct: linkedCts.Token);
            var awaited = await tcs.Task.AttachExternalCancellation(linkedCts.Token).SuppressCancellationThrow();

            ct.ThrowIfCancellationRequested();
            if (awaited.IsCanceled)
                return Fail(GuestAuthFailure.Unavailable, "Timeout.");

            var response = awaited.Result;
            if (response.IsFailure)
                return response.Error.Message.StartsWith(UnauthorizedStatusCode, StringComparison.Ordinal)
                    ? Fail(GuestAuthFailure.Rejected, "HTTP 401.")
                    : Fail(GuestAuthFailure.Unavailable, DescribeFailure(response.Error));

            var tokens = response.Value;
            return string.IsNullOrEmpty(tokens.accessToken) || string.IsNullOrEmpty(tokens.refreshToken)
                ? Fail(GuestAuthFailure.Unavailable, "The platform answered without tokens.")
                : Result<GuestTokens, GuestAuthError>.Success(new GuestTokens(tokens.accessToken, tokens.refreshToken));
        }

        // A failure message may carry the response body, so only its status prefix is kept.
        private static string DescribeFailure(Exception error)
        {
            var message = error.Message;
            var end = message.IndexOf(' ');
            return end is > 0 and <= 4 ? $"HTTP {message[..end]}." : "Request failed.";
        }

        private static Result<GuestTokens, GuestAuthError> Fail(GuestAuthFailure failure, string reason) =>
            Result<GuestTokens, GuestAuthError>.Failure(new GuestAuthError(failure, reason));

        [Serializable]
        private class RefreshRequest
        {
            public string refreshToken = string.Empty;
        }

        [Serializable]
        private class TokensResponse
        {
            public string accessToken = string.Empty;
            public string refreshToken = string.Empty;
            public bool firstLogin;
        }
    }
}
