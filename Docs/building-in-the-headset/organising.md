# Selecting, grouping, duplicating, locking and undo

This page shows you how to work with several objects at once, keep them together in groups, copy them, lock them in place, delete them and take changes back. It also covers the object list and choosing who sees an object.

How to select one object, in a headset or on desktop, is in [Moving, rotating, scaling and snapping](moving-and-snapping.md) and [Controls](controls.md).

## Select several objects

| To | On desktop | In a headset |
|---|---|---|
| Add an object to the selection, or take it out | Hold `Shift` or `Ctrl` and press it, in the world or in the object list | Turn on **Select more**, then point at objects and press |
| Turn **Select more** on or off | The **Select more** button over the object list, or on the quick menu | The same |

While **Select more** is on, each press adds an object or takes it out again, and pressing empty space does not clear the selection. Press **Select more** again to finish.

A group and something inside it cannot both be selected. The one you picked last stays selected.

With several objects selected:

- They move, rotate and scale together on one gizmo.
- The inspector shows a card, **2 OBJECTS SELECTED** (or however many), with their names, **New group**, **Add to an existing group** (when the scene has a group), **Duplicate**, **Delete** and **Clear selection**.
- The quick menu hides **Colour and texture**, **Gravity** and **Text**, which work on one object at a time.
- Grouping, duplicating, locking and deleting act on all of them as one step in History.

<!-- screenshot: three boxes selected, the inspector showing "3 OBJECTS SELECTED" with New group, Duplicate and Delete -->

## Groups

A group keeps objects together, so you can move, copy, lock and delete them as one thing. Grouping never moves anything: every object stays where it is in the world.

### Make a group

1. Select one or more objects.
2. On the quick menu, press **Groups** (the folder), then **New group from this object** or **New group from the selected objects**.

Or press **New group** on the several-objects card, or in an object's menu in the object list (its three dots). The new group is called **Group** (then **Group 2**, and so on) and is selected, ready for you to type its name.

### Select inside a group

Pointing at something inside a group selects the whole group first. Press it again to go one level in, and again to reach the object itself. One more press goes back out to the group. In the object list, pressing a row selects exactly that row.

The quick menu says **GROUP** over its buttons when a group is selected, and **IN GROUP** for an object inside one.

### Group tools

**Groups** (the folder) on the quick menu opens a row of the tools that apply to what is selected:

| Tool | When it shows | What it does |
|---|---|---|
| **New group from this object** / **from the selected objects** | Objects not in a group, or several selected | Puts them in a new group. |
| **Add to an existing group - then point at the group** | When the scene has another group | Then point at a group, or anything in it, to move the selection in. Press again to cancel. |
| **Select its group** | An object in a group | Selects the group it is in. |
| **Remove from its group** | An object in a group | Moves it out, one level up. |
| **Add objects to this group - point at them, then press again** | A group | Each object you point at, or press in the list, joins the group. Press again when done. |
| **Ungroup all - keep what is in it** | A group | Removes the group. What was in it stays. |

The object list offers most of the same tools in each row's menu (the three dots), with **Add new object** for a group. While you add objects to a group from the list, a **Done adding to** button under the list ends it. To take an object out of its group, use **Remove from its group** in its row menu.

With a group selected, **Add object** puts the new object inside the group.

## Duplicate

Press **Duplicate** on the quick menu, at the foot of the inspector, or in an object's menu in the list.

- The copy is made in exactly the same place, with every setting the same, and selected. Move it and the original stays behind.
- It is named after the original: a copy of **Box** is **Box 2**.
- A copy of something that falls starts one object-height above the original and drops onto it, so the two do not fly apart.
- From the panel (the card or a row's menu), the panel minimises so you can move the copy in the world. Bring it back with the radial menu's **World Editor** button, or `R` on desktop. From the quick menu, the panel stays as it is.
- Duplicating a group copies everything in it.

## Lock an object

Locking stops an object being moved or changed in the world by accident, such as the floor while you build on it.

To lock or unlock, use the **Locked** switch on the simple card, **Lock** on the quick menu, **Lock** or **Unlock** in its row menu in the object list, or **Locked** under the name in the inspector's **OBJECT** section in Advanced mode. With several selected, the quick menu's **Lock** locks them all.

A locked object:

- Can still be selected. Its outline goes red and the quick menu says **LOCKED**.
- Gets no move handles and cannot be grabbed.
- Has only **Done - deselect this object**, **Lock** (lit, press to unlock) and **Duplicate** on its quick menu. The copy is not locked.
- Says **Locked** under its name in the object list.
- Stays where it is in the groups: it cannot be grouped, ungrouped, or moved into or out of a group. A locked group takes no new objects.

Locking a group locks everything in it. To unlock something locked by its group, press its **Lock**: the editor selects the group, whose **Lock** is the one to turn off.

Locking is about the world. The inspector can still change and delete a locked object.

## Delete

| Where | How |
|---|---|
| The quick menu | Press **Delete**, then press it again within three seconds (**Press again to delete**). |
| The foot of the inspector, or the several-objects card | Press **Delete**, then **Confirm**. |
| An object's menu in the list (its three dots) | Pick **Delete**, then **Confirm delete**. |

Deleting a group deletes everything in it. Undo brings it all back.

## Undo and redo

Press **History - undo and redo** on the panel's header.

<!-- screenshot: the History window with Undo and Redo at the top and a list of steps, the current one highlighted -->

- **Undo** and **Redo** take one step back or forward.
- The list shows every step, newest at the top. Press a step to take the scene straight back to it. **Earliest point** is the scene before your first change, or before the oldest of the last 100 steps.
- Undone steps stay in the list, marked **(undone)**, until you make a new change. Then they are gone and cannot be redone.

One step can be bigger than one click: dragging a slider, everything in one opening of a colour window, and any action on several objects are each one step.

History keeps your last 100 steps. It is cleared when you open another scene.

## The object list

The **OBJECTS** list on the right shows everything in the scene, in the order chosen on its heading: **Order added** or **Name A-Z**. Under each name it says what the object is, such as **Sphere**, **Kit item** or **Group 3** (a group of three things), and, when it applies, who sees it and whether it is locked.

The **Tree** button on the panel's header switches the list between two views. Its label says which view is on:

| View | What it shows |
|---|---|
| **Tree** | Everything, with objects indented under their groups. Fold a group with its arrow. |
| **Top level** | Only the objects that are not inside a group. |

The editor remembers the view you chose.

## Who sees an object

You can show an object only on some devices: a control panel only in VR, say, or a heavy decoration only on PC.

In Simple mode, select the object and use the **Show on** row under the object list:

| Switch | Shows the object to |
|---|---|
| **PC** | Players on PC |
| **Android** | Players on Android headsets |
| **VR** | Players in a headset |
| **Flat screen** | Players on a flat screen |

The two pairs combine: an object shows when one of **PC** and **Android** is on for the player's device **and** one of **VR** and **Flat screen** is on for how they play. So **Android** and **VR** on, with the other two off, is "Android headsets only". The list says who will see it, such as **VR only**, **PC + VR only** or **Hidden everywhere**.

This applies to visitors. While you edit, everything stays visible so you can work on it.

In Advanced mode the same four switches are the **PLATFORM FILTER** component: **Show on PC**, **Show on Android**, **Show in VR** and **Show on flat screens**. Add it with **Add component**. See [Platform Filter](../building-in-unity/platform-filter.md).
