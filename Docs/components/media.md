# Media & Content Components

Bring outside content into a world: glTF models, video, web browsers, Street View and portals.

## GLTF

Loads a 3D model from a binary glTF (`.glb`) file on the web. The model is added as a child of the object, facing the object's blue axis (+Z).

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `url` | string | "" | Address of the `.glb` file |
| `addColliders` | boolean | false | Give every mesh in the model a Mesh Collider (convex unless `nonConvexColliders` is on) |
| `nonConvexColliders` | boolean | false | Make those colliders follow the meshes exactly (non-convex). Turning it on also adds the colliders |
| `slippery` | boolean | false | Give those colliders zero friction. Turning it on also adds the colliders |
| `climbable` | boolean | false | Put the meshes with those colliders on the Grabbable layer (20), so players can climb the model. Only with colliders turned on |
| `legacyRotate` | boolean | false | Turn the model 180° around Y, for models made for the older forward direction |
| `childrenLayer` | number | 0 | Layer for every part of the model (0 = Default) |
| `generateMipMaps` | boolean | false | Ignored: models always get mipmaps |

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.GLTF({
    url: "https://example.com/model.glb",
    addColliders: true,       // so players can stand on it
    nonConvexColliders: true, // exact collision for scenery that doesn't move
    climbable: false,
    legacyRotate: false,
    childrenLayer: 0
}));
```

![BS GLTF in the Unity Inspector](../images/components/gltf.png)

</div>

The component's `loaded` event fires once the model is in the scene, colliders included. A model that fails to load (a bad URL, or a file that isn't a binary `.glb`) also fires `loaded`, with a warning in the Console, so the space never waits on it; after 60 seconds without an answer it stops waiting too. Changing `url` loads the new model in place of the old one; a change made while a model is still loading is ignored. The model's parts are separate objects, so a click on one of their colliders isn't reported to the GLTF's object. For a clickable model, leave the model's colliders off and give the object itself a collider, on the UI layer (see [Layers](../building-in-unity/layers.md)).

**Node-name markers:** you can mark parts of the model in your 3D tool by putting these in a node's name. They work whatever the properties above say:

| Name contains | Effect |
|---|---|
| `sq-collider` | The node gets a Mesh Collider |
| `sq-nonconvexcollider` | The node gets a non-convex Mesh Collider (nodes with a mesh only) |
| `sq-climbable` | The node goes on the Grabbable layer (20), so it can be climbed |

## VideoPlayer

Plays a video on the object's own mesh: give the object a shape first, such as a [BS.Plane](geometry-primitives.md#plane) with a [BS.Material](rendering.md#material). **GameObject > BS > Objects > Video Player** sets one up for you.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `url` | string | "" | Address of the video: an MP4 file, or an HLS (`.m3u8`) or MPEG-TS stream, on demand or live. It can also be an HLS playlist your script wrote, as a `data:` URL (see [Your own playlist](#your-own-playlist)) |
| `volume` | number | 0.5 | Volume, 0 to 1 |
| `loop` | boolean | false | Start again at the end |
| `playOnAwake` | boolean | true | Play as soon as the `url` is set; when off, the video is only loaded and waits for `PlayToggle()` |
| `skipOnDrop` | boolean | true | Skip frames to keep up when playback falls behind |
| `waitForFirstFrame` | boolean | true | Wait for the first frame before playback starts |
| `time` | number | 0 | Playback position in seconds; set it to seek |
| `isPlaying`, `isLooping`, `isPrepared`, `isMuted` | boolean | — | Read-only: the player's state |
| `duration` | number | — | Read-only: the video's length in seconds |
| `failure` | string | "" | Read-only: why a `url` video stopped for good, or "" while nothing is wrong. Kept up to date for you (see [When a video fails](#when-a-video-fails)) |

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Plane({ width: 1.6, height: 0.9 }));
await obj.AddComponent(new BS.Material({ color: new BS.Vector4(1, 1, 1, 1) }));
const video = await obj.AddComponent(new BS.VideoPlayer({
    url: "https://example.com/video.mp4",
    volume: 1,
    loop: true,
    playOnAwake: false    // load it, then start it from a button
}));
```

