#nullable enable

using System;

namespace ElympicsPlayPad.Rooms.Models
{
    public class RoomCurrency
    {
        public string Ticker { get; set; } = null!;
        public string? Address { get; set; }
        public int Decimals { get; set; }
        public string IconUrl { get; set; } = null!;

        private bool Equals(RoomCurrency other) => Ticker == other.Ticker && Address == other.Address && Decimals == other.Decimals && IconUrl == other.IconUrl;
        public override bool Equals(object? obj) => ReferenceEquals(this, obj) || (obj is RoomCurrency other && Equals(other));

        public override int GetHashCode() => HashCode.Combine(Ticker, Address, Decimals, IconUrl);

        public static bool operator ==(RoomCurrency? left, RoomCurrency? right) => Equals(left, right);

        public static bool operator !=(RoomCurrency? left, RoomCurrency? right) => !Equals(left, right);
    }
}
