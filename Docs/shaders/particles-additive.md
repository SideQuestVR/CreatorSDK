# Particles/Additive

`BS/Mobile/Particles/Additive` adds the particle's colour to what's behind it, so it only brightens. Black is invisible. Use it for glows, sparks, fire and magic.

**Use it in place of:** VRChat/Mobile/Particles/Additive, URP particles with **Blending Mode** Additive, and built-in particle shaders with "additive" in their name.

**Cost:** the cheapest in the set. 5 instructions per pixel, 12 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Particle Texture** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A); alpha scales the colour |
| **Tint Color** | `_BaseColor` | Color | White | Multiplies the texture |
| **Render Face** | `_Cull` | | Both Sides | |
| **Sorting Priority** | `_QueueOffset` | | 0 | -50 to 50 |

The particle system's colour (its **Start Color**, **Color over Lifetime** and so on) reaches the shader as vertex colour and multiplies the texture. Unlit, fogged towards black, with no depth write.

**Keywords:** none.

## Tips

- Overlapping particles still cost for every layer. Fewer, larger particles are cheaper on Quest than many small ones.
- Switching a legacy particle material to it doubles its **Tint Color**, as the legacy shaders doubled it.
