# Colours, textures and text

This page shows you how to colour a shape, cover it with a texture or one of your own pictures, and put words in the world.

You can do all of it from the quick menu beside the selected object, in a headset or on desktop. Advanced mode also has the same controls in the inspector's **MATERIAL** and **TEXT** sections.

## Colour a shape

1. Select the shape.
2. On the quick menu, press **Colour and texture**. A window opens beside the menu, and the move handles go away while it is open.
3. Pick a colour on the wheel. The shape changes as you go.
4. Press **Colour and texture** again to close the window.

<!-- screenshot: the quick menu's colour window open beside a selected box: the colour wheel, the Texture label, and the World images, Your photos and Library tiles -->

Everything you change while the window is open is one step in [History](organising.md#undo-and-redo), so one undo takes it all back.

Lower the alpha to make the shape see-through. The editor switches it to a see-through material when alpha drops below full, and back to a solid one when you raise it again.

The **Colour and texture** button is there for shapes only, and not while the object is locked. A kit piece, text and a group have no colour to change here. On a ready-made **Lamp** or **Spotlight** it colours the bulb's shape, not the light: the light's colour is on its card (see [Lighting](lighting.md)); text has its own window (see [Text](#text)). With several objects selected the button is hidden: colour one at a time.

### In Advanced mode

The **MATERIAL** section has a **Colour** row:

| Part | What it does |
|---|---|
| The swatch | Opens the colour picker, with preset colours and your recent ones. **Done** keeps the colour. **Cancel** puts back the colour it opened with. |
| The hex field | Type a colour such as `#ff8800`, then press `Enter`. |
| **a** | The alpha: 1 is solid, lower is see-through. |

The section also has **Side** (**Front**, **Back** or **Double**: which faces are drawn) and, under **Advanced**, the shader settings. See [Material](../components/rendering.md#material).

## Put a texture on a shape

The quick menu's colour window lists textures under the colour wheel. Press one to put it on the shape. **None** takes the texture off.

| Section | What is in it |
|---|---|
| **WORLD IMAGES** | Pictures uploaded to this world's assets, up to 24. Only `.png` and `.jpg` pictures. |
| **YOUR PHOTOS** | A few of your newest hand-camera photos. **More** opens all of them. |
| **LIBRARY** | The texture library. |

Using one of your photos uploads it, if it is only on your headset, and puts its address on the shape. Everyone in the world can see it. It goes only on the object you picked it for.

### Stretch or Tile

When the shape has a texture, a row under **Texture** says how it sits:

| Choice | What it does | The number |
|---|---|---|
| **Stretch** | Fills each face of the object, following its shape. | How many times it repeats across a face, such as `2×`. |
| **Tile** | The same size on every face, however big the object is. | How wide one tile is, such as `0.5 m`. |

Press **-** and **+** to make the texture smaller or bigger. Switching between **Stretch** and **Tile** starts the number again at 1.

Use **Tile** for floors and walls you scale up, so the bricks or planks stay the same size. Use **Stretch** for a picture that should fill a face once.

### The texture library (Advanced mode)

In Advanced mode, the **MATERIAL** section has more texture rows:

| Row | What it does |
|---|---|
| **Texture** | Shows the texture's name. Press it to open the **Texture library**. |
| **Fit** | **Stretch** or **Tile**, as above. |
| **Repeat** or **Tile size** | The number, typed in: times across a face for **Stretch**, metres for **Tile**. |
| **Size** | Which resolution of a library texture to use. **256 (preview)** is the small one built into the app. Library textures only. |
| **Maps** | **Normal**, **Rough** and **AO**: the library texture's extra maps, off by default. Library textures only. |

The **Texture library** window has categories on the left and **Search by name or keyword…** at the top. **No texture** is the first tile on every page. Its **THIS WORLD** group has:

- **World images**: pictures uploaded to this world's assets, and pictures already on other objects here.
- **Photos**: camera photos, with **All**, **This world** (everyone's public photos taken in this world) and **Mine** (yours, from any world).

There is no box to type a picture's address. Pictures come from the world's assets or from photos.

<!-- screenshot: the Texture library window with the THIS WORLD and LIBRARY groups on the left and a page of texture tiles -->

## Text

Text is words floating in the world. You can make it on its own or on the front of a shape.

### Add text on its own

1. Press **Add object** and pick **Text** from the ready-made objects. See [Adding objects](adding-objects.md).
2. Place it. It goes at about eye height, facing you.
3. The **Edit text** window opens. Type the words and press **Done**.

### Add text to a shape

1. Select the shape.
2. Press **Add an ability** (Simple mode) or **Add component** (Advanced mode) and pick **Text**.

The text is a new object called **Text**, inside the shape and just in front of one face. It is selected, ready to edit. It moves with the shape. Adding text to the shape itself would replace the shape, which is why the editor does it this way.

### Change the words, size, colour and line-up

Select the text, then press **Text - type what it says** on the quick menu. A window opens beside the menu:

<!-- screenshot: the quick menu's Text window: Words with Edit, Size with - and +, a row of colours, and Left, Centre, Right -->

| Row | What it does |
|---|---|
| **Words** | What it says now. **Edit** opens the **Edit text** window to type new words. |
| **Size** | **-** and **+** step through the sizes, from 0.25 to 16. |
| **Colour** | Eleven colours: white, black, grey and a bright set. |
| **Line up** | **Left**, **Centre** or **Right**. |

Each press is one step in [History](organising.md#undo-and-redo). Press **Text - type what it says** again to close the window.

The quick menu's Text button is there only when one text object is selected and it is not locked.

In both modes the inspector has a **TEXT** section with the same settings and more: **Text**, **Colour** (with the full colour picker), **Font size**, **H align**, **V align**, and under **Advanced** **Rich text**, **Word wrap** and **Bounds**. See [Text](../components/rendering.md#text).
