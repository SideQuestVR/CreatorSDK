# Controls

Every keyboard key, mouse action and controller gesture the world editor uses, in one place. The pages linked from each section explain them in full.

On desktop you aim with the crosshair in the middle of the screen. In a headset you aim with the controller you are pointing with, and "click" means pulling its trigger.

## Selecting and placing

| To | On desktop | In a headset |
|---|---|---|
| Select an object | Aim at it and click | Point at it and pull the trigger, or grip it with your hand |
| Add to or take from the selection | Hold `Shift` or `Ctrl` and click | **Select more** on the quick menu, then point and pull the trigger |
| Deselect | **Done - deselect this object** on the quick menu, or **Clear selection** on the card | The same |
| Put down a new object | Click | Pull the trigger |
| Cancel a new object you are carrying | `Escape` | **B** or **Y** |

See [Adding objects](adding-objects.md) and [Selecting, grouping, duplicating, locking and undo](organising.md).

## Moving, rotating and scaling

| To | On desktop | In a headset |
|---|---|---|
| Drag a gizmo handle | Aim at it, hold the mouse button and move | Point at it, hold the trigger and move |
| Switch between Move, Rotate and Scale (a portal has no Rotate) | `G`, or the tool strip or quick menu | The tool strip or quick menu |
| Switch the axes between World and Local | `L` | The tool strip or quick menu |
| Put the handles at the pivot or the centre | `P` | The tool strip or quick menu |
| Move an object with your hand | Headset only | Grip it once to select it, then grip it again and move your hand |
| Turn and resize an object with your hands | Headset only | Grip the selected object with both hands and move them |
| Switch hand grabbing off or on | `H` | No |

See [Moving, rotating, scaling and snapping](moving-and-snapping.md).

## Snapping

| To | On desktop | In a headset |
|---|---|---|
| Snap while dragging | Hold `Shift` | Hold the trigger on your other hand. When moving an object with your hands, either trigger. |
| Change how a snap lines up (Flush, Centre, Edges) | **Snap** on the quick menu | **Snap** on the quick menu, or a quick grip squeeze with nothing within reach, even with the panel minimised |
| Open the snap settings | **Snapping** on the tool strip | The same |

The quick grip squeeze works only while the panel is open (not minimised), with controllers rather than hand tracking, and not while you are holding the hand camera or something else with that hand. A short, still squeeze counts; holding the grip still grabs as usual.

## The editor and its panel

| To | On desktop | In a headset |
|---|---|---|
| Open the editor | **Settings > General**, or `I` | **Settings > General**, or the radial menu |
| Open the editor again after closing it | `O` | **Settings > General**, or the radial menu |
| Bring the panel in front of you, or back after minimising | `R` | The radial menu's **World Editor** button |
| Lower the panel a step (after the lowest step it goes back to level) | `M` | No |
| Move the panel | Drag the handle under it | The same |
| Keep the panel with you as you move | The pin beside the handle | The same |
| Make the panel bigger | Drag a grip at either end of the bar under it, up to twice its size | The same |
| Show the selected object's colliders as green wireframes | `C` | No |

See [Building in the headset](README.md) for opening, minimising and closing the editor.

## Free camera

The **Free camera** button on the tool strip lets you fly instead of walking: no gravity, and you pass through walls. You move the way you are looking, up and down included. It turns itself on when the editor opens with no floor under you, or after a second of falling. It stays on while the editor is minimised. When you close the editor you drop to the floor where you are.

| To | On desktop | In a headset |
|---|---|---|
| Switch the free camera on or off | **Free camera** on the tool strip | **Free camera**, or press **A** on the right controller twice quickly (a double jump) |
| Fly | `W` `A` `S` `D` | Left stick |
| Go up | `E` or `Space` | Right stick up |
| Go down | `Q` | Right stick down |
| Go faster | Hold `Shift` | Click the left stick in |

On a gamepad, the left stick flies, and the right and left triggers go up and down.

## When the keys do nothing

- The letter keys do nothing while the pointer is on the panel, so you can type into its fields.
- They do nothing while `Ctrl`, `Alt` or `Cmd` is held.
- `G`, `L`, `P`, `C`, `H` and `M` only work while the editor is open or minimised.
- `I`, `O` and `R` work at any time. `I` and `O` open the editor only in a world you can edit.
