# Diffuse

`BS/Mobile/Diffuse` is a matte lit shader: the base texture and colour, tinted by the mesh's vertex colours, lit without a highlight.

**Use it in place of:** VRChat/Mobile/Diffuse and VRChat/Mobile/Lightmapped, and the built-in legacy and mobile Diffuse and VertexLit shaders.

**Cost:** the cheapest lit shader. 17 instructions per pixel, 37 with every keyword feature on; 65 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Tips

- If a mesh comes out with odd colours or black, its vertex colours are probably not meant for display: turn **Vertex Color** off.
- VRChat/Mobile/Lightmapped also becomes Diffuse: this shader doesn't read lightmaps, so it's lit by light probes instead.
