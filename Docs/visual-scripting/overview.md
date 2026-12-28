# Visual Scripting

The reference for Visual Scripting in the SDK: setup, every node the SDK adds, build checks and the samples. New to graphs? Start with [Getting Started with Graphs](getting-started.md), then [Triggering Things](triggers.md) and [JavaScript and Graphs](javascript.md).

## Overview

The SDK ships Unity Visual Scripting plus its own library of BS nodes: node graphs that run on `Script Machine` components. Graphs execute inside the space at runtime — you can build interactive behaviour (buttons, levers, doors, vehicles, scoreboards) without writing any JavaScript.

An object can carry several Script Machines, each running its own graph. A graph can live in two places:

| Source | Where it lives | Use when |
|--------|----------------|----------|
| Embed | Stored on the Script Machine component itself | One-off behaviour tied to a single object |
| Graph | A `ScriptGraphAsset` file in your project | Reusable behaviour shared across objects and scenes |

## Setup

One-time setup: press **Generate nodes** on the Visual Scripting nodes item in the Setup panel (`Creator SDK > Setup`). This configures the project's Visual Scripting settings and rebuilds the node library. To rebuild it again later, press **Run** on **Configure Visual Scripting** in the panel's Tools.

Run it again if the BS nodes described below do not appear in the fuzzy finder, or after updating the SDK.

## Your First Graph

[Getting Started with Graphs](getting-started.md) builds a first graph step by step: a cube that turns when it's clicked. [Triggering Things](triggers.md) has a picture of a graph for each way to start one, and [JavaScript and Graphs](javascript.md) shows graphs and your page calling each other.

## Event Nodes

Event nodes start a graph's control flow when something happens in the space. They all live under `Events > BS` in the fuzzy finder. The paths below are for browsing; to search, type the node's name.

**Player events** (`Events > BS > PlayerEvents`)

