# Moving, rotating, scaling and snapping

This page covers putting objects exactly where you want them: dragging the gizmo's handles, using the quick menu beside the selected object, reaching out and grabbing with your hands, typing numbers, and snapping objects to each other, to surfaces and to a grid.

Everything here works while the editor is open or minimised. When you close the editor, clicking and grabbing in the world go back to normal.

## Select an object

Point at an object in the world and click it: pull the trigger in a headset, or click on desktop. You can also press its row in the object list. When you pick an object in the world with the panel open, the list scrolls to show its row.

On desktop you aim with the crosshair in the middle of the screen, not the mouse cursor.

The selected object gets an outline, the gizmo's handles and the quick menu. If the object is in a group, the first click selects the group and the next click goes one level in. For selecting several objects and for groups, see [Selecting, grouping, duplicating, locking and undo](organising.md).

To deselect, press **Done - deselect this object**, the round button at the top of the quick menu, or the X (**Clear selection**) on the object's card in the panel.

## The gizmo

The gizmo is the set of handles on the selected object. It has three modes:

| Mode | Handles | What a drag does |
|---|---|---|
| **Move** | Arrows: red for X, green for Y, blue for Z | Moves the object along that axis. |
| **Rotate** | Rings around the object | Turns the object around that axis. |
| **Scale** | A handle on each axis, and a grey one in the centre | An axis handle stretches the object along that axis. The centre resizes it evenly. |

A handle lights up when you point at it, so you can see which one you are about to take.

To drag a handle:

- **On desktop:** aim the crosshair at the handle, hold the mouse button and move.
- **In a headset:** point the controller at the handle, hold the trigger and move.

<!-- screenshot: a selected box with the Move arrows, and the quick menu beside it -->

### Mode, axes and handles

Three buttons on the tool strip under the panel's header set how the gizmo works. Each button's picture shows the current setting; hover over it to read it.

| Button | What it does | Key |
|---|---|---|
| Mode | Cycles **Move**, **Rotate** and **Scale**. A portal skips **Rotate**. | `G` |
| **Axes** | **World** lines the handles up with the world. **Local** lines them up with the object, so they turn with it. Scale always uses the object's own axes. | `L` |
| **Handles at** | **Pivot** puts the handles at the object's own origin. **Centre** puts them in the middle of its bounds. | `P` |

The quick menu has the same buttons. **Axes** and **Handles at** apply to every object, not only the selected one.

### Several objects

With several objects selected, the gizmo moves, turns and scales them together. Each drag is one undo step.

## The quick menu

When you select an object, a strip of round buttons appears beside it, to your right and facing you. It stays with the object as the object moves, so a button stays where you reached for it. Point at a button to read what it does.

