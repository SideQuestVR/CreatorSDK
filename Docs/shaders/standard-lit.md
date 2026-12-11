# Standard Lit

`BS/Mobile/Standard Lit` is the general-purpose lit shader: a base texture and colour, an optional normal map, one shiny highlight from the main light, and optional emission. Use it when no other shader in the set fits better.

**Use it in place of:** URP Simple Lit and Baked Lit, and any shader not in the [porting tables](overview.md#porting), Shader Graphs included.

**Cost:** low. 40 instructions per pixel, 77 with every keyword feature on; 90 per vertex, about 24 of them the wind, which is skipped while Wind Strength is 0. With a baked lightmap, 96 per pixel and 83 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A). Tiling and offset apply to every texture |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | Off | Multiplies in the mesh's vertex colours |
| **Normal Map** | `_BumpMap` | Texture | None | A tangent-space normal map |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |
| **Specular Color** | `_SpecColor` | Color | Dark grey (0.2) | Colour and strength of the highlight. Black turns it off |
| **Smoothness** | `_Smoothness` | Range 0 to 1 | 0.5 | Higher is a smaller, sharper highlight |
| **Emission Map** | `_EmissionMap` | Texture | White | Light the surface gives off, multiplied by Emission Color |
| **Emission Color** | `_EmissionColor` | HDR Color | Black | Black turns emission off |
| **Global Illumination** | | Popup | None | Shown under the emission. **Baked** has a lightmap bake take the emission as light for the things around it |
| **Wind Strength** | `_WindStrength` | Range 0 to 1 | 0 | About how far the wind pushes a vertex at its strongest, in metres. 0 is no wind |
| **Wind Speed** | `_WindSpeed` | Range 0 to 10 | 1 | How fast the mesh sways. 1 is a slow sway of about six seconds |
| **Wind Mask** | `_WindMask` | Popup | Whole Mesh | Which parts sway: Whole Mesh, Vertex Color Red, Vertex Color Alpha, UV1 Y or UV2 Y. See [Scroll and Wind](overview.md#scroll-and-wind) |

And the [common settings](overview.md#common-settings).

**Keywords:** `_NORMALMAP` when a normal map is set, `_EMISSION` when Emission Color isn't black, `_ALPHATEST_ON` for Cutout, `_WIND_ON` while Wind Strength is above 0 (it sways the shadow), `LIGHTMAP_ON` on a mesh with a baked lightmap.

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. The highlight still comes from the main light (from the baked sun on light baked in the app), and the normal map shapes the main light but not the baked light. See [Lighting](overview.md#lighting).

## Tips

- With Specular Color black it lights like [Diffuse](diffuse.md), but still pays for the highlight: use Diffuse for matte things.
- The highlight comes from the main light only. Other lights add diffuse light.
- A material switched to Standard Lit from a shader without a specular colour gets a black Specular Color, so it starts matte.
