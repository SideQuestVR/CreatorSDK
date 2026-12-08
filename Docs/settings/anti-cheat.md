# Anti-cheat

The app can tell your world when a player moves in a way your settings don't allow. It never punishes anyone: you decide what to do, and how strict to be.

## What protects your world already

- **Settings live on altvr.app.** Injected code can't change them.
- **[Scripts may change physics](overview.md#scripts-may-change-physics)** can be set to *Never* or *Signed* (it is *Any script* unless you change it).
- **[Zones](zones.md)** and **[signed changes](signed-changes.md)** let your game change physics without opening that up.

None of it stops a modified app. That is what the rest of this page is for.

## BS Movement Watch

Add one **BS Movement Watch** to your world to be told about abnormal movement (**GameObject > BS > Player > Movement Watch**). Without one, nothing is watched.

Once a watch has been on during a visit, the app keeps watching until the player leaves, with the strictest values any watch had: disabling it, destroying it or loosening its values changes nothing, so code injected into a cheater's page can't switch their reports off.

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
| `kinds` | all | What to watch for, as a list or text with commas (`"speed,teleport"`); see below |
| `margin` | 1.5 | How far past what is allowed counts: 1.5 is half as much again. For `speed`, `teleport` and `hover` |
| `seconds` | 0.5 | How long speeding or hovering must go on. The other kinds count at once |
| Ignore Areas (Unity) | none | Boxes, in the object's space, where movement isn't judged: vehicles, launch pads, moving platforms |

## The event

```js
scene.On("player-anomaly", (e) => {
    const { user, kind, value, limit, seconds, source } = e.detail;
    if (kind === "gravity" || kind === "time") scores.void(user.uid);
});
```

Visual Scripting: **On Player Anomaly**, with the same values.

| Field | What it is |
|---|---|
| `user` | The player it is about |
| `kind` | See below |
| `value`, `limit` | What was seen, and the most that was allowed |
| `seconds` | How long it went on |
| `source` | `self`: the player's own app noticed it |
| `seenBy` | How many players' apps reported it: 1 |

Each player's app judges its own player, with everything it knows: the settings, zones and signed change in force, seats, flight, the grapple, pushes, teleports and moving floors. It tells your world, and every other player's app tells theirs, over a channel only the app writes: injected code can't send a report, hide one or make one about somebody else. A kind is reported at most every 2 seconds per player.

| Kind | What it means |
|---|---|
| `gravity`, `time` | Gravity or the speed of time isn't what the app set. Only where scripts may not change them (*Never* or *Signed*); the app puts them back at once |
| `ability` | An ability the settings turn off (run, jump, crouch, grab, teleport, grapple, flight) was switched on from outside |
| `teleport` | A jump in position that no teleport, and no reach of the player's own teleport, explains |
| `speed` | Faster than the settings in force for that player allow |
| `hover` | Off the ground and not falling, with no flight, grapple, seat or low gravity to explain it |
| `wall` | Passed through a solid collider |

A player with a [signed change](signed-changes.md) in force is judged by it: a boost isn't speeding, nor is the moment after it ends. Zones are accounted for the same way, and so are seats, Ride Zones, climbing, a smooth teleport and being pulled along by a friend's hand.

## What a report is worth

| | |
|---|---|
| A report | Exact for `gravity`, `time` and `ability`. Injected code can't hide it or fake it. A modified app won't send it. |
| Your own bot | Watch `client.transforms` from altspace.js on your server. Nobody can hide from it or fake it, a modified app included. |

**One page's word proves nothing.** A cheater's page can tell your server anything, about anyone. For scores, kicks and bans, rely on what your page heard from the app, checked on your server where it matters, or on your own bot.

## Building a game that holds up

1. **Choose *Never* or *Signed*** for Scripts may change physics, and turn **Scripts may move players** off if nothing needs it.
2. **Set the world's own settings to the slowest a player should be.** Give more with zones and signed changes.
3. **Keep score where players can't reach it:** on your server, with a referee bot, not in a page or a public space property.
4. **Check the order of things.** A lap isn't a lap unless every checkpoint was passed in order, in a time someone could manage.
5. **Use reports to decide, not to punish at once.** Void a score, send someone back to a checkpoint, ask a moderator. Allow for lag.
6. **Test with friends on bad connections** before you act on `speed`, `hover` or `wall`.

## What it can't do

- A modified app can ignore your settings and send no reports. Your bot may still see it.
- Something that looks like ordinary play, such as aiming help or a second account, isn't noticed.
- Objects aren't watched, only players.