![BS Video Player in the Unity Inspector](../images/components/video-player.png)

</div>

**Methods:**

```js
video.PlayToggle();   // Play, or pause if playing. Does nothing until the video is loaded (isPrepared)
video.MuteToggle();   // Mute or unmute
video.Stop();         // Stop and go back to the start
```

**Properties:**

```js
video.time = 30;                                          // Seek to 30 seconds
video.url = "https://example.com/next.mp4";               // Switch videos; keeps playing if it was

const playing = await video.GetProperty(BS.PN.isPlaying); // Read the live state
video.WatchProperties([BS.PN.time]);                      // Keep video.time up to date (about once a second)
```

The read-only properties keep the value they had when your script last asked, so read them with `GetProperty` (or `time` with `WatchProperties`) rather than straight off the component. `failure` is the exception: it reaches your script by itself whenever it changes.

**What plays:** MP4 files, which start and seek without downloading the whole file, and HLS playlists and MPEG-TS streams, on demand or live. The picture can be H.264 anywhere, or HEVC where the device has a decoder for it; the device's own hardware decoder plays it. A live stream has a `duration` of 0, ignores `loop` and can't seek. Pausing a live stream and playing it again picks it up where it is now.

### Your own playlist

When your script finds the addresses of a video's parts itself, it can write the HLS playlist for them and play it straight away, with no server to host the playlist. Give `url` the playlist text as a `data:` URL:

```js
const videoUrl = "https://media.example.com/video.mp4";   // fragmented MP4, read in byte ranges
const media = [
    "#EXTM3U",
    "#EXT-X-VERSION:7",
    "#EXT-X-TARGETDURATION:6",
    "#EXT-X-PLAYLIST-TYPE:VOD",
    `#EXT-X-MAP:URI="${videoUrl}",BYTERANGE="741@0"`,
    "#EXTINF:5.0,",
    "#EXT-X-BYTERANGE:200000@741",
    videoUrl,
    "#EXTINF:5.0,",
    "#EXT-X-BYTERANGE:180000@200741",
    videoUrl,
    "#EXT-X-ENDLIST"
].join("\n");

const asDataUrl = text => "data:application/vnd.apple.mpegurl;base64," + btoa(text);
video.url = asDataUrl(media);
```

The playlists a playlist names can be `data:` URLs too: a master playlist's variants, a separate sound playlist (`#EXT-X-MEDIA:TYPE=AUDIO,...,URI="data:..."`) and an `EXT-X-MAP`. For example, a picture-only stream with its sound in its own playlist:

```js
const master = [
    "#EXTM3U",
    `#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="a",NAME="sound",DEFAULT=YES,AUTOSELECT=YES,URI="${asDataUrl(soundPlaylist)}"`,
    `#EXT-X-STREAM-INF:BANDWIDTH=2500000,CODECS="avc1.640028,mp4a.40.2",AUDIO="a"`,
    asDataUrl(picturePlaylist)
].join("\n");
video.url = asDataUrl(master);
```

- Base64 and plain percent-encoded text (`"data:," + encodeURIComponent(text)`) both work. `btoa` only takes Latin-1 text, which is fine for playlists of ordinary URLs.
- Every other address in the playlist must be a full `http` or `https` URL. A `data:` playlist has no address of its own, so a relative one such as `seg1.ts` is refused, and `failure` says so. As with `url` itself, addresses on the player's own machine or network (such as `192.168.1.1` or `localhost`) don't load unless your world's page is served from there too; this holds for every address a video fetches, redirects included.
- The `data:` URL you give `url` must hold a playlist (text starting with `#EXTM3U`), not the video itself.
- Each playlist can be up to 4 MB once its own `data:` URLs are taken out, and all of them together up to 8 MB (the `url` itself counts, nested playlists included), in up to 64 `data:` URLs, nested at most 4 deep.
- Each video player keeps its playlists to itself, and lets them go when the video stops or its `url` changes. In a `failure`, a playlist of yours is named `data-url.invalid`.

