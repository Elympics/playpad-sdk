# Offline game modes

The host (for example JoyFlick) can launch your game in a mode that has no match, such as an onboarding run for a new guest. PlayPad passes that mode to the game and stops the session before authentication, so the game can run its offline content.

## `gameMode` values

The host sends `gameMode` in the handshake response.

| Value | Meaning |
|---|---|
| missing, empty, blank or `standard` | The standard online flow. Nothing changes. |
| anything else, for example `onboarding` or `onboarding_ghost` | An offline mode. The value is trimmed and compared case-sensitively. |

A game that doesn't know an offline value should start nothing and log an error.

`replay` is handled by PlayPad itself: it starts a snapshot replay the host asks for. A game must start nothing for `replay`. Without a `replay` case it takes the path above: that is right because PlayPad runs the replay, and its error line is expected. See [replay-control.md](replay-control.md).

## What the session does in an offline mode

`SessionManager.AuthenticateFromExternalAndConnect()` runs the handshake, then returns normally:

- It does not authenticate, look up the region, start matchmaking or the lobby, or watch for authentication changes.
- `ISessionManager.IsOffline` is `true` and `ISessionManager.GameMode` holds the mode.
- `CurrentSession` is set before `FinishSessionInfoUpdate`, from the handshake, but it isn't authenticated:
  - It carries the handshake's `UserPrefs` (JoyFlick lists the site language first), `IsMobile`, `LaunchMode`, `Environment`, `Capabilities`, `Features` and the host's closest region. When the host sends none, the session manager's `fallbackRegion` is used, because nothing is pinged offline.
  - Its `AuthData` is empty: `UserId` is `Guid.Empty`, `JwtToken` is empty and `AuthType` is `None`, so `IsAuthorized()` returns `false`. It has no wallets.
  - So code that treats a session as a signed-in player must check `IsOffline` or `IsAuthorized()` first.
- `FinishSessionInfoUpdate` is raised once, and a second call to `AuthenticateFromExternalAndConnect()` still throws "already initialized".
- `ConnectedWithPlayPad` is `true`, so code that skips `AuthenticateFromExternalAndConnect()` when already connected (for example after reloading a scene) must still check `IsOffline`.
- In WebGL, `IExternalAuthenticator.ChangeRegion` throws a `SessionmanagerException` offline. Nothing would raise `FinishSessionInfoUpdate` again, so the wait for it would never end.
  In the Editor and standalone builds `ChangeRegion` completes, and the session manager ignores the region update.

What keeps working: the heartbeat (it starts with the handshake), `HideSplashScreen`, breadcrumbs and `Quit`.

```csharp
await sessionManager.AuthenticateFromExternalAndConnect();
var languages = sessionManager.CurrentSession?.UserPrefs.Languages; // in both flows
if (sessionManager.IsOffline)
{
    RunOfflineContent(sessionManager.GameMode!);
    return;
}
```

## Your game's part

The game runs the offline content itself, in one process, and ends it by sending `Quit` with the score: `PlayPadCommunicator.Instance!.LobbyCommunicator?.Quit(new QuitArgs { Score = ... })`. The host decides what happens next.

Guests get an empty `jwt` from the host. An offline mode never asks for authentication, so this doesn't fail. In the standard flow an empty `jwt` still fails as before.

## Developer override

In the Editor and non-WebGL players, the `ELYMPICS_GAME_MODE` launch parameter replaces the handshake's game mode. Use it to try an offline mode without a host:

| Source | Name |
|---|---|
| Environment variable | `ELYMPICS_GAME_MODE` |
| Command-line argument | `--elympics-game-mode=onboarding` |

A non-blank value wins and goes through the same normalisation, so `standard` forces the online flow. The override is ignored in WebGL players.

## Testing in a WebGL build

The bundled `ElympicsLobby` WebGL template (v0.7.0 and later) can send a `gameMode` in its handshake, but only in local mode, and the URL cannot set it. A built template always has its config injected, and then the page reads only `region` and `queue` from the URL, so `?gameMode=` and `?localMode=` are ignored in every Unity build.

To start the offline flow:

1. On the template page, open Game Config and tick `localMode`.
2. Enter `onboarding` (or `onboarding_ghost`) in the `gameMode` field.
3. Apply and reload.

The settings are saved in the browser's localStorage, separately for each game ID and build. Without a `gameMode`, or with `standard`, the standard flow runs.

`localMode` also switches to the local identity and the local Agones mock (`ws://localhost:9200`) for standard matches. To test the real standard flow, untick `localMode`; entering `standard` alone isn't enough.
