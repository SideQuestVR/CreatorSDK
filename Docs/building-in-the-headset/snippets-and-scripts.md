# Snippets and script graphs

Snippets are ready-made pieces of community code that build something in your world, such as a game or a gadget. Script graphs are visual scripts that make objects react and change. This page covers the snippets already in a scene and what the editor shows for script graphs.

## What the editor offers

In this version of the editor you cannot add new snippets or write script graphs:

- **Add object** has no Snippets entry. Snippets already in a scene are kept, and you can move, pack and unpack them as described below.
- **Add component** does not offer **Script Graph**, or the components that only do something with a script: **Collider Events**, **Held Events** and **Attached Object**.

To build with snippets or visual scripting, use Unity and the Creator SDK. See [Snippets](../building-in-unity/snippets.md) and [Visual Scripting](../visual-scripting/overview.md).

## Snippets in a scene

A snippet in the editor is a **marker**: a flat teal square slab that shows where the snippet is built. You move, duplicate, delete and undo a marker like any other object. A snippet's maker can allow only one per world. Then it cannot be duplicated, and its card says **Its maker allows one per world, so it cannot be duplicated.**

<!-- screenshot: a snippet marker (teal slab) selected, with its SNIPPET card showing Unpack here -->

A marker is either:

- **Packed**: only the marker is there, so it is quick to move. Nothing is built or running.
- **Unpacked**: the snippet is built and running at the marker.

Packing and unpacking are not edits. They change what runs while you edit, not what is saved, and they are not undo steps. Visitors always get every snippet in the saved scene running. When you leave the editor (unless you discard your changes), every marker is unpacked, so the world is as visitors see it.

### Where the snippet controls are

In either mode, select the marker and use:

- the **SNIPPET** card in the inspector, or
- the box button (**Snippet**) on its quick menu, which opens the same buttons.

The card names the snippet and its maker, and says what state it is in.

### Move a snippet

1. Select the marker.
2. Press **Pack up**, so only the marker is left.
3. Move the marker to where you want the snippet.
4. Press **Unpack here** to build it there.

Moving an unpacked marker leaves the running snippet where it was. The card then says **Moved since it was unpacked: it is still running where it was.** Press **Unpack again here** to build it at the marker.

### Snippet buttons

| Button | What it does |
|---|---|
| **Unpack here** | Builds the snippet where its marker is. |
| **Unpack again here** | Takes the running snippet out and starts it afresh where its marker is. |
| **Pack up** | Takes the snippet out and leaves only its marker. |
| **Try again** | Shown when the snippet could not be loaded. Check your connection, then press it. |
| **Refresh world** | Shown when the snippet needs the world reloaded. See below. |

### What the card can say

| The card says | What it means |
|---|---|
| **Unpacking…** | The snippet is loading. |
| **Unpacked and running.** | The snippet is built and running at its marker. |
| **Not built: its maker allows one per world, and this world already has one.** | There is already one of this snippet in the world. |
| **It could not be loaded.** | Check your connection, then press **Try again**. |
| **This snippet can only be started and cleared when the world loads.** | The snippet needs the world reloaded to finish the change. See below. |

### Refresh world

Some snippets only start and clean up when the world loads. After you pack up, unpack or delete one of these, the change cannot finish until the world reloads. The card offers **Refresh world**, and a bar under the header names the snippets that are waiting, with **Refresh world** and **Later**.

<!-- screenshot: the bar under the header saying a snippet can only be started and cleared when the world loads, with Refresh world and Later -->

**Refresh world** reloads the world and opens the editor again. Your unsaved changes are kept, and offered back with **Restore** when the editor reopens (see [Getting work back after a crash](scenes-and-saving.md#getting-work-back-after-a-crash)). **Later** hides the bar.

If the world does not reload, the bar says **The world did not refresh.** and offers the button again. The app does not reload a world while one is still loading.

## Script graphs on objects

An object in your scene can already have a script graph. In Advanced mode it has a **SCRIPT GRAPH** section in the inspector:

| It shows | What it means |
|---|---|
| **No machines on this object yet.** | The object has the script graph component but no scripts on it. |
| A count of machines and their names | Each **Machine** is one script on the object. |
| **Remove** beside a machine | Takes that script off the object. It cannot be undone. |

You cannot open or change a graph in the editor. Script graphs on objects still run while you edit.

If the editor closes before you save, the work it keeps for you does not include script graphs: they come back as they were at the last save. See [Scenes, saving and publishing](scenes-and-saving.md).

## Related

- [Snippets](../building-in-unity/snippets.md): adding and writing snippets in Unity.
- [Visual Scripting](../visual-scripting/overview.md): building script graphs in Unity.
- [Abilities and components](abilities-and-components.md): Simple and Advanced mode, and adding components.