### When a video fails

When a `url` video stops for good, `failure` says why in one short sentence, such as `this stream can't be played: ...`, `the connection to media.example.com keeps dropping` or `the video decoder failed`. It names a website at most, never a full address. It goes back to "" whenever the `url` is set, so a new reason always arrives as a change, even one that reads the same as the last. The same reason is in the log as a line starting `[BSVideoPlayer]`.

`failure` reaches your script by itself, with an `object-update` event on the video's GameObject, so you can try another source:

```js
let triedFallback = false;
obj.On("object-update", () => {
    if (video.failure && !triedFallback) {
        console.log("The video stopped:", video.failure);
        triedFallback = true;          // so a fallback that fails too isn't retried forever
        video.url = fallbackUrl;
    }
});
```

A sound that stops while the picture carries on is not a failure: the video keeps playing without it, and only the log says so.

The picture is also a texture for other materials to show: `asset_video_` followed by the video player's `unityId`, from its first frame on. See [Textures](../browser/textures.md) for putting a texture reference on a material.

The sound goes through the app's mixer, so it follows the player's volume settings and is included in in-app recordings, but it sounds the same wherever they stand. In the Inspector, **Route Audio Through Audio Source** makes it come from the screen instead, with the settings of the object's own Audio Source if it has one; set it before the video starts.

A Video Clip stored in your world, with no `url`, plays as it always has, through a Unity Video Player on the same object; `skipOnDrop` and `waitForFirstFrame` only apply to those. A Video Player you add yourself also decides where a `url` video's picture and sound go: its **Render Mode** and target (a material property or a Render Texture) and its **Audio Output Mode**.

## Browser

A web page on a flat panel in your world. Everything browsers can do (messages, textures, actions, the space's own browser) is in the [Browser](../browser/overview.md) section.

<div class="docs-tabs">

```js
const browser = await obj.AddComponent(new BS.Browser({
    url: "https://example.com",
    pageWidth: 1280,        // pixels; drawn at 1300 pixels per metre
    pageHeight: 720,
    actions: "",            // JSON actions to run when it starts
    rolloffMode: BS.AudioRolloff.Flat,  // how its sound fades with distance: Flat, Logarithmic or Linear
    minDistance: 1,         // metres at full volume
    maxDistance: 500        // metres where the fade ends
}));
```

![BS Browser in the Unity Inspector](../images/components/browser.png)

</div>

**Methods:**

```js
browser.ToggleInteraction(false);   // stop clicks and scrolling reaching the page (true turns them back on)
browser.RunActions(JSON.stringify({ actions: [{ actionType: "postmessage", strParam1: "hello" }] }));
```

`pageWidth` and `pageHeight` can change at any time; a browser created from a script starts at 1024 × 576. `mipMaps` and `pixelsPerUnit` aren't used. By default the page's sound doesn't fade with distance; `rolloffMode`, `minDistance` and `maxDistance` change that (see [Sound](../browser/bs-browser.md#sound)). `useCustomUserAgent` and `userAgent` choose how the page's browser names itself to websites (see [User agent](../browser/bs-browser.md#user-agent)). See [The BS Browser](../browser/bs-browser.md) for the action types, events and sizes.

## StreetView

Google Street View panorama viewer: surrounds the object with the panorama.

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.StreetView({
    panoId: "CAoSLEFGM..."  // Street View panorama ID
}));
```

![BS Street View in the Unity Inspector](../images/components/street-view.png)

</div>

Changing `panoId` loads the new panorama.

## Portal

A doorway to another space. It looks the space up and shows its name and icon, and when the local player walks into it, the app takes them there. In SDK Play Mode you stay in your world, and the Console says where the portal would have gone. See [Portal](../building-in-unity/easy-prefabs.md#portal-bsportal) for its size and placement.

<div class="docs-tabs">

```js
await obj.AddComponent(new BS.Portal({
    url: "https://my-world.worldspace.host"   // the other space's address
}));
```

![BS Portal in the Unity Inspector](../images/components/portal.png)

</div>
