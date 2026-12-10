# Glossary

The words these docs use, in one place. Each entry links to the page that covers it in full.

## A

**Allow list**: the nodes and Unity members the app will run in a Visual Scripting graph. A graph that uses anything else doesn't run in the app at all, though it may work in Play mode. The Builder's checklist lists every node that isn't allowed. See [Build Validation](../visual-scripting/overview.md#build-validation).

**App only**: something that works in the app but does nothing in [Play mode](#p), such as toasts, haptics and recording. The node tables and API pages say so where it applies. See [What works in Play mode](../getting-started/testing-in-play-mode.md#what-works-in-play-mode).

**`asset_browser_world`**: the texture name of your world's own page. Type it into a BS Material's **Texture** field and that surface shows the page live. See [The Space Browser](../browser/space-browser.md#show-it-in-the-world).

**Attached object**: an object put on a player, such as a hat on the head, or a player put on an object, such as a rider on a seat, with the **BS Attached Object** component. See [AttachedObject](../components/vr-interaction.md#attachedobject).

## B

**Balanced**: the middle [safety level](#s). See [Safety Levels](../safety-levels/overview.md).

**`.bee` file**: an [encrypted bundle](../building-in-unity/encrypted-bundles.md): one prefab for both Windows and Quest in one encrypted file.

**BS**: the SDK's prefix. In Unity its components are called BS *something* (BS Rigidbody, BS Browser, BS Synced Object). In JavaScript the whole API sits under `window.BS`: `BS.Scene`, `BS.GameObject`, `BS.Vector3`.

**BS Browser**: a web page on a panel in your world that players can click, scroll and type into. See [The BS Browser](../browser/bs-browser.md).

**BS nodes**: the Visual Scripting nodes the SDK adds to Unity's own, under `BS` and `Events > BS` in the fuzzy finder. See [Visual Scripting](../visual-scripting/overview.md).

**BS Object Id**: a component that gives a scene object a stable id. Your page needs it to find the object with `scene.Find`, and every player's copy of a synced object needs the same one. See [BSObjectId](../multiplayer/overview.md#bsobjectid).

**Builder**: the window that builds and publishes your world, and builds inventory objects, avatars and snippets (`Creator SDK > Builder`). See [The Builder Window](../building-in-unity/builder.md).

**Build checklist**: the Builder's checks on your project and scene. Errors stop the build. See [The Build Checklist](../building-in-unity/builder.md#the-build-checklist).

**BullSchript**: what the Visual Scripting nodes call JavaScript. **Inject BullSchript** runs code in your world's page, and **On BullSchript Callback Received** gets an answer back. See [JavaScript and Graphs](../visual-scripting/javascript.md).

## C

**Component**: a piece of behaviour on a GameObject: a shape, a material, a collider, a sound. You add BS components in the Inspector or from JavaScript. See [Components](../components/overview.md).

**Control port**: the arrow-shaped connections on a node. A wire between them carries the flow: "now do this". See [How a graph runs](../visual-scripting/getting-started.md#how-a-graph-runs).

**Coroutine**: a setting on an event node. With **Coroutine** ticked, the flow it starts can wait, for example with **Wait For Seconds**. See [Waiting and timers](../visual-scripting/triggers.md#waiting-and-timers).

**Creator SDK**: this package, `com.sidequest.creator-sdk`: the components, nodes, Builder and JavaScript API you build worlds with. See [Installation](../getting-started/installation.md).

**Custom avatar**: a humanoid model you build in Unity and wear in the app, from level 50. See [Custom Avatars](../building-in-unity/custom-avatars.md).

**Custom event**: Unity's own way for one graph to start another: **Trigger Custom Event** fires a named event on an object, and a **Custom Event** node with that name on that object starts its flow. See [Events between graphs](../visual-scripting/triggers.md#events-between-graphs).

## D

**Developer tools**: Chromium's DevTools for your world's page, where `console.log` lines and errors appear. See [Page logs and developer tools](../getting-started/testing-in-play-mode.md#page-logs-and-developer-tools).

## E

**Easy Prefabs**: ready-made objects under `GameObject > BS`: seats, mirrors, portals, grabbable things and more. See [Easy Prefabs](../building-in-unity/easy-prefabs.md).

**Embed**: a graph stored on its Script Machine, for one object only. The alternative is a [graph asset](#g).

**Event node**: a node that starts a flow when something happens: **On Start**, **On Click**, **On Grab**, **On One Shot**. Every graph starts from one. See [Triggering Things](../visual-scripting/triggers.md).

## F

**Flow**: one run through a graph, from an event node along the control wires. It ends when it reaches a node with nothing wired after it.

**Full Trust**: the most open [safety level](#s). See [Safety Levels](../safety-levels/overview.md).

**Fuzzy finder**: Unity's searchable list of nodes. It opens when you right-click an empty spot in a graph, or drag a wire from a port and let go. Search by the node's own name, not its category.

## G

**GameObject**: an object in the scene. On its own it is an empty container with a position; its components make it something. See [GameObject API](../javascript-api/gameobject-api.md).

**Global event**: a named event any graph in the world can hear. **Trigger Global Event** sends it and **On Global Event** receives it, with no object to aim at. See [Events between graphs](../visual-scripting/triggers.md#events-between-graphs).

**Grabbable layer**: layer 20. Colliders on it can be picked up. See [Layers](../building-in-unity/layers.md#the-layer-list).

**Graph**: a Visual Scripting script graph: nodes wired together, run by a Script Machine. A **graph asset** is a graph saved as a file in your project, so several objects can use it. See [Visual Scripting](../visual-scripting/overview.md).

## H

**Held events**: the events of a grabbed object: its trigger, buttons and thumbstick while a player holds it. They need a **BS Held Events** component. See [HeldEvents](../components/vr-interaction.md#heldevents).

## I

**Instance**: one room of a world. A world has one **public instance** (with **overflows** when it is full) and can have **private instances**. Instances share no players, voice, one-shots or space state, but the public instance and its overflows share [world state](#w). See [Rooms and instances](../multiplayer/overview.md#rooms-and-instances).

**Inventory object**: a prefab a player keeps in their account and brings into worlds. See [Inventory Objects](../building-in-unity/inventory-objects.md).

## L

**Large world**: a world big enough that positions far from (0, 0, 0) lose precision. The SDK can move the world's origin to follow players. See [Large Worlds](../building-in-unity/large-worlds.md).

**Layer**: Unity's layer on a GameObject. Here it also decides what players can click, grab, stand on and teleport to. See [Layers](../building-in-unity/layers.md).

**Local multiplayer**: testing your world with up to four players on one computer, before you publish. See [Testing Multiplayer Locally](../multiplayer/local-testing.md).

**Local player**: you, the player on this device. Each player runs their own copy of your world, so "the local player" is a different person on each device. Nodes such as **Teleport To Location** act on the local player only.

## M

**Matchmade game**: a world set up on altvr.app to be played in matches, each with a room of its own. See [Matches](../javascript-api/matches.md).

**MCP**: the Model Context Protocol server built into the app, which lets an AI agent play and test your world. See [AI Agents (MCP)](ai-agents-mcp.md).

**Member node**: a node that reads, writes or calls a member of a Unity or SDK type, such as **Transform: Rotate** or **Light: Set Enabled**. Only approved members run in the app. See [Codebase Member Nodes](../visual-scripting/overview.md#codebase-member-nodes).

## N

**Node**: one box in a graph. It has ports on its left (inputs) and right (outputs). Unity's own code calls nodes *units*.

## O

**One-shot**: a short message to everyone else in the room right now. It isn't kept, and it never comes back to the player who sent it. See [One-shots](../multiplayer/overview.md#one-shots).

**Owner** (of a synced object): the player whose copy of the object is simulated; everyone else's copy follows it. See [Who owns it](../multiplayer/overview.md#who-owns-it).

## P

**Page**: your world's web page, `Assets/WebRoot/index.html`. It runs your JavaScript in the space browser, and is uploaded with your world. Also called the world's page or the space's page.

**Play mode**: pressing **Play** in Unity. Your world runs in the Editor with you as the only player, unless you turn on local multiplayer. A few features are [app only](#a). See [Testing in Play Mode](../getting-started/testing-in-play-mode.md).

**Port**: a connection point on a node. **Control ports** (arrows) carry the flow; **value ports** (dots) carry data such as a number, some text or an object. A wire joins an output port to an input port of the same kind.

**Private instance**: a separate room of your world for a small group. See [Private Instances](../javascript-api/private-instances.md).

**Protected**: space state that only the world's owner, its group's Owners and Moderators, and SideQuest admins can write. Everyone can read it. **Public** space state can be written by anyone in the room. See [Space state](../multiplayer/overview.md#space-state).

## R

**Return ID**: the label that pairs a request with its answer. **Inject BullSchript** sends its result back to the **On BullSchript Callback Received** node with the same Return ID, and so does `scene.SendToVisualScripting` from your page. See [JavaScript and Graphs](../visual-scripting/javascript.md).

**Role token**: a signed statement of a player's role in your world (owner, moderator, staff or visitor) that your own server can check. See [World Roles](../javascript-api/world-roles.md).

**Room**: where the players in one instance of a space meet: they see and hear each other, and share one-shots, space state and synced objects. See [Multiplayer](../multiplayer/overview.md).

## S

**Safe**: the strictest [safety level](#s) that still shows other players' avatars and objects: only the app's built-in shaders run. See [Shaders for Safe](../safety-levels/shaders.md).

**Safety level**: each player's choice of how much of *other* players' avatars and inventory objects runs on their device: **Safe**, **Balanced**, **Full Trust** or **Off**. Your own world's content isn't affected. See [Safety Levels](../safety-levels/overview.md).

**Scene**: the Unity scene you build, and in JavaScript the `BS.Scene` object (`BS.Scene.GetInstance()`) that reaches into it. See [Scene API](../javascript-api/scene-api.md).

**Script Machine**: the component that runs a graph on a GameObject (`Add Component > Visual Scripting > Script Machine`). An object can have several.

**Seat**: a point a player clicks to sit on. See [Seats](../building-in-unity/seats.md).

**Send Page Message**: a node that sends text from a graph to your world's page, as a `browser-message` event on an object. See [A graph sends text to your page](../visual-scripting/javascript.md#a-graph-sends-text-to-your-page).

**Setup panel**: `Creator SDK > Setup`: the checklist that gets a Unity project ready for the SDK, including generating the Visual Scripting nodes. See [First Run: the Setup Panel](../getting-started/installation.md#first-run-the-setup-panel).

**Snippet**: a ready-made feature, such as a video player or a leaderboard, that you drop into a world. See [Snippets](../building-in-unity/snippets.md).

**Space**: a place players visit, reached by its web address. Every world you publish is a space at its own address. See [Every space is a website](../browser/overview.md#every-space-is-a-website).

**Space browser**: the hidden browser that loads your world's page and runs its JavaScript. See [The Space Browser](../browser/space-browser.md).

**Space state**: named values that belong to the space, in one instance. Every player in the room has a copy, every change reaches all of them (the writer included), and the values are kept for 24 hours after the last change. See [Space state](../multiplayer/overview.md#space-state).

**Subgraph**: a graph used as a single node inside another graph, to reuse a piece of logic.

**Synced object**: an object whose position and rotation are shared by its owner with everyone else, with a **BS Synced Object** component. See [Synced objects](../multiplayer/overview.md#synced-objects).

## T

**Toast**: a short notification shown to the local player. **Add Toast Message** in a graph, `scene.ShowToast` in JavaScript. App only.

**Trigger**: three different things share the word.
- A **trigger collider** has **Is Trigger** ticked: things pass through it, and **On Trigger Enter** fires when they do. See [Trigger zones](../visual-scripting/triggers.md#trigger-zones).
- The **trigger** on a VR controller is the index-finger button. **On Trigger** and **On GunTrigger** report it while a player holds an object.
- Nodes named **Trigger** *something*, such as **Trigger Global Event**, *send* an event.

## U

**UI layer**: layer 5. Clicks and pointers reach colliders on the UI and Menu layers only, so anything players click goes on it. See [Layers](../building-in-unity/layers.md#the-layer-list).

**UI Panel**: a flat surface in the world that your script fills with buttons, labels and sliders. See [UI System](../components/ui-system.md) and [UI Kit](../components/ui-kit.md).

**User**: a player in the space. Pages see them as `scene.users` and `scene.localUser`; graphs get a **BSUser** from nodes like **On User Joined**. `uid` is the same on every visit; `id` is for this visit only. See [Players](../multiplayer/overview.md#players).

**User state**: named values for each player. A player writes only their own; everyone reads everyone's; they are removed 30 seconds after the player leaves. See [User state](../multiplayer/overview.md#user-state).

## V

**Value port**: see [Port](#p).

**Variables**: named values a graph keeps. **Graph** variables belong to one graph, **Object** variables to a GameObject (every graph on it can read them), **Scene** variables to the scene. Unity's Blackboard panel lists them.

**Visual Scripting**: Unity's node-graph scripting. The SDK adds its own nodes and runs your graphs in the app. See [Visual Scripting](../visual-scripting/overview.md).

**Visual Scripting Relay**: a component that lets a graph fire UnityEvents you set up in the Inspector, with **Trigger Visual Scripting Relay**.

## W

**WebRoot**: the `Assets/WebRoot` folder. It holds your world's page, `index.html`, and the Builder uploads it with your world: the files directly in the folder, of the kinds a world can serve, not subfolders. See [What gets uploaded](../building-in-unity/publishing.md#what-gets-uploaded).

**World**: what you build with the SDK: a Unity scene and its page, published by the Builder to an address of its own. See [Publishing Your World](../building-in-unity/publishing.md).

**World Option**: a button on players' radial menu that belongs to your world, from a **BS World Option** component. See [WorldOption](../components/special.md#worldoption).

**World settings**: what players can do in your world and how they move, set on altvr.app. See [World Settings](../settings/overview.md).

**World state**: named JSON values shared by a world's public instance and all its overflows, where [space state](#s) belongs to one instance. App only. See [World State](../javascript-api/user-multiplayer.md#world-state).
