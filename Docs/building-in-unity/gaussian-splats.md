# Gaussian Splats

A Gaussian splat is a captured scene or object made of millions of small soft blobs instead of triangles. Worlds can show one with the **BSSplat** component, or stream one from an address with **BSStreamingSplat** (see [Streaming a splat](#streaming-a-splat)). The app draws splats with the Gracia SDK on PC and Quest.

A BSSplat's file goes into your world's bundle, so there is nothing to host. Splats are for **worlds and snippet bundles only**: inventory objects and custom avatars can't carry them.

## Supported files

| Format | What it is |
|---|---|
| `.ply` | A still splat (the usual export from capture tools) |
| `.sog` | A still splat, compressed |
| `.mint` | An animated splat that loops |
| `.guf` | Gracia's own format |

## Adding a splat

1. Put the splat file anywhere under `Assets`.
2. Make a GameObject and choose **Add Component > BS > BSSplat**.
3. Drag the file from the Project window onto **Splat File**. The SDK switches the file to its own importer (shown in the file's **Importer** dropdown), which keeps the file's bytes so they can go into the bundle.
4. Move, rotate and scale the GameObject to place the splat.
5. Build and publish as usual.

Don't drag a splat file straight into the Scene view or the Hierarchy. With the Gracia SDK installed that makes Gracia's own splat object, which worlds can't use: the build refuses it. Always go through **BSSplat**.

Turn the GameObject or the component off to hide the splat, for example from a script graph. A graph can also show another splat file in its place: set the component's **Splat** to another splat asset from your project (an object variable holding it). BSSplat isn't in the JavaScript API, because its file has to be an asset in your project.

**Seeing it in the editor.** The splat shows in the Scene view when the Gracia SDK (`ai.gracia.sdk` 0.6.8 or later) is in your project. Clicking the splat selects its GameObject. Without it you can still add and build the splat: it just doesn't show until you join the world in the app. The preview isn't saved in your scene and isn't built.

## Streaming a splat

**BSStreamingSplat** shows a splat streamed from an address instead of one built into your world. It uses Gracia streaming: MINT content over HTTPS, a still capture or a moving one that plays and loops.

1. Make a GameObject and choose **Add Component > BS > BSStreamingSplat**.
2. Paste the stream's address into **Url**, and its access key into **Key** if the stream needs one.
3. Move, rotate and scale the GameObject to place the splat.

A page script can add one and change it, like any component (`new BS.StreamingSplat({ url })`, see [StreamingSplat](../components/rendering.md#streamingsplat)), and so can a script graph (its **Url** and **Key**). Set another address to switch streams, or an empty one to end the stream (turning the GameObject or the component off only hides it).

- The world's load doesn't wait for a stream: it fills in after the world opens.
- Only `https` and `http` addresses load, and nothing on the player's own network unless your world is served from there. Use https: over http the key travels unencrypted.
- Anyone who can read your world's page or bundle can read the key.
- It doesn't show in the Scene view while you edit. In your own Play mode it shows when the Gracia SDK is in your project.
- A streamed splat counts toward the same splat budget as the others (below).

## Size and cost

- **Download:** the whole file is part of your world, so everyone downloads it when they join. A `.ply` is large (about 250 bytes per splat, so roughly 250 MB for a million splats). Use `.sog` if your capture tool exports it.
- **Splat budget:** the app draws about a million splats (1,048,576) at once. Every splat that is loaded and switched on counts, whether or not the camera sees it. Keep the total below that, especially for Quest, and switch off splats that aren't needed.
- **Memory:** each splat's bytes arrive in memory with the world. Once its GameObject is on, the app writes them to its cache a little each frame, then frees the copy in memory.

Test on a Quest before you publish.

## Privacy of your capture

Your world's bundle is encrypted, but Gracia reads splats only from files. So while a player is in your world, their app keeps an unencrypted copy of each splat in its cache, and deletes it when the splat is gone (on PC, if the file is still in use then, the next time the app starts at the latest). On Quest that cache is private to the app. On PC, a determined player could copy it.
