# Bumped Diffuse

`BS/Mobile/Bumped Diffuse` is [Diffuse](diffuse.md) with a normal map: a matte surface with small bumps and grooves that catch the light.

**Use it in place of:** VRChat/Mobile/Bumped Diffuse, and the built-in legacy and mobile Bumped Diffuse.

**Cost:** low. 32 instructions per pixel, 52 with every keyword feature on; 75 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Normal Map** | `_BumpMap` | Texture | Flat | A tangent-space normal map. Always read |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout. The normal map is always read, so without one use [Diffuse](diffuse.md).
