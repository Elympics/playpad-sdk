namespace ElympicsPlayPad.Auth.Models
{
    internal enum GuestAuthFailure
    {
        /// <summary>The platform refused the request: HTTP 401 when creating a guest; any 4xx but 408 and 429 on a refresh, whose token is then unknown, used up or expired.</summary>
        Rejected,

        /// <summary>No answer or an unexpected one: network error, timeout, other HTTP status.</summary>
        Unavailable,
    }

    internal readonly struct GuestAuthError
    {
        public GuestAuthError(GuestAuthFailure failure, string reason)
        {
            Failure = failure;
            Reason = reason;
        }

        public GuestAuthFailure Failure { get; }

        /// <summary>Never contains tokens.</summary>
        public string Reason { get; }
    }
}
