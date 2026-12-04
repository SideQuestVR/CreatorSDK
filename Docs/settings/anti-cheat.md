# Anti-cheat

The app can tell your world when a player moves in a way your settings don't allow. It never punishes anyone: you decide what to do, and how strict to be.

## What protects your world already

- **Settings live on altvr.app.** Injected code can't change them.
- **[Scripts may change physics](overview.md#scripts-may-change-physics)** is *Never* unless you change it.
- **[Zones](zones.md)** and **[signed changes](signed-changes.md)** let your game change physics without opening that up.

None of it stops a modified app. That is what the rest of this page is for.

## BS Movement Watch

Add one **BS Movement Watch** to your world to be told about abnormal movement. Without one, nothing is watched.

<div class="docs-tabs">

```js
const watch = await new BS.GameObject("Watch").AddComponent(new BS.MovementWatch({
    kinds: ["speed", "teleport", "gravity", "time"],
    margin: 1.5,
    seconds: 0.5,
}));
```

![BS Movement Watch in the Inspector](../images/components/BSMovementWatch.png)

</div>

| Property | Default | What it does |
|---|---|---|
| `kinds` | all | What to watch for; see below |
| `margin` | 1.5 | How far past what is allowed counts: 1.5 is half as much again. For `speed`, `teleport` and `hover` |
| `seconds` | 0.5 | How long it must go on. `teleport`, `wall`, `gravity` and `time` count at once |
| Ignore areas (Unity) | none | Boxes where movement isn't judged: vehicles, launch pads, moving platforms |

## The event

```js
scene.On("player-anomaly", (e) => {
    const { user, kind, value, limit, source, seenBy } = e.detail;
    if (kind === "gravity" || seenBy >= 2) scores.void(user.uid);
});
```

Visual Scripting: **On Player Anomaly**, with the same values.

| Field | What it is |
|---|---|
| `user` | The player it is about |
| `kind` | See below |
| `value`, `limit` | What was seen, and the most that was allowed |
| `seconds` | How long it went on |
| `source` | `self` when the player's own app noticed, `seen` when other apps did |
| `seenBy` | How many players' apps saw it |

| Kind | Noticed by | What it means |
|---|---|---|
| `gravity`, `time` | their own app, exactly | Gravity or the speed of time isn't what the app set |
| `ability`, `physics` | their own app, exactly | An ability or the player's body was changed from outside |
| `teleport` | both | A jump in position no teleport explains |
| `speed` | both | Faster than the settings in force for that player allow |
| `hover` | both | Off the ground and not falling, with no flight, grapple, seat or zero gravity to explain it |
| `wall` | both | Passed through a solid collider |

A player with a [signed change](signed-changes.md) in force is judged by it: a boost isn't speeding. Zones, seats, vehicles, the grapple and flight are accounted for too.

## What a report is worth

| | |
|---|---|
| `self` | Exact, and injected code can't hide it. A modified app won't send it. |
| `seen` | Other players' apps judging what they see. The player it is about can't hide it. Lag and world physics can look like cheating. |
| Your own bot | Watch `client.transforms` from altspace.js on your server. Nobody can hide from it or fake it. |

**One page's word proves nothing.** A cheater's page can tell your server anything, about anyone. For scores, kicks and bans, rely on several players (`seenBy`), or on your own bot.

## Building a game that holds up

1. **Choose *Never* or *Signed*** for Scripts may change physics, and turn **Scripts may move players** off if nothing needs it.
2. **Set the world's own settings to the slowest a player should be.** Give more with zones and signed changes.
3. **Keep score where players can't reach it:** on your server, with a referee bot, not in a page or a public space property.
4. **Check the order of things.** A lap isn't a lap unless every checkpoint was passed in order, in a time someone could manage.
5. **Use reports to decide, not to punish at once.** Void a score, send someone back to a checkpoint, ask a moderator. Allow for lag.
6. **Test with friends on bad connections** before you act on `speed`, `hover` or `wall`.

## What it can't do

- A modified app can ignore your settings. Other players' apps and your bot may still see it.
- Something that looks like ordinary play, such as aiming help or a second account, isn't noticed.
- Objects aren't watched, only players.
