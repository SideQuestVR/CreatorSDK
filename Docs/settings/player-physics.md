# Player Physics in Play

**BS Player Physics** changes how the local player moves while it is enabled: gravity, speeds, jumping, the grapple and the other settings marked "in play" in [Every Setting](all-settings.md).

It needs **Scripts may change physics** set to **Any script** on altvr.app, or a world whose settings were never saved there. With the other choices it does nothing and logs one warning; use [zones](zones.md) or [signed changes](signed-changes.md) instead.

<div class="docs-tabs">

```js
const boost = new BS.GameObject("Boost");
const physics = await boost.AddComponent(new BS.PlayerPhysics({
    changes: { physics_move_speed: 12, physics_jump_strength: 2 },
}));

// change what it changes
physics.changes = { physics_move_speed: 6 };

// off and on: the world's own values come back while it is off
await boost.SetActive(false);
await boost.SetActive(true);
```

![BS Player Physics in the Inspector](../images/components/BSPlayerPhysics.png)

</div>

## Properties

| Property | Type | What it does |
|---|---|---|
| `changes` | object or text | Settings by their key: `{ physics_gravity: 1.6 }`, or as text, `"physics_gravity=1.6;enable_spider_man=on"` (the Inspector's form). What it leaves out stays as it is. A key that can't change in play, or a value outside its limits, is left out with a warning. Reading it back after Unity has sent it gives the text form. |

## Methods

| Method | What it does |
|---|---|
| `ApplySigned(grant)` | Takes a [signed change](signed-changes.md), in a world set to *Only when signed by your server*. Resolves with `{ ok, reason, expires }`. It works whether or not this component is enabled. |

## Good to know

- **It is local.** It changes the player whose machine it runs on, and only there. To change one player, run it for that player: every player can have different physics at the same time.
- **Several at once:** for each setting, the one enabled last wins. Ending one puts back what was under it.
- **It ends** when it is disabled or destroyed, when its object is inactive, and when the player leaves.
- **Gravity** is the local player's whole world: objects on their machine fall that way too. A synced object follows the player who owns it.

## Example: a low-gravity room

With *Any script*. For a version that needs no script and can't be cheated, see [Zones](zones.md).

```js
const room = await BS.GameObject.Find("MoonRoom");          // has a trigger collider and BS Collider Events
const low = new BS.GameObject("LowGravity");
await low.AddComponent(new BS.PlayerPhysics({ changes: { physics_gravity: 1.6 } }));
await low.SetActive(false);

room.On("trigger-enter", (e) => { if (e.detail.user?.isLocal) low.SetActive(true); });
room.On("trigger-exit", (e) => { if (e.detail.user?.isLocal) low.SetActive(false); });
```

## Visual Scripting

Enable and disable the component (or its object) like any other. **Set Player Physics** (BS > Player > Physics) sets one key on it: **Value** for a number, **On** for a switch. **Clear Player Physics** takes one off again.

The Unity menu has it as **GameObject > BS > Player > Player Physics**.

## Pushing players

`scene.AddPlayerForce` and Visual Scripting's Add Player Force need *Any script* too.
