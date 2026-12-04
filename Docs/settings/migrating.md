# Moving from SetSettings

World settings moved to altvr.app so that injected code can't change them. Your world's settings were copied there for you. This page says what replaces what.

| You used | Now |
|---|---|
| `scene.SetSettings`, `scene.SetSomeSettings` | **Edit world > Settings** on altvr.app. The call does nothing and logs a warning. |
| The Scene Settings object (BS Settings), its properties in Visual Scripting | The same. The component does nothing. |
| `settings.SpawnPoint` | `scene.SetSpawnPoint(position, yRotation)`, or a [Spawn](../components/player-setup.md#spawn) |
| `VisualScriptingAcceleration` | `scene.SetVisualScriptingAcceleration`, unchanged |
| Locks (`SettingsLocked`, `PhysicsSettingsLocked`, `MegaphoneLocked`, `ObjectSpawningLocked`) | Not needed: only the site decides |
| Changing speed, jump, grapple and so on in play | [Zones](zones.md), [signed changes](signed-changes.md), or [BS Player Physics](player-physics.md) with *Any script* |
| `scene.Gravity`, `BS.Unity.Physics.SetGravity`, Visual Scripting's **Physics: Set Gravity** | **Gravity** on altvr.app, or `physics_gravity` in a zone, signed change or BS Player Physics. Reading gravity still works. |
| `scene.TimeScale`, `BS.Unity.Time.SetTimeScale`, Visual Scripting's **Time: Set Time Scale** and the fixed time step | No replacement. Animate what should look slow instead. |
| A-Frame `sq-gravityfield` | A zone |
| A-Frame `sq-timedilationfield`, `sq-speedfield` | Gone. A zone with a walking speed does what a speed field was for. |
| A-Frame `sq-` settings on the scene | **Edit world > Settings** |
| `AddPlayerForce` | Unchanged, with *Any script* |
| `TeleportTo` | Unchanged, unless **Scripts may move players** is off |
| `SetCanMove` and the other `SetCan...` calls | Unchanged. They can't give an ability the settings turn off. |

**If your world changed settings while people play,** we set **Scripts may change physics** to **Any script** for it, so nothing stopped working when its settings were copied. Players can cheat in it as before. Move to zones or signed changes, then choose *Never* or *Signed*.

## Examples

**A speed boost at the start of a race.** Before: `SetSettings` with a higher `PhysicsMoveSpeed`, then again with the old one. Now, one of:
- a [zone](zones.md) across the start line, **For a time**, 5 seconds, Walking speed 12;
- a [signed change](signed-changes.md) from your race server;
- with *Any script*: `new BS.PlayerPhysics({ changes: { physics_move_speed: 12 } })`, destroyed after 5 seconds.

**Moving the spawn point between maps.** Before: `settings.SpawnPoint = ...; scene.SetSettings(settings)`. Now: `scene.SetSpawnPoint(new BS.Vector3(0, 10, 0), 90)`.

**A grapple area.** Before: `EnableSpiderMan` on and off from a trigger. Now: a zone, **While inside**, Grapple on.
