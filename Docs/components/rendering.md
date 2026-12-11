# Rendering & Visual Components

Lights, materials, text, billboards, mirrors, skinned meshes, passthrough and custom shaders: the components that change how objects look.

## Light

Adds a real-time light. It wraps a Unity Light: in the Inspector, set the values on the Light component.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `type` | number | 0 | A `BS.LightType`: `Spot` (0), `Directional` (1) or `Point` (2) |
| `color` | Vector4 | 1, 1, 1, 1 | Colour, RGBA from 0 to 1 |
| `intensity` | number | 1 | Brightness |
| `range` | number | 10 | How far the light reaches, in metres (Point and Spot) |
| `spotAngle` | number | 30 | Cone angle in degrees (Spot) |
| `innerSpotAngle` | number | 21.8 | Inner cone angle in degrees (Spot) |
| `shadows` | number | 0 | A `BS.LightShadows`: `None` (0), `Hard` (1) or `Soft` (2) |

The default type is Spot, pointing along the object's +Z. `BS.LightType`'s other members are light types the app can't render in real time.

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Light({
    type: BS.LightType.Point,
    color: new BS.Vector4(1, 0.9, 0.8, 1),
    intensity: 2,
    range: 10,
    shadows: BS.LightShadows.None
}));
```

![BS Light in the Unity Inspector](../images/components/light.png)

</div>

## Material

Applies a material/shader to the object.

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Material({
    shaderName: "Unlit/Diffuse",        // Shader name
    texture: "https://example.com/texture.png",
    color: new BS.Vector4(1, 1, 1, 1),  // RGBA tint
    side: BS.MaterialSide.Front,        // Front, Back, Double
    generateMipMaps: false,
    normalMap: "",                      // Optional maps: empty = off (URL, asset id or scheme reference)
    roughnessMap: "",                   //   read from the GREEN channel (white = rough)
    aoMap: "",                          //   read from the RED channel
    textureScale: 1,                    // UV tiling, or tiles per metre on the triplanar shaders
    normalStrength: 1,
    shaderProperties: "",               // The shader's other values as JSON, see below
    part: ""                            // On a kit asset: which of its parts, see below
}));
```

![BS Material in the Unity Inspector](../images/components/material.png)

</div>

The bundled diffuse shaders come in two families, each with an opaque and an alpha-blended twin, and
all four tint by `color` (the Transparent twins also honour its alpha):

| Shader | Mapping |
|---|---|
| `Unlit/Diffuse`, `Unlit/DiffuseTransparent` | Mesh UVs, tiled by `textureScale` |
| `Unlit/DiffuseTriplanar`, `Unlit/DiffuseTriplanarTransparent` | World-space triplanar (no UVs needed); `textureScale` = tiles per metre |

**The built-in shaders.** `shaderName` also takes any of the 15 [built-in shaders](../shaders/overview.md) by name,
for example `"BS/Mobile/Standard Lit"`. On these the properties above go where that shader expects them:

| Property | On a built-in shader |
|---|---|
| `texture`, `textureScale` | The base map and its tiling |
| `color` | The base colour. With an alpha below 1 the material draws see-through; at 1 it draws solid |
| `side` | Which faces are drawn |
| `normalMap`, `normalStrength` | The normal map and its strength, on the shaders that have one |
| `roughnessMap`, `aoMap` | Not used |

