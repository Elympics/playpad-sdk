using System;
using System.Text;
using ElympicsPlayPad.Auth.Models;
using UnityEngine;

namespace ElympicsPlayPad.Auth
{
    internal static class JwtTokenUtil
    {
        public static bool IsJwtExpired(string cachedDataJwtToken) => GetTimeLeft(cachedDataJwtToken) < TimeSpan.Zero;

        public static TimeSpan GetTimeLeft(string jwtToken) => TimeSpan.FromSeconds(ReadPayload(jwtToken).exp - DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        public static JwtTokenPayload ReadPayload(string jwtToken)
        {
            var split = jwtToken.Split('.');
            if (split.Length != 3)
                throw new ArgumentException("Token must consist from 3 delimited by dot parts");

            var payloadData = Base64Url.Decode(split[1]);
            var data = Encoding.UTF8.GetString(payloadData);
            return JsonUtility.FromJson<JwtTokenPayload>(data);
        }
    }
}
