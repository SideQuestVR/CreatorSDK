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
4. **Line it up with the robot**: press **Align** in its checklist. See [Aligning Your Avatar](custom-avatars.md#aligning-your-avatar).
5. **Press Build and upload.** The avatar is built for Windows and Quest into one [encrypted bundle](encrypted-bundles.md) and
   goes in your avatar slot. If the slot already holds one, the Builder asks first: the new avatar replaces it, and SideQuest
   deletes the old file.
6. In the app, open **Me > Avatar**, choose **Your custom avatar…**, pick it and press **Wear**.

**Remove**, beside the avatar in the tab's **Your avatar slot**, empties the slot and deletes the file.

The Avatars tab also has **Build a file only**: a local build with no checks and no upload, for avatars that ship with the app.

## Aligning Your Avatar

FlexaBody, the body that moves your avatar, starts from the pose it finds it in. Without an alignment, that is the pose
your model was imported in. If that pose is far from the robot's (arms hanging down, curled fingers, feet turned out), arms, fingers and feet can
point the wrong way when you move. Line your avatar up with the robot first.

1. In the Avatars tab, each filled slot's checklist starts with **Not aligned** and an **Align** button. Press **Align**.
2. Your avatar opens over a ghost robot in a T-pose, away from your scene. Your scene doesn't change.
3. Press **Auto Align**. Your avatar's arms, hands, fingers, legs and feet turn to point the robot's way.
4. Fix what is left, fingers and feet especially. Pick a bone in the list, or click its dot in the Scene view, and turn it
   with the rotate tool (**E**). With **Mirror left and right** on, the same bone on the other side turns too.
5. Press **Save**. The slot now says **Aligned with the robot**.

Aim for the robot's pose: arms straight out to the sides and level, palms down, fingers straight along the hand, legs
straight down and feet pointing forward. Auto Align leaves a small bend in each elbow. Keep it: a dead straight arm doesn't
say which way the elbow bends.

The spine, neck and head stay as you made them: they are your avatar's natural posture.

**Undo** works as usual. **Reset bone** puts one bone back as your model has it, and **Reset** puts them all back.

Your prefab never changes. The pose is kept in the Builder's setup beside it, and slots with the same prefab share one
alignment. The build puts it in the avatar, and the app puts every copy in that pose before it moves.

If your model's pose changes later (you export it again, say), the slot says so: align it again. **Remove** forgets the
alignment.

## What It Can Be Made Of

Skinned and plain meshes, sprites, lines and trails, particles, one point or spot light, up to two 3D sounds, LOD groups,
text, constraints, jiggle bones (Jiggle Rig, from the Jiggle Physics package that comes with the SDK), BS Text, BS
Billboard and BS Geometry, and Visual Scripting graphs. No
physics: an avatar has no Rigidbody, colliders or joints, and nothing to hold. [What Objects and Avatars May
Use](what-content-may-use.md) lists every component and node.

Extra arms and legs (a second pair of arms, a centaur's hind legs) aren't part of the humanoid skeleton, so nothing
animates them: they stay as modelled. The Avatar Creator's Check step lists each one and can make it copy the humanoid
arm or leg on its side (BS Limb Follow), limb by limb; every player's copy does that on its own, nothing more is sent.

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
| Trail and line renderers | 4 between them; a trail lasts up to 2 s, a line has up to 64 points (scripts are held to both) |
| Constraints | 100, waiting on each other at most 20 deep (a constraint waits on its sources and on constrained parts above it), no loops |
| Animator, Script Machine | One of each, on the prefab's root |
| Jiggle rigs | 8 |
| Size | 3 m tall and 4 m across before it is scaled to you |
| Textures and meshes, in memory | 64 MB on each platform |
| Sound, compressed | 5 MB on each platform |
| File size | 100,000,000 bytes, for Windows and Quest together |

## Talking

When its wearer speaks, the avatar's mouth moves with the voice. The Avatar Creator's Face tab sets how (BS Avatar Face):
Find it reads a VRChat avatar's lip sync, a VRM's vowel expressions, shapes named after Oculus visemes (`viseme_aa`,
`vrc.v_aa`) or vowels (`A`, `lip_a`), ARKit face shapes (`jawOpen`, `mouthFunnel` ...), a single mouth-open shape, or the
humanoid jaw bone. You can also set each viseme's shape by hand, pose mouth bones per viseme in prefab mode, or show cells
of a mouth texture (a grid of mouths). Talk and Eyes under the preview show it speaking and blinking. Without the
component, the app still finds shapes named after Oculus or VRChat visemes.

## Walking, Running and Jumping

In the Avatar Creator's **Move** step, **Locomotion** picks the app's walk style for your avatar: Male, Female, Robot or
Zombie. It covers standing, walking, running, strafing, turning, crouching and jumping. **Automatic** walks as the wearer's
usual look does. Your own walk clips aren't supported: an avatar that has some still loads, and walks with its style. For
your own animations, use emotes. In the VR (FlexaBody) preview, click the view and walk with W A S D (Shift runs), turn with
Q and E, crouch with C and jump with Space.

## What Other Players See

Each player picks a [safety level](../safety-levels/overview.md) for other players' custom avatars in **Settings**: one for everyone and one for friends. The levels are **Off**, **Safe** (the default on Quest), **Balanced** (the default on PC) and **Full Trust**. They see the version of your avatar you made for their level, or the next safer one (see [Three Versions](../safety-levels/three-versions.md)). With none that fits, or with custom avatars Off, they see your usual look. So do players in a world that doesn't allow custom avatars (`customAvatarsAllowed` in [Scene Settings](../javascript-api/scene-settings.md)), unless they chose a level themselves. A player who hid yours from your card never sees it. On a Quest, the custom avatars around them also have to fit its memory.

You always see yourself in your most trusting version, with everything in it running.

At Safe, other players see your avatar drawn with the [15 built-in shaders](../safety-levels/shaders.md), as you picked them in the Builder. At Balanced and Full Trust they see your own shaders, except in a world that turns [avatars grey](../javascript-api/scene-settings.md#one-setting-the-spawn-point-the-sky): there the built-in shaders draw it, on your own screen too, until the colours are back.

Your avatar is only ever loaded from SideQuest, after SideQuest has checked that it is yours. At Safe and Balanced nothing in it can load an address, so it can never make anyone's device fetch something from your server. Only players who give you Full Trust run its web and media parts.

## Scripts

Scripts in your avatar run where the world allows avatar scripts (`customAvatarScriptingAllowed`): on your own copy, and on
other players' copies at Balanced and Full Trust. Players who give you Full Trust run them even where the world doesn't, and
so does your own copy when your Custom Avatars setting for everyone is Full Trust. See [Scripts at Each Level](../safety-levels/scripts.md). They use
the avatar list of nodes, which is the object list without physics and holding.

Every player has their own copy of your avatar. **Your copy** is the one on your device. **Send Haptic Impulse** and **Set
Synced Value** run there, and on Full Trust copies; on Balanced copies they do nothing and end that script's flow. To show everyone what your
scripts decide, set **synced values** on your copy and read them with **Get Synced Value** or **On Synced Value Changed** on
every copy, as for [inventory objects](inventory-objects.md#your-copy-and-everyone-else39s). **Is Owner** says whether a script
runs on your copy.
