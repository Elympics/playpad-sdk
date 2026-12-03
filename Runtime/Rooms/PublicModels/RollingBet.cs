#nullable enable

using System;

namespace ElympicsPlayPad.Rooms.Models
{
    public record RollingBet(Guid RollingBetId, int? NumberOfPlayers, string EntryFee, string Prize)
    {
        public virtual bool Equals(RollingBet? other) => RollingBetId == other?.RollingBetId;
        public override int GetHashCode() => RollingBetId.GetHashCode();
    }
}
