using System;
using System.Globalization;
using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth.Models;

#nullable enable

namespace ElympicsPlayPad.Auth
{
    /// <summary>Logs in as a guest of the JoyFlick platform (<c>POST /auth/v2/shadow</c> and <c>/auth/v2/refresh</c>).</summary>
    internal class PlatformGuestAuthClient : IGuestAuthClient
    {
        internal static TimeSpan AuthenticationTimeout = TimeSpan.FromSeconds(30);

        private readonly string _createGuestUrl;
        private readonly string _refreshUrl;

        public PlatformGuestAuthClient(string platformUrl)
        {
            var baseUrl = platformUrl.TrimEnd('/');
            _createGuestUrl = $"{baseUrl}/auth/v2/shadow";
            _refreshUrl = $"{baseUrl}/auth/v2/refresh";
        }

        public UniTask<Result<GuestTokens, GuestAuthError>> CreateGuestAsync(CancellationToken ct = default) => PostAsync(_createGuestUrl, null, false, ct);

        public UniTask<Result<GuestTokens, GuestAuthError>> RefreshAsync(string refreshToken, CancellationToken ct = default) =>
            PostAsync(_refreshUrl, new RefreshRequest { refreshToken = refreshToken }, true, ct);

        private static async UniTask<Result<GuestTokens, GuestAuthError>> PostAsync(string url, RefreshRequest? body, bool isRefresh, CancellationToken ct)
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
                return Fail(ClassifyFailure(response.Error.Message, isRefresh), DescribeFailure(response.Error));

            var tokens = response.Value;
            return string.IsNullOrEmpty(tokens.accessToken) || string.IsNullOrEmpty(tokens.refreshToken)
                ? Fail(GuestAuthFailure.Unavailable, "The platform answered without tokens.")
                : Result<GuestTokens, GuestAuthError>.Success(new GuestTokens(tokens.accessToken, tokens.refreshToken));
        }

        // Creating a guest sends no credentials, so only 401 counts as a refusal there. A refresh token the platform
        // refuses with any other 4xx but 408 and 429 is as good as gone.
        internal static GuestAuthFailure ClassifyFailure(string message, bool isRefresh)
        {
            if (!TryParseStatus(message, out var status))
                return GuestAuthFailure.Unavailable;
            var isRejected = isRefresh ? status is >= 400 and < 500 and not 408 and not 429 : status == 401;
            return isRejected ? GuestAuthFailure.Rejected : GuestAuthFailure.Unavailable;
        }

        // A failure message may carry the response body after its first line, so only the status is kept. Without a
        // response (status 0) there is no body, and the first line also names the transport error.
        private static string DescribeFailure(Exception error)
        {
            var message = error.Message;
            if (!TryParseStatus(message, out var status))
                return "Request failed.";
            if (status != 0)
                return $"HTTP {status}.";
            var lineEnd = message.IndexOf('\n');
            var firstLine = lineEnd < 0 ? message : message.Substring(0, lineEnd);
            var detailStart = firstLine.IndexOf(" - ", StringComparison.Ordinal);
            var detail = detailStart < 0 ? string.Empty : firstLine.Substring(detailStart + 3).Trim();
            return detail.Length == 0 ? "HTTP 0." : $"HTTP 0 ({detail}).";
        }

        private static bool TryParseStatus(string message, out int status)
        {
            var end = message.IndexOf(' ');
            status = 0;
            return end > 0 && int.TryParse(message.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out status);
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
        }
    }
}
