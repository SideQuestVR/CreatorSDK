# Gaussian Splats

A Gaussian splat is a captured scene or object made of millions of small soft blobs instead of triangles. Worlds can show one with the **BS Gaussian Splat** component. The app draws splats with the Gracia SDK on PC and Quest.

The splat file goes into your world's bundle, so there is nothing to host. Splats are for **worlds and snippet bundles only**: inventory objects and custom avatars can't carry them.

## Supported files

| Format | What it is |
|---|---|
| `.ply` | A still splat (the usual export from capture tools) |
| `.sog` | A still splat, compressed |
| `.mint` | An animated splat that loops |
| `.guf` | Gracia's own format |

## Adding a splat

1. Put the splat file anywhere under `Assets`.
2. Make a GameObject and choose **Add Component > BS > Gaussian Splat**.
3. Drag the file from the Project window onto **Splat File**. The SDK switches the file to its own importer (shown in the file's **Importer** dropdown), which keeps the file's bytes so they can go into the bundle.
4. Move, rotate and scale the GameObject to place the splat.
5. Build and publish as usual.

Don't drag a splat file straight into the Scene view or the Hierarchy. With the Gracia SDK installed that makes Gracia's own splat object, which worlds can't use: the build refuses it. Always go through **BS Gaussian Splat**.

Turn the GameObject or the component off to hide the splat, for example from a script graph.

**Seeing it in the editor.** The splat shows in the Scene view when the Gracia SDK (`ai.gracia.sdk` 0.6.8 or later) is in your project. Clicking the splat selects its GameObject. Without it you can still add and build the splat: it just doesn't show until you join the world in the app. The preview isn't saved in your scene and isn't built.

## Size and cost

- **Download:** the whole file is part of your world, so everyone downloads it when they join. A `.ply` is large (about 250 bytes per splat, so roughly 250 MB for a million splats). Use `.sog` if your capture tool exports it.
- **Splat budget:** the app draws about a million splats (1,048,576) at once. Every splat that is loaded and switched on counts, whether or not the camera sees it. Keep the total below that, especially for Quest, and switch off splats that aren't needed.
- **Memory:** each splat's bytes arrive in memory with the world. Once its GameObject is on, the app writes them to its cache a little each frame, then frees the copy in memory.

Test on a Quest before you publish.

## Privacy of your capture

Your world's bundle is encrypted, but Gracia reads splats only from files. So while a player is in your world, their app keeps an unencrypted copy of each splat in its cache, and deletes it when the splat is gone (on PC, if the file is still in use then, the next time the app starts at the latest). On Quest that cache is private to the app. On PC, a determined player could copy it.
