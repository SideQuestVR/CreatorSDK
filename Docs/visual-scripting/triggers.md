# Triggering Things

Every graph starts at an event node: nothing runs until one fires. This page goes through the ways to start a graph, with a picture of a small graph for each one that you can copy. [Getting Started with Graphs](getting-started.md) covers the basics; the [Node Reference](overview.md#event-nodes) lists every event node.

| To react to | Use | Section |
|---|---|---|
| The world starting, every frame | On Start, On Update | [Start and every frame](#start-and-every-frame) |
| A click, or a pointer over the object | On Click, On BS Pointer Enter / Exit | [Clicks](#clicks) |
| Something walking into an area | On Trigger Enter / Exit | [Trigger zones](#trigger-zones) |
| A player picking the object up | On Grab, On Release, the held events | [Grabbing](#grabbing) |
| A controller button | On Controller Button Pressed / Released | [Controller buttons](#controller-buttons) |
| A few seconds passing | Wait For Seconds, Timer, Cooldown | [Waiting and timers](#waiting-and-timers) |
| Another graph | Custom Event, Trigger Global Event | [Events between graphs](#events-between-graphs) |
| Players arriving, leaving, respawning | On User Joined, On User Left, On Player Teleported | [Players coming and going](#players-coming-and-going) |
| Another player's action | On One Shot, On Space State Value Changed | [Multiplayer: messages and shared values](#multiplayer-messages-and-shared-values) |
| A button on the player's radial menu, a UI panel | On World Option, On UI Click and the other UI events | [Menus and UI](#menus-and-ui) |
| Your page's JavaScript | On BullSchript Callback Received | [JavaScript and Graphs](javascript.md) |

?> Every player's device runs its own copy of your world and its graphs. An event fires on the device where it happened: a click only on the clicker's, a trigger zone on each device that sees something walk in. To make something happen for everyone, see [Multiplayer: messages and shared values](#multiplayer-messages-and-shared-values).

## Start and every frame

**On Start** runs once, when the object starts: when the world loads, or later for an object that is turned on later. **On Update** runs once every frame, for as long as the object is active.

![On Update wired to Transform: Rotate; Time: Get Delta Time times 90 feeds its Y Angle](../images/visual-scripting/vs-update-spin.png)

This graph turns its object 90° a second around its Y axis. **Time: Get Delta Time** is the time the last frame took, in seconds, so multiplying it by 90 gives the same speed at any frame rate.

- On Update runs on every player's device, every frame, so keep what it does small. If something only changes now and then, start it from an event instead.
- An embedded graph (Source **Embed**) starts with On Start and On Update already in it. Leave them where they are when you don't need them: an event node with nothing wired to it does nothing.

## Clicks

**On Click** fires when the local player clicks the object, with the mouse on desktop or the laser in VR. The object needs a collider, on the **UI** or **Menu** layer: clicks reach no other layer (see [Layers](../building-in-unity/layers.md)).

![On Click wired to Light: Set Enabled; Light: Get Enabled goes through Negate into its value](../images/visual-scripting/vs-click-lamp.png)

A lamp switch: each click turns the object's Light off if it's on, and on if it's off. **Light: Get Enabled** reads the light, **Negate** flips true and false, and **Light: Set Enabled** writes the result. The object needs a Light component; to switch a light on another object, drag that object into the two Light nodes' fields.

- On Click outputs the `Point` that was clicked and the surface `Normal` there, both in world space.
- **On BS Pointer Enter**, **On BS Pointer Move** and **On BS Pointer Exit** fire when a pointer comes onto the object, moves across it and leaves it. Use them to highlight what the player is about to click. They follow the same layer rule as On Click.
- The lamp changes only for the player who clicked. To switch it for everyone, see [the shared switch](#space-state-a-shared-switch).

## Trigger zones

A trigger zone is a collider with **Is Trigger** ticked: players walk through it, and **On Trigger Enter** fires when something comes in. **On Trigger Exit** fires when it leaves. They are Unity's own nodes, under `Events > Physics`.

![On Trigger Enter's Collider goes into User From Collider; If Is Local User, Teleport To Location sends the player to 0, 0, 20](../images/visual-scripting/vs-teleport-pad.png)

A teleport pad. When the local player steps on it, they go to (0, 0, 20), facing 180°.

1. Create a cube and flatten it into a pad. Leave it on the **Default** layer, and tick **Is Trigger** on its Box Collider.
2. Add a Script Machine to the pad and build the graph above. **User From Collider** is under `BS > User`; **Teleport To Location** (shown as **Teleport**) is under `BS > User` too.
3. Press **Play** and walk onto the pad.

The **If** matters. Each player's device runs this graph, and other players walk into your copy of the pad too. **Is Local User** is true only for the body or hands of the player on this device, so each player teleports only themselves. Without it, everyone would be teleported each time anyone stepped on it.

- Unity reports a trigger only when one of the two objects has a Rigidbody. Players have one, so a pad without a Rigidbody still sees them, but two static objects never do.
- On the Default layer, only the player's body sets off the trigger: hands pass through Default without touching it. See [Layers](../building-in-unity/layers.md#movement-and-collisions) for what touches what.
- **On BS Trigger Enter Event Received** (`Events > BS > Trigger`) does the same as On Trigger Enter and also outputs the `user` (a BSUser) and `isUser`.
- For a plain teleporter, the ready-made [Teleporter](../building-in-unity/easy-prefabs.md#teleporter-bsteleporter) needs no graph.

## Grabbing

**On Grab** and **On Release** fire when a player picks the object up and lets go. To make an object grabbable, give it a collider and a Rigidbody, then add **BS Grababble**, which puts it on the Grabbable layer (see [Grababble](../components/vr-interaction.md#grababble)). Put the Script Machine on the object with the Rigidbody.

![On Grab sets Light: Set Enabled to true; On Release sets it to false](../images/visual-scripting/vs-grab-flashlight.png)

A flashlight that shines only while it's held. Both events output `Is Left`, which says which hand.

The **held events** react to the buttons of the hand holding the object: **On GunTrigger** (fire), **On PrimaryDown**, **On Thumbstick** and the rest. They need a **BS Held Events** component on the object; BS Grababble adds one. See [Held events](overview.md#event-nodes) for the list.

## Controller buttons

**On Controller Button Pressed** and **On Controller Button Released** fire for any controller button, whether or not the player holds anything. They output `Button Type` and `Hand Side` as numbers:

| Button Type | Button |
|---|---|
| 0 | Trigger |
| 1 | Grip |
| 2 | Primary (A / X) |
| 3 | Secondary (B / Y) |
| 4 | Thumbstick click |
| 5 | The hand's grab, from any device |
| 6 | The hand's trigger, from any device |

To react to one button, compare `Button Type` with its number (an **Equal** node with `2` for A / X) and branch with **If**. Which buttons arrive depends on the device: a VR controller sends all seven, a gamepad sends 2 to 6, a touchscreen 2, 4, 5 and 6, and a keyboard only 5 (G, H and E) and 6 (1, 3, and the left mouse button while holding something). In 2D, 0 and 1 arrive as well while the player holds something. Buttons 5 and 6 come from every kind of device, so use them for anything every player must be able to do. See [Which device sends what](../javascript-api/scene-settings.md#which-device-sends-what), [ButtonType](../reference/enums.md#buttontype) and [HandSide](../reference/enums.md#handside).

**On Controller Axis Update** gives the thumbstick (`X Axis`, `Y Axis`) and **On Trigger Axis Update** how far the trigger is pulled. To stop the app using a button while your world does, see the **Set Block** nodes under [Player](overview.md#bs-node-categories).

## Waiting and timers

A flow can wait. **Wait For Seconds** (under `Time`) pauses the flow for a number of seconds, then carries on.

![On Click with Coroutine ticked: Transform: Rotate Y 90, Wait For Seconds 5, Transform: Rotate Y -90](../images/visual-scripting/vs-door-timer.png)

A door that swings open when clicked and closes again 5 seconds later.

A flow can only wait if its event node has **Coroutine** ticked. Select the event node and tick **Coroutine** in the Graph Inspector; the node then shows a double arrow in its top-right corner, as On Click does above. Without it, the Console says `Port 'enter' on '...' can only be triggered in a coroutine.`, naming the Wait node, and the flow stops there.

- Each click starts a flow of its own. A second click during those 5 seconds opens the door another 90°. Keep a Graph variable that says the door is open and test it with **If** first, or put a **Cooldown** in front.
- **Timer** counts a duration and fires on each tick and at the end; **Cooldown** lets a flow through only once in a set time. Both are under `Time`, and neither needs Coroutine.
- **Wait Until** and **Wait While** wait for a condition instead of a time.

## Events between graphs

Graphs can start each other. Both kinds of event below stay on this player's device: they don't go over the network.

**Custom events** go to the graphs on one object.

![On Click wired to Trigger Custom Event named Ring; Custom Event named Ring wired to Audio Source: Play](../images/visual-scripting/vs-custom-event.png)

**Trigger Custom Event** fires the event named `Ring` on its target object (**This** here). Every **Custom Event** node named `Ring` in a graph on that object runs. Both nodes are Unity's own, under `Events`; change **Arguments** to pass values along.

**Global events** go to every graph in the world, on any object. The SDK adds them.

![On Click wired to Trigger Global Event named LightsOut](../images/visual-scripting/vs-global-event-send.png)

![On Global Event named LightsOut wired to Light: Set Enabled, set to false](../images/visual-scripting/vs-global-event-receive.png)

One switch, many lights: put the first graph on the switch and the second on each light. **Trigger Global Event** is under `BS > Utils`, **On Global Event** under `Events > BS > Utils`.

## Players coming and going

| Node | Fires when |
|---|---|
| On User Joined | A player arrives, you included, and for each player already there when you arrive. Outputs `User Info` |
| On User Left | A player leaves. Outputs `User Info` |
| On User Leaving | You are about to leave the world. Save what you want to leave behind here |
| On Player Teleported | You were teleported, by anything. `Is Spawn` is true when you arrived or respawned: use it to reset a game |

`User Info` is a BSUser: the player's `name`, `id`, `uid`, `isLocal` and `isSpaceAdmin`. Connect it to an **Expose** node to read them. The [Node Reference](overview.md#event-nodes) has the details of each.

## Multiplayer: messages and shared values

Your graphs run on every player's device, each on its own copy of the world. What happens on one device stays there unless you send it. Graphs have two ways to send things:

| | One-shot message | Space state |
|---|---|---|
| What it is | A message to everyone else, sent once | A value the space keeps, that everyone can read |
| Use it for | Things that happen: a bell rings, a shot is fired | Things that are: a lamp is on, the score is 3 to 1 |
| Comes back to the sender | No | Yes, as a change |
| Players who arrive later | Never see it | Get every value |

See [Multiplayer](../multiplayer/overview.md) for the full picture.

### One-shot: a bell everyone hears

![On Click wired to SendOneShot with Data ring, then Audio Source: Play; On One Shot's Data equals ring through If to Audio Source: Play](../images/visual-scripting/vs-one-shot.png)

The top row sends `ring` to every other player when the bell is clicked, and plays the sound for the player who clicked: a one-shot never comes back to its sender. The bottom row runs on everyone else's device: when `ring` arrives, it plays the sound there.

- **SendOneShot** is **Send a One Shot Message** under `BS > Networking`; **On One Shot** is under `Events > BS > Networking`. Its **All Instances** box is ignored.
- Every On One Shot in the world hears every one-shot, so check `Data` before acting on it, as the **Equal** and **If** do here.

### Space state: a shared switch

A lamp that every player sees in the same state, including players who arrive later. It takes two graphs on the lamp: one to write the value when clicked, one to follow it.

![On Click to If; Get Space State Value lamp equals on decides between Set Space State Value lamp off and lamp on](../images/visual-scripting/vs-shared-switch-click.png)

The click graph reads the space's `lamp` value with **Get Space State Value** and writes the opposite one: `off` if it's `on`, and `on` otherwise. It doesn't touch the light itself.

![On Space State Value Changed for lamp; its Value equals on sets Light: Set Enabled](../images/visual-scripting/vs-shared-switch-listen.png)

The listening graph turns the light on or off whenever `lamp` changes, on every player's device. The writer's own change comes back to them too, so their lamp follows it like everyone else's, and a player who arrives later gets the current value.

- The nodes are under `BS > Networking` (shown as **Get Space Value** and **Set Space Value**) and `Events > BS > Networking` (shown as **Space Value Changed**).
- With **Is Public Property** ticked, any player can change the value. Untick it for a protected value, which only the world's owner, its group's Owners and Moderators and SideQuest admins can change; see [Who can write, and what lasts](../multiplayer/overview.md#who-can-write-and-what-lasts).
- Text comes out as it went in (`on`). With **Value Is JSON** ticked, the value is JSON, such as `42`, `true` or an object.
- Space state is kept for a day after the last change. To clear what you don't need, use **On User Leaving**, and only when its **Is Last User** is true: other players are still using the values otherwise.

## Menus and UI

- **On World Option** fires when the local player presses a **BS World Option** on the object: a button on their radial menu. It outputs `Is On`. See [WorldOption](../components/special.md#worldoption).
- **UI panels** made with the UI nodes have their own events, **On UI Click**, **On Slider Changed** and the rest. See [UI events](overview.md#event-nodes).

## From your page's JavaScript

Your world's page can start a graph with `scene.SendToVisualScripting`, which fires **On BullSchript Callback Received**, and a graph can call your page's functions. [JavaScript and Graphs](javascript.md) shows both directions.
