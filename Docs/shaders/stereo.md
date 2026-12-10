# Stereo

`BS/Mobile/Stereo` is [Unlit](unlit.md) for stereo (3D) pictures and video. The texture holds a picture for each eye, side by side or one above the other, and each eye sees only its own, so the picture has depth in a headset. Use it for 3D photos, stereo video screens and stereo windows.

Anything that doesn't draw for one eye in particular (the desktop app, cameras, mirrors and photos taken in the app) shows the left eye's picture.

**Use it for:** side-by-side and over-under stereo pictures and video. The [porting map](overview.md#porting) never picks it: switch a material to it yourself, or pick it in the Builder.

**Cost:** the same per pixel as Unlit: 11 instructions per pixel, 31 with every keyword feature on. Picking each eye's half is done per vertex: 34 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Both eyes' pictures in one texture: colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Stereo Layout** | `_StereoLayout` | Side By Side (0) or Over Under (1) | Side By Side | **Side By Side:** the left eye's picture is the left half. **Over Under:** the left eye's picture is the top half |
| **Swap Eyes** | `_SwapEyes` | Toggle | Off | For pictures with the right eye's first (right-left, or the right eye's on top) |
| **Vertex Color** | `_VertexColor` | Toggle | Off | Multiplies in the mesh's vertex colours |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout.

## Tips

- Give the mesh UVs from 0 to 1 for one whole picture, as for Unlit: the shader picks each eye's half. A quad shows the whole picture to each eye.
- Shape the mesh like **one eye's** picture. A side-by-side 3840 × 1080 picture is two 1920 × 1080 pictures, so its quad is 16:9.
- **Tiling** and **Offset** crop or zoom each eye's picture. It isn't repeated: past the edge of an eye's picture, its edge pixels stretch.
- Each eye's picture stops half a texel short of the middle of the texture, so the other eye's picture doesn't bleed in along the seam.
- A video player's texture works as the base map too.
- Stereo casts no shadows.
