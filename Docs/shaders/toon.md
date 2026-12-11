# Toon

`BS/Mobile/Toon` is a light toon shader for avatars and stylised objects, adapted from the [Poiyomi Toon Shader](https://github.com/poiyomi/PoiyomiToonShader) (MIT License). It keeps the parts most avatars use: step or ramp shading with a shadow colour, one matcap, one rim light, a toon highlight, a normal map and emission. It uses Poiyomi's property names, so a Poiyomi material keeps those settings when you switch it to Toon.

**Use it in place of:** Poiyomi Toon and other toon shaders (see [Porting](overview.md#toon-shaders)), and VRChat/Mobile/Toon Standard.

**Cost:** about Toon Lit's with its extras off; with everything on, the highest in the set. 36 instructions per pixel with its matcap, rim light, highlight, ramp and shadow colour map off, 192 with every feature on; 68 per vertex. A baked lightmap adds about 55 per pixel and takes 6 off per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | Off | Multiplies the base colour by the mesh's vertex colour |
| **Normal Map** | `_BumpMap` | Texture | None | A tangent-space normal map. It moves the shadow edge |
| **Normal Scale** | `_BumpScale` | Float | 1 | Strength of the normal map |
| **Lighting Type** | `_LightingMode` | Popup | Step | **Step**: a shadow edge set by Border and Blur. **Ramp Texture**: the Ramp sets the shading. **Flat**: no shading |
| **Ramp** | `_ToonRamp` | Texture | White | Ramp Texture only. Read left (shadow) to right (lit). Set its **Wrap Mode** to **Clamp** |
| **Ramp Offset** | `_ShadowOffset` | Range -1 to 1 | 0 | Ramp Texture only. Slides the ramp: higher is more lit |
| **Shadow Color** | `_ShadowColor` | Color | Lilac (0.82, 0.76, 0.85) | Multiplies the light on the shadow side |
| **Shadow Color Map** | `_ShadowColorTex` | Texture | None | A painted shadow colour: its colour, blended in by its alpha, multiplies Shadow Color. Uses the base map's tiling |
| **Shadow Border** | `_ShadowBorder` | Range 0 to 1 | 0.5 | Step only. Where the shadow starts |
| **Shadow Blur** | `_ShadowBlur` | Range 0 to 1 | 0.1 | Step only. How soft the edge is |
| **Shadow Strength** | `_ShadowStrength` | Range 0 to 1 | 1 | 0 removes the shading |
| **Min Brightness** | `_LightingMinLightBrightness` | Range 0 to 1 | 0 | Light never goes below this, so the model shows in dark worlds |
| **Max Brightness** | `_LightingCap` | Range 0 to 10 | 1 | Light never goes above this, so the model doesn't wash out in bright worlds |
| **Specular Strength** | `_SpecularStrength` | Range 0 to 1 | 0 | A hard-edged highlight from the main light. 0 turns it off |
| **Specular Color** | `_SpecularColor` | Color | White | Colour of the highlight |
| **Specular Size** | `_SpecularSize` | Range 0 to 1 | 0.2 | Size of the highlight |
| **Specular Blur** | `_SpecularBlur` | Range 0 to 1 | 0.05 | Softness of its edge |
| **Matcap** (Enable) | `_MatcapEnable` | Toggle | Off | Turns the matcap on |
| **Matcap** | `_Matcap` | Texture | White | A matcap image: the lit sphere the surface takes its colour from by facing |
| **Matcap Color** | `_MatcapColor` | Color | White | Tints the matcap. Its alpha scales the mask |
| **Matcap Intensity** | `_MatcapIntensity` | Range 0 to 5 | 1 | Brightness of the matcap |
| **Matcap Border** | `_MatcapBorder` | Range 0 to 5 | 0.43 | How much of the matcap image is used: 0.5 reaches its edge |
| **Matcap Mask (R)** | `_MatcapMask` | Texture | White | Where the matcap shows, in red |
| **Matcap Replace** | `_MatcapReplace` | Range 0 to 1 | 1 | How much the matcap replaces the base colour |
| **Matcap Multiply** | `_MatcapMultiply` | Range 0 to 1 | 0 | How much it multiplies the base colour |
| **Matcap Add** | `_MatcapAdd` | Range 0 to 1 | 0 | How much it adds to the base colour |
| **Rim Light** (Enable) | `_EnableRimLighting` | Toggle | Off | Turns the rim light on |
| **Rim Color** | `_RimLightColor` | Color | White | Its alpha scales the rim |
| **Rim Width** | `_RimWidth` | Range 0 to 1 | 0.8 | How far in from the silhouette the rim reaches |
| **Rim Blur** | `_RimBlur` | Range 0 to 1 | 0.65 | Softness of its inner edge |
| **Rim Power** | `_RimPower` | Range 0 to 10 | 1 | Higher pushes the rim towards the edge |
| **Rim Brightness** | `_RimBrightness` | Range 0 to 10 | 1 | The rim added to the base colour, which is then lit |
| **Rim Emission** | `_RimStrength` | Range 0 to 20 | 0 | The rim added as light of its own, which shows in the dark |
| **Emission Map** | `_EmissionMap` | Texture | White | Light the surface gives off, multiplied by Emission Color |
| **Emission Color** | `_EmissionColor` | HDR Color | Black | Black turns emission off |
| **Global Illumination** | | Popup | None | Shown under the emission. **Baked** has a lightmap bake take the emission as light for the things around it |

The matcap and rim light change the base colour before it's lit, so they darken in shadow and in dark worlds. Masks use the base map's tiling and offset. And the [common settings](overview.md#common-settings).

**Keywords:** `_NORMALMAP` when a normal map is set, `_EMISSION` when Emission Color isn't black, `_ALPHATEST_ON` for Cutout, `LIGHTMAP_ON` on a mesh with a baked lightmap. The matcap, rim light, highlight, ramp and shadow colour map have no keyword: they're skipped when they're off (the shadow colour map when none is set).

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. As on [Toon Lit](toon-lit.md), the baked light is used as it was baked: the ramp or step and **Shadow Color** shade only the main light added on top, and **Min Brightness** and **Max Brightness** still hold the total. On light baked in the app nothing is added on top, and the highlight follows the baked sun. See [Lighting](overview.md#lighting).

## From Poiyomi

Taken from Poiyomi, simplified to one layer each: the half-Lambert light map and the shadow edge with border and blur (its "Multilayer Math" lighting with one layer), the ramp texture with an offset ("Texture Ramp"), shadow strength, minimum and maximum brightness, the matcap's UV ("Normal / UTS" mode) and its replace, multiply and add blend, and the rim light's width, blur and power. Left out: audio link, decals, extra layers, dissolves, glitter, hue shifting, light volumes and the rest.

A Poiyomi material switched to Toon in the Inspector keeps the values of every property above that it has, its shadow colour map (`_ShadowColorTex`, as in lilToon) too. Its other **Lighting Type**s become **Step**, and with **Limit Brightness** off, Max Brightness becomes 10.

## Tips

- For flat cartoon colour with a hard shadow only, [Toon Lit](toon-lit.md) costs a fraction of this.
- Keep **Max Brightness** at 1 for avatars: worlds with bright lights won't wash them out.
- For an outline, use [Toon Outline](toon-outline.md).
