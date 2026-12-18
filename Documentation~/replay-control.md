# Replay control

A host page (for example a match viewer) can play, stop, seek and change the speed of a snapshot replay inside the game's iframe, and gets live reports back. PlayPad implements the game side of replay control protocol 3, on top of the SDK's `ReplayController`. For the URL and handshake ways the game writes no code: in the handshake path it gets the offline mode `replay` and, like for any offline value it doesn't know, starts nothing (see [offline-game-modes.md](offline-game-modes.md)).

## Ways in

Every way gives the host the same reports, except when the replay fails (see `ended` (gave up) below).

| Launch | How it starts | Starts |
|---|---|---|
| URL | The page opens the game with `elympicsLaunchMode=snapshotReplay` and the SDK's replay parameters. The game's own bootstrap launches it. | Playing |
| Handshake | The handshake carries `gameMode: "replay"`. PlayPad itself requests the files, downloads and loads them, and launches the replay, without the game. | Paused |
| Game | The game starts a replay itself with the SDK's `ElympicsMatchLauncher.Instance.LaunchSnapshotReplayAsync`, outside the `replay` offline mode. PlayPad attaches to every replay the SDK starts. | Playing |

Each started replay sends its own `loaded`. After `ended` with `why: "gave-up"` the run is closed for good: PlayPad doesn't report later launches (the replay still plays, but the page gets nothing for it) and doesn't answer commands. A release (see `ended` (gave up) below) doesn't close the run: a later launch sends its own `loaded`. A replay the game starts itself that fails to start sends the page no replay report (the game gets the failed launch result).

The handshake path is an offline mode (see [offline-game-modes.md](offline-game-modes.md)): no authentication, matchmaking or lobby. After the handshake, PlayPad sends `GetReplayFiles {}` and the host answers

```json
{ "framesFile": "https://...", "shownUserId"?: "<guid>", "shownPlayerIndex"?: 0, "protocolVersions": [3] }
```

`shownUserId` and `shownPlayerIndex` are optional, and they pick the player to watch: the player with that user ID, else the one with that index, else the lowest-numbered human player.

- `shownUserId` means only a user ID. A GUID is passed on. Missing or blank means none. Anything else (including `0` or `1`) logs a warning and counts as none: it is never read as a player index, and it never makes PlayPad give up.
- `shownPlayerIndex` is an integer. Missing, `null`, blank or negative means none; `0` is player 0. Anything that is not an integer (`true`, `"abc"`, `1.5`) logs a warning and counts as none.

PlayPad sends the request right after the handshake (the host waits 20 s for it) and waits 30 s for the answer. PlayPad gives up, with a reason, when the request fails or gets no answer in 30 s, `framesFile` is missing, `protocolVersions` lacks `3`, the download fails or takes longer than 60 s, or the SDK refuses the replay.

### Frames file download

- WebGL: a `fetch` in `PlayPadReplayFiles.jslib`. A gzipped file (bytes `1F 8B`) is decompressed with `DecompressionStream`.
- Editor and standalone players: `UnityWebRequest` on `http(s)` URLs. A gzipped file gives up with a reason there.

## Messages

Commands go from the page to the game as the web event `ReplayCommand`, whose `message` is a JSON string. Reports go from the game to the page as the void message `ReplayReport`, whose payload is the report object.

### Commands

```json
{ "n": 1, "kind": "play" }
{ "n": 2, "kind": "stop" }
{ "n": 3, "kind": "move", "to": 1234 }
{ "n": 4, "kind": "move", "progress": 0.5 }
{ "n": 5, "kind": "speed", "speed": 2 }
```

- `n` is a whole number from 1 up, chosen by the page, and echoed in the answer. A command with an invalid `n` is dropped and logged.
- `move` needs exactly one of `to` (a whole tick) or `progress`. `0` counts as given.
- Allowed speeds are 0.25, 0.5, 1, 2, 4 and 8.
- Commands that arrive before the first `loaded` are queued (up to 256) and answered after it. Past 256 each one is refused at once. If the replay gives up instead, the queued ones get no answer. If a replay the game starts fails to start, they stay queued, and a later launch answers them after its `loaded`.

### Reports

| Kind | Shape | When |
|---|---|---|
| `loaded` | `{"kind":"loaded","version":3,"unit":"tick","commands":["play","stop","move","speed"],"first":…,"last":…,"mark":…\|null,"cut":…\|null,"tickMs":…,"facts":{"gameId","matchId","versionId","versionName","shownUserId"},"firstProgress":…}` | Once per started replay, when it is ready |
| `position` | `{"kind":"position","at":…,"playing":…,"speed":…,"drawing":…,"progress":…}` plus `"moved":true` after a move | After `loaded`, after a command that changed something, every 250 ms of real time while playing, once when playing stops, while paused when `drawing` or `at` change, and, if it was playing, once as `playing:false` when the SDK releases the controller |
| `done` | `{"kind":"done","n":…}` | A command was carried out. Comes before its `position` |
| `refused` | `{"kind":"refused","n":…,"reason":"…"}` | A command was not carried out. Gets no `position` of its own. After a release it follows the `playing:false` position |
| `ended` | `{"kind":"ended","why":"last"\|"cut","at":…}` | The replay reached its last or cut tick. One per loaded replay, then `position {playing:false}`. A later visit to the end after a seek back sends only `position {playing:false}` |
| `ended` (gave up) | `{"kind":"ended","why":"gave-up","at":null,"reason":"…"}` | The replay could not start on the URL or handshake path, so it replaces `loaded`; or it failed after `loaded` on the handshake path, and then `at` is the tick it stopped at. After it the run is closed (see [Ways in](#ways-in)). A replay that fails after start on the URL or game path, or is torn down after start without a failure (match end, return to boot) on any path, only releases the controller: the page gets `position {playing:false}` if it was playing, and later commands get `refused "the replay is closed"` until a later launch sends a new `loaded` |

Ticks and `n` are integers. `tickMs`, `speed` and `progress` are numbers. `mark`, `cut` and `at` are `null` when absent. `moved` is only ever `true`.

## Declaring support

The WebGL post-process step writes `replayControlProtocols: [3]` into `<output folder name>.elympicsmeta.json` in the build's `Build/` folder (`Build.elympicsmeta.json` when the output folder is named `Build`), so the host knows the build can be driven before it loads it.
