# Gaussian Splats

A Gaussian splat is a captured scene or object made of millions of small soft blobs instead of triangles. Worlds show one with the **BSSplat** component. Like Unity's Video Player it has a **Source**: a file from your project, or a URL it streams from. The app draws splats with the RIGS Player (`com.sidequest.creator-sdk.rigs-player`), which comes with the SDK, on PC and Quest.

With **File** the splat goes into your world's bundle, so there is nothing to host. With **URL** your world stays small, and the splat streams from your web server (see [Streaming a splat](#streaming-a-splat)). Splats are for **worlds and snippet bundles only**: inventory objects and custom avatars can't carry them.

## Supported files

Splats are `.rigs` files. A `.rigs` file can hold a still scan, a large scan that loads detail as you move through it, or a movie that plays and loops; the player reads which from the file.

To make one, open **https://rigs-convert.bonto.page** in Chrome or Edge, drop a `.ply`, `.splat`, `.spz`, `.sog`, `.ksplat` or compressed `.ply` file on it, press **Convert** and save the `.rigs` file. The conversion runs in your browser: your file isn't uploaded.

Splat files from SDK 4.0.47 (`.ply`, `.sog`, `.mint`, `.guf`) no longer load. Convert them to `.rigs` and pick the new file in each BSSplat.

## Adding a splat

1. Put the `.rigs` file anywhere under `Assets`.
2. Make a GameObject and choose **Add Component > BS > BSSplat**.
3. Leave **Source** on **File** and drag the file from the Project window onto **Splat File**. The SDK switches the file to its own importer (shown in the file's **Importer** dropdown), which keeps the file's bytes so they can go into the bundle.
4. Move, rotate and scale the GameObject to place the splat. Use the same positive scale on all three axes. At scale 1 a scan or a movie fills about 5.9 units around the GameObject's position.
5. Build and publish as usual.

Turn the GameObject or the component off to hide the splat, for example from a script graph. A graph can also show another splat file in its place: set the component's **Splat** to another splat asset from your project (an object variable holding it). A page script can only give a splat a URL, because a file has to be an asset in your project.

**Seeing it in the editor.** The splat shows in the Scene view while you edit, and when you press Play. A movie stays on its first frame until you press Play. The RIGS Player draws through a renderer feature on your project's URP renderer: if it isn't there, the BSSplat inspector says so and its **Add RIGS to the URP renderer** button adds it (or choose **RIGS > Add to URP renderer**). Your project only needs this to see splats in the editor; the app has its own.

## Options

| Option | Default | What it does |
| --- | --- | --- |
| Show In Scene View | On | Shows the splat while you edit. Turn it off if a large scan slows the editor down. |
| Playing, Loop, Speed | On, on, 1 | Movies only: play as soon as the splat shows, start over at the end, and how fast (0 to 3). |
| Quality | Auto | **Auto** picks how many blobs to draw from the splat, the device and the frame rate. **Fixed** draws up to **Visible Budget** on every device. |
| Visible Budget | 50,000 | The number for **Fixed**, 25,000 to 400,000. A high number is slow on Quest. |
| Importance | 1 | With several splats on at once, how much of the shared number of blobs this one gets (0.1 to 10). |
| Detail Priority | Balanced | Large scans only. **Range** is sharper further away, **Fov** towards the edges of the view. |
| Create Collider | On | Adds the collision mesh stored in the `.rigs` file, if it has one. |
| Load Fine Detail | On | PC only: the finest detail of animated surfaces and small scans. |
| Detail Slots | 160 | Animated surfaces only: detail kept on the graphics card. Fewer use less of its memory. |

The app sets the resolution of the whole view itself, so there is no option for it.

## Streaming a splat

With **Source** on **URL**, a BSSplat shows a `.rigs` file streamed from an address instead of one built into your world. The player reads the start of the file first, then only the parts it needs, so a large scan starts showing before it has all arrived.

1. Upload the `.rigs` file to a web server that answers byte-range requests with `206` responses, and serves the file without compression. Links that redirect, such as SideQuest's file links, work too, as long as each redirect stays on `https`.
2. Make a GameObject and choose **Add Component > BS > BSSplat**.
3. Set **Source** to **URL** and paste the file's address into **URL**.
4. Move, rotate and scale the GameObject to place the splat.

All the [options](#options) work for a streamed splat too. A page script can add one and change its address (`new BS.Splat({ url })`, see [Splat](../components/rendering.md#splat)), and so can a script graph (its **Url**). Giving a splat a URL or a file also switches **Source** to it. Set another address to switch streams, or an empty one to end the stream (turning the GameObject or the component off only hides it).

- The world's load doesn't wait for a stream: it fills in after the world opens.
- Only `https` addresses load, and nothing on the player's own network unless your world is served from there.
- It shows in the Scene view while you edit, which streams it from the address. Turn off **Show In Scene View** to stop that.
- **URL** also takes a path to a file on your computer (**Browse...** picks one), to try a splat before you upload it. That works only in the editor: players see nothing, and the inspector warns you.

## Size and cost

- **Download:** with **File**, the whole file is part of your world, so everyone downloads it when they join. The inspector shows its size. Stream a large scan from a **URL** instead.
- **Drawing:** each splat draws a limited number of its blobs per frame, chosen for the view and the device (on Quest, about 50,000 for a still scan, up to 62,500 for a large one and up to 120,000 for a movie). Every splat that is on costs that much again, so on Quest keep few on at once and switch off the ones that aren't needed.
- **Memory:** the bytes of each splat in your world arrive in memory with the world. Once its GameObject is on, the app writes them to its cache a little each frame, then frees the copy in memory.

Test on a Quest before you publish.

## Privacy of your capture

Your world's bundle is encrypted, but the RIGS Player reads splats only from files or addresses. So while a player is in your world, their app keeps an unencrypted copy of each splat file from your world in its cache, and deletes it when the splat is gone (on PC, if the file is still in use then, the next time the app starts at the latest). On Quest that cache is private to the app. On PC, a determined player could copy it. A streamed splat's address is in your world, so anyone who can read your world can download its file.
