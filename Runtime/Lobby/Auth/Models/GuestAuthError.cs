namespace ElympicsPlayPad.Auth.Models
{
    internal enum GuestAuthFailure
    {
        /// <summary>The platform answered HTTP 401: the refresh token is unknown, used up or expired.</summary>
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
