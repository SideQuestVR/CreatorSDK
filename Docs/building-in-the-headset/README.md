# Building in the headset

You can build a world from inside the app, in a headset or on desktop, without Unity. The world editor puts shapes, ready-made objects and thousands of kit pieces in your world, lets you move them with your hands or the mouse, gives them abilities such as light, sound and seats, and saves the result as a scene your visitors see.

This section is for building in the app. If you build in Unity instead, start at [Installation](../getting-started/installation.md). The two meet in places: seats and the other components listed here are the same ones the Unity SDK uses.

## Who can edit a world

Only the world's owner, and SideQuest staff. In anyone else's world the Settings button is not shown, and the radial menu's editor buttons are greyed out.

## Open the editor

1. Go to the world you own.
2. Open the menu and go to **Settings > General**.
3. Press **Enable world editing mode**.

The editor's panel opens in front of you. The first time, it can take a few seconds to load.

You can also add two buttons to the radial menu with **Edit Radial Menu** (the pencil on the radial menu, or **Settings > General > Radial Menu**):

| Button | What it does |
|---|---|
| **World Editor** | Opens the panel, or brings back a minimised one. Pressed again, it minimises the panel. |
| **World Editing** | Switches world editing mode on and off, like the button in Settings. |

## Close or minimise it

- **Minimise** (the last button on the panel's header) puts the panel away but keeps editing mode on. Bring it back with the radial menu's **World Editor** button, so add that button before you minimise. On desktop, `R` also brings it back.
- **Disable world editing mode** in **Settings > General** closes the editor. If you have unsaved changes, it asks first.

<!-- screenshot: the whole editor panel in Simple mode with a box selected, inspector on the left and the object list on the right -->

## The panel

| Part | What it is |
|---|---|
| Header | **World Editor**, then the panel's buttons: the object list's **Tree** or **Top level** view, **Lighting**, **World settings**, **Advanced mode**, **History - undo and redo**, **Scenes - save and load** and **Minimise**. |
| Tool strip | Under the header: the scene's name (press it for your scenes), the gizmo's mode (move, rotate or scale), its axes (world or local) and where its handles sit (centre or pivot), the **Free camera** and **Snapping**. |
| Left column | The inspector: everything about the selected object. |
| Right column | **Add object** and the list of objects in the scene. |

Hover over any button to see what it does. In a headset, point at it.

When you select an object, a **quick menu** also opens beside it in the world: a row of buttons for moving, colouring, grouping, duplicating and deleting it without going back to the panel. See [Moving, rotating, scaling and snapping](moving-and-snapping.md).

## Simple and Advanced

The **Advanced mode** button (the sliders, on the header) switches between two views of the same world. You start in Simple. In Simple mode, **Advanced: show every component** at the foot of the selected object's card does the same.

| | Simple | Advanced |
|---|---|---|
| The selected object | A short card: its name, **Locked**, rows for a light or a portal, **Solid**, **Falls** and **Can be picked up** (shapes and kit pieces only), and **More** (name, position, rotation, scale) | Every component, with all its settings |
| Adding to an object | **Add an ability**: light, text, sound, video, a web page, mirrors, photos, portals, seats, spawn points, spawners, 3D models, street view, always facing the viewer | **Add component**: everything, by category |
| Header | The buttons you need to build | Also collider wireframes and scene and object statistics |

Nothing is lost by switching. An object with components Simple mode doesn't show says so in one line, and Advanced edits them. See [Abilities and components](abilities-and-components.md).

## Your first world

1. Open the editor in your world.
2. Press **Add object**, then pick a **Box**. Place it in front of you. See [Adding objects](adding-objects.md).
3. Move it into place. On desktop drag the arrows; in a headset grip it to select it and grip again to move it. See [Moving, rotating, scaling and snapping](moving-and-snapping.md).
4. Give it a colour with **Colour and texture** on its quick menu. See [Colours, textures and text](colours-textures-and-text.md).
5. Press **Add an ability** and add a **Light**, or add a ready-made **Lamp** from **Add object**.
6. Open **World settings** and set where visitors arrive. See [World settings](world-settings.md).
7. Open **Scenes - save and load** and save. Visitors see the scene that is live. See [Scenes, saving and publishing](scenes-and-saving.md).

## In this section

- [Adding objects](adding-objects.md)
- [Moving, rotating, scaling and snapping](moving-and-snapping.md)
- [Abilities and components](abilities-and-components.md)
- [Colours, textures and text](colours-textures-and-text.md)
- [Selecting, grouping, duplicating, locking and undo](organising.md)
- [Lighting](lighting.md)
- [Scenes, saving and publishing](scenes-and-saving.md)
- [World settings](world-settings.md)
- [Snippets and script graphs](snippets-and-scripts.md): what the editor shows for snippets and script graphs already in a scene
- [Controls](controls.md): every key and hand gesture in one table
