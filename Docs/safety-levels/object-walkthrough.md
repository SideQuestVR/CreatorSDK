# Walkthrough: an Inventory Object

This builds a scripted lantern in two versions: a Balanced one that flickers, plays a crackle and lights its surroundings, and a Safe one that just glows.

## 1. Make the Balanced Version

1. Make the lantern prefab, `Lantern`, with:
   - a mesh under 50,000 triangles and 8 materials;
   - a light;
   - an audio source with the crackle clip;
   - a particle system for sparks (at most 100 particles);
   - a script graph that flickers the light, in a Script Machine on the prefab's root (an object has one at most, and one Animator at most, also on the root).
2. Add a collider so it can be picked up.

Use the [held-object nodes](scripts.md#nodes-for-held-objects) for anything that should react to the player holding it. For example, **Is Held By Me** and **Holder Haptics** can buzz the hand when the lantern is shaken.

## 2. Make the Safe Version

1. Duplicate it: `Lantern Safe`.
2. Delete the light, the audio source, the particle system and the script graph.
3. Give the glass an emissive material on a [built-in shader](shaders.md), such as Standard Lit with emission.
4. Keep it under 32,000 triangles and 4 materials.

## 3. Fill the Slots

1. Open **Creator SDK > Builder > Inventory**.
2. Put `Lantern Safe` in **Safe** and `Lantern` in **Balanced**.
3. Leave **Full Trust** empty: Full Trust players get the Balanced version.

## 4. Check, Pick Shaders, Build

1. Read each slot's checks.
2. If the Safe version still uses a shader of your own, pick its built-in replacement.
3. Add a name, a description and pictures as usual, and press **Build and upload**. See [Inventory Objects](../building-in-unity/inventory-objects.md).

## What People See

- **You:** the Balanced version, with everything running, whatever your own level.
- **Players at Balanced or Full Trust:** the flickering, crackling lantern.
- **Players at Safe:** the glowing Safe lantern.
- **Players who turned other people's objects off:** nothing.

Without the Safe version, Safe players would see a placeholder box where your lantern is.
