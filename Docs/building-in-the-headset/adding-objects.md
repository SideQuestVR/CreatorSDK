# Adding objects

**Add object** puts new things in your world: shapes, ready-made objects such as seats and lamps, pieces from the object library, and empty groups. You choose one, carry it to where you want it, and put it down.

## Add an object

1. Press **Add object**. It is at the top of the right-hand column in both Simple and Advanced mode.
2. Pick something from the grid. Use the list on the left to narrow it down, or type in the search box.
3. The panel moves out of the way and the object follows your pointer as a see-through copy. Point where you want it.
4. Click to put it down. In a headset, pull the trigger. On desktop, click.

The panel comes back where it was once the object is down.

To change your mind while you are carrying it, press `Escape` on a keyboard, or **B** or **Y** on a controller. The object is removed as if you had never added it, and there is nothing left to undo.

If you pick something else while you are still carrying an object, the first one stays where it is and you carry the new one.

<!-- screenshot: the Add object window with All selected, the search box and a page of tiles -->

## Where it goes

While you carry an object:

- Point at a surface, such as the floor, a table or a wall, and the object rests against it rather than sinking into it.
- Point at nothing and it goes about 2.5 m along your pointer, set down on the floor or whatever is below that point. With nothing below, it floats there.
- A kit piece clicks onto a matching face of another kit piece when **Kit pieces click together** is on in **Snapping**.
- In open space it lines up with the snapping grid.

See [Moving, rotating, scaling and snapping](moving-and-snapping.md) for the grid and for moving it again afterwards.

If a group is selected when you add something, the new object goes inside that group. Otherwise it goes at the top level of the scene.

<!-- screenshot: a see-through box being carried on the pointer and resting on the floor -->

## Finding things

The list on the left of **Add object**:

| Entry | What it holds |
|---|---|
| **Group** | An empty group, added straight away. See [Groups](#groups). |
| **All** | Everything below, in one list. Selected when the window opens. |
| **Shapes** | Boxes, spheres and the other basic shapes. See [Shapes](#shapes). |
| **Ready-made** | Objects that already do something: seats, lamps, balls to throw. See [Ready-made objects](#ready-made-objects). |
| The object library's categories | Furniture, buildings, props and the rest of the library, one category at a time. The number after each name is how many it holds. |

The search box searches whatever is selected on the left, and says so (**Search everything…** for **All**). Searching matches the start of words: "ch" finds "Chair" and "Wooden Chair" but not "Bench". Names that start with what you typed come first. From three letters on, it also finds names that contain it anywhere, so "air" finds "Armchair".

When you search inside one category and the same search would find more across everything, **Search everything** appears under the grid. Press it to search the whole library.

The line under the grid says how many items there are. A long list is split into pages: use **Previous** and **Next**.

## Shapes

**Shapes** are the SDK's geometry primitives, each in its own colour:

- **Box**, **Sphere**, **Cylinder**, **Cone**, **Plane**, **Circle**, **Ring**, **Torus**, **Torus Knot**, **Capsule**
- **Icosahedron**, **Dodecahedron**, **Octahedron**, **Tetrahedron**
- **Shape**, **Extrude**, **Tube**, **Lathe**
- **Klein Bottle**, **Apple**, **Fermat Spiral**, **Catenoid**, **Helicoid**, **Horn**, **Mobius Strip**, **Mobius 3D**, **Natica Shell**, **Pillow**, **Scherk Surface**, **Snail**, **Spiral**, **Spring**

For what each shape is and its settings, see [Geometry primitives](../components/geometry-primitives.md). To change a shape's colour, see [Colours, textures and text](colours-textures-and-text.md).

## Ready-made objects

**Ready-made** objects come with their components already set up, so you get a seat or a ball to throw without building one yourself. They are the in-app versions of the Unity SDK's [Easy Prefabs](../building-in-unity/easy-prefabs.md).

| Object | What it does |
|---|---|
| **Text** | Words floating in the world, facing you. A window opens to type them as soon as you put it down. |
| **Seat** | A thin cushion players click to sit on. Moving or jumping stands them up. |
| **Avatar mirror** | A copy of each nearby player's avatar stands here and mirrors them. Put it on the floor. |
| **Photo wall** | A board players pin their photos to. |
| **Mirror** | A 2.5 m mirror. |
| **Lamp** | A bulb that lights everything around it with a warm light. |
| **Spotlight** | A cone of light shining straight down. Turn it to aim it. |
| **Sound** | A sound that plays on a loop from where it stands, quieter with distance. It is silent until you give it the address of an mp3, ogg or wav file. Only offered in app versions that support it. |
| **Spawn point** | Where players arrive, facing the way you faced when you added it. The editor shows it as a green post and arrow; visitors see nothing. |
| **Portal** | A doorway to another space. It goes nowhere until you give it an address in **Goes to**, or pick a world or game by name. |
| **Ball** | A ball anyone can pick up and throw. Everyone sees where it goes. |
| **Stick** | A stick picked up anywhere along its length, like a bat or a sword. |
| **Climbing hold** | A bar to climb by. It does not move, so grabbing it holds on to the world. |
| **Spawner** | Grab it to take a copy. The original stays where it is. |

Lamps and spotlights light your shapes and library pieces but cast no shadows on them. On Quest an object is lit by at most four lights, so light a room with a few lamps rather than dozens. See [Lighting](lighting.md).

Change a ready-made object's settings like any other object's: see [Abilities and components](abilities-and-components.md).

## The object library

The library's pieces come from kit packs that download in the background after you install the app. While they are downloading:

- **Loading assets…** and a percentage show at the top of **Add object** and above the object list.
- A piece whose pack has not arrived shows **Loading…** instead of a picture. You can still pick it. Its pack is fetched first, and the piece appears when it arrives.

Many building pieces, such as walls and floors, are made to a grid size. Adding one sets the editor's grid to that size, so the next pieces line up with it. You can change it again in **Snapping**.

If the library cannot be loaded, the list says **The object library is not available.** Shapes and ready-made objects still work.

## Groups

**Group** at the top of the list adds an empty group and selects it, ready for you to name it. It is not carried on the pointer: it has nothing to show. Add objects into it, or move objects into it later. See [Selecting, grouping, duplicating, locking and undo](organising.md).

## Undo

Adding an object is one step in the history. Undo removes it, and Redo puts it back where you placed it. See [Selecting, grouping, duplicating, locking and undo](organising.md).
