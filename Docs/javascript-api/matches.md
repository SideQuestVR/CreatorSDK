# Matches

A **matchmade game** is a world its creator has set up on altvr.app to be played in matches: players pick a match size and find a match (or create a lobby, or play solo), and each match gets a room of its own. Players never walk into your world's normal room; they arrive in a match's room, and only players with a seat in that match can get in.

Your world's code can read the match it is being played in, hear when it fills and starts, and act on it: start it early when it's the host's call, ask for a rematch, or give up the player's seat.

!> **Only in the app, and only in a matchmade game.** In SDK Play Mode, in an open-world game and in any other world, `scene.match` stays `null` and every call answers `app_unavailable` (or `not_in_match`).

## How a match goes

1. **Lobby.** The match's room exists from the moment the match is made. Seats fill while it waits: from the queue, the host's party and invitations, or a portal. Players arrive as they load in. Its `status` is `"lobby"`.
2. **Started.** Once every seat is taken and everyone is in the room, or when its host starts it early, the match starts: `status` becomes `"inProgress"` and `match-started` fires on every client. **No new room is made**; everyone is already here. This is where your game begins its round.
3. **Ended.** When nobody has a seat any more, the match is over (`match-ended`).

A player who drops out (a crash, a lost connection, loading somewhere else) keeps their seat for a couple of minutes and can come back: their seat's `isPresent` goes `false`, then `true` again. Seats are never refilled after the start.

## Reading the match

```js
const scene = BS.Scene.GetInstance();

scene.On("match-changed", e => {
    const match = e.detail;               // also scene.match
    if (!match) return;                   // not in a match's room
    showWaiting(match.acceptedSeats, match.playerCount);
});

scene.On("match-started", e => {
    startRound(e.detail.seats.filter(s => s.isPresent));
});

scene.On("match-ended", () => showResults());

// Or ask for it now:
const reply = await scene.GetMatch();
```

`match-changed` fires whenever anything about the match changes (a seat taken, somebody arriving or dropping out, the status), and once after your page has loaded in a match's room. `scene.match` always holds the latest one.

| Field | What it is |
|---|---|
| `key` | The match's id, the same on every client |
| `kind` | `"matchmade"` (from the queue), `"custom"` (a lobby a player created) or `"solo"` |
| `status` | `"lobby"`, `"inProgress"` or `"ended"` |
| `worldsId`, `worldName` | Your game |
| `playerCount` | How many players the match is for |
| `acceptedSeats`, `pendingSeats`, `openSeats` | Seats taken; offered to somebody who hasn't answered yet; free |
| `isHost` | Whether this player hosts it (the lobby's creator, or whoever took over when they left) |
| `isRematch` | A rematch of an earlier match |
| `startedAt` | When it started (ISO 8601, UTC); `null` in the lobby |
| `seats` | Everybody with a seat (below) |

Each seat:

| Field | What it is |
|---|---|
| `uid` | The player's uid: the same as their entry in `scene.users` once they are in the room |
| `name` | Their display name |
| `isHost` | They host the match |
| `isPresent` | They are in the room now |
| `isLocal` | This player's own seat |

Every client reads the same match from the server, so all players agree on who is seated and when it started. As with `isSpaceAdmin`, it comes from each player's own app: fine for running your game, not proof of anything.

## Acting on the match

```js
// The host starts now, with whoever is here.
const started = await scene.StartMatch();
if (!started.ok) console.log(started.error);   // "not_host", "match_started"...

// Once it has started: a new match in a new room. This player is taken there (the page ends);
// the others are offered a seat and choose for themselves.
await scene.RequestRematch();

// Give up this player's seat now (just leaving the room keeps it a couple of minutes).
await scene.LeaveMatch();
```

All three never reject: check `ok`, and `error` when it's `false`:

| `error` | Meaning |
|---|---|
| `app_unavailable` | SDK Play Mode, or an app without matches |
| `not_in_match` | This client isn't in a match's room |
| `not_host` | `StartMatch` by somebody who doesn't host the match |
| `match_started` | `StartMatch` after the match has started |
| `match_not_started` | `RequestRematch` before the match has started |
| `rate_limited`, `failed`, `unavailable` | The server refused or couldn't be reached; try again later |

## Visual Scripting

| Node | What it does |
|---|---|
| **On Match Changed** | Fires on any change, and once after the world loads in a match's room. Outputs `In Match`, `Status`, `Player Count`, `Accepted Seats`, `Open Seats`, `Is Host`, `Match Key`. `In Match` is false outside a match's room and once the match is over |
| **On Match Started** | Fires when the match starts. Same outputs |
| **On Match Ended** | Fires when the match is over. Same outputs |
| **Get Match** | The match now: the outputs above plus `Kind`, `Player Uids` (everybody seated), `Present Uids` (those in the room) and `Host Uid` |
| **Start Match**, **Request Rematch**, **Leave Match** | The three actions. Their answers arrive on **On Match Result** (`Op`, `Success`, `Error`) |

## What isn't there yet

No spectators, no list of open lobbies, no skill rating, no refilling seats after the start, and no ready check run by the server: a game that wants players to ready up builds it itself, from `isPresent` and its own UI, and its host calls `StartMatch`.
