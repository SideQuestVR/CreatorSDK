# Safety Levels

Custom avatars and inventory objects travel with their owner into other people's worlds. Each player decides how much of *other* players' avatars and objects runs on their own device by choosing a **safety level**: **Safe**, **Balanced** or **Full Trust**, or **Off** to see none. They choose separately for avatars and for objects, and separately for everyone and for their friends.

Your own copy is never limited: the avatar you wear and the objects you spawn always run with everything you built into them, on your own device. A safety level only changes what **other players** see of them.

## The Levels

| | Safe | Balanced | Full Trust ⚠ |
|---|---|---|---|
| **Who uses it** | The default on Quest | The default on PC | Players who choose it, for people they trust |
| **Scripts** | Don't run | Run, but only on the object's or avatar's own parts | Run as they do on the owner's copy |
| **Components** | The Safe set: meshes, animation, constraints, jiggle bones, text, physics on objects | The Safe set plus sound, lights, trails, lines, cloth, Timeline, seats and scripts | Everything the owner's copy has, including browsers, video, web media and cameras |
| **Shaders** | The 15 built-in shaders only, as you chose them in the Builder | Your own shaders | Your own shaders |
| **Triangles** | 32,000 | 50,000 | 70,000 |
| **Material slots** | 4 | 8 | 16 |
| **Particle systems / particles** | Avatars 1 / 30, objects none | Avatars 2 / 200, objects 1 / 100 | Avatars 4 / 300, objects 2 / 200 |
| **Lights, audio sources** | None | 1, 2 | Avatars 1, 2; objects 4, 4 |
| **Jiggle bones** | 12 | 16 | 24 |
| **Trail and line renderers** | None | Avatars 2 | Avatars 4 |
| **Meshes and textures** | 32 MB | 48 MB | 64 MB |

The same rules apply on PC and Quest, and they are counted the same way on both, so a version fits a level on every platform or on none:

- **Triangles** include particles drawn as meshes: each particle counts its mesh's triangles, up to the particles the level keeps.
- **Meshes and textures:** a compressed texture counts 4 bits a pixel (about Quest's ASTC 6x6) whatever format it is compressed to; an uncompressed one counts its full size. Mipmaps count. A mesh counts every vertex value at full size, and its triangles.
- **Baked lightmaps don't count.** The lightmaps the Builder takes with a prefab (a BS Baked Lighting component with **Include Lightmaps** on) are free at every level, so bake your light.

When something is over a level's limits, players at that level get your next safer version. If there is none, an object shows a placeholder; holding the pointer on it opens a card that lists the limits it is over.

Full Trust is the riskiest level: other players' content can then load web pages, video and sounds from the internet (which tells those servers the viewer's IP address), look through cameras, and read where the viewer is. Players only choose it for people they trust.

At every level, the [upload limits](../building-in-unity/what-content-may-use.md) and the content check still apply, and some things are never allowed in avatars or objects at all: anything that changes the world or other players' movement, teleports, portals, settings, and content that loads other content.

On every copy, yours included:

- **BS Light is taken off.** Its light stays as a plain Light. On other players' copies, lights past their level's count are removed, not just switched off.
- **Nothing else can add to your avatar or object.** A world's scripts and its page can't add components or objects to it, or move objects into or out of it. Its own scripts have no way to add components either.

**Seats** work from Balanced: other players sit on a seat in your object only by pressing to sit, on their own device.

## Three Versions of One Avatar or Object

So that everyone sees as much as their level allows, you can build up to **three versions** of the same avatar or object, one for each level, in the Builder's three slots. A player gets the version for their level. If you didn't make that one, or it's over their level's limits, they get the next safer version you made. If there's none, they see your usual avatar look, or a placeholder box where your object is.

See [Three Versions](three-versions.md).

## In This Section

- [Three Versions](three-versions.md): the Builder's Safe, Balanced and Full Trust slots, and who sees which.
- [What Each Level May Use](../building-in-unity/what-content-may-use.md): every component and script node, by level.
- [Shaders for Safe](shaders.md): picking a built-in shader for each of yours.
- [Scripts at Each Level](scripts.md): what runs where, the nodes made for held objects, and the limits scripts run within.
- [Walkthrough: a Custom Avatar](avatar-walkthrough.md)
- [Walkthrough: an Inventory Object](object-walkthrough.md)
- [Troubleshooting](troubleshooting.md)
