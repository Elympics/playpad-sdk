#nullable enable

using System;
using System.Collections.Generic;
using Elympics;

namespace ElympicsPlayPad.Rooms.Models
{
    public record MatchDetails(
        IReadOnlyList<Guid> MatchedPlayersId,
        string WebServerAddress,
        string UserSecret,
        byte[] GameEngineData,
        float[] MatchmakerData)
    {
        public virtual bool Equals(MatchDetails? other)
        {
            if (other is null)
                return false;
            if (ReferenceEquals(this, other))
                return true;
            return MatchedPlayersId.SequenceEqualNullable(other.MatchedPlayersId)
                && WebServerAddress == other.WebServerAddress
                && UserSecret == other.UserSecret
                && GameEngineData.SequenceEqualNullable(other.GameEngineData)
                && MatchmakerData.SequenceEqualNullable(other.MatchmakerData);
        }

        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        public override string ToString() => $"{nameof(MatchedPlayersId)}:{Environment.NewLine}\t{string.Join(Environment.NewLine + "\t", MatchedPlayersId ?? new List<Guid>())}{Environment.NewLine}"
            + $"{nameof(WebServerAddress)}:{WebServerAddress}{Environment.NewLine}"
            + $"{nameof(GameEngineData)}:{GameEngineData?.Length}{Environment.NewLine}"
            + $"{nameof(MatchmakerData)}:{MatchmakerData?.Length}{Environment.NewLine}";

        public override int GetHashCode()
        {
            var hashCode = new HashCode();
            hashCode.Add(MatchedPlayersId.Count);
            hashCode.Add(WebServerAddress);
            hashCode.Add(UserSecret);
            hashCode.Add(GameEngineData.Length);
            hashCode.Add(MatchmakerData.Length);
            return hashCode.ToHashCode();
        }
    }
}
