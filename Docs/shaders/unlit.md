# Unlit

`BS/Mobile/Unlit` draws the base texture and colour as they are, with no lighting. Use it for screens, signs, glowing parts, skies inside objects and text.

On Quest it's also what every material on a shader outside this set is drawn with, for everyone (see [On Quest](overview.md#on-quest)): the material keeps its main texture, colour, cutout or transparency, render face and sorting.

**Use it in place of:** URP Unlit, the built-in Unlit and Mobile/Unlit shaders, TextMeshPro, sprites and UI, and opaque particles.

**Cost:** the cheapest surface shader. 11 instructions per pixel, 31 with every keyword feature on; 14 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Alpha Only Texture** | `_AlphaOnly` | Toggle | Off | Reads the base map's colour as white and uses only its alpha. For font atlases and other Alpha 8 textures, whose colour reads black |
| **Vertex Color** | `_VertexColor` | Toggle | Off | Multiplies in the mesh's vertex colours |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Text and Sprites

A TextMeshPro material drawn with Unlit on Quest, or switched to it in the Inspector, gets **Vertex Color** (the text colour) and **Alpha Only Texture** on. Distance-field text is drawn as Cutout at 0.5, which gives sharp letters at normal weight; outlines, glow, softness and bold are left out. Sprites and UI become Transparent with vertex colour, and UI masks don't clip them.

## Tips

- Unlit casts no shadows.
- For a glow, Additive is cheaper than a bright emissive lit material, and doesn't need bloom.
