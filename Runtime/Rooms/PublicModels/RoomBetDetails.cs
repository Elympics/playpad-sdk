#nullable enable

using System;
using Elympics.Util;

namespace ElympicsPlayPad.Rooms.Models
{
    public record RoomBetDetails(string BetValueRaw, RoomCoin Coin, RollingBet? RollingBet)
    {
        public decimal BetValue => RawCoinConverter.FromRaw(BetValueRaw, Coin.Currency.Decimals);

        public virtual bool Equals(RoomBetDetails? other) => other != null && BetValueRaw == other.BetValueRaw && Coin.Equals(other.Coin);

        public override int GetHashCode() => HashCode.Combine(BetValue, Coin);

        public override string ToString() => $"${nameof(BetValue)}:{BetValue}{Environment.NewLine}"
                                             + $"{nameof(Coin)}: Id: {Coin.CoinId} | Ticker: {Coin.Currency.Ticker} | ChainType: {Coin.Chain.Type}";
    }
}
