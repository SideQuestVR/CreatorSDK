# Parallax

`BS/Mobile/Parallax` is [Bumped Specular](bumped-specular.md) with parallax: a height map shifts the texture with the viewing angle, so bricks, tiles and panels look deeper than the flat surface they're on. It reads the height map once (offset parallax), which is cheap but shallow; it doesn't hide parts of the surface behind others.

**Use it in place of:** the built-in legacy Parallax Diffuse and Parallax Specular.

**Cost:** middling: one more texture read than Bumped Specular. 64 instructions per pixel, 85 with every keyword feature on; 99 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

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
| **Gloss From Base Alpha** | `_GlossFromBaseAlpha` | Toggle | On | The base map's alpha masks the highlight |
| **Height Map (G)** | `_ParallaxMap` | Texture | Grey | Height in the green channel: white is high, black is low. Always read |
| **Height Scale** | `_Parallax` | Range 0.005 to 0.08 | 0.02 | How deep it looks |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Tips

- Keep **Height Scale** low. Large values smear the texture at grazing angles.
- Height maps import with **sRGB (Color Texture)** off.
- Use it on flat or gently curved surfaces. Without a height map, use [Bumped Specular](bumped-specular.md).
