# Particles/Multiply

`BS/Mobile/Particles/Multiply` multiplies what's behind it by the particle's colour, so it only darkens or tints. White is invisible, and so is anything with zero alpha. Use it for shadows under things, scorch marks, dark smoke and tinted glass effects.

**Use it in place of:** VRChat/Mobile/Particles/Multiply, URP particles with **Blending Mode** Multiply, and built-in particle shaders with "multiply" in their name.

**Cost:** the cheapest in the set. 5 instructions per pixel, 12 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Particle Texture** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A); alpha fades the effect towards none |
| **Tint Color** | `_BaseColor` | Color | White | Multiplies the texture |
| **Render Face** | `_Cull` | | Both Sides | |
| **Sorting Priority** | `_QueueOffset` | | 0 | -50 to 50 |

The particle system's colour reaches the shader as vertex colour and multiplies the texture. Unlit, fogged towards white, with no depth write.

**Keywords:** none.
