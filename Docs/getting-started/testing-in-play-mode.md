# Testing in Play Mode

Press **Play** and your world runs in the Editor: your page loads, its scripts run against the open scene, and you walk around it as a player. You don't need to build, upload or sign in first.

## What happens when you press Play

- **The open scene is the world.** Play mode runs the scene you have open, not a built bundle, so there's nothing to build first.
- **Your page loads from your project.** The SDK serves `Assets/WebRoot` from your machine at `http://localhost:42068/`, and the space browser opens it a couple of seconds after Play starts. Every file in the folder is served, folders included. Publishing uploads the files directly in `Assets/WebRoot`, and only some kinds: see [What gets uploaded](../building-in-unity/publishing.md#what-gets-uploaded).
- **Nothing needs adding to the scene.** If the scene has no BSStarterUpper (the object that runs the page and links it to Unity), Play adds one and the Console says `BSStarterUpper not found, adding one.` Builds leave it out. If `Assets/WebRoot/index.html` doesn't exist yet, Play creates a starter page.
- **You play as the app's player.** The SDK brings in the same FlexaBody player the app uses, with the settings a new player starts with, wearing the ghost robot avatar. It has gravity and a body: it walks, jumps, crouches and bumps into things, and its hands are physics hands. When the page has loaded, it moves to your [spawn point](../building-in-unity/easy-prefabs.md#spawn-point-and-spawn-range-bsspawn), or to the world origin if you have none. A scene that already has its own FlexaBody player keeps it, and the SDK doesn't add one.
- **Desktop or headset.** With no headset you play in 2D with the keyboard and mouse (or a gamepad). If a headset is running through OpenXR when you press Play, you play in VR with its controllers or hands, as in the app, except that pointing at pages, panels and clickable objects doesn't work in a headset in Play mode yet: test those with the mouse.

Changes to `index.html` show the next time you press Play. Your page's address in Play mode is `http://localhost:42068/`, not your world's address, so code that builds URLs from `location` should allow for both.

## Moving around

These are the app's desktop controls:

| Input | What it does |
|---|---|
| W, A, S, D | Walk. |
| Shift | Run, where the space has **Enable Run** on. |
| Right mouse button (hold) | Look around with the mouse. The cursor hides while you hold it and comes back where it was. |
| Space | Jump. |
| C, X | Crouch down, stand back up. |
| Tab | Teleport, where the space allows it. |

## Clicking, grabbing and typing

| Input | What it does |
|---|---|
| Left click on a web page or UI panel (BS Browsers, BS UI panels, Unity canvases) | It gets the click, hover and scroll, as on a desktop. |
| Left click on a collider on the **UI** (5) or **Menu** (22) layer | It's clicked: the page's `click` event and Visual Scripting's **On Click** fire. While the cursor is on it, the page's `pointer-enter`, `pointer-move` and `pointer-exit` events and **On BS Pointer Enter / Move / Exit** fire too, for the right hand. |
| Left click while holding something | Uses it (the hand's trigger). In Play mode only for your right hand; in the app for whichever hand holds it. |
| E | Picks up what the cursor is on with your right hand, or puts down what it holds. Only objects with a collider on the **Grabbable** (20) or **UserLayer8** (12) layer can be picked up; far-away ones are pulled to you, where the space has **Enable Force Grab** on. A click alone doesn't pick anything up. |
| G, H | Grab with the left or right hand; press again to let go. |
| R, T | Raise the left or right hand, or lower it again. |

Colliders on other layers can't be clicked, as in the app (see [Layers](../building-in-unity/layers.md)). The page's `grab` and `drop` events fire for the hand that grabbed.

While you hold an object, these keys are the controller's buttons, for the object's [Held Events](../components/vr-interaction.md#heldevents). Space still jumps and Tab still teleports while you hold something.

| Key | Controller input |
|---|---|
| 3 (or left click) | Right trigger |
| Space | Right primary button |
| Tab | Right secondary button |
| 1 | Left trigger |
| Q | Left primary button |
| Z | Left secondary button |

**Typing:** once a text field in a web page has focus, type on your keyboard. The keys you type also reach the player, so W, A, S and D walk you while you type and E picks things up. The app holds those keys back while you type; Play mode doesn't yet.

**Seats:** click a seat to sit on it. Jumping (Space) or walking (W, A, S, D) stands you up, unless the seat turns that off. See [Seats](../building-in-unity/seats.md).

**Triggers, teleporters and portals:** the player carries all five player tags (`BSLocalCharacter` on the body, and the hand, head and feet tags: see [Tags](../building-in-unity/tags.md)), so spawn points, teleporters, trigger volumes and portals notice it. A portal doesn't take you anywhere in Play mode: the Console says where it would go.

## Scene cameras and audio

The player brings its own camera and Audio Listener. When Play starts, and whenever a scene loads, the SDK switches off every other enabled camera tagged **MainCamera** (the Console says `[Player] Disabled scene camera '…'`) and every other Audio Listener. Cameras with other tags keep running.

In the app the player brings their camera and listener too, so remove your scene's: the Builder's checklist warns about scene cameras that draw to the screen and about Audio Listeners, with a button to fix each.

## Page logs and developer tools

- **The Unity Console** shows your page's `console.log` lines, starting `[Ora JS]`. Lines from BS Browser pages appear there too.
- **Page developer tools:** while the world is playing, open **Creator SDK > Setup** and press **Open** on **Page developer tools** (under **Tools**). You get Chrome's developer tools for your world's page: its console, with any script errors, its network requests and its elements. The button only works in Play mode; if the Console says `The page hasn't started yet`, wait for the world to load and try again. These tools are for your world's page, not for BS Browsers.

## What works in Play mode

Play mode runs your page, scene and graphs for real, but some things only the app does:

| | In Play mode | In the app |
|---|---|---|
| Your page's scripts, snippets and Visual Scripting graphs | Yes | Yes |
| Walking, jumping, crouching, teleporting, grabbing, held-object buttons | Yes, with the keys above or a headset's controllers | Yes |
| Clicking (UI and Menu layers), pages and panels | With the mouse; not yet with a headset's laser | Yes |
| BS Browsers, UI panels, mirrors, physics | Yes | Yes |
| Spawn points, teleporters, seats, trigger volumes, attachments | Yes | Yes |
| `TeleportTo`, `AddPlayerForce`, `ReleaseGrab`, and the `SetCan…` and `SetBlock…` switches | Yes | Yes |
| Portals | The Console says where it would go | Takes the player there |
| [Scene settings](../javascript-api/scene-settings.md) | Enable Teleport, Teleport Max Range, Enable Force Grab, Enable Run, the safety net and its height, Enable Distance Limit and the clipping planes. Not the `Physics…` settings | Yes |
| The grapple (Enable Spider Man) | Off, as for a new player in the app | Once the player switches it on |
| [Controller events](../javascript-api/scene-settings.md#controller-input-events) (`button-pressed`, `button-released`, `controller-axis-update`, `trigger-axis-update`) | As in the app (see [Which device sends what](../javascript-api/scene-settings.md#which-device-sends-what)): on the keyboard, G and H send `GRAB_ACTION` and 1 and 3 `TRIGGER_ACTION`, and while you hold something `GRIP` and `TRIGGER` as well; a gamepad or a headset sends the rest | Yes |
| [Keyboard events](../javascript-api/scene-events.md#keyboard-events) (`key-press`, `key-release`, `IsKeyDown`) | Yes, including the keys that move the player | Yes, on desktop |
| `pose-update` | Only with local multiplayer on | Yes |
| Space state | Yes, in memory until Play stops; a room's limits aren't applied | Yes: see [Multiplayer](../multiplayer/overview.md) |
| Other players, user state, one-shots | Only with local multiplayer on: see [Playing without local multiplayer](../multiplayer/local-testing.md#playing-without-local-multiplayer) | Yes: see [Multiplayer](../multiplayer/overview.md) |
| Haptics, toasts | No effect | Yes |
| [Script Graph Bridge](../visual-scripting/script-graph-bridge.md) | No | Yes |
| Player tags | All five | All five |

A few details of the app's player aren't in Play mode yet: a press that turns into a drag still counts as a click, a seat's personal poses aren't used, and a Ride Zone doesn't move you.

## If nothing responds

- **The mouse and keys do nothing:** the project's **Active Input Handling** has to be **Both**. The Setup panel's item sets it; Unity restarts to apply it.
- **Clicks do nothing:** the object needs a collider on the UI or Menu layer, and nothing else in front of it.
- **There's no player:** the Console says why. A scene with its own FlexaBody player keeps that one instead.

More in [Troubleshooting](../reference/troubleshooting.md).
