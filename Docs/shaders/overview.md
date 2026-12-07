# Mobile Shaders

The **BS/Mobile** shaders are a set of light shaders made for Quest: lit and unlit, PBR, toon, matcap and particles. Each one does as little work on the graphics chip as it can, and they come with the SDK.

## On Quest

A shader is a small program that runs on the graphics chip. One that is too heavy for a Quest can stall the chip, and on a Quest that stalls the whole app. So the app treats other players' shaders differently on Quest:

- **On PC**, everyone sees your materials with your shaders.
- **On Quest**, other players see your inventory objects and avatars drawn with these shaders. A material on any other shader is drawn **unlit**: its main texture, colour and transparency, with no light or shading. So use these shaders.

On Quest, each material is drawn like this:

| The material's shader | Other players see it with | You see your own with |
|---|---|---|
| A BS/Mobile shader | The app's own copy of that shader | The shader as built into your object |
| Any other shader | [Unlit](unlit.md) | [Unlit](unlit.md) |

So a shader you write under a BS/Mobile name runs only on your own Quest; everyone else sees the app's shader of that name.

Unlit keeps the material's main texture with its tiling, its main colour, and whether it's opaque, cutout, transparent, additive or multiply (see [What Carries Over](#what-carries-over)). Lighting, normal maps, shine and every other effect are lost.

**To decide how your object looks on Quest, use these shaders yourself.** What you see in the editor is then what Quest players see.

## The Shaders

Cost is the number of graphics-chip instructions per pixel, counted in the Direct3D 11 build of each shader, with every feature off and with every feature on. It's a rough guide for comparing the shaders with each other, not a Quest measurement. Cutout alone adds about 20, to smooth the cut edge under MSAA. Toon's lower figure has its matcap, rim light, highlight and ramp switched off. The lit shaders also run about 65 to 100 instructions per vertex, for the ambient and the other lights.

| Shader | For | Instructions per pixel |
|---|---|---|
| [Unlit](unlit.md) | No lighting: signs, screens, glowing parts, text. Opaque, cutout, transparent, additive or multiply | 11 to 31 |
| [Diffuse](diffuse.md) | Matte surfaces with one texture | 17 to 37 |
| [Bumped Diffuse](bumped-diffuse.md) | Matte surfaces with a normal map | 32 to 52 |
| [Bumped Specular](bumped-specular.md) | Shiny surfaces with a normal map | 55 to 76 |
| [Parallax](parallax.md) | Bumped Specular with depth from a height map: bricks, tiles, panels | 64 to 85 |
| [Standard Lit](standard-lit.md) | Anything: texture, optional normal map, highlight and emission | 38 to 75 |
| [PBR](pbr.md) | Metal, plastic, wood and other real materials, with a mask map and reflections | 93 to 131 |
| [MatCap Lit](matcap-lit.md) | A lit surface with a matcap for shine | 47 to 67 |
| [Toon Lit](toon-lit.md) | Flat cartoon colour with one hard shadow | 29 to 49 |
| [Toon](toon.md) | Avatars and stylised objects: ramp or step shading, matcap, rim light, highlight | 33 to 177 |
| [Toon Outline](toon-outline.md) | Toon with an outline. Draws the mesh twice | 33 to 177 |
| [Particles/Additive](particles-additive.md) | Glows, sparks, fire | 5 |
| [Particles/Multiply](particles-multiply.md) | Shadows, smoke that darkens, tints | 5 |
| [Particles/Alpha Blended](particles-alpha-blended.md) | Smoke, dust, leaves | 5 |

Every shader is in the shader menu under **BS > Mobile**.

## Common Settings

Every shader but the particle ones has these, at the top of the material's Inspector:

| Inspector name | Property | Default | Description |
|---|---|---|---|
| **Render Mode** | `_RenderMode` | Opaque | Opaque, Cutout, Transparent, Additive or Multiply: see below |
| **Render Face** | `_Cull` | Front Faces Only | Which sides are drawn: Front Faces Only, Back Faces Only or Both Sides. **Both Sides** for leaves, cloth and other thin surfaces |
| **Alpha Cutoff** | `_Cutoff` | 0.5 | Cutout only: the base alpha below which the surface has a hole |
| **Sorting Priority** | `_QueueOffset` | 0 | -50 to 50. Moves the material earlier or later in drawing; mostly for ordering transparent materials |
| **Enable GPU Instancing** | | Off | Draws many copies of the same mesh and material together |

The particle shaders have **Render Face** (default **Both Sides**) and **Sorting Priority**.

| Render Mode | What it does | Cost |
|---|---|---|
| **Opaque** | Solid | The cheapest |
| **Cutout** | Solid, with holes where the base alpha is under **Alpha Cutoff**. Edges are smoothed when MSAA is on | A little more: holes stop the chip skipping hidden pixels early |
| **Transparent** | Blended by the base alpha. No shadows, and it's drawn after solid things without hiding what's behind it | Every layer behind it is drawn too |
| **Additive** | Adds its colour to what's behind it | As Transparent |
| **Multiply** | Darkens what's behind it by its colour | As Transparent |

## Lighting

The shaders light things as cheaply as they can:

- **The main light** (the brightest directional light) is worked out for every pixel.
- **Other lights** are worked out at each vertex on Quest and added as plain diffuse light, so a point light looks softer on a mesh with few vertices. On PC, where the app uses Forward+, they are worked out per pixel.
- **Ambient light** comes from the world's light probes, or its Adaptive Probe Volumes, at each vertex.
- **Reflections** (PBR only) are one sample of the nearest reflection probe on Quest, and of the sky on PC.
- **Shadows:** the lit shaders cast shadows; none of the shaders receive them.
- **Not read:** baked lightmaps, light layers, light cookies and screen-space ambient occlusion. These shaders are made for things that move. For a world's static, light-mapped scenery, use URP's own shaders.

## Features and Keywords

Some features turn on a shader keyword, so they cost nothing when they're off: an empty normal map slot, a black emission colour or a render mode other than Cutout leaves them out. The pages list them under **Keywords**. Every combination is in the app, so a material can use any of them.

Features without a keyword (the Toon shaders' matcap, rim light, highlight and ramp) are skipped when they're off, which costs a little but not much.

## Porting

These tables give the closest BS/Mobile shader for a material on another shader, for moving your materials over by hand. The first row that matches wins, reading the tables in order. Switching a material to a BS/Mobile shader in the Inspector carries its settings over (see [What Carries Over](#what-carries-over)), so the usual way to port an object is to pick the shader from these tables for each material and then check its look.

### VRChat

| Shader | Becomes |
|---|---|
| VRChat/Mobile/Standard Lite | [PBR](pbr.md) |
| VRChat/Mobile/Toon Standard | [Toon](toon.md) ([Toon Outline](toon-outline.md) when the name goes on with "outline") |
| VRChat/Mobile/Bumped Mapped Specular | [Bumped Specular](bumped-specular.md) |
| VRChat/Mobile/Bumped Diffuse | [Bumped Diffuse](bumped-diffuse.md) |
| VRChat/Mobile/Diffuse | [Diffuse](diffuse.md) |
| VRChat/Mobile/MatCap Lit | [MatCap Lit](matcap-lit.md) |
| VRChat/Mobile/Toon Lit | [Toon Lit](toon-lit.md) |
| VRChat/Mobile/Lightmapped | [Diffuse](diffuse.md) |
| VRChat/Mobile/Particles/Additive | [Particles/Additive](particles-additive.md) |
| VRChat/Mobile/Particles/Multiply | [Particles/Multiply](particles-multiply.md) |
| Any other VRChat/Mobile shader | The BS/Mobile shader of the same name, or [Standard Lit](standard-lit.md) (VRChat/Mobile/Skybox, for one) |

The VRChat shaders that tint by vertex colour keep doing so.

### URP

| Shader | Becomes |
|---|---|
| Universal Render Pipeline/Lit | [PBR](pbr.md) |
| Universal Render Pipeline/Complex Lit | [PBR](pbr.md) |
| Universal Render Pipeline/Simple Lit | [Standard Lit](standard-lit.md) |
| Universal Render Pipeline/Baked Lit | [Standard Lit](standard-lit.md) |
| Universal Render Pipeline/Unlit | [Unlit](unlit.md) |
| Universal Render Pipeline/Particles/Unlit, Lit or Simple Lit | By **Blending Mode**: Additive to [Particles/Additive](particles-additive.md), Multiply to [Particles/Multiply](particles-multiply.md), Alpha or Premultiply to [Particles/Alpha Blended](particles-alpha-blended.md). Opaque particles become [Unlit](unlit.md) with vertex colour |
| Universal Render Pipeline/2D/... (sprites) | [Unlit](unlit.md), transparent, with vertex colour |
| Universal Render Pipeline/Toon | [Toon](toon.md), by the toon row below |
| Any other URP shader (terrain, SpeedTree and so on) | [Standard Lit](standard-lit.md) |

URP's **Surface Type**, **Blending Mode** and **Alpha Clipping** set the render mode. A metallic map becomes PBR's mask map, with its green channel not read as occlusion (URP's metallic maps don't hold occlusion there). URP's separate occlusion map, detail maps, clear coat and height map are left behind.

### Toon Shaders

| Shader | Becomes |
|---|---|
| A name with "poiyomi" in it (.poiyomi/Poiyomi Toon, and locked Poiyomi materials) | [Toon](toon.md), or [Toon Outline](toon-outline.md) when the material's outlines are on or the name has "outline" in it |
| Any other name with "toon" in it (lilToon, Unity Toon Shader and others) | [Toon](toon.md), or [Toon Outline](toon-outline.md) when the name has "outline" in it |

Toon uses Poiyomi's property names, so a Poiyomi material keeps its shading type, shadow colour, border and blur, ramp, matcap, rim light, outline, and minimum and maximum brightness, as far as Toon has them. Its **Rendering Preset** sets the render mode.

### Built-in and Other Shaders

| Shader | Becomes |
|---|---|
| Standard, Standard (Specular setup), Autodesk Interactive | [PBR](pbr.md), with **Rendering Mode** as the render mode |
| TextMeshPro/... | [Unlit](unlit.md) with vertex colour and **Alpha Only Texture**: distance-field text as Cutout at 0.5, bitmap text as Transparent. Outlines, glow and other text effects are left out |
| Sprites/..., UI/... | [Unlit](unlit.md), transparent, with vertex colour. UI masks don't clip it |
| A name with "particle" in it (Particles/..., Legacy Shaders/Particles/..., Mobile/Particles/...) | By name: "additive" to [Particles/Additive](particles-additive.md), "multiply" to [Particles/Multiply](particles-multiply.md), "alpha blended" to [Particles/Alpha Blended](particles-alpha-blended.md). Otherwise by the material's blend, and opaque particles become [Unlit](unlit.md) |
| Unlit/..., Mobile/Unlit... | [Unlit](unlit.md) |
| Legacy Shaders/ or Mobile/ Diffuse, VertexLit (also under Transparent/ and Transparent/Cutout/) | [Diffuse](diffuse.md) |
| Legacy Shaders/ or Mobile/ Bumped Diffuse | [Bumped Diffuse](bumped-diffuse.md) |
| Legacy Shaders/ or Mobile/ Bumped Specular, Specular | [Bumped Specular](bumped-specular.md) |
| Legacy Shaders/ Parallax Diffuse, Parallax Specular | [Parallax](parallax.md) |
| Anything else, Shader Graphs included | [Standard Lit](standard-lit.md) |

### What Carries Over

When you switch a material to a BS/Mobile shader in the Inspector, and when a Quest draws a material on another shader with [Unlit](unlit.md), these carry over as far as the new shader has them (Unlit has the main texture and colour, alpha cutoff, render mode, render face, sorting and vertex colour):

| From the old material | To |
|---|---|
| Main texture (`_BaseMap`, `_MainTex` or the shader's main texture), with its tiling and offset | **Base Map** |
| Main colour (`_BaseColor`, `_Color` or the shader's main colour; twice a legacy particle's `_TintColor`) | **Base Color** |
| Normal map and its scale | **Normal Map** |
| Emission colour and map, when the old material has emission switched on | **Emission** |
| Alpha cutoff | **Alpha Cutoff** |
| Metallic, smoothness (or glossiness, or legacy shininess) and a metallic map | PBR's **Metallic**, **Smoothness** and **Mask Map**; Standard Lit's **Smoothness** |
| Specular colour, when the old material has it on | **Specular Color** |
| Height map and scale | Parallax's **Height Map** |
| Opaque, cutout, transparent, additive or multiply, from URP's **Surface Type**, **Blending Mode** and **Alpha Clipping**, the Standard shader's **Rendering Mode**, Poiyomi's **Rendering Preset**, or else the material's keywords, blend settings and render queue | **Render Mode** |
| Which faces are drawn | **Render Face** |
| URP's sorting priority, or a custom render queue within 50 of its usual one | **Sorting Priority** |
| Vertex colour, for particle, sprite, text and the VRChat shaders that tint by it | **Vertex Color** |
| A TextMeshPro font atlas or other Alpha 8 main texture | Unlit's **Alpha Only Texture** |

Everything else is left behind: detail and secondary textures, texture animation, stencil settings and any effect a custom shader adds.

## Tips

- **Use one material per object where you can.** Each material is a separate draw. Put an object's textures into one texture (an atlas) and use one material for all of it.
- **1024 x 1024 is plenty for most textures** on a Quest. Bigger ones take memory and download time and rarely show.
- **Turn on GPU Instancing** for a material used by many copies of the same mesh.
- **Prefer Opaque, then Cutout, then Transparent.**
- **Leave unused features empty.** An empty normal map slot or a black emission colour costs nothing.
- **Toon Outline draws the mesh twice.** Use Toon when you don't need the outline, and Width 0 turns the second draw off.
- **Check on a Quest.** These shaders are light, but a Quest still has far less to spare than a PC: see [Performance](../reference/performance.md).
