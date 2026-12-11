# Mobile Shaders

The **BS/Mobile** shaders are a set of light shaders made for Quest: lit and unlit, PBR, toon, matcap, stereo pictures and particles. Each one does as little work on the graphics chip as it can, and they come with the SDK.

## Other Players' Safe Copies

A shader is a small program that runs on the graphics chip. One that is too heavy can stall the chip, and on a Quest that stalls the whole app. So on other players' copies at the **Safe** [safety level](../safety-levels/overview.md) (the default on Quest), only these 15 shaders run. That applies on PC and Quest alike:

| The material's shader | Other players at Safe see it with | At Balanced and Full Trust, and on your own copy |
|---|---|---|
| A BS/Mobile shader | The app's own copy of that shader | The shader as built |
| Any other shader | The built-in shader you picked for it in the Builder (see [Shaders for Safe](../safety-levels/shaders.md)), else the closest match | The shader as built |

The replacement keeps as much of the material's look as it can (see [What Carries Over](#what-carries-over)).

**To decide exactly how your avatar or object looks at Safe, use these shaders in its Safe version.** What you see in the editor is then what Safe players see.

## The Shaders

Cost is the number of graphics-chip instructions per pixel, counted in the Direct3D 11 build of each shader, with every feature off and with every feature on. It's a rough guide for comparing the shaders with each other, not a Quest measurement. Cutout alone adds about 20, to smooth the cut edge under MSAA. Toon's lower figure has its matcap, rim light, highlight, ramp and shadow colour map switched off. The lit shaders also run about 65 to 100 instructions per vertex, for the ambient and the other lights. On the four shaders with [wind](#scroll-and-wind), about 24 of the per-vertex instructions are the sway, which is skipped while **Wind Strength** is 0. A [baked lightmap](#lighting) adds about 45 per pixel in this count, or about 55 on the shaders with a highlight. The count holds the code for both kinds of baked light, and a pixel runs only its own kind; most of the rest is a smoother lightmap read for PC, and on Quest the lightmap is one more texture read (two on a shader with a highlight, under light baked in the app). It takes about 6 off per vertex.

| Shader | For | Instructions per pixel |
|---|---|---|
| [Unlit](unlit.md) | No lighting: signs, screens, glowing parts, text. Opaque, cutout, transparent, additive or multiply | 11 to 31 |
| [Stereo](stereo.md) | Unlit for stereo (3D) pictures and video: each eye sees its own half of the texture | 11 to 31 |
| [Diffuse](diffuse.md) | Matte surfaces with one texture | 19 to 39 |
| [Bumped Diffuse](bumped-diffuse.md) | Matte surfaces with a normal map | 34 to 54 |
| [Bumped Specular](bumped-specular.md) | Shiny surfaces with a normal map | 57 to 78 |
| [Parallax](parallax.md) | Bumped Specular with depth from a height map: bricks, tiles, panels | 66 to 87 |
| [Standard Lit](standard-lit.md) | Anything: texture, optional normal map, highlight and emission | 40 to 77 |
| [PBR](pbr.md) | Metal, plastic, wood and other real materials, with a mask map and reflections | 95 to 133 |
| [MatCap Lit](matcap-lit.md) | A lit surface with a matcap for shine | 49 to 69 |
| [Toon Lit](toon-lit.md) | Flat cartoon colour with one hard shadow | 31 to 51 |
| [Toon](toon.md) | Avatars and stylised objects: ramp or step shading, matcap, rim light, highlight | 36 to 192 |
| [Toon Outline](toon-outline.md) | Toon with an outline. Draws the mesh twice | 36 to 192 |
| [Particles/Additive](particles-additive.md) | Glows, sparks, fire | 5 |
| [Particles/Multiply](particles-multiply.md) | Shadows, smoke that darkens, tints | 5 |
| [Particles/Alpha Blended](particles-alpha-blended.md) | Smoke, dust, leaves | 5 |

Every shader is in the shader menu under **BS > Mobile**.

## Common Settings

Every shader but the particle ones has these, at the top of the material's Inspector:

| Inspector name | Property | Default | Description |
|---|---|---|---|
| **Render Mode** | `_RenderMode` | Opaque | Opaque, Cutout, Transparent, Additive or Multiply: see below |
| **Render Face** | `_Cull` | Front Faces Only | Which sides are drawn: Front Faces Only, Back Faces Only or Both Sides. **Both Sides** for leaves, cloth and other thin surfaces: see [Lighting](#lighting) for how a back face is lit |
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
- **Baked lightmaps** are read by the ten lit shaders: [Standard Lit](standard-lit.md), [Diffuse](diffuse.md), [Bumped Diffuse](bumped-diffuse.md), [Bumped Specular](bumped-specular.md), [Parallax](parallax.md), [MatCap Lit](matcap-lit.md), [PBR](pbr.md), [Toon Lit](toon-lit.md), [Toon](toon.md) and [Toon Outline](toon-outline.md). On a mesh that has one, the lightmap takes the place of the ambient light and is read for every pixel; the main light and the other lights still add theirs. The bake takes the material's base colour for bounced light, and the emission of Standard Lit, PBR, Toon and Toon Outline when **Global Illumination** under the emission is set to **Baked**. Unlit, Stereo and the particle shaders take no light, baked or not. Bake with fully baked lights or in **Baked Indirect** mode. In Baked Indirect a Mixed light's own light stays realtime, and since these shaders don't receive shadows it reaches indoors too; a fully baked light keeps its shadows. Subtractive and Shadowmask aren't supported: shadow masks aren't read, and a Mixed light can be counted twice. On a material with **Render Face** on **Both Sides** or **Back**, the bake treats the surface as two-sided.
- **Light baked in the app:** a world lit by the app's own light baker, in its scene editor, has lightmaps that hold all of the light: sun, sky, lamps, bounced light and soft shadows. A surface baked that way is lit by its lightmap alone. The realtime sun and lamps add nothing to it, and a highlight (Standard Lit, Bumped Specular, Parallax, PBR and Toon's highlight) comes from the baked sun. Matcaps, rim light, reflections and emission are as usual, and so is what each shader does with its light: PBR's occlusion map dims it, Toon and Toon Outline keep it between **Min Brightness** and **Max Brightness**, and Toon Outline's outline takes it too. A mesh in the same world with a bake from Unity is still lit as above.
- **Reflections** (PBR only) are one sample of the nearest reflection probe on Quest, and of the sky on PC.
- **Back faces** take the main light from their own side, so with **Render Face** on **Both Sides** the back of a leaf or the inside of a tent isn't lit as if it faced the sun. The ambient light, and on Quest the other lights, are worked out for the front and used on both sides.
- **Shadows:** the lit shaders cast shadows; none of the shaders receive them.
- **Not read:** light layers, light cookies and screen-space ambient occlusion, and a bake's directional lightmaps and shadow masks. A normal map doesn't shape baked light. For light-mapped scenery that needs those, use URP's own shaders.

## Scroll and Wind

Two effects are built in. Both are off until you set them.

**Scroll Speed** ([Unlit](unlit.md) and [Diffuse](diffuse.md)) slides the base map across the mesh, for flowing water, conveyor belts and moving signs. X and Y are in tiles a second, and are added to the UVs after the tiling and offset, so a positive X slides the picture left and a positive Y slides it down. In Cutout, the holes and the holes in the shadow move with the picture.

**Wind** ([Unlit](unlit.md), [Diffuse](diffuse.md), [Standard Lit](standard-lit.md) and [Toon Lit](toon-lit.md)) sways the mesh from side to side. **Wind Strength** is about how far a vertex moves at its strongest, in metres, **Wind Speed** is how fast it sways, and **Wind Mask** picks the parts that move:

| Wind Mask | Each vertex sways by |
|---|---|
| **Whole Mesh** | The full strength |
| **Vertex Color Red** | The red of its vertex colour: paint a trunk black and its crown white |
| **Vertex Color Alpha** | The alpha of its vertex colour |
| **UV1 Y** | The height of its first UV: none at the bottom of the texture, the full strength at the top |
| **UV2 Y** | The height of its second UV. A baked lightmap uses that UV too, so pick another mask for a light-mapped mesh |

The mask works with **Vertex Color** on or off: that toggle only decides whether the vertex colours tint the surface. The sway's timing comes from where each vertex is in the world, so gusts travel across a field and two trees don't move in step. The mesh's shadow sways with it: the inspector, `BSMaterial` and `MobileShaders.SetupKeywordsAndRenderState` switch that on from **Wind Strength**. A script, animation or property block that raises the strength from 0 by itself moves the mesh and leaves its shadow still, so call `SetupKeywordsAndRenderState` on the material afterwards.

Wind moves only what is drawn. Colliders stay where they are, and so do the bounds Unity culls the mesh by, so a mesh that sways a long way can vanish at the edge of the view: keep the strength small against the size of the mesh.

## Features and Keywords

Some features turn on a shader keyword, so they cost nothing when they're off: an empty normal map slot, a black emission colour or a render mode other than Cutout leaves them out. The pages list them under **Keywords**. Every combination is in the app, so a material can use any of them. `LIGHTMAP_ON` is Unity's own: it's on for a mesh with a baked lightmap.

Features without a keyword (the Toon shaders' matcap, rim light, highlight, ramp and shadow colour map, and wind on the surface itself) are skipped when they're off, which costs a little but not much. Scroll is two instructions per vertex whether it's moving or not.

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

Toon uses Poiyomi's property names, so a Poiyomi material keeps its shading type, shadow colour and shadow colour map, border and blur, ramp, matcap, rim light, outline, and minimum and maximum brightness, as far as Toon has them. Its **Rendering Preset** sets the render mode.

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

When you switch a material to a BS/Mobile shader in the Inspector, and when a Safe copy draws a material on another shader with a built-in one, these carry over as far as the new shader has them (Unlit has the main texture and colour, alpha cutoff, render mode, render face, sorting and vertex colour):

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
