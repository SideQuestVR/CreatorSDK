# Scripts at Each Level

Visual Scripting graphs in avatars and objects run differently on each copy:

| Copy | Scripts |
|---|---|
| **Your own** (you wear it or spawned it) | Everything the content allows |
| **Other players' at Safe** | None |
| **Other players' at Balanced** | The Balanced node set, on the content's own parts. Nodes marked for the owner (attach to the player, haptics, the player's own info) run only on your copy |
| **Other players' at Full Trust** | Everything, as on your own copy |

[What Each Level May Use](../building-in-unity/what-content-may-use.md) lists every node by level. A graph using a node its copy's level doesn't allow is refused when it's built.

## Only Its Own Parts

A graph acts only on the avatar's or object's own GameObjects and components. Anything else that reaches it, such as the collider from a collision with the world, can be compared and checked for null but not changed or used: the flow stops there.

## Nodes for Held Objects

These work at Balanced, for the player holding the object on their own device:

- **Is Held By Me:** whether the local player is holding it.
- **Holder Id:** an id for whoever holds it, the same for everyone in the room and with no name in it.
- **Holder Pose:** the local holder's head and hands, while they hold it. Nothing otherwise.
- **Self Cast:** a ray from inside the object, up to 10 m, that passes through players and gives the hit point, normal and distance. Up to 4 a frame and 40 a second.
- **Holder Haptics:** a buzz in the holding hand, up to half strength and 10 a second.

## Linked Objects

These work at Balanced too, in inventory objects:

- **Find Linked Objects:** the other objects in the room that the same player spawned with a link tag, set in the Builder. Never another player's objects, and never the object itself.
- **Linked Object Pose:** where one of them is.
- **Read Linked Synced Value:** one of its synced values, read only.

A linked object's parts can't be moved, changed or reached. See [Linked Objects](../building-in-unity/inventory-objects.md#linked-objects).

## Showing Everyone the Same Thing

Each player's copy runs its own scripts. To make everyone see what your copy decides, use **synced values**: **Set Synced Value** on your copy, and **Get Synced Value** and **On Synced Value Changed** on every copy. A piece of content may have 32 of them, each up to 256 characters, set up to 10 times a second. See [Inventory Objects](../building-in-unity/inventory-objects.md).

## Limits Scripts Run Within

On every copy:

- **Time:** 5,000 steps and 4 ms a frame for one copy, 6 ms for all players' content together. A copy over that three times in 30 seconds has its scripts stopped.
- **Lights:** intensity up to 5 and range up to 15 m (on avatars, 2 and 5 m), and no more than 3 big brightness changes a second from lights and colours together.
- **Lines:** up to 1,000 points.
- **Physics:** speed up to 15 m/s, spin up to 50 radians a second, and forces set up to 60 times a second.
- **Particles:** Emit up to 200 at a time and 1,000 a second.
- **Sound:** 8 one-shots at once, 10 started a second.
- **Text:** up to 4,096 characters.
