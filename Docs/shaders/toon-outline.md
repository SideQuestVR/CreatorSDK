# Toon Outline

`BS/Mobile/Toon Outline` is [Toon](toon.md) with an outline. The outline is a second draw of the mesh: a copy pushed out along its normals with its front faces hidden, so only a rim of it shows around the model. That doubles the vertex work and the draw calls of everything that uses it.

**Use it in place of:** Poiyomi materials with outlines on, toon shaders with "outline" in their name, and VRChat/Mobile/Toon Standard (Outline).

**Cost:** as [Toon](toon.md), plus the outline draw. 36 instructions per pixel with its matcap, rim light, highlight, ramp and shadow colour map off, 192 with every feature on; 68 per vertex. The outline draw adds 8 to 30 per pixel, 53 on a mesh with a baked lightmap, and 42 per vertex (Direct3D 11, a rough guide: see [The Shaders](overview.md#the-shaders)).

## Properties

Everything [Toon](toon.md) has, and:

| Inspector name | Property | Type | Default | Description |
|---|---|---|---|---|
| **Outline Width (cm)** | `_LineWidth` | Range 0 to 10 | 0.5 | Thickness in centimetres at the object's scale (Poiyomi's units). 0 turns the second draw off |
| **Outline Color** | `_LineColor` | Color | Near black (0.1) | Lit by the main light and ambient light, without shading |
| **Outline Mask (R)** | `_OutlineMask` | Texture | White | Width multiplier, in red: black parts get no outline |

**Keywords:** as Toon. The outline draw reads `_ALPHATEST_ON` too, so cutout parts have no outline where they have holes.

**Baked lightmaps:** as Toon. The outline isn't lit by a lightmap baked in Unity: it takes the main light and the ambient light, as on a mesh without one. Under light baked in the app the outline takes the baked light and nothing realtime.

## Tips

- The outline is drawn for Opaque and Cutout only. Transparent, Additive and Multiply materials leave it out.
- Use the mask to keep the outline off the face and fine parts, where it can look heavy.
- Hard edges with split normals open gaps in the outline. Smooth normals, or a slightly thinner outline, hide them.
