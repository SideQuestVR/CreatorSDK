# Bumped Diffuse

`BS/Mobile/Bumped Diffuse` is [Diffuse](diffuse.md) with a normal map: a matte surface with small bumps and grooves that catch the light.

**Use it in place of:** VRChat/Mobile/Bumped Diffuse, and the built-in legacy and mobile Bumped Diffuse.

**Cost:** low. 34 instructions per pixel, 54 with every keyword feature on; 75 per vertex. With a baked lightmap, 78 per pixel and 69 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Normal Map** | `_BumpMap` | Texture | Flat | A tangent-space normal map. Always read |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout, `LIGHTMAP_ON` on a mesh with a baked lightmap. The normal map is always read, so without one use [Diffuse](diffuse.md).

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. The normal map shapes the main light but not the baked light. See [Lighting](overview.md#lighting).
