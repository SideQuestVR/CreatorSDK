# Moving from SetSettings

World settings moved to altvr.app so that injected code can't change them. Your world's settings were copied there for you. This page says what replaces what.

| You used | Now |
|---|---|
| `scene.SetSettings`, `scene.SetSomeSettings` | **Edit world > Settings** on altvr.app. With *Never* or *Signed*, the call changes none of the site's settings and logs a warning. With *Any script* it works as before, for the settings it changes. |
| The Scene Settings object (BS Settings), its properties in Visual Scripting | The same: with *Never* or *Signed* it changes none of the site's settings, with *Any script* it works as before. |
| `settings.SpawnPoint` | `scene.SetSpawnPoint(x, y, z, yRotation)`, or a [Spawn](../components/player-setup.md#spawn) |
| `VisualScriptingAcceleration` | `scene.SetVisualScriptingAcceleration`, unchanged |
| Locks (`SettingsLocked`, `PhysicsSettingsLocked`, `MegaphoneLocked`, `ObjectSpawningLocked`) | Not needed: the site decides. With *Any script* they still lock what your own scripts can change |
| Changing speed, jump, grapple and so on in play | [Zones](zones.md), [signed changes](signed-changes.md), or [BS Player Physics](player-physics.md) with *Any script* |
| `scene.Gravity`, `BS.Unity.Physics.SetGravity`, Visual Scripting's **Physics: Set Gravity** | With *Any script*, unchanged. Otherwise **Gravity** on altvr.app, or `physics_gravity` in a zone or signed change: the app puts gravity back whatever else changes it. Reading gravity still works. |
| `scene.TimeScale`, `BS.Unity.Time.SetTimeScale`, Visual Scripting's **Time: Set Time Scale** | With *Any script*, unchanged. Otherwise no replacement: the app keeps time at 1. Animate what should look slow instead. |
| A-Frame `sq-gravityfield`, `sq-timedilationfield` | With *Any script*, unchanged. Otherwise a zone. |
| A-Frame `sq-speedfield` | It never worked. A zone with a walking speed does what it was for. |
| A-Frame `sq-` settings on the scene | **Edit world > Settings** |
| `AddPlayerForce` | Unchanged, with *Any script*. Otherwise it does nothing and the page is told why. |
| `TeleportTo` | Unchanged, unless **Scripts may move players** is off |
| `SetCanMove` and the other `SetCan...` calls | Unchanged. They can't give an ability the settings turn off. |

**If your world changed settings while people play,** we set **Scripts may change physics** to **Any script** for it, so its `SetSettings` calls, BS Settings, gravity and pushes keep working (in the app release that has this page's features). Players can cheat in it as before. Move to zones or signed changes, then choose *Never* or *Signed*.

**If you change a setting on altvr.app** and your page also sets it with `SetSettings`, the page wins with *Any script*. Take it out of the page, or choose *Never*.

With *Any script*, `SetSettings` changes the settings whose values differ from what the page sent last time (the first time, from their defaults), since it always sends all of them. To set one outright, whatever its value, use `scene.SetSomeSettings({ EnableTeleport: true })`.

## Examples

**A speed boost at the start of a race.** Before: `SetSettings` with a higher `PhysicsMoveSpeed`, then again with the old one. Now, one of:
- a [zone](zones.md) across the start line, **For a time**, 5 seconds, Walking speed 12;
- a [signed change](signed-changes.md) from your race server;
- with *Any script*: `new BS.PlayerPhysics({ changes: { physics_move_speed: 12 } })`, destroyed after 5 seconds.

**Moving the spawn point between maps.** Before: `settings.SpawnPoint = ...; scene.SetSettings(settings)`. Now: `scene.SetSpawnPoint(0, 10, 0, 90)`.

**A grapple area.** Before: `EnableSpiderMan` on and off from a trigger. Now: a zone, **While inside**, Grapple on.