| Node | Purpose |
|------|---------|
| On Click | A user clicked the object's collider, which must be on the UI or Menu layer. The object input defaults to this object; outputs the click `Point` and `Normal` |
| On BS Pointer Enter | One of the player's pointers (the mouse cursor, or the laser of the hand that is pointing) came onto the object's collider. It reaches the same objects as On Click: UI or Menu layer, in pointer range, nothing else clickable or UI in front. The object input defaults to this object; outputs the `Point` and `Normal` it hits and the `Hand Side` as a number (see [HandSide](../reference/enums.md#handside); the mouse is the right hand). Like Unity's own object events, and unlike On Click, the three pointer nodes read the object input once, when the graph starts listening, so an object that is only known later needs the graph on that object |
| On BS Pointer Move | The pointer moved across the object: at most once a frame, and only once the point has moved a millimetre. Same outputs as On BS Pointer Enter |
| On BS Pointer Exit | The pointer left the object, or stopped pointing (a desktop player turning with the right mouse button, a VR player switching pointer hand). Outputs `Hand Side` |

**Held events** (`Events > BS > HeldEvents`) — fire while a player holds the object. On Grab and On Release fire for anything a player grabs: without BS Held Events, on the object with the Rigidbody, or the collider's object if there's no Rigidbody. The others need a **BS Held Events** component on the object, which makes it grabbable and reports the input (see [HeldEvents](../components/vr-interaction.md#heldevents)); like anything grabbable, its collider goes on the Grabbable layer. The object input defaults to this object; every held event outputs `Is Left`, which reports which hand.

| Node | Purpose |
|------|---------|
| On Grab | The object was grabbed |
| On Release | The object was released |
| On Trigger | Continuously while held: the trigger's `Input` (float, 0 to 1) |
| On GunTrigger | The trigger was pulled past the BS Held Events **Sensitivity**. With **Auto** on, it repeats every **Fire Rate** seconds while the trigger stays pulled |
| On PrimaryDown | Primary button pressed while holding |
| On PrimaryUp | Primary button released while holding |
| On SecondaryDown | Secondary button pressed while holding |
| On SecondaryUp | Secondary button released while holding |
| On ThumbClickDown | Thumbstick clicked in while holding |
| On ThumbClickUp | Thumbstick click released while holding |
| On Thumbstick | Continuously while held: the thumbstick's `Input` (Vector2) |

**Controller events** (`Events > BS > Controller`) — global controller input, not tied to a held object. Which buttons arrive depends on the player's device; on the keyboard in Play mode only the hands' grab (G, H, E) and trigger (1, 3, or a click while holding something) do, with Grip and Trigger as well while holding something. See [Controller buttons](triggers.md#controller-buttons).

| Node | Purpose |
|------|---------|
| On Controller Button Pressed | Any controller button pressed. Outputs `Button Type` and `Hand Side` as numbers (see [ButtonType](../reference/enums.md#buttontype) and [HandSide](../reference/enums.md#handside)) |
| On Controller Button Released | Any controller button released. Outputs `Button Type` and `Hand Side` |
| On Controller Axis Update | Thumbstick axis changed. Outputs `Hand Side`, `X Axis`, `Y Axis` |
| On Trigger Axis Update | Trigger axis changed. Outputs `Hand Side` and `Trigger Value` |
| On Pointer Over UI | One of the player's pointers moved onto UI (a canvas or UI Toolkit panel, the app's or the world's, the radial menu included) or off it. Outputs `Is Over UI` and `Hand Side`; the mouse is the right hand. UI doesn't stop a world's own input, so use it to pause a tool that reads the trigger or mouse directly while the player uses a panel |

**Trigger events** (`Events > BS > Trigger`)

| Node | Purpose |
|------|---------|
| On BS Trigger Enter Event Received | A collider entered this object's trigger. Outputs the `Collider`, and the `user` (BSUser) when the collider belongs to a player |

**Browser events** (`Events > BS > Browser`)

| Node | Purpose |
|------|---------|
| On BullSchript Callback Received | The answer to an **Inject BullSchript** with this `Return ID`, or a `scene.SendToVisualScripting` from your page with it. Outputs `Data`, as JSON text. See [JavaScript and Graphs](javascript.md) |
| On Receive Browser Message | A page in a BS Browser sent a message. Fires for every browser in the space. Outputs `Message`; see [Messages](../browser/messages.md) |

**Space events** (`Events > BS > Space`)

| Node | Purpose |
|------|---------|
| On Quest Home Loaded | A Quest home finished loading. Takes the `Quest Home Object`; outputs `Success` and `Error Message` |
| On World Option | The local player pressed the **BS World Option** on this object (a button on their radial menu). The object input defaults to this object; outputs `Is On`, the state after the press. See [WorldOption](../components/special.md#worldoption) |
| On Get User State | The answer to a **Get User Saved Value**: `Data`, the saved text (empty when nothing is saved). It has no key filter, so every On Get User State hears every answer: ask for one value at a time. App only |

**Networking events** (`Events > BS > Networking`) — see [Multiplayer](../multiplayer/overview.md).

| Node | Purpose |
|------|---------|
| On One Shot | A one-shot network message arrived. Outputs `Data` |
| On Space State Properties Changed | A space state property changed. Filter by `Property Name` (leave empty for all); outputs `New Value` and whether it is a public property |
| On Space State Value Changed | As above, plus the JSON value and a `Deleted` flag. Filter by `Path` (leave empty for all); outputs `Value`, `JSON`, `Is Public Property?`, `Deleted` |
| On Space State Result | The outcome of a write you tagged with a `Request Id`. Outputs `Ok`, `Error`, `Path`, `JSON` |
| On Space State Error | A failed **Set Space State Property** write (the only way its failure can reach a graph), or a **Set Space State Value** whose text isn't valid JSON with `Value Is JSON?` on. Filter by `Property Name`; outputs `Code`, `Message`. Other failed Set and Delete Space State Value writes don't come here: give them a `Request Id` and watch On Space State Result |
| On World State Value Changed | As On Space State Value Changed, for [world state](../javascript-api/user-multiplayer.md#world-state). Filter by `Path` (leave empty for all); outputs `Value`, `JSON`, `Is Public Property?`, `Deleted`. App only |
| On World State Result | The outcome of a world-state write you tagged with a `Request Id`. Outputs `Ok`, `Error`, `Path`, `JSON`. In Play mode every write answers `Ok` false, with `app_unavailable` |
| On World State Error | A **Set World State Value** whose text isn't valid JSON with `Value Is JSON?` on, or a failed world-state write the app made itself. Filter by `Property Name`; outputs `Code`, `Message`. Your other failed writes reach On World State Result when they have a `Request Id` |

**User events** (`Events > BS > User`)

| Node | Purpose |
|------|---------|
| On User Joined | A user joined the space. Outputs `User Info` (BSUser). Fires for you in every world you load, once the room's join has said whether you're a space admin, so `isSpaceAdmin` is already right |
| On User Left | A user left the space. Outputs `User Info` (BSUser) |
| On User Leaving | You (the local player) are about to leave: for another world, home, a rejoin or quitting. Outputs `Reason` (`switch`, `home`, `reload` or `quit`), `Is Last User` and `Peers`. Write the space state you want to leave behind straight away: the app sends it before going, but waits only a moment for the graph. It doesn't fire on a crash, a dropped connection, a Quest quit, or in the editor. See [Leaving](../javascript-api/scene-events.md#leaving) |
| On Player Teleported | You (the local player) were just teleported: by a script, a portal, a seat, arriving, respawning from the menu, or the app catching a fall out of the world. Outputs `Position`, `Rotation` (Euler degrees, only Y used) and `Is Spawn`, true for arriving, a respawn and a fall caught, and for a `Teleport To Location` with `Is Spawn` on. Use `Is Spawn` to reset a game when the player respawns |
| On User State Value Changed | A participant's prop changed. Filter by `Key` (leave empty for all); outputs `Value`, `JSON`, `UserId`, `Is Local`, `Deleted` |
| On User State Result | The outcome of a write you tagged with a `Request Id`. Outputs `Ok`, `Error`, `Key`, `JSON` |
| On User State Error | **Any** failed user-state write, including uncorrelated ones. Filter by `Key`; outputs `Code`, `Message` |
| On Player Anomaly | A **BS Movement Watch** saw a player move in a way the world's settings don't allow. Outputs `User`, `Kind`, `Value`, `Limit`, `Seconds`, `Source` and `Seen By`. App only. See [Anti-cheat](../settings/anti-cheat.md#the-event) |

**Utility events** (`Events > BS > Utils`)

| Node | Purpose |
|------|---------|
| On Global Event | A named global event fired (see `Trigger Global Event`). Configurable argument count |
| On World Browser Texture | The space's own page has a new texture: when it first paints, and again after a resize. Outputs the `Texture` (materials can use it as `asset_browser_world`) |

**World file events** (`Events > BS > World`) — the answers to the Persist File nodes below. See [Saving Data](../javascript-api/saving-data.md#visual-scripting).

| Node | Purpose |
|------|---------|
| On Persist File Saved | A save finished. Outputs `Saved Name`, `Success` and `Error` |
| On Persist File Loaded | A load finished. Outputs `Loaded Name`, `Success`, `Data` and `Error` |

**Private instance events** (`Events > BS > World`) — app only. See [Private Instances](../javascript-api/private-instances.md#visual-scripting).

| Node | Purpose |
|------|---------|
| On Private Instance Result | A Create, Join or Leave Private Instance was answered. Outputs `Op`, `Success`, `Key`, `Join Code` and `Error` |
| On Room Joined | The player has joined a room of this world. Outputs `Room Kind`, `Is Private Instance`, `Is Event Instance` and `Instance Key` |

**Recording events** (`Events > BS > Recording`) — app only. See [Recording](../javascript-api/recording.md#visual-scripting).

| Node | Purpose |
|------|---------|
| On Recording State Changed | This player's recorder changed state. Outputs `State`, `Take Id`, `Error` and `JSON` |
| On Program Changed | The program changed. Outputs `Program Feed Id`, `Preview Feed Id`, `Take Id` and `JSON` |

**UI events** (`Events > BS > UI`) — fired by UI elements created with the UI nodes below.

| Node | Purpose |
|------|---------|
| On UI Click | A UI element was clicked |
| On UI Change | A UI element's value changed |
| On UI Mouse Event | A mouse event occurred on a UI element |
| On Toggle Changed | A toggle was switched |
| On Slider Changed | A slider value changed |
| On Slider Int Changed | An integer slider value changed |
| On MinMax Slider Changed | A min-max slider range changed |
| On Dropdown Changed | A dropdown selection changed |
| On Text Field Changed | A text field's text changed |
| On Int Field Changed | An integer field's value changed |
| On Radio Button Changed | A radio button was selected |
| On Radio Button Group Changed | A radio button group's selection changed |
| On Color Picker Changed | A colour picker's colour changed: live while dragging, and once on release. Outputs `Element ID`, `Hex` and `Color` |

## BS Node Categories

The action-side BS nodes, grouped as they appear in the fuzzy finder.

**Player** (`BS > Player`) — control what the local player can do. Movement toggles live under `BS > Player > Actions`, input blocking under `BS > Player > Input`, player physics under `BS > Player > Physics`.

| Node | Purpose |
|------|---------|
| Set Can Move | Enable/disable locomotion |
| Set Can Rotate | Enable/disable snap turning |
| Set Can Jump | Enable/disable jumping |
| Set Can Crouch | Enable/disable crouching |
| Set Can Grab | Enable/disable grabbing |
| Set Can Grapple | Enable/disable grappling |
| Set Can Teleport | Enable/disable teleporting |
| Set Block Left Trigger | Block the left trigger from the platform |
| Set Block Left Primary | Block the left primary button |
| Set Block Left Secondary | Block the left secondary button |
| Set Block Left Thumbstick | Block the left thumbstick |
| Set Block Right Trigger | Block the right trigger |
| Set Block Right Primary | Block the right primary button |
| Set Block Right Secondary | Block the right secondary button |
| Set Block Right Thumbstick | Block the right thumbstick |
| Set Block Left Thumbstick Click | Stop the left thumbstick click making the player run |
| Set Block Right Thumbstick Click | Stop the right thumbstick click recentring a seated player in their seat |
| Set Player Physics | Set one setting of a **BS Player Physics** (`Player Physics`, this object's when empty) by its `Key`: `Value` for a number, `On` for a switch. `Taken` says whether it took. See [Player Physics](../settings/player-physics.md#visual-scripting) |
| Clear Player Physics | Take one `Key` off a **BS Player Physics**, so the value under it applies again |

**Space** (`BS > Space`, `BS > Networking`) — space-level actions.

| Node | Purpose |
|------|---------|
| Get Space URL | Get the current space URL |
| Set Avatar Saturation | Set how much colour every avatar keeps on this player's screen: `Saturation` from 1 (full colour) to 0 (black and white), over `Fade Seconds` (0 for at once). Nobody else's view changes |
| Set Player Scale (deprecated) | Does nothing. Set **Player Scale** on the world's Scene Settings object instead: a player's size is one of the world's settings, which its owner can also set on altvr.app |
| Set Player Height (deprecated) | Does nothing. There is no size by height any more; use **Player Scale** on the Scene Settings object |
| Set World Option | Set the toggle state of a **BS World Option**. The object input defaults to this object |
| Get Users | Get the users in the space, as a list of BSUser |
| Go To URL | Send the local player to another space by its `URL` (http or https only); the server picks the instance. Ignored while a space is loading, this one included, so not straight from On Start; in SDK Play Mode it only logs |
| Verify Host | Check the address the world is running from. It waits for the space to load, so it can run from On Start. `Match` says how to read `URL`: Domain compares only the host, and Regular Expression runs it against the page's entire URL. In the wrong place it runs `Outcome` (teleport to `Teleport Position`, or show `Error Message` and send the player to `World URL`) and carries on from **Wrong Host**; otherwise it carries on from **Verified**, which also runs if the address can't be read. Either way it carries on later, in a new flow, so pass values from before the node through graph or object variables. SDK Play Mode skips the check. Unlike the [VerifyHost component](../components/special.md#verifyhost), its inputs live in the graph, which a page can edit |
| Verify Group | Check the player is a member of a SideQuest group (`Group ID`, the number in its `altvr.app/groups/` address). It waits for the space to load, so it can run from On Start. A player who isn't a member, isn't signed in, or whose app can't find out gets `Outcome` (teleport to `Teleport Position`, or show `Error Message` and send them to `World URL`) and the graph carries on from **Not Member**; a member carries on from **Member**. **Member** also runs when the check is skipped (SDK Play Mode); a `Group ID` that isn't a number runs no outcome and carries on from **Not Member**. Either way it carries on later, in a new flow, so pass values from before the node through graph or object variables. See the [VerifyGroup component](../components/special.md#verifygroup) |
| Load Quest Home | Load a Quest home environment |
| Send a One Shot Message | Broadcast a one-shot network message |
| Set World Browser Size | Size the space's own page in pixels (default 1024 × 768), for example 1920 × 1080 to fill a 16:9 screen through `asset_browser_world`. Clamped to 320–3840 × 180–2160; 0 × 0 restores the default, as does loading the next space |
| Set Space State Property | Set a public/protected space state property (string value) |
| Set Space State Value | Set a value at a dotted `Path`. `Value Is JSON?` switches the text between a plain string and parsed JSON, so numbers, booleans, arrays and objects all work. Optional `Request Id` correlates the result |
| Delete Space State Value | Remove a `Path` **and everything under it** |
| Get Space State Value | Read the local mirror. Outputs `Value`, `JSON`, `Exists`, `Is Public Property?` (no trigger — it is a pure value node) |
| Set World State Value | As Set Space State Value, for [world state](../javascript-api/user-multiplayer.md#world-state), which the world's public instance and its overflows share. App only: in Play mode the write is refused with `app_unavailable` |
| Delete World State Value | Remove a world-state `Path` and everything under it. App only |
| Get World State Value | Read world state from the local mirror. Outputs `Value`, `JSON`, `Exists`, `Is Public Property?`. `Exists` is always false in Play mode |
| Is Space Favourited | Whether the signed-in player has bookmarked this world. False for a guest, until the bookmarks have loaded, and in Play mode |

**User** (`BS > User`) — act on users.

| Node | Purpose |
|------|---------|
| Get User Info | The BSUser whose id, uid or name matches the input (null when nobody does). Its output port is labelled `Name`, but it holds the whole BSUser: name, id, uid, color, isLocal, isSpaceAdmin |
| Get Local User Info | The local user's BSUser |
| User From Collider | The user a `Collider` belongs to (a player's body or hands), local or remote: `Is User`, `Is Local User` (the local player's own body or hands), their `User Info` (BSUser) and their `User Data` component, or false and nulls for anything else. The JavaScript twin is `e.detail.user` on collision and trigger events |
| Get User State | A user's head position/rotation (despite the name — it is not a prop reader) |
| Get Local User State | The local user's head position/rotation |
| Set My User State Value | Set one of **your own** synced props. `Value Is JSON?` parses the text; `Moderators Can Write?` opens it to space moderators (default: only you). No user id — user state is owner-writes-only |
| Delete My User State Value | Remove one of your own props |
| Get User State Value | Read any participant's prop from the local mirror. `UserId Or Me` defaults to `"me"`; outputs `Value`, `JSON`, `Exists` |
| Get Local User Language | The local user's language, such as `English` (empty in Play mode) |
| Add Force To Player | Apply a physics force to the player, with a `Mode` (ForceMode). It does nothing, with a warning, when the world's settings on altvr.app don't let scripts change physics (see [Scripts may change physics](../settings/overview.md#scripts-may-change-physics)) |
| Teleport To Location | Teleport the player to `Position`, turned to face `Rotation` (degrees around Y). `Is Spawn` marks it as a respawn for On Player Teleported |
| Lock Player Position | Stop the player moving and grabbing |
| Unlock Player Position | Release the lock |
| Release Grab | Make the local player let go of `Object`, or of whatever the `Hand` (Both, Left or Right) holds when `Object` is empty. The object's `drop` event fires as for a normal drop. `Released` is true if something was let go |
| Attach To Player | Attach `Object` to the local player using its BS Attached Object's settings: the bone and offsets, or a seat for the player to sit on. `Object` defaults to this object. `Attached` is false if it has no BS Attached Object. Play mode only does head attachments and seats |
| Detach From Player | Undo Attach To Player: `Object` comes off the local player, or the local player gets up from it. `Detached` is false if it has no BS Attached Object |
| Get the voice volume of the Local User | `Volume` is the local player's voice as the room hears it: a peak level from 0 to 1, and 0 while muted. App only |
| Add Toast Message | Show a notification with your `Message`, after `Delay` seconds, for `Timeout` seconds (default 5). App only. The JavaScript twin is [`scene.ShowToast`](../javascript-api/scene-api.md#showing-a-toast) |
| Open Group Page | Show the local player the app's page for the group `Group Id` (the number in altvr.app/groups/...), where they can join it. Shown only just after the player clicks something in your world, one page per click: run it from a click event. App only. See [Showing a Group, World or Event](../javascript-api/scene-api.md#showing-a-group-world-or-event) |
| Open World Page | Show the local player the app's page for the world `World Id` (altvr.app/worlds/...), where they can bookmark it. Shown as for Open Group Page |
| Open Event Page | Show the local player the app's page for an event, where they can follow it: `Group Id` and `Event Id` are the two parts of altvr.app/events/.../.... Shown as for Open Group Page |
| Set User Saved Value | Save the text `Value` under `Key` for the local player, on their device, for this world: it is still there on their next visit. App only |
| Get User Saved Value | Ask for a value saved with Set User Saved Value (`Key`); the answer arrives on **On Get User State**. App only |
| Remove User Saved Value | Forget a saved `Key`. App only |
| Grant XP | Give the local player XP by `Event Key` (1 to 64 lowercase letters, digits and `_ . -`). The world sends only the key: the rules set for this world on SideQuest decide whether it pays, how much and how often. App only |

**Utils** (`BS > Utils`, `BS > Browser`, `BS > Networking`) — helpers and content loading.

| Node | Purpose |
|------|---------|
| Load Texture from URL | Download an image into a `Texture`; carries on from `Loaded` or `Failed` |
| Load Text from URL | Download text with `GET`, or send `Body` with `POST`; carries on from `Loaded` or `Failed` |
| Load Audio from URL | Download an audio clip; carries on from `Loaded` or `Failed` |
| GameObject texture to Base64 | Read an object's texture as base64 |
| Trigger Global Event | Fire a named global event (pairs with `On Global Event`) |
| Trigger Visual Scripting Relay | Fire a **Visual Scripting Relay** component's event (`Add Component > BS > Visual Scripting Relay`), passing it a `Value` of the relay's type, so a graph can drive UnityEvents set up in the Inspector |
| Is Android | True on Quest (Android). False in the Unity editor, whatever the build target |
| Is Windows | True on Windows, the Windows editor included |
| Is VR | True when the user is in a headset, false on a flat screen. In Play mode, true only when an XR headset is active |
| Is Low End Mobile | True on a headset older than the Quest 3: Quest 2, Quest Pro, Quest 1 and any the app doesn't recognise. False on PC, on Quest 3 and 3S and newer, and in the Unity editor |
| Get Platform | Which platform the user is on, as comma-separated text that starts with `VR` or `2D` and ends with the operating system (empty in Play mode) |
| Copy Text To Clipboard | Copy a string to the user's clipboard |
| Deep Link | Launch another Quest app by its `App ID` (digits only, not a URL), optionally passing it a `Message`. Quest only: on Windows and in Play mode nothing happens |
| Send Haptic Impulse | Buzz a VR controller: `Amplitude` (0 to 1), `Duration` (seconds), `Hand` (default the right). Nothing happens without a VR controller. It isn't in a category: search for it by name |
| Menu Browser Open URL | Offer the player the website `Url` in their menu browser: the app names the site and opens it only if they choose to. The graph isn't told. In Play mode nothing opens. See [Opening a Website](../javascript-api/scene-api.md#opening-a-website) |
| Color: TryParseHtmlString | Parse an HTML color string into a Color |
| String To Float Invariant Culture | Locale-safe string → float |
| Float To String Invariant Culture | Locale-safe float → string |
| UnEscape Url | Decode URL escapes in a string |
| Audio: Get AudioListener Spectrum Data | Sample spectrum data from the listener |
| Audio: Get AudioSource Spectrum Data | Sample spectrum data from an AudioSource |
| Inject BullSchript | Run JavaScript in the space's page. With a `Return ID`, the result arrives on `On BullSchript Callback Received`. See [JavaScript and Graphs](javascript.md) |
| Send Page Message | Send the text `Message` to the space's page, as a `browser-message` event on the `Target` object (this object when empty). It runs no code and waits for nothing, so it is cheap enough for every frame. The page must know the object. See [A graph sends text to your page](javascript.md#a-graph-sends-text-to-your-page) |
| Read BullSchript from File | Load JavaScript source from a file |

**World files** (`BS > World`) — save and load text files with your published world. See [Saving Data](../javascript-api/saving-data.md#visual-scripting).

| Node | Purpose |
|------|---------|
| Persist File Set | Save `Data` as the file `Name`; the result arrives on `On Persist File Saved` |
| Persist File Get | Load the file `Name`; the contents arrive on `On Persist File Loaded` |

**Private instances** (`BS > World`) — app only. See [Private Instances](../javascript-api/private-instances.md#visual-scripting).

| Node | Purpose |
|------|---------|
| Get Room Info | Which room of the world this is. Outputs `Room Kind`, `Is Private Instance`, `Is Event Instance`, `Instance Key`, `Access`, `Event Id`, `Max Occupancy`, `Can Overflow`, `Can Create` and `Is Admin` |
| Get World Info | The world this room belongs to. Outputs `Is World`, `World Id`, `Name`, `Description`, `Image Url`, `Banner Url`, `Access Level` and `Is Owner` |
| Create Private Instance | Create a private instance of this world for the player; the answer arrives on `On Private Instance Result` |
| Join Private Instance | Ask the player to move to the private instance `Key`; the answer arrives on `On Private Instance Result` |
| Leave Private Instance | Ask the player to go back to the world's public instance; the answer arrives on `On Private Instance Result` |

**Recording** (`BS > Recording`) — app only. See [Recording](../javascript-api/recording.md#visual-scripting).

| Node | Purpose |
|------|---------|
| Start Recording | Start recording on this player's device. Outputs `Take Id` and `Error` |
| Stop Recording | Stop recording. Outputs `Error` |
| Cut To Feed | Cut a camera feed to the program. Outputs `Error` |

**Player content** (`BS > Content`, `BS > Holder`, `BS > Physics`, `Events > BS > Content`) — for inventory objects and custom avatars, where each player's device runs its own copy of the object's graphs. They work in a world's graphs too. See [Scripts at Each Level](../safety-levels/scripts.md#nodes-for-held-objects) and [Showing Everyone the Same Thing](../safety-levels/scripts.md#showing-everyone-the-same-thing). In Play mode nothing is ever held.

| Node | Purpose |
|------|---------|
| Is Owner | Whether this graph runs on its owner's copy: the device of whoever spawned the object or wears the avatar. Always true in a world's graphs and in Play mode |
| Set Synced Value | On the owner's copy, set the value `Name` to `Value` and send it to every other copy; on anyone else's copy it does nothing. Values are true/false, numbers, text up to 256 characters, Vectors, Quaternions and Colors; 32 names, each set up to 10 times a second. In a world's graph or in Play mode the value stays on this device |
| Get Synced Value | The synced value `Name` as the owner last set it: `Value`, and `Has Value` (false until it is set) |
| On Synced Value Changed | A synced value of this copy changed, on every copy, the owner's included. Filter by `Name` (leave empty for all); outputs `Changed Name` and `Value` |
| Is Held By Me | `Held By Me`, `Left Hand`, `Right Hand`: whether the player on this device holds the object, and in which hand |
| Holder Id | `Holder Id`: a token for whoever holds the object, the same on every device and naming nobody (empty when nobody holds it). Also `Is Held` |
| Holder Pose | While the local player holds it: `Has Pose`, and the world-space position and rotation of their head and each hand. Zero otherwise |
| Holder Haptics | Buzz the hand holding the object, on this device: `Amplitude` up to 0.5, `Duration` up to 0.5 s, at most 10 a second. `Played` is false when it isn't held here or it is too soon |
| Self Cast | A ray `From` one of the object's own parts (this object when empty) along `Direction` (world space; zero means the part's forward), up to `Distance` metres (10 at most). It starts inside the object and passes through the object itself, triggers and players. Outputs `Hit`, `Point`, `Normal`, `Hit Distance`. Past 4 a frame or 40 a second, `Hit` is false |
| Find Linked Objects | In an inventory object: the other objects in the room that the same player spawned with this `Link Tag` (set in the Builder). `Objects`, a list of at most 16 in a fixed order (each device lists only the ones it has loaded), and `Count`. Never another player's objects, nor this one. Finds nothing in a world's graph or in Play mode. See [Linked Objects](../building-in-unity/inventory-objects.md#linked-objects) |
| Linked Object Pose | Where a linked object (`Object`) is, in world space: `Found`, `Position`, `Rotation`. It can't be moved from here |
| Read Linked Synced Value | A synced value `Name` of a linked object (`Object`), as its owner's copy last set it: `Value` and `Has Value`. Read only |

**Large worlds** (`BS > Large World`, `Events > BS > Large World`) — see [Large Worlds](../building-in-unity/large-worlds.md#visual-scripting-nodes). The app makes the shifts: in Play mode none happens.

| Node | Purpose |
|------|---------|
| On Origin Shifted | Fires during every shift, inside the physics step. Outputs `Delta`: move your own content by it here |
| Request Origin Shift | Ask for a shift by `Delta`. Outputs `Accepted` |
| Shift Origin To Player | Shift so the local player is back within 32 m of zero. Outputs the `Delta` asked for |
| Suggest Origin Shift | The shift that would bring the player back near zero, for a `Threshold` (32 to 1024 m), or zero. Asks for nothing |
| Set Origin | Set the origin outright from `Origin` (`"x,y,z"`). Outputs `Accepted` |
| Get Origin | The `Origin`, as `"x,y,z"` |
| Local To Global | A Unity position (`Local`) as a global `"x,y,z"` (`Global`) |
| Global To Local | A global `"x,y,z"` (`Global`) as a Unity position (`Local`), and `Is Valid` |

**Matches** (`BS > Match`, `Events > BS > Match`) — app only, for matchmade games. See [Matches](../javascript-api/matches.md#visual-scripting).

| Node | Purpose |
|------|---------|
| On Match Changed | Any change to the match, and once after the world loads in a match's room. Outputs `In Match`, `Status`, `Player Count`, `Accepted Seats`, `Open Seats`, `Is Host`, `Match Key` |
| On Match Started / On Match Ended | The match started, or is over. Same outputs |
| Get Match | The match now: the outputs above, plus `Kind`, `Player Uids`, `Present Uids` and `Host Uid` |
| Start Match / Request Rematch / Leave Match | Each answers on **On Match Result** (`Op`, `Success`, `Error`); in Play mode with `app_unavailable` |

**UI** (`BS > UI`) — build UI Toolkit panels from graphs. Elements raise the `Events > BS > UI` events above.

| Node | Purpose |
|------|---------|
| Create UI Panel | Create a UI panel to hold elements |
| Destroy UI Panel | Remove a panel |
| Get UI Panel | Look up an existing panel |
| Create UI Element | Create a generic element |
| Create UI Box | Container: box |
| Create UI Foldout | Container: collapsible foldout |
| Create UI ScrollView | Container: scrollable view |
| Create UI Button | Control: button |
| Create UI Label | Control: text label |
| Create UI Toggle | Control: checkbox toggle |
| Create UI Slider | Control: slider |
| Create UI Dropdown | Control: dropdown |
| Create UI Text Field | Control: text input |
| Create UI Int Field | Control: integer input |
| Create UI Float Field | Control: float input |
| Create UI Color Picker | Control: colour picker (see [UIColorPicker](../components/ui-system.md#uicolorpicker)). The picker is drawn in the app; in Play mode it is an empty element |
| Create UI Image | Display: image |
| Create UI Progress Bar | Display: progress bar |
| Register UI Click | Subscribe an element to click events |
| Register UI Event | Subscribe an element to a named event |
| Attach UI Child | Add an element to a parent |
| Detach UI Child | Remove an element from its parent |
| Set UI Parent | Reparent an element |
| Destroy UI Element | Delete an element |
| Get UI Text / Set UI Text | Read/write an element's text |
| Get UI Value / Set UI Value | Read/write an element's value |
| Get UI Property / Set UI Property | Read/write a named property |
| Set UI Kit Property | Set any property of a [UI Kit](../components/ui-kit.md) control: type its name in **Property** |
| Add UI Class / Remove UI Class | Put a style class on an element, or take it off (see [UI Kit](../components/ui-kit.md#layout-classes-on-plain-elements)) |
| Set UI Enabled | Enable/disable an element |
| Set UI Visible | Show/hide an element |
| Get UI Style / Set UI Style | Read/write a named style |
| Get UI Size / Set UI Size | Read/write width/height |
| Get UI Position / Set UI Position | Read/write position |
| Get UI Flexbox / Set UI Flexbox | Read/write flexbox layout |
| Get UI Spacing / Set UI Spacing | Read/write margin/padding |
| Get UI Border / Set UI Border | Read/write border styling |
| Get UI Background / Set UI Background | Read/write background styling |
| Get UI Appearance / Set UI Appearance | Read/write appearance styling |
| Get UI Typography / Set UI Typography | Read/write font styling |
| Load UXML Asset | Load a UXML layout asset |
| Process UXML Tree | Instantiate a loaded UXML tree |

### Deprecated Nodes

Six older nodes are hidden from the fuzzy finder. Graphs that already use them still run, and Unity marks them **Deprecated** with what to use instead:

| Node | Use instead |
|------|-------------|
| Load glTF/glb from URL | Set the BS GLTF's `Url`. The old node does the same: it sets the URL of a BS GLTF component that's already on an object, and doesn't create one |
| BS glTF is Loaded | The BS GLTF's `IsLoaded` |
| World Browser Open URL | Set the BS Browser's `Url` |
| BS Synced Object Take Ownership | The BS Synced Object's own **Take Ownership** member node |
| BS Synced Object Is Owner | The BS Synced Object's own **Do I Own** member node |
| Trigger VisualScriptingEvent | Trigger Visual Scripting Relay |

### Nodes That Do Nothing

These are in the fuzzy finder but do nothing, in the app or in Play mode. Don't build on them.

| Node | What happens |
|------|--------------|
| On Receive Menu Browser Message | Never fires |
| Get Menu Browser URL | Always empty |
| On UI Keyboard Event | Never fires: graphs get no key events from UI elements. Your page still gets them |
| On Camera Snap | Never fires |
| Select file (GLB/JPG/PNG), On Select File | No file picker opens, and On Select File never fires. See [Legacy APIs](../reference/legacy-apis.md#unsupported-calls) |
| Base64 To CDN, On Base64 CDN Link | Nothing is uploaded, and On Base64 CDN Link never fires. See [Legacy APIs](../reference/legacy-apis.md#unsupported-calls) |
| Set User Avatar | The app doesn't act on it |

## Standard Unity Nodes

The stock Unity Visual Scripting node set is also available:

| Category | What's in it |
|----------|--------------|
| Control | If, Sequence, For/While loops, For Each, Switch, Select |
| Logic | Comparisons, And/Or/Negate |
| Math | Scalar and Vector arithmetic, Lerp, Min/Max, trigonometry |
| Time | Timer, Cooldown, Wait For Seconds, Wait Until |
| Collections | Lists and Dictionaries: create, add, remove, get item |
| Variables | Graph, Object, Scene and Application scoped variables |
| Events | Custom Event / Trigger Custom Event, lifecycle events (Start, Update) |
| Nesting | Subgraphs — reuse a graph inside another graph |

## Codebase Member Nodes

Beyond the dedicated nodes above, graphs can call approved Unity and SDK members directly. Type a class and member name in the fuzzy finder to get get/set/invoke nodes:

```
Transform: Rotate        // invoke a method
Transform: Set Position  // set a property
Debug: Log               // static call
```

BS components have member nodes too, for their properties and methods: a BS GLTF's `Url`, a BS Browser's `_RunActions`, a BS Synced Object's **Take Ownership**.

Only approved members run in the app. The fuzzy finder isn't limited to them: the node library takes in whole assemblies (Unity's and .NET's), so it offers many members the app won't run. Stick to the BS nodes and common `UnityEngine` members (Transform, GameObject, Rigidbody, Debug, ...), and let the Builder's check below tell you about the rest.

## Build Validation

The app only runs graphs whose nodes are on its allow list: the BS nodes, Unity's own Visual Scripting nodes, and the approved members. The Builder's checklist checks for this with its **Visual Scripting node support** check (see [The Build Checklist](../building-in-unity/builder.md#the-build-checklist)). It looks at:

- every script graph and state graph asset in the project, whether a scene uses it or not;
- every Script Machine and State Machine in every prefab, on any object in it;
- every Script Machine and State Machine in the scene being built, on inactive objects too;
- and inside all of them, the subgraphs, states and transitions they nest.

If any node isn't allowed, the checklist shows an error that blocks the build and can't be overridden:

```
3 Visual Scripting node type(s) aren't allowed in spaces
```

Under it, the first 15 offenders are listed by identifier, such as `UnityEngine.Application.OpenURL`. Remove or replace those nodes and build again. Graph assets you don't use count too, such as ones from imported samples: delete them. See also [Troubleshooting](../reference/troubleshooting.md#the-build-stops-quotvisual-scripting-node-types-aren39t-allowed-in-spacesquot).

The Console lists them as well each time Unity reloads scripts (when the project opens, and after code changes): `[VisualScripting] Found elements that are not allowed for Visual Scripting`, then one error per node that starts `[VisualScripting] Element not allowed` and ends with the node's identifier.

Some nodes still run in the app today but aren't on the Banter node list, and a coming app update won't run graphs that use them. The checklist shows these as a warning, which doesn't block the build or the upload:

```
2 Visual Scripting node(s) aren't on the Banter node list
```

Under it, each node is listed with the graph asset, prefab or scene object that uses it, and **Select** picks those out. The warning covers:

- member nodes (Get, Set and Invoke) that aren't approved;
- **Literal**, **Expose** and **Create Struct** nodes of a type with no approved members, such as `Literal of System.Version`;
- a type value of such a type, in a node's input (Get Component's type, say) or in a graph variable;
- a formula that reads a member, as in `[a.position]`: use a **Get Member** node instead;
- graphs nested more than 16 levels deep.

Replace them before you upload. Once the update is out, the app won't run graphs that use them in any world, including worlds uploaded before.

!> Play mode doesn't enforce the allow list, so a graph can work there and not in the app. In the app, a Script Machine that uses a node that isn't allowed doesn't run at all. Fix everything the Builder lists, the warnings included.

## Sample Graphs

Both SDK samples ship ready-made graphs — import them via `Window > Package Manager > SideQuest Creator SDK > Samples`. Unity copies them into `Assets/Samples/`.

**Basics** imports four worlds, each in its own folder with its own scene, plus a shared folder:

| Folder | Scene | What it is |
|--------|-------|------------|
| `Basics` | BasicScene | Buttons, levers, held objects and player info |
| `Gadgets` | GadgetsExample | A draw tool, a flight thruster, a gravity gun and a simple gun |
| `GravityMazeExampleGame` | RealmsOfGravity | A small game that changes the direction of gravity |
| `Networking` | Networking | One-shot messages and space state between players |
| `-SharedAssets-` | | Materials, models, shaders, textures and a library of subgraphs the worlds share |

The graphs, and the BS nodes they show:

| Graph | Folder | Shows |
|-------|--------|-------|
| PhysicButton | `Basics/ScriptGraphs` | A physical push button (On Click) |
| GrabReleaseEvent | `Basics/ScriptGraphs` | On Grab and On Release |
| HeldEvent, HeldEventOneSided | `Basics/ScriptGraphs` | Every held event, for either hand or one |
| AngularLever, SlidingLever | `Basics/ScriptGraphs` | Levers that report their angle or position, with standard nodes only |
| ArmatureAttatchment | `Basics/ScriptGraphs` | Attaching an object to an avatar's armature |
| `PlayerInfo` | `Basics/ScriptGraphs` | Get Local User Info, Get User State, On BS Trigger Enter Event Received |
| DrawGadget, DrawGadgetUI | `Gadgets/DrawTool/ScriptGraphs` | A drawing tool: held events, space state properties, Get Local User Info |
| HandThruster | `Gadgets/FlightThruster/ScriptGraphs` | A hand-held thruster: held events and Rigidbody forces |
| GravityGun | `Gadgets/GravityTilt/ScripGraphs` | On GunTrigger, and a raycast that changes the direction of gravity |
| SimpleGun, Projectile, Pooling | `Gadgets/SimpleGun/ScriptGraphs` | A gun: On GunTrigger, Send a One Shot Message and On One Shot, and an object pool for its projectiles |
| GravitySystem, MovingPlatform, PlatformButton, SetGravityTrigger, SetPlatformState | `GravityMazeExampleGame/ScriptGraphs` | The gravity maze game: On Click and standard nodes |
| OneShotSender, OneShotReciver | `Networking/ScriptGraphs` | Send a One Shot Message and On One Shot |
| SetSpaceStatePropertie, ReceiveSpaceStatePropertie | `Networking/ScriptGraphs` | Set Space State Property and On Space State Properties Changed |

The subgraph library in `-SharedAssets-/Subgraphs`, for your own graphs:

| Folder | Subgraphs |
|--------|-----------|
| `common` | DirectionalTrigger, HDRcolor, Remap, SimpleSpaceStateBoole (a shared on/off value in space state), SmoothFloat, Timestep, isColliderLocalPlayer |
| `SavedVariables` | GetSavedVariable, SetSavedVariable, RemoveSavedVariable: values kept in the page's `localStorage` through Inject BullSchript, so on that one device |
| `SpaceSettings` | SpaceSettings, plus one subgraph per setting (allow guests, portals, spider-man, teleport, clipping plane, nametags, radar, max occupancy, refresh rate), each applied through JavaScript; see [Scene Settings](../javascript-api/scene-settings.md) |
| `Tweening` | TweenColor, TweenFloat, TweenQuaternion, TweenVector2, TweenVector3 |

**FlexaWorld** (scene `FlexaWorld.unity`; graphs in `Assets/Prefabs/ScriptGraphs/`):

| Graph | Purpose |
|-------|---------|
| Gun | A grabbable, firing gun (On GunTrigger) |
| Kart | A drivable kart: held events, with a Set Angular X Drive subgraph |
| SpaceSettings/* | The same space-settings subgraphs as the Basics sample's |

## Controlling Graphs from JavaScript

Graphs and your page can start each other and pass values both ways: see [JavaScript and Graphs](javascript.md). It also covers the `BS.ScriptGraph` component, which lists and adds an object's Script Machines, and [Advanced: ScriptGraphBridge](script-graph-bridge.md) edits graphs from JavaScript.
