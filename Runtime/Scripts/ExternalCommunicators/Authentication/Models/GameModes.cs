#nullable enable
using System;

namespace ElympicsPlayPad.ExternalCommunicators.Authentication.Models
{
    internal static class GameModes
    {
        internal const string Standard = "standard";

        /// <summary>The host replays a recorded match in the game; see <c>Documentation~/replay-control.md</c>.</summary>
        internal const string Replay = "replay";

        /// <returns>The trimmed mode, or <c>null</c> for the standard flow (missing, blank or "standard").</returns>
        internal static string? Normalize(string? gameMode)
        {
            var trimmed = gameMode?.Trim();
            return string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, Standard, StringComparison.Ordinal)
                ? null
                : trimmed;
        }
    }
}