| Button | What it does |
|---|---|
| **Done - deselect this object** | The round button at the top. Deselects the object and puts the menu away. |
| **Move**, **Rotate**, **Scale** | The gizmo's mode. The lit button is the current one. |
| **Snap** | How a snap lines the object up: Flush, Centre or Edges. Press to cycle. See [Line up](#line-up). |
| **Axes** | World or Local, as on the tool strip. |
| **Handles** | At the pivot or the centre of the bounds, as on the tool strip. |
| **Lock** | Stops the object being moved, changed or deleted. |
| **Select more** | Point at other objects to add them to the selection, or take them out. |
| **Groups** | Group tools for the selection. |
| **Colour and texture** | Opens a colour picker and the textures beside the menu. Only for shapes that have a colour, so not for a portal or a spawn point. |
| **Text** | Type what the object says. Only for objects that already show text, such as a **Text** object. |
| **Gravity** | Makes the object fall. It asks before adding or removing physics. Only for shapes and kit pieces, not for things such as portals, spawn points, sounds, mirrors, photo walls, lights and text, unless they already fall. |
| **Duplicate** | Makes a copy in the same place. |
| **Delete** | Deletes the object. Press it twice: the first press turns it red. |

Only the buttons that apply to the selected object are shown. A portal has no **Rotate**: it turns itself to face whoever looks at it, so its handles go back to **Move**. A locked object shows only **Done**, **Lock** and **Duplicate**.

Above the buttons a short tag says what you have selected when that is not obvious: **GROUP**, **IN GROUP** or **LOCKED**. While you are snapping it says **SNAP** and the line-up, for example **SNAP · CENTRE**.

For **Lock**, **Select more**, **Groups**, **Duplicate** and **Delete**, see [Selecting, grouping, duplicating, locking and undo](organising.md). For **Colour and texture** and **Text**, see [Colours, textures and text](colours-textures-and-text.md). For **Gravity**, see [Abilities and components](abilities-and-components.md).

## Move objects with your hands

In a headset you can reach out and take hold of objects with the grip button, the same way you pick up a prop.

1. Put your hand on the object, or within about 10 cm of it, and squeeze the grip. The first grip only selects it.
2. Squeeze the grip on it again, keep holding, and move your hand. The object follows your hand and turns with it.
3. Let go of the grip. The object stays exactly where you left it. It does not fall.

The object only starts to follow once your hand has moved about 3 cm or turned a little, so a twitch of the hand does not nudge it.

To turn and resize an object, take hold of it with both hands and move them both:

- Move your hands apart to make it bigger, together to make it smaller.
- Turn your hands around each other, or roll both wrists, to turn it.

One two-handed gesture can make an object up to 20 times bigger or down to a twentieth of its size. Let go and take hold again to go further.

If you grab part of a selected group, the whole group moves. A locked object cannot be grabbed: your hand reaches past it to what is behind or under it.

Hand grabbing is on whenever the editor is open or minimised. On a keyboard, `H` switches it off and on.

## Type exact numbers

In Simple mode, open **More** at the foot of the object's card. In Advanced mode, use the inspector's **TRANSFORM** card. Both have **Position**, **Rotation** and **Scale** fields for the selected object. Position is in metres and rotation in degrees. Inside a group, the position is measured from the group.

**Reset** puts them back: **All**, or only **Position**, **Rotation** or **Scale**. Each reset is one undo step.

## Snapping

Moving is free unless you ask for a snap. To snap, hold the snap button while you drag:

- **In a headset:** hold the trigger on your other hand, the one that is not dragging. When you are holding the object with your hands, either trigger works.
- **On desktop:** hold `Shift`.

What a snap does depends on the drag:

| Drag | While you hold snap |
|---|---|
| Move | The object sticks flush to whatever it is near, on any side, lined up by the [line-up](#line-up) you have chosen. The face it sticks to lights up. Over a floor or other surface it rests on it, tilted to match the surface. In open space it lands on the grid. Kit pieces click into matching faces when **Kit pieces click together** is on. |
| Rotate | The object turns in steps of the **Turn step**. |
| Scale | The size goes up and down in tenths of the size it had when you started the drag. |

When you snap an object you are holding in your hand, its turn also goes to the nearest **Turn step**, and a two-handed resize goes in tenths too.

In a headset your controllers give a light tick when the snap catches and each time it moves to a new place, so you can feel it line up without watching.

A snap only reaches things nearby, about half a metre away. Let go of the snap button mid-drag and the object goes back to following your hand or the handle.

Only a single selected object snaps while you drag. With several selected they move freely.

Without holding anything, one snap still happens: a kit piece you let go of near a matching face of another kit piece joins it, if **Kit pieces click together** is on.

### Line up

The **Snap** button on the quick menu sets how a snapped object lines up with the face it sticks to:

| Setting | What it does |
|---|---|
| **Flush** | Sits against what it touches and slides freely along it. |
| **Centre** | Sits against what it touches, centred on that face. |
| **Edges** | Sits against what it touches, with the nearest edges lined up. |

Press **Snap** to go to the next one. The button's picture and the tag over the quick menu show the current one.

In a headset you can change it without the menu: with the panel open and nothing within reach of your hand, give a grip a quick squeeze and let go. Each squeeze moves on to the next setting. Your controller ticks, more firmly when it comes back round to **Flush**, and a small card above your hand shows the choice for a moment. This needs controllers, not hand tracking, and works with nothing selected or while your other hand is moving an object.

<!-- screenshot: the snap line-up card above a controller, with Centre lit -->

### The Snapping window

**Snapping** on the tool strip opens the snap settings. They are saved with the scene.

| Setting | What it does |
|---|---|
| **Kit pieces click together** | A kit piece let go near a matching face joins it, without holding snap. On by default. |
| **Grid size** | Under **WHILE HOLDING SNAP**. The spacing of the grid objects land on in open space: **0.25 m** to **5 m**. 0.5 m by default. Adding a library piece that was made to a grid size sets it to that size. |
| **Turn step** | Under **WHILE HOLDING SNAP**. How far each step of a snapped turn goes: **Free**, **15°**, **45°** or **90°**. 45° by default. |

<!-- screenshot: the Snapping window -->

## Objects with physics

An object that has physics (a **Rigidbody**, for example from **Gravity** or **Falls**) moves under the handles, but does not snap while you drag it with them. When you let go, it still clicks into a kit socket if one is near.

## See also

- [Controls](controls.md): every key and gesture in one table.
- [Adding objects](adding-objects.md): placing new objects.
