# World Settings

What players can do in your world, how they move and how strong gravity is are set on **altvr.app**: open your world, choose **Edit world**, then **Settings**. Changes reach players the next time they join.

Settings live on the site, not in the world's files, so that code a player injects into your page can't change them. What can still change them while people play is up to you.

## Scripts may change physics

Under **Settings > Scripts**:

| Choice | Who can change player physics, gravity and abilities in play | Players can cheat |
|---|---|---|
| **Never** (default) | Only [zones](zones.md) built into your world | No |
| **Only when signed by your server** | Zones, and [changes your own server signs](signed-changes.md) | No, as long as your server decides by its own rules |
| **Any script** | Zones, and any script in the world: [BS Player Physics](player-physics.md), and `SetSettings`, BS Settings, gravity, time scale and pushes as before | Yes |

"No" means by injecting code. Nothing that runs on a player's machine can stop a modified app: see [Anti-cheat](anti-cheat.md).

**Which one?**
- **A social world, an art piece, a casual toy:** *Any script*. It is the least work, and nobody gains by cheating in a swimming pool.
- **A game with zero-gravity rooms, speed pads or grapple areas:** *Never*, with zones. No server and no code.
- **A game with power-ups, races or leaderboards:** *Only when signed by your server*.

**Scripts may move players** is a separate switch, on by default. Off, scripts can't teleport players (`TeleportTo`, Visual Scripting's Teleport To). Spawns, BS Teleporters, portals and players' own teleport keep working.

## The pages in this section

- [Every setting](all-settings.md): names, defaults and limits.
- [Player physics in play](player-physics.md): the BS Player Physics component.
- [Zones](zones.md): different physics in part of your world, with no code.
- [Signed changes](signed-changes.md): changes from your own server.
- [Anti-cheat](anti-cheat.md): being told about abnormal movement, and building games that hold up.
- [Moving from SetSettings](migrating.md): what replaces what.

## Where a value comes from

For each setting, the last of these that has one wins:

1. The default.
2. The site's setting for your world. With *Any script*, a setting your page (`SetSettings`) or BS Settings changed is the world's own value instead, as it was before settings moved to the site.
3. The zones the player is in, in the order they entered.
4. BS Player Physics components, in the order they were enabled (*Any script* only).
5. The signed change in force (*Signed* only).

When a zone, component or signed change ends, the one below it is back. Everything is put back when the player leaves.

**A world whose Settings were never saved on altvr.app** still takes its settings from its own files: `SetSettings` and the Scene Settings object work as before, scripts may change physics, and zones work. Saving the Settings tab once makes the site decide from then on.
