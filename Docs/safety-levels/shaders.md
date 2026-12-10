# Shaders for Safe

On other players' **Safe** copies, only the app's **15 built-in shaders** run:

| | | |
|---|---|---|
| [Standard Lit](../shaders/standard-lit.md) | [PBR](../shaders/pbr.md) | [Diffuse](../shaders/diffuse.md) |
| [Bumped Diffuse](../shaders/bumped-diffuse.md) | [Bumped Specular](../shaders/bumped-specular.md) | [Parallax](../shaders/parallax.md) |
| [Toon Lit](../shaders/toon-lit.md) | [Toon](../shaders/toon.md) | [Toon Outline](../shaders/toon-outline.md) |
| [MatCap Lit](../shaders/matcap-lit.md) | [Unlit](../shaders/unlit.md) | [Stereo](../shaders/stereo.md) |
| [Particles/Additive](../shaders/particles-additive.md) | [Particles/Multiply](../shaders/particles-multiply.md) | [Particles/Alpha Blended](../shaders/particles-alpha-blended.md) |

They're all `BS/Mobile/...` and come with the SDK. Balanced and Full Trust copies, and your own copy, keep your own shaders.

## Picking Replacements

When your **Safe** slot uses any other shader, the Builder lists each one, with how many of the version's materials use it and a choice of the 15. It suggests the closest match (URP Lit → PBR, Simple Lit → Standard Lit, Poiyomi → Toon, particles by how they blend), but **you have to confirm each choice**. Build stays off until every shader has one.

On other players' Safe copies, each material on that shader is then drawn with the one you picked, keeping as much of its look as that shader has: its main texture and colour, normal map, emission, metallic and smoothness, cutout, transparency, render face and sorting. See [What Carries Over](../shaders/overview.md#what-carries-over).

## Getting the Best Safe Look

- **Use the built-in shaders in the Safe version yourself.** What you see in the editor is then exactly what Safe players see, and there's nothing to pick.
- **Put the colour in the main texture.** A shader with its colour in a texture called anything but the main one may come out plain. The app looks for the main texture by name and by Unity's main-texture flag, then takes the first colour texture it finds.
- **Bake effects into textures.** Glow, gradients and patterns your own shader works out by itself won't run in Safe.
- **Watch the 4-material limit.** Combine materials with a texture atlas for the Safe version.
