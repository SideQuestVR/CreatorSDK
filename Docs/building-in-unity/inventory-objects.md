# Inventory Objects

An inventory object is one Unity prefab that a player keeps in their account and brings into worlds: a lamp, a hat stand, a musical box, a vehicle to look at. You build it in the Builder's **Inventory** tab, and it lands in your own inventory. In the app, **Me > Inventory** lists what you have; spawn one in a world and the other players there can see it, pick it up and save their own copy.

?> Inventories are being switched on gradually. While yours isn't, the Inventory tab says so; you can still check and photograph a prefab.

## Making One

1. **Make a prefab** of the object, and save it. Its own size and rotation are kept; where its root sits doesn't matter.
2. **Open the Builder's Inventory tab:** **Creator SDK > Builder**, then **Inventory**; or right-click the prefab in the Project window and choose **BS > Build Inventory Object**.
3. **Sign in** at the top of the [Builder](builder.md) if you aren't: one sign-in serves every tab. If the tab says your sign-in is from before inventories, sign out and in again.
4. **Pick the prefab**, and give the object a name (up to 80 characters) and a description (up to 500). If its scripts should be able to find your other objects, or be found by them, give it a **link tag** too (see [Linked Objects](#linked-objects)).
5. **Read the checklist.** Red items stop the build, amber ones are worth a look, and the rest are just so you know.
6. **Look at the pictures** (see [Pictures](#pictures)).
7. **Press Build and upload.** The window builds the object for Windows and Quest into one [encrypted bundle](encrypted-bundles.md), checks that it fits in your storage, and uploads it. Building switches Unity between the two platforms, so it takes a while the first time, and scripts reload when it's done.

**Cancel** stops between steps. Nothing is added to your inventory until every file has arrived.

Both **Android** and **Windows** Build Support have to be installed (see [Installation](../getting-started/installation.md)). Building never changes your prefab. It does turn on **Read/Write** in the import settings of the models the prefab uses.

## What It Can Be Made Of

| Allowed | |
|---|---|
| Meshes, skinned meshes, sprites, lines, trails | With any material. Other players at Safe see the [built-in shaders](../safety-levels/shaders.md) you pick (see below) |
| Particle systems, lights | |
| 3D audio | |
| Animator and Animation | **One Animator at most, on the prefab's root.** They may move, show and hide parts, and change material values (colours, numbers) and blend shapes. They can't swap materials or sprites, change lights, sounds, physics or scripts, or have events |
| LOD groups | |
| Text | Text Mesh, TextMeshPro and BS Text |
| Physics | Rigidbody, and box, sphere, capsule and mesh colliders |
| Constraints | Position, Rotation, Scale, Parent, Aim and Look At |
| Jiggle bones | Jiggle Rigs, up to 24 bones in all (fewer at Safe and Balanced: see [Safety Levels](../safety-levels/overview.md)) |
| BS components | Text, Billboard, Light, Rigidbody, Physic Material, the four colliders, Grababble, Grab Handle, Held Events, Geometry, Object Id, and up to 3 Attached Objects |
| Visual Scripting graphs | **One Script Machine at most, on the prefab's root.** Made of the nodes on the object list. Scripts in objects are not switched on for everyone yet: until they are, they stay off |

The one-Animator, one-Script-Machine rule holds in every version and at every safety level. The Builder won't upload a version with two of either, or one on a child, and the app won't show one.

Joints, seats, cameras that draw to a texture, video, browsers and mirrors are allowed too, but other players only run them at some [safety levels](../safety-levels/overview.md): seats from Balanced, and cameras, video, browsers and mirrors only at Full Trust. Anything else is refused: canvases, portals, teleporters, settings, page scripts, events set in the Inspector, and any script that isn't in the list. The checklist names the component and where it is. [What Each Level May Use](what-content-may-use.md) lists every component and node, by level.

**An object can attach up to 3 parts to you**, such as a hat or a pair of gloves. Give each part a BS Attached Object and choose its bone. You can have 3 parts attached at once, counting everything you've spawned: to attach another, take one off first. An object with more than 3 attaches none of them, and the Builder refuses it. A seat's own Attached Object doesn't count, as it puts the player on the object. To change your whole look, use the avatar creator or, from level 50, a [custom avatar](custom-avatars.md).

Nothing in an object can load an address, so an object can never tell anyone's device to fetch something from your server.

An object without a collider (or with none switched on) gets a box around it, so it can still be picked up. The box is only for that: nothing collides with it, so players and other objects pass through, and the object stays where it is put. Add your own colliders to make it solid, or for a closer fit.

A few things change when an object is spawned, so that it behaves in anyone's world:

- **Physics.** With a Rigidbody that isn't kinematic and a collider of its own, the object falls (if it uses gravity) and can be pushed and thrown. Otherwise, it stays where it is put until someone picks it up.
- **Mesh colliders** become convex.
- **Lights** reach at most 15 m, are at most 5 bright and cast no shadows; directional and area lights are taken off.
- **Audio** is 3D and heard up to 20 m away. Players hear it through their own **Inventory Volume**, which is 20% unless they change it.
- **Particles** push nothing and send no messages, and don't carry lights.
- **Tags and layers** are cleared.
- **Placement.** It is spawned standing on the floor in front of the player, its blue axis towards them.
- **Grabbing.** If you add no Grababble or Grab Handle, it can be held anywhere it has a collider. Grababble and Held Events never block the player's buttons.
- **Geometry** has at most 64 segments a side (and a knot 8 turns), sizes up to 30 m, and point lists up to 4,096 characters, however it was set.
- **Shaders at Safe.** On other players' copies at the Safe [safety level](../safety-levels/overview.md) (the default on Quest), only the [15 built-in shaders](../safety-levels/shaders.md) run: each of yours is drawn with the one you picked for it in the Builder. Balanced and Full Trust copies, and your own copy, keep every shader you built it with.

## Safety Levels

Each player picks how much of other players' objects runs on their device: **Off**, **Safe** (the default on Quest), **Balanced** (the default on PC) or **Full Trust**. You can build a Safe, a Balanced and a Full Trust version of the same object in the Builder's three slots; each player sees the one for their level, or the next safer one, or a placeholder box. Scripts run on other players' copies only at Balanced and Full Trust. See [Safety Levels](../safety-levels/overview.md) and [Walkthrough: an Inventory Object](../safety-levels/object-walkthrough.md).

## Your Copy and Everyone Else's

Everyone in the room has their own copy of your object. **Your copy** is the one on your device, as the player who spawned it; it stays yours when someone else picks it up. A few things only work there:

- **Attached Object** attaches a part to you (never to anyone else): on the bone you choose, without physics. Everyone sees it on you. On other copies the component is taken off.
- **Attach To Player, Detach From Player, Send Haptic Impulse** and **Set Synced Value** run on your copy, and on other players' Full Trust copies. On Balanced copies they do nothing and end that script's flow: there, "the player" would be them.

To show everyone what your copy's scripts decide, use **synced values**: **Set Synced Value** (on your copy) sets a named value, and **Get Synced Value** and **On Synced Value Changed** read it on every copy, yours included. They take true/false, numbers, text up to 256 characters, Vectors, Quaternions and Colors; an object may have 32 of them, set up to 10 times a second. **Is Owner** says whether a script runs on your copy.

### Limits

| | Most |
|---|---|
| Longest side | 30 m |
| Triangles | 500,000. Over 100,000 is a warning: fewer runs better on Quest |
| GameObjects | 1,000 |
| Materials | 64 |
| Lights | 4 |
| Audio sources | 4 |
| Particle systems | 10, with 2,000 particles at once between them |
| Rigidbodies | 1: the object moves as one |
| Colliders | 64 |
| Attached Objects | 3, seats not counted |
| Textures and meshes, in memory | 256 MB on each platform |
| Sound, compressed | 10 MB on each platform |
| File size | 100,000,000 bytes (95.3 MB), for Windows and Quest together |

The file's size counts towards everyone's storage who keeps the object, and everyone who sees it downloads their platform's part of it. Textures are usually most of it: lower their **Max Size**, and compress them.

## Linked Objects

Objects you spawn can work together: a cat that walks over to its bed and lies down in it, a lantern that lights up when its matches are near. Each object's scripts still act only on that object; what links them is that one can **find** the others and **read** them.

Give every object that should be found the same **link tag**, in the Builder's Inventory tab: up to 32 letters, digits, `_` and `-`, such as `cat-furniture`. The tag is built into the object, and kept with the prefab's slots, so an update has it too. An object that only looks for others needs no tag of its own.

Three nodes, in **BS > Content**:

| Node | What it gives |
|---|---|
| Find Linked Objects | The other objects in the room that the **same player** spawned with this `Link Tag`: `Objects`, a list of at most 16, and `Count`. Every device lists them in the same order, but only the ones it has loaded, so two devices' lists can differ. It never holds the object itself |
| Linked Object Pose | Where one of them (`Object`) is, in world space: `Position` and `Rotation`. `Found` is false, and the rest zero, once it has gone |
| Read Linked Synced Value | One of its [synced values](#your-copy-and-everyone-else39s), `Name`, as its owner's copy last set it: `Value`, and `Has Value` (false until it is set, and once the object has gone) |

That is all a linked object gives. A script can't move it, change it, or reach any of its parts, so to make two objects agree on something, one says it with a synced value and the other reads it.

For the cat and its bed, both tagged `cat-furniture`:

1. **The bed** sets a synced value `free` to true, and to false while something lies in it.
2. **The cat**, now and then (a **Timer**, or **On Update** with a **Cooldown**): **Find Linked Objects** `cat-furniture`, then **First Item** of `Objects`. If **Read Linked Synced Value** `free` is true, it walks to **Linked Object Pose**'s `Position` and lies down.
3. Let **your copy** decide (**Is Owner**), and share what it decided with synced values, as for anything else everyone should see the same way.

Rules that hold everywhere:

- **Only the same player's.** An object finds only the objects spawned by the player who spawned it, never anyone else's, so nothing another player brings can find, read or move yours. What counts is who spawned them, not who made them: a cat you made and a bed you saved from someone else are linked when you spawn both and both have the tag.
- **A tag isn't yours alone.** Anyone can give their object the same tag, so a linked object may not be the one you made, and its synced values say whatever its maker chose. Check what you read before trusting it: a value you expect, a position that isn't too far away.
- **On every copy.** Like the rest of an object's scripts, these run on your own copy, and on other players' copies at Balanced and Full Trust. Each copy finds the objects on its own device, and one that is still loading there, or shown as a placeholder, isn't found yet: look again now and then rather than once, and check `Found` before using a position.
- **In the app only.** In Unity's Play mode nothing is linked, and Find Linked Objects gives an empty list.

## Pictures

The window takes four pictures by itself, in a small studio of its own: the main one from the front corner, then the front, a side and the back. The **front** is the side that faces along the prefab's blue axis. The main picture is the one players see in their inventory.

- **Turn left** and **Turn right** turn the object in the main picture.
- **Retake** takes all four again. They're also taken again when you save the prefab, or a material or texture it uses.

Pictures show the prefab as it is in Unity, without its own lights, and at the nearest level of detail. Things that are only made when it's spawned don't show in them.

## Storage

Your inventory holds a certain amount, which grows with your level: 50 MB at level 1, up to 512 MB at level 50. The bar in the window shows how much is used, and what the next level holds. Each object counts with its full size, whether you made it or saved it. Going down a level removes nothing, but nothing can be added until it fits.

If an object doesn't fit, the window says how much is missing, and uploads nothing. Make it smaller, or remove something from the list.

## Updating, Replacing and Deleting

An object never changes once it's uploaded. An update is a **new** object, which leaves everyone else's copy as it is.

Building a prefab you've uploaded before, or pressing **Update** on one of your objects, asks what to do, with the size of both:

- **Replace mine:** the old one leaves your inventory and its storage is free again. The new one takes its place.
- **Keep both:** the new one is added beside it.

Which prefab became which object is remembered in `ProjectSettings/BSInventoryObjects.json`. Without that file, **Update** still works: pick the prefab yourself.

**Delete** takes one of your objects out of your inventory. Anyone who saved it keeps it. Objects you saved from someone else have **Remove** instead, which only removes your copy.

## In Worlds

An object stays in the world while the player who spawned it does, and goes when they leave. Anyone can save a copy of what they see. Owners, moderators and staff can remove any object.

Players can spawn objects in every world unless its owner turns it off, for everyone but the owner, moderators and staff:

- on **altvr.app**, in your world's **Edit world**: **Players can spawn objects from their inventory**;
- in the world itself, with the **Enable Object Spawning** setting, and a lock that keeps it off. See [Object spawning](../javascript-api/scene-settings.md#object-spawning).

Turning it off takes the objects that are already there with it.
