# Lighting

The **Lighting** window sets the sun for your world: which way it shines, whether it casts shadows, and the soft shading where objects meet. This page covers each setting, rebaking after you move things, and what your visitors see.

Open it with the sun button (**Lighting**) in the editor's header. It is there in Simple and Advanced mode. You can also reach it from [World settings](world-settings.md), which has a **Lighting** button and a **Rebake lighting** button of its own.

<!-- screenshot: the Lighting window open, showing IN THE WORLD, SHADOWS AND SHADING, SUN DIRECTION and QUALITY -->

## Shadows and shading are baked, not live

Sun shadows and ambient occlusion are worked out once rather than every frame. When you move, add or remove things, the shadows and shading stay where they were until you rebake. Changing a sun setting (direction, height or a shadow quality setting) redraws the sun's shadows straight away, with everything where it is now.

Both are off in a new scene. Lighting settings are saved with each scene, so different scenes in the same world can be lit differently.

## Settings

### In the world

| Setting | What it does |
|---|---|
| **Show lights** | Shows an arrow for the sun's direction in front of you, and each light's reach and cone, while you edit. Only you see these, and only in the editor. It is not saved with the scene. |

### Shadows and shading

| Setting | What it does |
|---|---|
| **Sun shadows** | Shadows cast by the sun. Off by default. |
| **Ambient occlusion** | Soft shading where objects meet. Off by default. |
| **Rebake lighting** | Works out the sun shadows and ambient occlusion again, for where everything is now. |

### Sun direction

| Setting | What it does |
|---|---|
| **Direction** | Which way the sun shines from, in 15° steps all the way round. Starts at 45°. |
| **Height** | How high the sun is above the horizon, from 10° to 80° in 10° steps. Starts at 50°. |

### Quality

| Setting | What it does |
|---|---|
| **Shadow resolution** | The size of the shadow map: **512**, **1024** (the default) or **2048**. Larger gives sharper shadows. |
| **Shadow quality** | **Low**, **Medium** or **High**. How smoothly the edge of a shadow fades. **Medium** is what the platform does on its own. |
| **Shadow softness** | How wide the edge of a shadow is, from 50% (crisp) to 300% (very soft). 100% by default. Very soft shadows on **Low** quality can look grainy. |
| **Shading from** | What the ambient occlusion is worked out from. **Colliders** (the default) uses the objects' colliders. **Visible shapes** uses what you can see, so it also covers objects that have no collider. |
| **Shading strength** | How dark the ambient occlusion is, from 50% to 300%. 250% by default. |
| **Shading detail** | **Low**, **Medium** or **High** (the default). Higher detail shows tighter shading in corners and gaps. It only costs more while a bake runs. |

While ambient occlusion is on, changing **Shading from** or **Shading detail** bakes it again by itself.

## Rebake after moving things

1. Turn on **Sun shadows**, **Ambient occlusion** or both.
2. Build. Move, add and remove objects as you like.
3. Press **Rebake lighting**: in the Lighting window, in World settings, or on the bar described below.

While ambient occlusion bakes, a small box at the top of the panel shows **Baking lighting…** with a percentage. **Rebake lighting** is busy until the bake finishes, so pressing it again does not start a second bake.

<!-- screenshot: the "Baking lighting… 40%" progress box at the top of the panel -->

### The "Lighting is out of date" bar

When sun shadows or ambient occlusion are on and something you can see has moved since the last bake, a bar appears under the header once you have stopped editing for a couple of seconds:

> **Lighting is out of date: things have moved since it was baked.**

| Button | What it does |
|---|---|
| **Rebake lighting** | Bakes the lighting again now. |
| **Later** | Hides the bar until your next edit. |

The Lighting window says the same thing above its **Rebake lighting** button, and World settings says the shadows and shading "are out of date".

The bar does not appear while a bake is running, and it does not appear when both sun shadows and ambient occlusion are off.

<!-- screenshot: the "Lighting is out of date" bar under the header, with Rebake lighting and Later -->

Opening a different scene that has no saved bake keeps the previous scene's shadows and shading, so its lighting shows as out of date until you rebake.

## What visitors see

Your lighting settings and the baked ambient occlusion are saved with the scene when you press **Save to world** (see [Scenes, saving and publishing](scenes-and-saving.md)). Visitors see the lighting of the scene that was last saved, not what you have in the editor.

If ambient occlusion is on and out of date when you save, the save bakes it first. The **Scene saved** message tells you when that did not fully work:

| The message ends with | What it means |
|---|---|
| **(ambient occlusion not baked)** | Ambient occlusion is on but there was no bake to save, so visitors get none. Rebake and save again. |
| **(ambient occlusion out of date)** | The bake did not finish in time, so the older bake was saved. Rebake and save again. |
| **(lighting not saved)** | The scene was saved but its lighting was not. Save again. |

## Related

- [Lights](../components/rendering.md#light) you place as objects have their own colour, brightness and reach. See [Abilities and components](abilities-and-components.md).
- [World settings](world-settings.md) for the sky.
