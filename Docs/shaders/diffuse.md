# Diffuse

`BS/Mobile/Diffuse` is a matte lit shader: the base texture and colour, tinted by the mesh's vertex colours, lit without a highlight.

**Use it in place of:** VRChat/Mobile/Diffuse and VRChat/Mobile/Lightmapped, and the built-in legacy and mobile Diffuse and VertexLit shaders.

**Cost:** the cheapest lit shader. 19 instructions per pixel, 39 with every keyword feature on; 91 per vertex, about 24 of them the wind, which is skipped while Wind Strength is 0. With a baked lightmap, 63 per pixel and 85 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Scroll Speed** | `_ScrollSpeed` | Vector (X, Y) | 0, 0 | Slides the base map, in tiles a second: see [Scroll and Wind](overview.md#scroll-and-wind). 0 stands still |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Wind Strength** | `_WindStrength` | Range 0 to 1 | 0 | About how far the wind pushes a vertex at its strongest, in metres. 0 is no wind |
| **Wind Speed** | `_WindSpeed` | Range 0 to 10 | 1 | How fast the mesh sways. 1 is a slow sway of about six seconds |
| **Wind Mask** | `_WindMask` | Popup | Whole Mesh | Which parts sway: Whole Mesh, Vertex Color Red, Vertex Color Alpha, UV1 Y or UV2 Y. See [Scroll and Wind](overview.md#scroll-and-wind) |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout, `_WIND_ON` while Wind Strength is above 0 (it sways the shadow), `LIGHTMAP_ON` on a mesh with a baked lightmap.

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes, tinted by the base colour and the vertex colours as usual. See [Lighting](overview.md#lighting).

## Tips

- If a mesh comes out with odd colours or black, its vertex colours are probably not meant for display: turn **Vertex Color** off.
- VRChat/Mobile/Lightmapped also becomes Diffuse, which reads the mesh's baked lightmap when it has one.
- For a tree, paint the trunk's vertex colours black and the crown's white, set **Wind Mask** to **Vertex Color Red**, and turn **Vertex Color** off so the paint doesn't tint the tree.
