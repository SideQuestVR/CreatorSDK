# Toon Lit

`BS/Mobile/Toon Lit` is the simplest cartoon shader: flat colour with one hard shadow edge. The lit side takes the light's colour, the shadow side is tinted by **Shadow Color**, and the edge between them is one pixel wide, anti-aliased.

**Use it in place of:** VRChat/Mobile/Toon Lit.

**Cost:** low. 29 instructions per pixel, 49 with every keyword feature on; 67 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Shadow Color** | `_ShadowColor` | Color | Grey-blue (0.7, 0.7, 0.75) | Multiplies the light on the shadow side. White means no shadow |
| **Shadow Border** | `_ShadowBorder` | Range 0 to 1 | 0.5 | Where the shadow starts: lower moves it further round to the dark side |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Tips

- The shadow side keeps some of the light, so a model never goes black in a bright world.
- For a soft edge, a ramp, rim light or matcap, use [Toon](toon.md).
