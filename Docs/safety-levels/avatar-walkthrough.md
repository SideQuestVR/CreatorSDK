# Walkthrough: a Custom Avatar

This builds one custom avatar in three versions: a detailed Full Trust one with your own toon shader and a scripted effect, a Balanced one without the effect, and a light Safe one that reaches Quest players.

## 1. Make the Full Trust Version

1. Set up your avatar as a prefab with a **humanoid** Animator, as in [Custom Avatars](../building-in-unity/custom-avatars.md).
2. Keep it under 70,000 triangles, 16 materials, 4 particle systems (300 particles) and 24 jiggle bones.
3. Use any shaders and scripts the avatar list allows.

## 2. Make the Balanced Version

1. Duplicate the prefab (**Ctrl+D**) and name it, for example, `Wizard Balanced`.
2. Take it under 50,000 triangles and 8 materials, 2 particle systems (200 particles) and 16 jiggle bones.
3. Remove anything that's Full Trust only (see [What Each Level May Use](../building-in-unity/what-content-may-use.md)).

It can keep your own shaders and its scripts.

## 3. Make the Safe Version

1. Duplicate again: `Wizard Safe`.
2. Take it under 32,000 triangles, **4 materials** (combine them with a texture atlas), 1 particle system with 30 particles, and 12 jiggle bones.
3. Remove sounds and lights.

Scripts won't run on other players' Safe copies, so leave the avatar looking right without them. Switch its materials to the [built-in shaders](shaders.md), or leave them and pick replacements in step 5.

?> Share meshes and textures between the versions where you can. All three are in one download.

## 4. Fill the Slots

1. Open **Creator SDK > Builder > Avatars**.
2. Sign in if you aren't.
3. Put `Wizard Safe` in **Safe**, `Wizard Balanced` in **Balanced** and `Wizard` in **Full Trust**.

The Builder checks each one against its level.

## 5. Pick Safe Shaders

If the Safe version uses shaders other than the built-in ones, the Builder lists them. Pick a built-in shader for each and confirm it. Toon shaders map well to **Toon** or **Toon Outline**.

## 6. Line It Up with the Robot

1. Press **Align** in the Full Trust slot's checklist.
2. Press **Auto Align**, then turn any fingers and feet that are still off with the rotate tool (**E**).
3. Press **Save**.

Do the same for each other prefab. Slots with the same prefab share one alignment. See [Aligning Your Avatar](../building-in-unity/custom-avatars.md#aligning-your-avatar).

## 7. Build and Upload

Press **Build and upload**. The three versions go into one file in your custom avatar slot, replacing the avatar there (SideQuest deletes the old one).

## What People See

- **You:** the Full Trust version, everywhere you wear it.
- **Players at Full Trust:** the Full Trust version.
- **Players at Balanced** (PC by default): the Balanced version.
- **Players at Safe** (Quest by default): the Safe version, drawn with your shader choices.
- **Players who turned custom avatars off:** your usual look.
