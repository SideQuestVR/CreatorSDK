# MatCap Lit

`BS/Mobile/MatCap Lit` is [Diffuse](diffuse.md) with a matcap: an image of a lit sphere that the surface takes colour from by the way it faces you. It's a cheap way to fake shine, metal or a painted look. The matcap is added to, or multiplies, the base colour before lighting, so it follows the world's light.

**Use it in place of:** VRChat/Mobile/MatCap Lit.

**Cost:** low. 49 instructions per pixel, 69 with every keyword feature on; 66 per vertex. With a baked lightmap, 93 per pixel and 60 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Base Map** | `_BaseMap` | Texture | White | Colour (RGB) and alpha (A) |
| **Base Color** | `_BaseColor` | Color | White | Multiplies the base map |
| **Vertex Color** | `_VertexColor` | Toggle | On | Multiplies in the mesh's vertex colours |
| **Matcap** | `_Matcap` | Texture | Black | The matcap image |
| **Matcap Color (A Strength)** | `_MatcapColor` | Color | White | Tints the matcap; its alpha is the matcap's strength |
| **Matcap Border** | `_MatcapBorder` | Range 0 to 1 | 0.43 | How much of the matcap image is used: 0.5 reaches its edge |
| **Matcap Blend** | `_MatcapMode` | Popup | Add | **Add** brightens the base colour; **Multiply** tints it |

And the [common settings](overview.md#common-settings).

**Keywords:** `_ALPHATEST_ON` for Cutout, `LIGHTMAP_ON` on a mesh with a baked lightmap.

**Baked lightmaps:** a mesh with a lightmap is lit by it in place of the light probes. The matcap is as usual. See [Lighting](overview.md#lighting).

## Tips

- Matcap images should be square, with the sphere filling it, and the **Wrap Mode** set to **Clamp**.
- With **Add**, black parts of the matcap change nothing. With **Multiply**, white parts change nothing.
