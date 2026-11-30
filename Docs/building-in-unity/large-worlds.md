# Large Worlds

A world can be as big as you like, but three things change as players get further from Unity's (0,0,0): positions get less precise, the app's safety net and distance limit may decide a player is lost, and places you wrote down as Unity positions stop meaning what they did. This page covers all three: how a large world works, how to set one up, and how players are caught and put back.

## Do I need this?

| How far players go | What to do |
|---|---|
| Up to about 2 km from zero | Nothing special. Check the [far clipping plane](#seeing-and-hearing-far-away): 1,500 m unless you change it. |
| Below Y = -250 | Move the [safety net](#the-safety-net), or they are put back as if they had fallen out of the world. |
| 2 to 100 km | Use a [floating origin](#how-a-large-world-works). Without one, hands, physics and cameras shake more and more. |
| 100 km or more | Use a floating origin **and** turn off the [distance limit](#the-100-km-distance-limit), or they are sent home. |
| 10,000 km or more | The same, and bring the [return point](#the-return-point) along as they travel. |

Unity stores a position as 32-bit floats, so the further from zero, the coarser the steps it can move in:

| Distance from zero | Smallest step |
|---|---|
| 1 km | 0.06 mm |
| 10 km | 1 mm |
| 100 km | 8 mm |
| 200 km | 1.6 cm |
| 1,000 km | 6 cm |
| 10,000 km | 1 m |

## How a large world works

A large world keeps each player near Unity's zero however far they travel, and moves the world around them instead.

Every player's app keeps its own **origin**: the global position, in metres, of Unity's (0,0,0). A **global position** is the origin plus a Unity position, kept in doubles (about 15 digits), so it stays exact to well under a millimetre even millions of kilometres out.

```
global position = origin + Unity position
```

Each player has their own origin, near wherever they are. Two players far apart see the same world, each with their own part of it near their Unity zero. Every world starts with its origin at zero, and until something shifts it, global and Unity positions are the same.

### Who moves what

When the origin **shifts** by a vector `delta`, everything moves by `delta` and the origin itself moves by `-delta`. It happens at the start of a physics step:

1. **The app** moves the local player by `delta`, and what follows them (the hand camera, floating panels), along with their [return point](#the-return-point) and the height of the safety net.
2. **The app** places other players for the new origin.
3. **Your world** moves its own content by `delta`, in the **On Origin Shifted** hook, in that same physics step.

The app never moves your world's content. Only your world knows what it holds (a terrain made of tiles, procedurally generated chunks, a handful of roots), so it moves it itself. Moved in the hook, before physics runs, Rigidbodies and interpolated objects stay smooth and the shift can't be seen.

A shift waits while the player is gliding on a teleport, climbing over a ledge or gripping a fixed handle, and runs as soon as they're done.

### Shift or set?

- **Shifting** (`ShiftOrigin`, `ShiftOriginToPlayer`, `autoShift`) moves the player and your content together, so nobody changes place in the world.
- **Setting** (`SetOrigin`) moves nothing. It changes what every Unity position *means*, so whatever stays where it is in Unity is now somewhere else in the world: the player, their return point, the safety net, and any synced object they own. Use it before anyone sees your content, for example to start a world at a chosen global position.

## Set one up

1. Put your world under as few root objects as you can, each built near its own pivot.
2. Choose **Add Component > BS > Large World** on one GameObject. Put it outside the roots you move.
3. Move the roots in the **On Origin Shifted** hook. See [Moving your content](#moving-your-content).
4. Turn on **Auto Shift**, or ask for shifts yourself. Do it [once the player has arrived](#start-shifting-after-the-player-arrives).
5. Choose the [safety net and distance limit](#settings-by-kind-of-world) that suit the world, on a [Scene Settings](easy-prefabs.md#scene-settings-bssettings) object or with `SetSettings`.
6. If players can go further from the spawn than the shift threshold, [keep the spawn point in step](#respawn-from-the-menu).
7. Test in the app. Nothing shifts in SDK Play Mode.

### Choosing a shift threshold

`autoShift` waits until the player is `shiftThreshold` metres from zero on X or Z, then brings them back to within 32 m of it. A fast vehicle crosses a small threshold often: at 300 m/s, 128 m means a shift about every 0.4 seconds and 1,024 m one about every 3.4. Positions are still precise to 0.1 mm at 1,024 m, so use a large threshold for fast travel.

### Start shifting after the player arrives

Until the loading screen opens, the player is still standing where they were in the space they came from. If that was more than `shiftThreshold` from zero, Auto Shift can move your content before they reach it, and your spawn point (a Unity position) is then the wrong place. To be safe:

- **In Unity:** leave the Large World's GameObject inactive, and activate it from **On Player Teleported** when **Is Spawn** is true.
- **From a page:** leave `autoShift` off and turn it on at the first `player-teleported` event with `isSpawn`.

```js
const scene = BS.Scene.GetInstance();
const world = await new BS.GameObject("Large World").AddComponent(new BS.LargeWorld({ shiftThreshold: 512 }));

scene.On("player-teleported", (e) => {
    if (e.detail.isSpawn) world.autoShift = true;
});
```

## Moving your content

### Visual Scripting

**On Origin Shifted** → the root's Transform **Get Position**, add **Delta** → Transform **Set Position**. Graphs run inside the physics step of the shift, so this is the way to move anything big, or anything the player can see up close.

The component's **On Origin Shifted** event in the Inspector is the same hook, for wiring to something that takes a `Vector3`.

### JavaScript

The page hears `origin-shifted` on the scene. `e.detail.delta` is the vector to move by and `e.detail.origin` the new origin as `"x,y,z"`:

```js
// Where the page put its objects, as Unity positions.
const placed = new Map(); // BS.GameObject -> BS.Vector3

scene.On("origin-shifted", async (e) => {
    const d = e.detail.delta;
    for (const [obj, p] of placed) {
        const moved = new BS.Vector3(p.x + d.x, p.y + d.y, p.z + d.z);
        placed.set(obj, moved);
        await obj.SetPosition(moved);
    }
});

// Global positions are text: parse them yourself when you need the numbers.
const origin = (await world.GetOrigin()).split(",").map(Number);
const here = await world.GetPlayerGlobalPosition();
const local = await world.GlobalToLocal("1048576,0,-2097152");
```

The page's event arrives after the physics step, a frame or more after the shift, so objects a page moves this way jump for a moment, and the ground must not be one of them.

### C#

`BS.WorldOrigin` (with its `Shifted` event) and `BS.GlobalPosition` are the same tools in C#. Your own C# [isn't part of a built world](../reference/troubleshooting.md), so use a graph or the page for the hook.

### Rules of thumb

- **Keep your content near zero.** Build each piece around its own root and place it with your own global coordinates. A mesh whose vertices are kilometres from its pivot shakes however the origin moves.
- **Shift in multiples of 64 m.** Shifts by whole powers of two keep the origin and every shifted position exact, so nothing drifts after many shifts. `autoShift`, `ShiftOriginToPlayer` and `SuggestShift` always do. A material that uses world position doesn't jump either, if its pattern repeats every 1, 2, 4 ... 64 m.
- **Move content in the hook, not in an update.** Moved a frame later, content visibly jumps, and for that frame the player is no longer where the ground is.
- **Shift whole pieces.** Move a few roots rather than thousands of objects, and keep what the player stands on in one piece.
- **Move synced objects too**, whoever owns them. An object under a root you move is moved with it.
- **Move the positions you keep.** A target, a path, a waypoint or a checkpoint stored as a Unity position needs `delta` added, or store it as a global position and convert when you use it.
- **Moving a transform doesn't move everything.** Trails and particles simulated in world space stay behind, a joint with no connected body keeps pulling towards its old world point, and a baked NavMesh stays where it was.

## Falling and getting lost

The app puts a player back for two reasons, and lets them go back themselves for a third:

| | Happens when | Puts the player at | Setting |
|---|---|---|---|
| **Safety net** | they fall below a height | their return point | `EnableSafetyNet`, `SafetyNetHeight` |
| **Distance limit** | they are 100 km or more from Unity's zero | their return point | `EnableDistanceLimit` |
| **Respawn** | they press it in the menu | the space's `SpawnPoint` | `SpawnPoint` |

All three raise [`player-teleported`](../javascript-api/scene-settings.md#teleport-event) (**On Player Teleported** in a graph) with `isSpawn` true. They stop the player's movement, let go of the grapple, and take them off a seat.

### The return point

The safety net and the distance limit put a player back where the **world last placed them**. That changes when:

- they arrive, or press Respawn,
- your world teleports them (`TeleportTo`, **Teleport To Location**, a BS Spawn, a BS Teleporter or portal),
- they get off a seat: it becomes the place they got off, even in mid-air. A player who jumps out of a plane over the sea is put back where they jumped, and falls again.

Walking, flying, riding a vehicle and the player's own teleport aim don't change it. A player who takes off from the spawn, flies for an hour and falls into the sea goes back to the spawn. Teleport them somewhere, or let them land and get out, and that is where they go instead. That makes a scripted teleport a checkpoint: teleporting a player to where they already stand moves their return point there. It takes them off a seat, so do it when they land rather than in flight.

Origin shifts move the return point with everything else, so it stays at the same place in your world. It is a Unity position, so far away it is as coarse as any other: to 6 cm when the player is 1,000 km from it, 1 m at 10,000 km.

### The safety net

The net is on unless you turn it off, and catches a player below Y = -250. The height is your world's own, as you built it:

- **An origin shift up or down moves the net too**, so it stays at the same place in the world.
- **`SetOrigin` doesn't move it.** It stays at the same Unity height.
- **Each world starts again** with the net on, at -250, until its settings say otherwise.

Keep it below everywhere players can stand, ride or be put back. A player put back below the net is caught again at once, and again on every frame after that.

Three ways to handle a deep world:

- **Lower the net**: set `SafetyNetHeight` below your deepest floor.
- **Turn it off** with `EnableSafetyNet` for a bottomless drop or for space, where down means nothing. A falling player is then only brought back by the distance limit.
- **Raise the world** so that its lowest point is above -250. This is the one to choose when the world has [synced objects](#synced-objects), whose net you can't move.

The net works whether or not players can teleport, and it catches a seated player too: they leave the vehicle.

### The 100 km distance limit

A player 100 km or more from zero is taken to be lost (flung out by broken physics, usually) and put back. For a world people really travel across, that sends a pilot or a passenger home in mid-flight. Set `EnableDistanceLimit` to `false` there.

- **It is measured in Unity positions**, from Unity's zero, in a straight line. Height counts.
- **With Auto Shift on, horizontal travel doesn't reach it**, because the player is always brought back near zero.
- **Vertical travel does reach it.** Auto Shift moves X and Z only. A rocket that climbs 100 km is sent home unless your world asks for vertical shifts (`ShiftOrigin`) or turns the limit off.
- **So does going home.** The return point keeps its place in the world, so after a 300 km trip it is 300 km from the player in Unity. A fall puts them there, which is past the limit, so they are put back again every frame, with a `player-teleported` each time, until the origin shifts. Auto Shift does that within a few frames. A world that shifts by hand has to ask for one.

So, in any world where a player can be 100 km or more from their return point or spawn, **turn the limit off even if you use a floating origin**.

Turning it off doesn't make distance free. Without a floating origin, physics 200 km out works in steps of 1.6 cm, and hands and vehicles show it.

Some players are brought back whatever you choose: one whose position is no longer a number, and one 10,000 km or more from Unity's zero. A single shift can't be larger than 10,000 km on an axis either, so a player's return point must never be further from them than that. In a world that big, move it along: teleport the player at each planet or station they reach.

### Respawn from the menu

Respawn goes to the space's `SpawnPoint`, and that isn't moved by origin shifts. It is a Unity position, so once the origin has shifted, the same numbers are another place in your world, close to wherever the player is now. They may land inside a hill or in mid-air instead of at home.

**From a page**, keep it in step. Send the same `BS.SceneSettings` object you set the space up with, since [`SetSettings` sends every setting](../javascript-api/scene-settings.md#how-settings-are-applied):

```js
const HOME = "0,1,0";    // the spawn's global position
const HOME_YAW = 90;

scene.On("origin-shifted", async () => {
    const p = await world.GlobalToLocal(HOME);
    settings.SpawnPoint = new BS.Vector4(p.x, p.y, p.z, HOME_YAW);
    await scene.SetSettings(settings);
});
```

It has no effect once `SettingsLocked` is on, and it replaces the values of a Scene Settings object in the scene.

**In a graph**, correct the arrival instead: **On Player Teleported** → if **Is Spawn** → **Global To Local** of your spawn's global position → if that is more than a metre from **Position** → **Teleport To Location** there, with **Is Spawn** off. A player caught by the safety net comes through here too, so this sends everyone home rather than to their return point.

If home can be 100 km or more away, turn the [distance limit](#the-100-km-distance-limit) off as well.

### Synced objects

A [synced object](../multiplayer/overview.md#synced-objects) that falls below Y = -250 is put back where it started, by its owner.

- That height can't be changed or turned off: `EnableSafetyNet` and `SafetyNetHeight` are for players only. A synced spaceship that flies more than 250 m below your world's zero is put back, so build such a world high up.
- Origin shifts move it, so it stays at the same place in the world. A copy spawned after a vertical shift starts with its own at Unity's -250.
- It applies while the object is held or ridden. A vehicle flown below it goes back to its start.
- There is no distance limit for objects.
- Where it started moves with origin shifts too, but not with `SetOrigin`.

### Settings by kind of world

| World | Floating origin | Safety net | Distance limit |
|---|---|---|---|
| An island or city a few km across | Auto Shift | On, a little below the lowest ground | On |
| A deep cave, mine or ocean | If it is also wide | On, below the deepest floor. With synced objects, raise the world instead | On |
| A bottomless drop | No | Off, and end the fall yourself with a trigger that teleports them | On |
| Flight over land, under 100 km | Auto Shift, threshold 512 to 1,024 | On, below the lowest ground | On |
| Flight over land, 100 km or more | Auto Shift, threshold 512 to 1,024 | On, below the lowest ground | **Off** |
| Space | By hand, on all three axes | Off | **Off** |

```js
const settings = new BS.SceneSettings();
settings.SafetyNetHeight = -600;         // below the sea bed
settings.EnableDistanceLimit = false;    // passengers stay aboard past 100 km
settings.AvatarSyncMode = "action";      // distant players move smoothly
settings.ClippingPlane = new BS.Vector2(0.05, 20000);
await scene.SetSettings(settings);
```

A-Frame pages set the same on the scene: `sq-safetynetheight="-600"`, `sq-disablesafetynet`, `sq-disabledistancelimit`. The [settings tables](../javascript-api/scene-settings.md#general-settings) list them all. None of the three has any effect on players in SDK Play Mode.

## Travelling a long way at once

To send a player somewhere far, convert the place and teleport them:

1. **Global To Local** the destination.
2. **Teleport To Location** (or `TeleportTo`) there. It becomes their return point.
3. Shift, or let Auto Shift do it.

For the moment between steps 2 and 3 the player is far from zero, so have the distance limit off for a trip of 100 km or more, and hide the moment (a fade, a tunnel). Have the ground at the far end ready before they land.

## Other players

The app sends other players, synced objects, spawned copies, portals, polaroids and grapple ropes as global positions, so everyone sees them in the right place whatever their origins. It can't do that for what your world sends itself:

- **Send global positions, never Unity ones.** Origins differ from player to player. Convert with `LocalToGlobal` / **Local To Global** before you put a position in space state, user state, a synced property or a one-shot message, and back with `GlobalToLocal` when you read one.
- **Never send an origin** as if it were everyone's.
- **Positions your page or graph is given are Unity positions** for this player: `TeleportTo`, raycasts, `player-teleported`, a player's head.

### Seeing and hearing far away

- **Far clipping plane**: the camera draws to 1,500 m. Raise the `y` of `ClippingPlane` for long views. Surfaces far away can flicker if the near plane is very small next to it.
- **Movement**: players far from each other are updated less often. `AvatarSyncMode` `"action"` suits flight and large open worlds.
- **Voices**: they fade out with distance as usual. `VoiceDistanceMultiplier` and `MegaphoneDistanceMultiplier` carry them further.

## Component reference

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `autoShift` | bool | `false` | Shift the origin by itself whenever the local player is more than `shiftThreshold` from zero on X or Z. |
| `shiftThreshold` | float | `128` | How far from zero (metres, 32 to 1024) the player may go before `autoShift` shifts the origin. |

With `autoShift` on, the component asks for a shift that brings the player back near zero, in whole 64 m steps, and never has more than one shift waiting. Leave it off to decide yourself when to shift, for example only while the player is not near something delicate. Vertical position is never shifted automatically.

### Methods

Global positions cross to pages and graphs as text, `"x,y,z"` (`.` decimals, every digit of a double), so nothing is rounded to a float on the way.

| Method | Returns | Description |
|--------|---------|-------------|
| `ShiftOrigin(delta)` | bool | Ask for the player and the world to move by `delta` (a Vector3) at the next physics step. Requests before that step add up. False when refused (not finite, or over 10,000 km on an axis). |
| `ShiftOriginToPlayer()` | Vector3 | Shift so the player is back within 32 m of zero on X and Z. Returns the delta asked for (zero when none was needed). |
| `SuggestShift()` | Vector3 | The shift `autoShift` would ask for now, or zero. Asks for nothing. |
| `SetOrigin(globalXyz)` | bool | Set the origin outright, `"x,y,z"`. Nothing moves. False when the text is not three numbers. |
| `GetOrigin()` | string | The origin, `"x,y,z"`. |
| `GetPlayerGlobalPosition()` | string | The local player's (head's) global position, `"x,y,z"`. |
| `LocalToGlobal(local)` | string | The global position of a Unity position. |
| `GlobalToLocal(globalXyz)` | Vector3 | The Unity position of a global position. |

### Visual Scripting nodes

Under **BS > Large World** and **Events > BS > Large World**:

| Node | Description |
|------|-------------|
| **On Origin Shifted** | Fires inside the physics step of every shift. Output: **Delta**. Move your content here. |
| **Request Origin Shift** | Ask for a shift by **Delta**. Output: **Accepted**. |
| **Shift Origin To Player** | Shift so the player is back within 32 m of zero. Output: the **Delta** asked for. |
| **Suggest Origin Shift** | The shift that would bring the player back near zero, for a **Threshold** (32 to 1024 m), or zero. Asks for nothing. |
| **Set Origin** | Set the origin outright from **Origin** (`"x,y,z"`). Output: **Accepted**. |
| **Get Origin** | The origin, `"x,y,z"`. |
| **Local To Global** | A Unity position as a global `"x,y,z"`. |
| **Global To Local** | A global `"x,y,z"` as a Unity position, and whether the text was valid. |

## Limits

- **Some things Unity builds or bakes at fixed positions do not move with your content:** baked occlusion culling data, meshes combined by build-time static batching (do not mark content that moves **Batching Static**), and baked light probes. Leave them out of large worlds, or keep that content where it never needs to move.
- **The app executes shifts.** In SDK Play Mode nothing takes the request, so no shift happens there (a request just waits).
- **Beyond about a million kilometres** from global zero, the network's own idea of how far apart players are gets coarse (64 m), so how often two players see each other move may be off. Their positions stay exact.

## Troubleshooting

| What you see | Likely cause |
|---|---|
| Players are sent home in mid-flight | The [distance limit](#the-100-km-distance-limit), or a vehicle below the [safety net](#the-safety-net). |
| A player is put back over and over | The return point is below the net, or 100 km or more away with the distance limit on. |
| Respawn lands in the wrong place | `SpawnPoint` is a Unity position and the origin has shifted. See [Respawn from the menu](#respawn-from-the-menu). |
| Players arrive in the wrong place, sometimes | Auto Shift ran before they arrived. See [Start shifting after the player arrives](#start-shifting-after-the-player-arrives). |
| A synced vehicle goes back to its start | It went below Y = -250. See [Synced objects](#synced-objects). |
| The player falls through the ground at a shift | The ground was moved after the hook, or by the page. |
| Other players' markers are in the wrong place | A Unity position was sent instead of a global one. |
| Everything shakes far out | No floating origin, or a mesh whose vertices are far from its pivot. |
