# Zones

A **BS Settings Zone** gives part of your world its own physics: a room with no gravity, a pad that makes players fast, an area where the grapple works. It needs no script and no server, and works with every choice of [Scripts may change physics](overview.md#scripts-may-change-physics).

The app reads your zones out of the published world when it loads and watches the player itself, so injected code can't add a zone, move one or change what one does.

## Making one

1. Add an empty object where the zone should be, and add **BS Settings Zone** (or use **GameObject > BS > Player > Settings Zone**).
2. Choose **Box** or **Sphere** and its size. The Scene view shows it.
3. Under **Changes**, add the settings it changes: for example **Gravity** 0.
4. Choose when it applies.

| Applies | What happens | For example |
|---|---|---|
| **While inside** | From entering to leaving | Zero-gravity room, swimming pool, grapple area |
| **For a time** | For **Seconds** after entering, inside or not. **Cooldown** is how long until it works again for that player | Speed pad, power-up |
| **Until another zone** | From entering until the player enters a zone in the same **Group**, or leaves the world | The start and finish of a race |

## Properties

| Property | Default | What it does |
|---|---|---|
| Shape, Center, Size, Radius | Box, 3 m (a sphere 1.5 m) | Where it is, in the object's own space. Position, rotation and scale all count. |
| Changes | none | Settings, chosen from a list, with their values: a tick for a switch. See [Every Setting](all-settings.md). |
| Applies | While inside | See above. |
| Seconds, Cooldown | 5, 0 | For **For a time**. |
| Group | empty | For **Until another zone**. A zone with no changes ends the others in its group. |

## Good to know

- **It is the player's head that counts**, as for seats and volumes.
- **It stays where it was published.** Moving, scaling, hiding or cloning the object in play changes nothing, so a zone can't ride on a vehicle.
- **Only zones in the published scene count.** One made by a script, or in a prefab spawned later, does nothing.
- **Zones inside zones:** the one entered last wins for a setting both change.
- **A script can still put a player inside one.** Turn **Scripts may move players** off if that matters.
- **In Play Mode** a zone only changes what the Play-mode player follows (see [What works in Play mode](../getting-started/testing-in-play-mode.md#what-works-in-play-mode)); its gravity, speeds and other physics values take effect in the app.

To react to one, put a trigger collider and BS Collider Events in the same place: zones raise no events of their own.
