# Bumped Specular

`BS/Mobile/Bumped Specular` is [Bumped Diffuse](bumped-diffuse.md) with a shiny highlight from the main light. The base texture's alpha can mask the highlight, as the older mobile shaders did ("Base (RGB) Gloss (A)").

**Use it in place of:** VRChat/Mobile/Bumped Mapped Specular, and the built-in legacy and mobile Bumped Specular and Specular.

**Cost:** low to middling. 57 instructions per pixel, 78 with every keyword feature on; 76 per vertex. With a baked lightmap, 113 per pixel and 70 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Normal Map** | `_BumpMap` | Texture | Flat | A tangent-space normal map. Always read |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |
| **Specular Color** | `_SpecColor` | Color | Dark grey (0.2) | Colour and strength of the highlight |
| **Smoothness** | `_Smoothness` | Range 0 to 1 | 0.5 | Higher is a smaller, sharper highlight |
| **Gloss From Base Alpha** | `_GlossFromBaseAlpha` | Toggle | On | The base map's alpha masks the highlight: white is shiny, black is matte |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout, `LIGHTMAP_ON` on a mesh with a baked lightmap.

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. The highlight still comes from the main light (from the baked sun on light baked in the app), and the normal map shapes the main light but not the baked light. See [Lighting](overview.md#lighting).

## Tips

- In Cutout and Transparent modes the base alpha also cuts or fades the surface. Turn **Gloss From Base Alpha** off if that alpha isn't a gloss mask.
- Switching a legacy material to it carries its **Shininess** over as Smoothness.
