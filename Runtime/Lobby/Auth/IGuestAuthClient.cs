using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth.Models;

namespace ElympicsPlayPad.Auth
{
    internal interface IGuestAuthClient
    {
        UniTask<Result<GuestTokens, GuestAuthError>> CreateGuestAsync(CancellationToken ct = default);

        UniTask<Result<GuestTokens, GuestAuthError>> RefreshAsync(string refreshToken, CancellationToken ct = default);
    }
}
