# Custom Avatars

At level 50 you can make your own avatar: a humanoid model you build in Unity, upload to your account's custom avatar
slot, and wear in every world that allows custom avatars. Only you can wear it: nobody can save a copy of your avatar.

Your account has one custom avatar slot. It is separate from your [inventory](inventory-objects.md) and doesn't use any of
its storage. What objects and avatars may be made of follows the same rules, but nothing else is shared.

## Making One

1. Import your model and set its **Rig** to **Humanoid** (Model import settings > Rig > Animation Type). Put it in a prefab
   with the **Animator** on the prefab's root.
2. Open **Creator SDK > Builder** and sign in. The **Avatars** tab shows once your account is level 50.
3. **Pick the prefab** and give it a name. The checklist says what has to change first.
4. **Press Build and upload.** The avatar is built for Windows and Quest into one [encrypted bundle](encrypted-bundles.md) and
   goes in your avatar slot. If the slot already holds one, the Builder asks first: the new avatar replaces it, and SideQuest
   deletes the old file.
5. In the app, open **Me > Avatar**, choose **Your custom avatar…**, pick it and press **Wear**.

**Remove**, beside the avatar in the tab's **Your avatar slot**, empties the slot and deletes the file.

The Avatars tab also has **Build a file only**: a local build with no checks and no upload, for avatars that ship with the app.

## What It Can Be Made Of

Skinned and plain meshes, sprites, lines and trails, particles, one point or spot light, up to two 3D sounds, LOD groups,
text, constraints, jiggle bones (Jiggle Rig), BS Text, BS Billboard and BS Geometry, and Visual Scripting graphs. No
physics: an avatar has no Rigidbody, colliders or joints, and nothing to hold. [What Objects and Avatars May
Use](what-content-may-use.md) lists every component and node.

Animations may move, show and hide parts, and change material values (colours, numbers) and blend shapes. They can't swap
materials or sprites, and can't have events. An avatar that grows past twice its size limit while it plays is shown in its
wearer's usual look instead.

### Limits

| | Most |
|---|---|
| Triangles | 70,000. Over 32,000 is a warning: everyone in a full room draws you |
| Materials | 16. Over 4 is a warning: each is drawn on its own |
| Bones | 256 |
| GameObjects | 1,500 |
| Lights | 1, point or spot, reaching 5 m |
| Audio sources | 2, heard up to 10 m |
| Particle systems | 6, with 1,000 particles at once between them |
| Jiggle rigs | 8 |
| Size | 3 m tall and 4 m across before it is scaled to you |
| Textures and meshes, in memory | 64 MB on each platform |
| Sound, compressed | 5 MB on each platform |
| File size | 100,000,000 bytes, for Windows and Quest together |

## What Other Players See

Each player chooses whose custom avatars they see, in **Settings > Custom Avatars**:

- **World Controlled** (the default): as the world says (`customAvatarsAllowed` in [Scene Settings](../javascript-api/scene-settings.md), and its lock).
- **Always Show** and **Always Hide**: whatever the world says.
- **Always Show Friends' Avatars** (off by default): their friends' custom avatars show in every world, whatever the choice above.

A player who hid yours from your card never sees it, friend or not. On a Quest, the custom avatars around them also have to
fit its memory. Anyone who doesn't see your custom avatar sees your usual look. You see yourself in it where the world
allows custom avatars, or everywhere if you chose Always Show.

On a Quest, other players see a material on one of the [mobile shaders](../shaders/overview.md) (`BS/Mobile/...`) drawn
with the app's own shader of that name; on your own Quest you see the version you built, so you may make your own shader under
one of those names. A material on any other shader is drawn unlit on every Quest. On PC every shader works as you built it.
Use the mobile shaders and you look the same to everyone.

Your avatar is only ever loaded from SideQuest, after SideQuest has checked that it is yours. Nothing in it can load an
address, so it can never make anyone's device fetch something from your server.

## Scripts

Scripts in your avatar run where the world allows them (`customAvatarScriptingAllowed`, off by default). They use the
avatar list of nodes, which is the object list without physics and holding.

Every player has their own copy of your avatar. **Your copy** is the one on your device. **Send Haptic Impulse** and **Set
Synced Value** run only there; on anyone else's copy they do nothing and end that script's flow. To show everyone what your
scripts decide, set **synced values** on your copy and read them with **Get Synced Value** or **On Synced Value Changed** on
every copy, as for [inventory objects](inventory-objects.md#your-copy-and-everyone-elses). **Is Owner** says whether a script
runs on your copy.
