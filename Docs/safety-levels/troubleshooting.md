# Troubleshooting

## Players see my usual look, or a placeholder

They're at a level you didn't make a version for, and every safer version you made is over their level's limits (or you made none).

- **Make a Safe version** if you haven't: most Quest players are at Safe.
- **Check the Builder's checks for that slot:** triangles, materials and texture data can't be taken off, so a version over them is skipped.

## My object or avatar looks plain or white for some players

Those players are at Safe, where only the [built-in shaders](shaders.md) run.

- **Pick a closer built-in shader** for each of yours in the Builder.
- **Put the colour in the main texture**, so the replacement finds it.
- **Use the built-in shaders in the Safe version yourself**, to see exactly what Safe players see.

## A light I set up with BS Light behaves differently

BS Light is taken off every copy, yours too. The light it was on stays and works as a plain Light; set it up on the Light itself.

## Sounds, lights or particles are missing for some players

Safe copies have no sound or lights, and Safe objects have no particles. Balanced keeps 2 sounds and 1 light. Anything past a level's count is taken off other players' copies. See [the levels](overview.md#the-levels).

## Scripts don't run for some players

Scripts never run on other players' Safe copies. On Balanced copies, nodes for the owner (attach to the player, the player's info, haptics) run only on your copy. See [Scripts at Each Level](scripts.md).

## Build is greyed out

- **Every slot is empty:** fill at least one.
- **A Safe shader has no confirmed replacement:** confirm each row in the shaders list.
- **A slot has a red problem:** fix it, or take that prefab out of the slot.

## The download is big

All versions are in one file. Share meshes, textures and materials between them, and keep textures to 1024 × 1024 where you can.
