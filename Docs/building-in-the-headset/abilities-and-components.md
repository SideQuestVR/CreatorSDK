# Abilities and components

This page covers what an object can do: be solid, fall, be picked up, give light, play a sound, take people somewhere. In Simple mode you give an object these with the simple card and **Add an ability**. In Advanced mode you see and edit every component on the object, and **Add component** offers the full list.

Abilities and components are the same thing. An ability is one of the components, picked out for building a place to hang out in. The settings each one has are described in the component reference, linked from the tables below.

## The simple card

Select an object in Simple mode and the inspector shows a short card.

<!-- screenshot: the simple card for a selected box: Name, "A box", Locked, Solid, Falls, Pick up, and More folded -->

| Part | What it does |
|---|---|
| **Name** and the X | The object's name. Type to rename it; the rename is one step in History. The X (**Clear selection**) deselects it. |
| The line under the name | What the object is, in plain words: "A box", "A spotlight, shining one way", "A group of 3 things". |
| **Locked** | **stays put in the world**. See [Locking](organising.md#lock-an-object). |
| **Solid** | **people bump into it**. Off, people and objects pass through it, but you can still point at it and select it. |
| **Falls** | **physics**. On, it falls under gravity and lands on things. |
| **Pick up** | **players can grab it**, carry it and throw it, and everyone sees it move. |
| **More** | The position, rotation and scale, and **Reset**. For a light, also **Shadows**. |

**Solid**, **Falls** and **Pick up** only appear on shapes and kit pieces. A kit piece has no **Solid** switch: its collision comes with the piece.

The switches look after each other:

- Turning **Solid** off on something that falls stops it falling first, so it does not drop through the floor for ever.
- Turning **Falls** on for something that is not solid makes it solid first.
- **Pick up** on its own holds the object still: when a player lets go, it stays where they let go. Turn on **Falls** as well to have it drop.
- Turning a switch off takes away only what that switch added. A setting you changed yourself in Advanced mode stays.

The quick menu's **Gravity** button does the same as **Falls**, and is shown for the same objects. It asks before it adds or removes anything: **Add physics?** when the object has no physics yet, and **Remove physics too?** when you turn gravity off, where **Keep physics** holds the object still and **Remove physics** puts it back as it was.

### Lights and portals

A light gets its own rows on the card: **Colour**, **Brightness**, **Reach** (point lights and spotlights) and **Spread** (spotlights). See [Lighting](lighting.md).

A portal gets **Goes to**: the address of the space it leads to, the link you would share to it. You can type the address, or press a world under it: **YOUR WORLDS** lists your own, newest first, and typing part of a name in **Find a world or game** finds any public world or game. While you are editing, walking into a portal goes nowhere. Close the editor to try it.

## Add an ability (Simple mode)

1. Select one object.
2. Press **Add an ability**, above the inspector.
3. Pick an ability. Type in **Search abilities…** to narrow the list.

The ability appears as a section under the card, first until you select something else. A **Light** or **Portal** adds rows to the card instead. Each section has a fold arrow and an X to remove it again.

<!-- screenshot: the Add an ability window with the list of abilities and their one-line descriptions -->

| Ability | What it does | Reference |
|---|---|---|
| **GLTF Model** | Shows a 3D model from a link or an upload. | [GLTF](../components/media.md#gltf) |
| **Text** | Floating text, in any colour and size. See [Text](colours-textures-and-text.md#text). | [Text](../components/rendering.md#text) |
| **Light** | Lights up the objects around it. | [Light](../components/rendering.md#light) |
| **Mirror** | A mirror surface that reflects the world. | [Mirror](../components/rendering.md#mirror) |
| **Billboard** | Always turns to face whoever is looking. | [Billboard](../components/rendering.md#billboard) |
| **Avatar Mirror** | A mirror image of a nearby player, copying their moves. | [Avatar Mirror](../building-in-unity/easy-prefabs.md#avatar-mirror-bsavatarmirror) |
| **Audio Source** | Plays a sound from a link, once or on a loop. | [AudioSource](../components/audio.md#audiosource) |
| **Video Player** | Plays a video from a link. | [VideoPlayer](../components/media.md#videoplayer) |
| **Browser** | A web page players can see and click. | [Browser](../components/media.md#browser) |
| **Street View** | A Google Street View panorama around it. | [StreetView](../components/media.md#streetview) |
| **Seat** | Players can click it to sit down. | [Seat](../components/player-setup.md#seat) |
| **Spawn Point** | Players arrive here, facing its arrow. | [Spawn](../components/player-setup.md#spawn) |
| **Spawner** | Grabbing it hands you a copy, like a dispenser. | [SpawnerObject](../components/special.md#spawnerobject) |
| **Photo Wall** | A wall players pin their photos to. | [Photo Wall](../building-in-unity/easy-prefabs.md#photo-wall-bsphotowall) |
| **Portal** | A doorway to another space. | [Portal](../components/media.md#portal) |

**Audio Source** is listed only when your version of the app can play a sound from a link.

Several of these also come ready-made from **Add object**, already on a suitable shape. See [Adding objects](adding-objects.md).

### Components Simple mode does not show

An object can have components that are not abilities: a joint, a physics setting, a script. Simple mode names them in one line under the card, for example "Also has hinge joint. Advanced mode (the sliders button, top right) edits it." Switch to Advanced mode, with **Advanced: show every component** at the foot of the card or the sliders button, to change or remove them. Nothing is lost by switching.

## Add component (Advanced mode)

In Advanced mode the inspector shows the object's **OBJECT** (name) and **TRANSFORM** sections, then one section per component: **MATERIAL** first, then **GEOMETRY**, then colliders, then everything else in the order it was added.

1. Select one object.
2. Press **Add component**.
3. Pick a category on the left, or stay on **All**, and search if you like.
4. Pick a component.

<!-- screenshot: the Add component window with the category rail on the left and the Physics category open -->

| Category | Components |
|---|---|
| **Rendering** | GLTF Model, Text, Light, Mirror, Billboard, Inverted Mesh, Platform Filter, Avatar Mirror |
| **Physics** | Rigidbody, Capsule Collider, Physics Material |
| **Joints** | Fixed Joint, Hinge Joint, Spring Joint, Character Joint, Configurable Joint |
| **Media** | Audio Source, Video Player, Browser, Street View |
| **Interaction** | Grabbable, Grab Handle, Seat, Spawn Point, Spawner |
| **Networking** | Synced Object, World Object |
| **Content** | Photo Wall, Portal |

Each one has a one-line description in the list. For their settings see [Rendering](../components/rendering.md), [Physics](../components/physics.md), [Joints](../components/joints.md), [Media](../components/media.md), [Audio](../components/audio.md), [VR Interaction](../components/vr-interaction.md), [Spawn, Seats & Settings](../components/player-setup.md) and [Special](../components/special.md); **Avatar Mirror** and **Photo Wall** are in [Easy prefabs](../building-in-unity/easy-prefabs.md). For **Platform Filter**, see also [Who sees an object](organising.md#who-sees-an-object).

Some components are not in the list, because the editor adds them for you or cannot set them up from inside the app: a shape's geometry, material and box, sphere or mesh collider come with the shape, and a kit piece's parts come with the piece. If an object already has one, its section still shows and you can edit it.

## One of each

An object can have one of each kind of component. A component the object already has stays in the list, greyed out, and says **Already on this object**.

## Editing a component

- Small sections start open and large ones start folded. Press the heading to open or fold it. The editor remembers that for each kind of component until the world reloads.
- The X on the heading removes the component (its tooltip says which).
- Every change is one step in [History](organising.md#undo-and-redo).
- A field that takes a link, a file or another object has a button that opens a picker with the choices that field accepts: **URL** (paste or type the address, then **Apply**), **Upload** (**Choose file…**; files up to 4 MB), **Library** (the kit) or **Scene object**. A reference to a scene object follows the object, so renaming it does not break it.
- Text fields refuse the characters | § ¶ ‽ and ¤, and say so: **Those words can’t include | § ¶ ‽ or ¤. Take it out and try again.**
- Typing a name into a field that points at another object only works if an object has that name. Otherwise the field goes back and says **There is no object called '...' in this scene. Check the name, or pick it.**

## Text on a shape

Adding **Text** to a shape, from **Add an ability** or **Add component**, does not put the text on the shape itself: that would replace the shape. It makes a new object called **Text** inside the shape, just in front of one face, and selects it so you can type. See [Colours, textures and text](colours-textures-and-text.md#text).
