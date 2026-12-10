# PBR

`BS/Mobile/PBR` is a light metallic / smoothness shader for real materials: metal, plastic, wood, stone. It uses URP's mobile lighting model for the main light, one sample of a reflection probe, and a single mask texture that holds metallic, occlusion and smoothness together.

**Use it in place of:** URP Lit and Complex Lit, the built-in Standard shaders, and VRChat/Mobile/Standard Lite.

**Cost:** higher than the other lit shaders, for its reflection and highlight. 93 instructions per pixel, 131 with every keyword feature on; 64 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Mask Map (R Metallic, G Occlusion, A Smoothness)** | `_MaskMap` | Texture | White | Metallic in red, ambient occlusion in green, smoothness in alpha. Blue isn't read. Always read: left empty, it's white |
| **Metallic** | `_Metallic` | Range 0 to 1 | 0 | Multiplies the mask's red |
| **Smoothness** | `_Smoothness` | Range 0 to 1 | 0.5 | Multiplies the mask's alpha |
| **Occlusion Strength** | `_OcclusionStrength` | Range 0 to 1 | 1 | How much the mask's green darkens ambient light and reflections. 0 ignores it |
| **Specular Highlights** | `_SpecularHighlights` | Toggle | On | The main light's highlight |
| **Environment Reflections** | `_EnvironmentReflections` | Toggle | On | The reflection probe sample. Off uses a flat colour from the world's ambient light, and saves a texture read |
| **Normal Map** | `_BumpMap` | Texture | None | A tangent-space normal map |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |
| **Emission Map** | `_EmissionMap` | Texture | White | Light the surface gives off, multiplied by Emission Color |
| **Emission Color** | `_EmissionColor` | HDR Color | Black | Black turns emission off |

And the [common settings](overview.md#common-settings).

**Keywords:** `_NORMALMAP` when a normal map is set, `_EMISSION` when Emission Color isn't black, `_ALPHATEST_ON` for Cutout.

## The Mask Map

The mask map packs three greyscale maps into one texture, which saves two texture reads per pixel. It's the same layout as HDRP's mask map, so one from there works as it is. Import it with **sRGB (Color Texture)** off.

Switching a URP or Standard material to PBR in the Inspector makes its metallic map the mask map. Those maps don't hold occlusion in green, so the switch sets **Occlusion Strength** to 0.

## Tips

- Reflections come from the reflection probe nearest the object on Quest. Bake the world's probes: see [Performance](../reference/performance.md).
- Only the main light gets a highlight. Other lights add diffuse light.
- For matte surfaces, [Standard Lit](standard-lit.md) or [Diffuse](diffuse.md) cost less.
