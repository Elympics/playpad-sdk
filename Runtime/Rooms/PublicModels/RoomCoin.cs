#nullable enable

using System;

namespace ElympicsPlayPad.Rooms.Models
{
    public class RoomCoin
    {
        public Guid CoinId { get; set; }
        public RoomChain Chain { get; set; }
        public RoomCurrency Currency { get; set; }

        private bool Equals(RoomCoin other) => CoinId.Equals(other.CoinId) && Chain.Equals(other.Chain) && Currency.Equals(other.Currency);
        public override bool Equals(object? obj) => ReferenceEquals(this, obj) || (obj is RoomCoin other && Equals(other));

        public override int GetHashCode() => HashCode.Combine(CoinId, Chain, Currency);

        public static bool operator ==(RoomCoin? left, RoomCoin? right) => Equals(left, right);

        public static bool operator !=(RoomCoin? left, RoomCoin? right) => !Equals(left, right);
    }
}
