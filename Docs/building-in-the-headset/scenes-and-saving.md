# Scenes, saving and publishing

A world can hold several scenes. One of them is the **active** scene: the one visitors see when they arrive. This page covers saving your work to the world, choosing which scene is active, managing scenes, and getting work back after the editor closes unexpectedly.

## Who can save

Anyone in the world can see its list of scenes and open one in the editor. Only the world's owner or SideQuest staff can save, create, rename, duplicate, delete or make a scene active. For anyone else, those buttons are faded and the window says why.

Scenes can only be saved in a hosted world. Elsewhere the Scenes window says **Scenes are not available in this space. Scenes can only be saved in a hosted world.**

## What other people see, and when

Your edits are not live. Everyone else in the world keeps seeing the active scene as it was last saved until you save it again.

- When you save the active scene, everyone in the world gets the new version.
- When you make a different scene active, everyone in the world switches to it.
- Saving a scene that is not active changes nothing for visitors.

When you open the editor, it opens the scene the world is showing.

## The scene name and its marks

The second bar of the panel shows the name of the scene you are editing, followed by marks that tell you where it stands:

| Mark | What it means |
|---|---|
| **never saved** | This scene is not in the world yet. It exists only in your editor. |
| **active** | Visitors see this scene. |
| **not active** | This scene is saved in the world, but visitors see a different one. |
| **unsaved changes** | You have changed something since the last save. |

<!-- screenshot: the second bar showing a scene name with "· active · unsaved changes" -->

## Save your work

1. Press the save button (**Scenes - save and load**) at the right of the header. Pressing the scene's name under the header opens the same window.
2. In the Scenes window, under **THIS SCENE**, press **Save to world**.

When the save reaches the world, a **Scene saved** message appears with the scene's name, and the **unsaved changes** mark goes. The scene's row in the list shows its new size and time.

The save also writes the scene's lighting. If the message adds **(lighting not saved)**, **(ambient occlusion not baked)** or **(ambient occlusion out of date)**, see [Lighting](lighting.md#what-visitors-see).

The first time you save a scene that has never been saved, it becomes a new scene in the world. If it is the world's first scene, it is also made active. Otherwise it is saved as **not active**: make it active yourself (below) when you want visitors to see it.

<!-- screenshot: the Scenes window with a list of scenes, one marked active and open, and the buttons under SELECTED SCENE and THIS SCENE -->

## The Scenes window

The list at the top, **SCENES IN THIS WORLD**, shows each scene with its number of objects, its size and when it was last saved. The scene visitors see is marked **active**, and the one you are editing is marked **open**. Press the refresh button beside the heading to read the list again.

Select a scene in the list, then use the buttons under **SELECTED SCENE**:

| Button | What it does |
|---|---|
| **Name** | Type a new name to rename the scene. |
| **Open** | Loads the scene into the editor, in place of the one you are editing. |
| **Make active** | Makes this the scene visitors see. Everyone in the world switches to it. |
| **Duplicate** | Makes a copy of the scene as it was last saved, with "copy" added to its name. |
| **Delete** | Deletes the scene from the world. Press it twice: the first press asks you to confirm. |

Under **THIS SCENE**:

| Button | What it does |
|---|---|
| **New scene** | Adds an empty scene to the world's list, called **New scene**. It does not open it: select it and press **Open** to start building in it. |
| **Save to world** | Saves the scene you are editing. |

### Opening a scene when you have unsaved changes

Opening another scene replaces what you are editing. If you have unsaved changes, the first press of **Open** warns you instead. Press **Save to world** to keep your changes, or press **Open** again within a few seconds to discard them.

### Deleting scenes

- If you delete the active scene, visitors are left with no scene until you make another one active.
- If you delete the scene you have open, you keep editing it. Saving it creates it again as a new scene.

## When a scene does not load completely

If a scene does not load completely, the Scenes window says so, and the editor stops treating what you have as that scene. Saving then creates a new scene and leaves the original untouched.

## Leaving the editor with unsaved changes

When you turn off world editing in the settings menu with unsaved changes, the app asks **Save your changes?**

| Choice | What it does |
|---|---|
| **Go to save screen** | Opens the Scenes window so you can press **Save to world**. Then turn off world editing again. |
| **Disable world editing mode** | Leaves the editor and throws your unsaved changes away. |

## Getting work back after a crash

While you have unsaved changes, the editor keeps a copy of them on your device a couple of seconds after each edit. This is not a save: nothing reaches the world, and nobody else sees it.

If the editor closes without saving (a crash, a lost connection, a call), the next time you open that scene a bar offers the changes back:

> **Unsaved changes to '...' from ... were kept after the editor closed unexpectedly. Restore them?**

| Button | What it does |
|---|---|
| **Restore** | Puts the kept objects back, as unsaved changes. Save to keep them. |
| **Discard** | Deletes the kept copy. Press it twice: the second press is **Confirm**. |

<!-- screenshot: the recovery bar with Restore and Discard -->

Things to know:

- The copy holds your objects and their settings. Script graphs and lighting come from the last save.
- If you edit or save before you answer, the kept copy is discarded.
- Saving, discarding, or leaving the editor without saving deletes the copy.
- The copy is kept on the device you were using, so it is offered back only there.
