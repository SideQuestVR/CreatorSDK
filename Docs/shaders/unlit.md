# Unlit

`BS/Mobile/Unlit` draws the base texture and colour as they are, with no lighting. Use it for screens, signs, glowing parts, skies inside objects and text.

On Quest it's also what every material on a shader outside this set is drawn with, for everyone (see [On Quest](overview.md#on-quest)): the material keeps its main texture, colour, cutout or transparency, render face and sorting.

**Use it in place of:** URP Unlit, the built-in Unlit and Mobile/Unlit shaders, TextMeshPro, sprites and UI, and opaque particles.

**Cost:** the cheapest surface shader. 11 instructions per pixel, 31 with every keyword feature on; 40 per vertex, about 24 of them the wind, which is skipped while Wind Strength is 0 (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Scroll Speed** | `_ScrollSpeed` | Vector (X, Y) | 0, 0 | Slides the base map, in tiles a second: see [Scroll and Wind](overview.md#scroll-and-wind). 0 stands still |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Alpha Only Texture** | `_AlphaOnly` | Toggle | Off | Reads the base map's colour as white and uses only its alpha. For font atlases and other Alpha 8 textures, whose colour reads black |
| **Vertex Color** | `_VertexColor` | Toggle | Off | Multiplies in the mesh's vertex colours |
| **Wind Strength** | `_WindStrength` | Range 0 to 1 | 0 | About how far the wind pushes a vertex at its strongest, in metres. 0 is no wind |
| **Wind Speed** | `_WindSpeed` | Range 0 to 10 | 1 | How fast the mesh sways. 1 is a slow sway of about six seconds |
| **Wind Mask** | `_WindMask` | Popup | Whole Mesh | Which parts sway: Whole Mesh, Vertex Color Red, Vertex Color Alpha, UV1 Y or UV2 Y. See [Scroll and Wind](overview.md#scroll-and-wind) |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Text and Sprites

A TextMeshPro material drawn with Unlit on Quest, or switched to it in the Inspector, gets **Vertex Color** (the text colour) and **Alpha Only Texture** on. Distance-field text is drawn as Cutout at 0.5, which gives sharp letters at normal weight; outlines, glow, softness and bold are left out. Sprites and UI become Transparent with vertex colour, and UI masks don't clip them.

## Tips

- Unlit casts no shadows, with or without wind.
- For flowing water, set **Scroll Speed** on a tiling texture; a second, see-through layer scrolling another way on top gives it depth.
- For a glow, Additive is cheaper than a bright emissive lit material, and doesn't need bloom.
