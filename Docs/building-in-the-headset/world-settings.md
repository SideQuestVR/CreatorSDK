# World settings

The **World settings** window holds what belongs to the world rather than to one object: the ground, the sky, a summary of the lighting, and where players arrive. This page covers each section.

Open it with the globe button (**World settings**) in the editor's header. It is there in Simple and Advanced mode.

<!-- screenshot: the World settings window showing GROUND, SKY, LIGHTING and SPAWN POINTS -->

Everything here is saved with the scene. Visitors see it once you press **Save to world** (see [Scenes, saving and publishing](scenes-and-saving.md)).

## Ground

Without something to stand on, players fall until the safety net catches them. The ground is a flat square with a collider, so players can stand on it.

### Add the ground

1. Stand where you want the ground to be.
2. In **GROUND**, press **Add ground**.

The ground is placed flat under your feet, 40 m across.

### Change or remove the ground

| Control | What it does |
|---|---|
| **Size** | How wide the ground is: **10 m**, **20 m**, **40 m**, **80 m**, **160 m** or **320 m**. |
| **Select ground** | Selects the ground and closes the window, so you can move it or change its colour like any other object. |
| **Remove ground** | Deletes the ground. Press it twice: the second press is **Confirm**. You can undo it. |

The ground is an ordinary object called **Ground**. You can also find it in the objects list. See [Moving, rotating, scaling and snapping](moving-and-snapping.md) and [Colours, textures and text](colours-textures-and-text.md).

## Sky

By default the world uses the app's own sky. You can put a 360° picture around the whole world instead.

1. In **SKY**, press **Choose sky**.
2. Pick a picture from this world's images or your photos. Use a wide 2:1 panorama.

<!-- screenshot: the picker titled "Sky — a 360° picture" -->

Once a sky is set:

| Button | What it does |
|---|---|
| **Change sky** | Pick a different picture. |
| **Remove sky** | Goes back to the app's own sky. |

## Lighting

**LIGHTING** says whether the scene has sun shadows or ambient occlusion, and whether they are out of date.

| Button | What it does |
|---|---|
| **Rebake lighting** | Works out the shadows and shading again for where everything is now. Shown only when sun shadows or ambient occlusion are on. |
| **Lighting** | Opens the Lighting window. |

See [Lighting](lighting.md) for the settings themselves.

## Spawn points

A spawn point is where players arrive in the world. Spawn points are objects: you move and turn them like any other, and while the editor is open each one shows as a green post, an arrow the way players will face, and a circle for its spread. Visitors do not see them.

| Spawn points in the scene | Where players arrive |
|---|---|
| None | Wherever the world puts them. |
| One | Everyone arrives at it. |
| Several | Each player arrives at one, picked at random. |

Players face the way the spawn point's arrow points, and land anywhere within its **Spread**.

### Add a spawn point

1. Stand where you want players to arrive, facing the way they should face.
2. In **SPAWN POINTS**, press **Add spawn point here**.

The new spawn point is placed where you stand, facing the way you face. You can undo it.

**Add spawn point here** is faded until the editor knows where you are standing. The window says **Waiting to hear where you are…** until then.

You can also add one from **Add object**, under **Ready-made**: **Spawn point**. See [Adding objects](adding-objects.md).

### Check and change spawn points

The window lists up to six spawn points with the way each one faces and its spread. Beside each one:

| Button | What it does |
|---|---|
| **Select** | Selects the spawn point and closes the window, so you can move or turn it. |
| **Go there** | Takes you to the spawn point, facing its way, so you can check it. |

If there are more than six, the rest are counted, and you can find them in the objects list.

To spread arrivals out, select a spawn point and set **Spread** on its **SPAWN POINT** section. Spread is a distance in metres: players land anywhere within it. A new spawn point starts at 0, so players arrive on the point itself.

To remove a spawn point, delete it like any other object. See [Selecting, grouping, duplicating, locking and undo](organising.md).

### When spawn points take effect

- Visitors use the spawn points once the scene is saved.
- While you edit, your own respawn and safety net use the first spawn point in the objects list.

## What players can do

What players can do in the world, such as teleport, run, grapple, voice and physics, is not set in the editor. Set it on altvr.app, in **Edit world > Settings**.
