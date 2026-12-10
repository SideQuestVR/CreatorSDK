# Particles/Alpha Blended

`BS/Mobile/Particles/Alpha Blended` draws particles with ordinary transparency by the texture's alpha. Use it for smoke, dust, clouds, leaves and debris.

**Use it in place of:** URP particles with **Blending Mode** Alpha or Premultiply, built-in particle shaders with "alpha blended" in their name, and other transparent particle shaders.

**Cost:** the cheapest in the set. 5 instructions per pixel, 12 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Particle Texture** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Tint Color** | `_BaseColor` | Color | White | Multiplies the texture |
| **Render Face** | `_Cull` | | Both Sides | |
| **Sorting Priority** | `_QueueOffset` | | 0 | -50 to 50 |

The particle system's colour reaches the shader as vertex colour and multiplies the texture. Unlit and fogged, with no depth write. Soft particles and flipbook blending aren't supported.

**Keywords:** none.

## Tips

- Large transparent particles that fill the view are the most expensive thing a Quest can draw: every layer is drawn over the ones behind it.