**The shader's other values.** `shaderProperties` holds values for the shader's own properties, as a JSON object of
property name to value. Each [shader's page](../shaders/overview.md) lists its properties.

```js
material.shaderProperties = JSON.stringify({
    _Smoothness: 0.8,
    _EmissionColor: [1, 0.5, 0, 1],
    _EmissionMap: "https://example.com/glow.png",
    _RenderMode: 1                      // 0 Opaque, 1 Cutout, 2 Transparent, 3 Additive, 4 Multiply
});
```

| Kind of property | Value |
|---|---|
| Float, Range, toggle, enum | A number, or `true` / `false`. A Range is held to its limits |
| Color | `[r, g, b]` or `[r, g, b, a]` |
| Vector | `[x, y]`, up to `[x, y, z, w]` |
| Texture | A texture reference, as below |

Only the properties the current shader has are written. The rest stay in the text and do nothing, so a value comes back
when you switch to a shader that has it. The base map, base colour, cull, normal map and normal strength are left to the
properties above. On the built-in shaders `_RenderMode` picks the blending; without it the material is see-through when
`color`'s alpha is below 1. It works on any shader, your own included.

Blending, depth, culling and stencil properties (`_SrcBlend`, `_DstBlend`, `_ZWrite`, `_ZTest`, `_ColorMask`, `_Stencil...`)
are never written from here, on any shader. The text holds up to 64 values in 16,384 characters; a longer one is dropped
whole. Each different text is a material of its own, kept until the world is left, so set it when something changes and
not every frame.

**Texture references.** `texture`, `normalMap`, `roughnessMap`, `aoMap` and a texture in `shaderProperties` each take one of:

| Reference | What it loads |
|---|---|
| An absolute URL (`https://…/brick.png`) | An image downloaded from the web. `generateMipMaps` applies to it. |
| `cc0:{slug}/{map}/{size}` | A texture from the CC0 texture library. `map` is `basecolor`, `normal` or `mask`; the mask packs R = AO, G = roughness, B = metallic, so `roughnessMap` and `aoMap` can both point at it. A 256 px preview shows at once for `basecolor`, and the texture at the requested size replaces it once it has downloaded. Resolved by the app; in Play mode only when the `com.sidequest.textures-cc0` package is installed. |
| `asset_browser_world` or `asset_browser_<id>` | A live web page: your space's own page, or a BS Browser's. The material follows the page, so it stays current when the browser resizes. See [Browser Textures](../browser/textures.md). |

Anything else (a relative path, a typo) leaves the slot at the shader's default.

**On the parts of a kit asset.** A [KitAsset](special.md#kitasset) draws a model from the app's library, and the
model's meshes are not objects of their own. `part` puts a Material on one of them, in place of the material that
mesh came with. Add the Material to the object that has the KitAsset, one for each part you want to change:

```js
// A wall with a window: the wall is the mesh on the model's root, the pane a child called Glass.
const wall = new BS.GameObject({ name: "Wall" });
await wall.AddComponent(new BS.KitAsset({ path: "LP_SciFi_Interior/Prefabs/Walls/SM_Wall_05_V1.prefab" }));

// Every part, tinted.
await wall.AddComponent(new BS.Material({ part: "*", color: new BS.Vector4(0.6, 0.8, 1, 1) }));
// One part, with a shader and values of its own.
await wall.AddComponent(new BS.Material({
    part: "/Glass",
    shaderName: "BS/Mobile/Standard Lit",
    color: new BS.Vector4(0.9, 0.2, 0.2, 0.5),
    shaderProperties: JSON.stringify({ _Smoothness: 0.9 })
}));
```

| `part` | The material goes on |
|---|---|
| `""` | The object's own mesh (a Geometry), as it always has |
| `"*"` | Every part of the kit asset |
| `"/"` | The mesh on the model's root |
| `"/Door/Handle"` | The mesh at that path of names below the root |
| `"/Leg#2"` | The second of several meshes with the same name in one place, in the model's order (`#3` the third) |
| `"/Door@1"` | That mesh's second material slot (`@2` the third). Without it, the first |

- A Material that names a part wins over the `"*"` one on that part. Of two that name the same part, the one
  added last shows.
- The levels of detail of one mesh are one part: `Tree_LOD0`, `Tree_LOD1` and `Tree_LOD2` are all `"/Tree"`.
- With `texture` left empty the part keeps the texture it came with (a kit's colours are usually one shared
  palette picture), under your `color`, and `textureScale` multiplies its tiling. `texture: "none"` takes the
  texture off. Any other value is a texture reference as above.
- Destroying the Material, or emptying its `part`, puts back what the part came with. It makes no difference
  whether the Material is added before or after the model appears, and it is applied again when `path` changes.
- A part that the kit draws with a shader of its own (leaves that sway, water) loses that effect while a
  Material is on it.
- A `part` that the model does not have does nothing. On an object with no KitAsset the Console says so.
- A `part` is up to 512 characters. An app from before `part` existed ignores it, and the Material shows on
  nothing there.

The world builder lists a model's parts in its **Materials** card. From C#, `BSKitAsset.Parts` holds them once the
model has appeared, each with its `Key`.

## Text

3D text, drawn with TextMesh Pro. It reads from the object's back (−Z), the opposite of its blue axis.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `text` | string | "" | The text |
| `color` | Vector4 | 1, 1, 1, 1 | Colour, RGBA from 0 to 1 |
| `fontSize` | number | 2 | Font size |
| `horizontalAlignment` | number | 1 | A `BS.HorizontalAlignment`: `Left` (0), `Center` (1) or `Right` (2) |
| `verticalAlignment` | number | 1 | A `BS.VerticalAlignment`: `Top` (0), `Center` (1) or `Bottom` (2) |
| `richText` | boolean | true | Allow TextMesh Pro rich-text tags such as `<b>` and `<color>` |
| `enableWordWrapping` | boolean | true | Wrap lines at the edge of the text box |
| `rectTransformSizeDelta` | Vector2 | 20, 5 | Size of the text box, in metres |

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Text({
    text: "Hello World",
    color: new BS.Vector4(1, 1, 1, 1),
    fontSize: 2,
    horizontalAlignment: BS.HorizontalAlignment.Center,
    verticalAlignment: BS.VerticalAlignment.Center,
    richText: true,
    enableWordWrapping: true,
    rectTransformSizeDelta: new BS.Vector2(10, 5)
}));
```

![BS Text in the Unity Inspector](../images/components/text.png)

</div>

## Billboard

Turns the object to face the player's view.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `smoothing` | number | 0 | 0 turns instantly; larger values turn more smoothly |
| `enableXAxis` | boolean | true | Rotate around X |
| `enableYAxis` | boolean | true | Rotate around Y |
| `enableZAxis` | boolean | true | Rotate around Z |

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Billboard({
    smoothing: 0,
    enableXAxis: false,  // stay upright: turn around Y only
    enableYAxis: true,
    enableZAxis: false
}));
```

![BS Billboard in the Unity Inspector](../images/components/billboard.png)

</div>

## Gaussian Splat

`BS.GaussianSplat` draws a Gaussian splat capture (3D Gaussian Splatting): a cloud of soft, coloured blobs that
together look like a photographed scene or object. Give it the address of a `.ply` file; the app downloads it when
the space loads or when `url` changes. Move, rotate and scale the GameObject to place it.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `url` | string | "" | The capture: a binary `.ply` from 3D Gaussian Splatting (the format most trainers and editors export) |
| `maxSplats` | number | 0 | The most splats drawn at once. 0 lets the app choose for the device |
| `resolution` | number | 0 | The size of the buffer splats are drawn into, as a share of the screen's (0.25 to 1). Smaller is faster and softer. 0 lets the app choose |
| `autoQuality` | boolean | true | Lower resolution and distant detail while the frame rate would drop, and raise them again after (standalone headsets) |
| `occludeByWorld` | boolean | true | Opaque world geometry in front of the splats hides them. Costs about 3 ms a frame on a Quest 3 when splats fill the view |
| `shDegree` | number | -1 | View-dependent colour, 0 (none) to 3 (all the file has). -1 lets the app choose: 1 on a Quest 3, 0 on a Quest 2 or Quest Pro, 3 on PC |
| `loadState` | string | "none" | Read only: `none`, `loading`, `loaded`, `failed`, or `unsupported` (an app that cannot draw splats) |
| `loadError` | string | "" | Read only: why the last load failed |
| `splatCount` | number | 0 | Read only: how many splats were loaded (fully transparent ones are left out) |

```js
const garden = new BS.GameObject("Garden");
const splat = await garden.AddComponent(new BS.GaussianSplat({ url: "https://example.com/garden.ply" }));
splat.On("loaded", () => console.log(splat.loadState, splat.splatCount, splat.loadError));
splat.On("progress", (e) => console.log("loading", e.detail.progress)); // up to 0.8 while downloading, then reading

// A tighter budget and no view-dependent colour, for a capture in the background
splat.maxSplats = 150000;
splat.shDegree = 0;
```

**Budgets.** Splats are expensive to draw on a standalone headset, mostly in the pixels they cover. The app keeps
them within a budget for the device: on a Quest 3 about 400,000 splats drawn at once up close and 480,000 from two
metres away hold 72 fps in an otherwise empty space; a Quest 2 or Quest Pro is given about half (not measured yet). Nearby parts of a capture keep their
full detail and distant parts lose their least important splats first. A file larger than the device takes is
refused with a `loadError` that says so (Quest 3: 1.5 million splats or 384 MB; Quest 2 and Quest Pro: 800,000 or
200 MB). Cut big captures down before uploading, for example with
[splat-transform](https://github.com/playcanvas/splat-transform), and use a
[Platform Filter](../building-in-unity/platform-filter.md)'s headset boxes to give older headsets a smaller file.

**What else to know**

- The file is a binary little-endian `.ply` with the usual 3D Gaussian Splatting properties (`x y z`, `f_dc_*`,
  `f_rest_*`, `opacity`, `scale_*`, `rot_*`), all floats. Captures differ in which way is up: if yours comes in
  upside down or facing away, rotate the GameObject.
- The address follows the same rules as other downloads: http or https, and nothing on the player's own network
  unless the space itself is served from there.
- A capture that fails to load does not stop the space opening: check `loadState` and `loadError`.
- Several captures in one space share one budget, and they are drawn one after another, not sorted into each
  other: keep them from overlapping.
- Splats show in the player's view, not in mirrors, camera photos or other cameras that draw into a texture.
- In the Unity editor's Play mode the creator SDK has no splat renderer: the component reports `unsupported` and
  shows a box gizmo where it sits.

## Mirror

Creates a reflective mirror surface: 2.5 × 2.5 m, seen from the object's back (−Z). Scale the object to change its size.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `renderTextureSize` | number | 1024 | Pixels per eye of the reflection; higher is sharper and costs more. 0 = Auto: the headset's (or screen's) resolution, at most 2048 |
| `cameraClear` | number | 1 | What fills the reflection behind objects: 1 = Skybox, 2 = Solid Color, 3 = Depth Only, 4 = Nothing |
| `backgroundColor` | string | "#000000" | Colour used with Solid Color, as a hex string |
| `display` | number | 0 | What it shows: 0 = everything on its culling layers, 1 = only the players' avatars, 2 = its layers without the avatars |
| `avatars` | number | 0 | Whose avatars: 0 = everyone's, 1 = only the local player's own |
| `antiAliasing` | number | 1 | Smooths jagged edges (MSAA): 1 = off, 2, 4 or 8 samples |
| `shadows` | boolean | true | Draws shadows in the reflection |
| `quality` | number | 0 | 0 = High (the settings above), 1 = Low: half the resolution, no anti-aliasing, no shadows |

<div class="docs-tabs">

```js
const mirror = await obj.AddComponent(new BS.Mirror({
    renderTextureSize: 1024,
    cameraClear: 2,
    backgroundColor: "#202030",
    display: 1,         // only the players' avatars, see-through around them
    avatars: 1          // ...and only your own
}));

mirror.display = 0;     // change either one any time
```

![BS Mirror in the Unity Inspector](../images/components/mirror.png)

</div>

**Methods:**

```js
mirror.SetCullingLayer(5);   // Show only this layer in the mirror
mirror.AddCullingLayer(6);   // Also show this layer
```

**Ready-made:** **GameObject > BS > Objects > Mirror with Controls** is a mirror with a panel where players pick Everything, People or Just me, and High or Low quality, for themselves; see [Easy Prefabs](../building-in-unity/easy-prefabs.md#mirror-with-controls).

**In the Inspector** every setting is a drop-down (Camera Clear, Display, Avatars) or a colour picker (Background Color).

**At runtime, without code:** BS Mirror has one-call methods you can pick from a UnityEvent (a button's On Click) or a Visual Scripting node: `ShowEverything`, `ShowAvatarsOnly`, `ShowWorldOnly`, `ShowAllAvatars`, `ShowLocalAvatarOnly`, `UseHighQuality`, `UseLowQuality`. Visual Scripting can also set `Display`, `Avatars`, `Quality`, `AntiAliasing` and `Shadows` directly.

**A-Frame:** `<a-entity sq-mirror="display: avatars; avatars: local; quality: low">`. `display` takes `everything`, `avatars` or `world`; `avatars` takes `all` or `local`; `quality` takes `high` or `low` (numbers work too). Changing the attribute later changes the mirror.

**Quality:** a mirror renders the room a second time for each eye, so it is one of the most expensive things in a world. Set `renderTextureSize` to 0 (Auto) to match the headset, add `antiAliasing` for clean edges up close, and turn `shadows` off where the reflection doesn't need them. `quality` 1 (Low) is the cheap version of the same mirror (half resolution, no anti-aliasing, no shadows) that players can pick on Mirror with Controls. Keep the culling layers to what the reflection needs, and give big mirrors a way to switch off.

**Only your own avatar:** with `avatars` 1 each player sees only themself (and the copies on Avatar Mirrors, which show them too). With `display` 0 the world stays and other players drop out of the reflection; with `display` 1 it shows just you, see-through around you. Each client decides for itself, so everyone in the room sees their own reflection in the same mirror.

**Avatars only:** with `display` 1 the mirror shows every player's avatar (yours, everyone else's and the copies standing on [Avatar Mirrors](../building-in-unity/easy-prefabs.md#avatar-mirror-bsavatarmirror)) and nothing else, whatever its culling layers say. Around them the mirror is see-through, so they stand over whatever is behind it; `cameraClear` and `backgroundColor` don't apply. `display` 2 does the opposite: the world without anyone in it. Avatars only exist in the client, so in SDK Play Mode an avatars-only mirror shows everything on its culling layers instead.

## InvertedMesh

Turns the object's mesh inside out, so you see it from inside: a sky sphere, or a room built from a box. It reverses the mesh's triangles once, when it starts. Normals aren't flipped, so it looks best with an unlit material.

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Sphere({ radius: 50 }));   // the shape first
await obj.AddComponent(new BS.InvertedMesh());
```

![BS Inverted Mesh in the Unity Inspector](../images/components/inverted-mesh.png)

</div>

The object needs its mesh by the time the component starts, so add the shape first. If the shape is rebuilt later (a property changes), the new mesh isn't turned inside out.

## SkinnedMeshRenderer

Exposes a skinned mesh, such as a character in your scene, to your script, most usefully its blend shapes. It works with the Skinned Mesh Renderer already on the object and doesn't add one, so add a **BS Skinned Mesh Renderer** in the Inspector next to it and [find it from your script](overview.md#using-objects-placed-in-the-editor). The Skinned Mesh Renderer's own settings win, and are read back into the properties.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `updateWhenOffscreen` | boolean | false | Keep skinning even when no camera sees the mesh |
| `skinnedMotionVectors` | boolean | true | Motion vectors for the skinned mesh |
| `quality` | number | 0 | Most bones per vertex: 0 = Auto, or 1, 2 or 4 |
| `blendShapes` | string | — | Read-only: the blend shapes as JSON, `{"blendShapes":[{"index":0,"name":"smile","weight":0}, …]}` |
| `bones` | string | — | Read-only: the bones as JSON, `{"bones":[{"name":…,"path":…,"instanceId":…}, …]}`, paths relative to the root bone |
| `rootBoneInstanceId` | number | — | Read-only: Unity instance ID of the root bone |

**Methods:**

<div class="docs-tabs">

```js
const scene = BS.Scene.GetInstance();
const face = await scene.Find("Face");
const smr = face.GetComponent(BS.CT.SkinnedMeshRenderer);

const smile = await smr.GetBlendShapeIndex("smile");   // -1 if there's no such shape
await smr.SetBlendShapeWeight(smile, 100);              // weights run 0 to 100
const weight = await smr.GetBlendShapeWeight(smile);   // 100
```

![BS Skinned Mesh Renderer in the Unity Inspector](../images/components/skinned-mesh-renderer.png)

</div>

`blendShapes` lists the weights from when the component started; it isn't updated by `SetBlendShapeWeight`.

## Passthrough

Turns a surface into a window to the player's real room: the headset's passthrough shows through it. On any object with a mesh, choose **Add Component > BS > Passthrough**. That also puts the **BS Passthrough** material on its renderer. For a ready-made one, choose **GameObject > BS > Objects > Passthrough Box**: a 1 m box with no collider, so it's a window rather than a wall. A quad makes a window, a hole in a wall shows the room behind it, and an inverted sphere around the player (with [InvertedMesh](#invertedmesh)) makes the whole world mixed reality.

Things in front of the window still cover it, and transparent things in front of it blend over it as usual. The material's **Opacity** and **Mask (alpha)** fade the window, for soft edges. Its whole surface still counts as window, even where the mask is fully transparent: it writes depth there, and an older-style transparent shader in front of that part can let a little of the room through.

While a window is open on a headset that shows passthrough, post-processing (bloom and the like) and HDR are off for the whole world, because both would hide the window.

It's an ordinary component with nothing in the script API. To open or close a window from a script or a graph, enable or disable its object. The headset's passthrough stays on while any enabled Passthrough is in the world, and turns off about two seconds after the last one goes. Passthrough costs the headset battery and heat, so close windows nobody is looking at.

Passthrough works on standalone headsets that offer it to OpenXR apps: Quest, Steam Frame, Pico 4 Ultra and Android XR. Everywhere else the window draws its **Fallback Colour** (black unless you change it): on PC VR over Link or SteamVR, on desktop, in the editor, and in mono views such as photos, recordings, mirrors and portals.

Keep windows on your world's own layers, such as Default. The client draws the Menu, UIOnTop, AvatarOnTop and AvatarPreview layers over the world, so a window on one of those cuts through everything in front of it, the player's hands included. The Inspector warns about this.

Windows mark their pixels with stencil bit 128, so don't write that bit in your own shaders. Where it's set, the client leaves the pixel's transparency as it is: a shader that sets it outside a window can let the room show through, and one that clears it inside a window closes the window there.

## Custom shaders in VR

The headset draws both eyes in one pass: single-pass instanced rendering, or multiview on Quest. A shader has to pass the eye from its vertex program to its fragment program, or it shows in one eye only.

Shader Graph does this for you, and so do URP's own shaders, so only hand-written `.shader` files need it. Play mode on a flat screen doesn't show the problem: check custom shaders in a headset.

The numbered lines are the ones a vertex and fragment program need:

```hlsl
#pragma vertex Vertex
#pragma fragment Fragment
#pragma multi_compile_instancing

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

struct Attributes
{
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID                   // 1
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO                       // 2
};

Varyings Vertex(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);                  // 3
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);   // 4
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    output.uv = input.uv;
    return output;
}

half4 Fragment(Varyings input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input); // 5: before anything that depends on the eye
    return half4(input.uv, 0, 1);
}
```

**Screen textures.** `_CameraOpaqueTexture` and `_CameraDepthTexture` hold one slice per eye, so declaring one as a `sampler2D` reads the same eye on both sides. Include URP's declaration and use its helper, which picks the right eye (it needs step 5):

```hlsl
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

// In the fragment program:
half3 behind = SampleSceneColor(GetNormalizedScreenSpaceUV(input.positionCS));
```

For depth, include `DeclareDepthTexture.hlsl` and call `SampleSceneDepth`. For other per-eye textures of your own, use `TEXTURE2D_X` and `SAMPLE_TEXTURE2D_X`.

!> The app's Quest settings turn the opaque and depth textures off, so on Quest a shader that reads them doesn't get the scene. That goes for Shader Graph's **Scene Color** and **Scene Depth** nodes too. Effects built on them, such as refraction or soft edges against geometry, work on Windows only: give Quest a version that doesn't need them, with a [Platform Filter](../building-in-unity/platform-filter.md).

The checklist's **VR shaders** check warns about hand-written shaders that miss these steps. It reads the `.shader` file itself, so a shader that keeps its vertex program's output in an include isn't checked.
