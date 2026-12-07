using System;

namespace ElympicsPlayPad.Auth.Models
{
    [Serializable]
    internal class JwtTokenPayload
    {
        public string nameid;
        public long nbf;
        public long exp;
        public long iat;
    }
}
