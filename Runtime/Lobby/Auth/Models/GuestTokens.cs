namespace ElympicsPlayPad.Auth.Models
{
    internal readonly struct GuestTokens
    {
        public GuestTokens(string accessToken, string refreshToken)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
        }

        public string AccessToken { get; }
        public string RefreshToken { get; }
    }
}
