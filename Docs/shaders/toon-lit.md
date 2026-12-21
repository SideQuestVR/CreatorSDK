# Toon Lit

`BS/Mobile/Toon Lit` is the simplest cartoon shader: flat colour with one hard shadow edge. The lit side takes the light's colour, the shadow side is tinted by **Shadow Color**, and the edge between them is one pixel wide, anti-aliased.

**Use it in place of:** VRChat/Mobile/Toon Lit.

**Cost:** low. 31 instructions per pixel, 51 with every keyword feature on; 90 per vertex, about 24 of them the wind, which is skipped while Wind Strength is 0. With a baked lightmap, 74 per pixel and 84 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Shadow Color** | `_ShadowColor` | Color | Grey-blue (0.7, 0.7, 0.75) | Multiplies the light on the shadow side. White means no shadow |
| **Shadow Border** | `_ShadowBorder` | Range 0 to 1 | 0.5 | Where the shadow starts: lower moves it further round to the dark side |
| **Wind Strength** | `_WindStrength` | Range 0 to 1 | 0 | About how far the wind pushes a vertex at its strongest, in metres. 0 is no wind |
| **Wind Speed** | `_WindSpeed` | Range 0 to 10 | 1 | How fast the mesh sways. 1 is a slow sway of about six seconds |
| **Wind Mask** | `_WindMask` | Popup | Whole Mesh | Which parts sway: Whole Mesh, Vertex Color Red, Vertex Color Alpha, UV1 Y or UV2 Y. See [Scroll and Wind](overview.md#scroll-and-wind) |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout, `_WIND_ON` while Wind Strength is above 0 (it sways the shadow), `LIGHTMAP_ON` on a mesh with a baked lightmap.

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. The baked light is used as it was baked, with its own soft shadows: the hard shadow edge and **Shadow Color** shade only the main light added on top. On light baked in the app nothing is added on top, so there is no hard edge. See [Lighting](overview.md#lighting).

## Tips

- The shadow side keeps some of the light, so a model never goes black in a bright world.
- For a soft edge, a ramp, rim light or matcap, use [Toon](toon.md).
