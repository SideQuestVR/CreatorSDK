# Three Versions

The Builder's **Inventory** and **Avatars** tabs each have three prefab slots: **Safe**, **Balanced** and **Full Trust**. Each slot is the version of your avatar or object that players at that [safety level](overview.md) see.

- **Fill at least one.** Leave out the ones you don't need.
- **Use the same prefab in several slots** if one version suits them. It's stored once.
- **Make each version fit its level.** The Builder checks each slot against its level and lists what's over: too many triangles or materials, too much texture data, components the level takes off, and (for Safe) shaders that need a built-in replacement.

## Who Sees Which

A player sees the version for their own level. If there isn't one, or it's over their level's limits, they see the next **safer** version you made:

| Their level | They see |
|---|---|
| Full Trust | Your Full Trust version, else Balanced, else Safe |
| Balanced | Your Balanced version, else Safe |
| Safe | Your Safe version |
| Off | Nothing of yours |

If none fits, a player sees your **usual avatar look** in place of a custom avatar, or a **placeholder** (a see-through box the size of the object) in place of an inventory object. The placeholder moves with your object and can be picked up, but shows nothing of it.

You always see your own most trusting version: your Full Trust one if you made it, else Balanced, else Safe.

?> Most players are on Safe (on Quest) or Balanced (on PC). A **Safe** version is what reaches everyone. Without one, Quest players see your usual look or a placeholder.

## What Changes Between Versions

A version is a whole prefab, so it can differ in anything:

- **Detail:** a 70,000-triangle Full Trust avatar and a 30,000-triangle Safe one.
- **Materials:** many materials for Full Trust, a few with a texture atlas for Safe (Safe allows 4).
- **Shaders:** your own shaders in Balanced and Full Trust; the [built-in ones](shaders.md) in Safe.
- **Effects:** particles, lights and sound in Balanced; fewer or none in Safe.
- **Scripts:** a scripted Balanced version and a still Safe one (scripts never run on other players' Safe copies).

Anything a level doesn't allow is taken off other players' copies before they appear, so a version can carry a little more than its level allows: lights, sounds, particle systems and jiggle rigs past the level's counts are removed, and particle counts are lowered. What can't be taken off (triangles, materials, texture data) makes the version too big, and players get the next safer one.

## Keeping the Download Small

All three versions go into one file, and everyone who sees any of them downloads all of it. Share meshes, textures and materials between versions wherever you can: something used by two versions is stored once.

## Where the Builder Keeps Your Choices

The slots and your [shader choices](shaders.md) are saved in a small file beside the first slot's prefab, named after it (for example `Wizard Setup.asset`). Keep it with the prefabs in source control. Delete it to start the slots afresh.
