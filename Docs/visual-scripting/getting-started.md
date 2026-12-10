# Getting Started with Graphs

Visual Scripting lets you make a world interactive without writing code: you wire nodes together in a graph, and the graph runs on an object in your scene. This page explains how a graph runs, then builds two small ones. [Triggering Things](triggers.md) goes on from here, with a picture of a graph for each way to start one.

## Before you start

- Install the SDK and finish the Setup panel (`Creator SDK > Setup`). Its **Visual Scripting nodes** item puts the SDK's nodes into Unity's node list; see [Installation](../getting-started/installation.md#first-run-the-setup-panel).
- Open the scene of your world.

## How a graph runs

A graph is a set of nodes joined by wires. It runs on a GameObject, from a **Script Machine** component on that object. In a graph, **This** means that object.

![On Start wired to Debug: Log, whose Message says "Hello from my first graph!"](../images/visual-scripting/vs-hello-start.png)

Read a graph from left to right:

- **Event nodes** start the graph. The green bar along the top marks them. **On Start** runs once when the object starts; **On Click** runs each time a player clicks the object. Nothing in a graph runs until an event node fires.
- **Control wires** join the arrow-shaped ports, and carry the order of things: "when this has happened, do that". The run that follows them from an event node is called a **flow**. It ends at a node with nothing wired after it.
- **Value wires** join the round ports, and carry data: a number, some text, an object. A node reads its inputs when the flow reaches it.
- An input with no wire uses the value typed into its box, like the message above.

The picture above prints `Hello from my first graph!` to the Console once, when the object starts.

A Script Machine keeps its graph in one of two places:

| Source | Where the graph lives | Use it for |
|---|---|---|
| Embed | On the Script Machine itself | Behaviour for this one object. It can point at other objects in the scene. |
| Graph | In a graph asset, a file in your project | Behaviour you reuse on several objects or in other scenes. A graph asset can't hold references to scene objects; use **This**, or an Object variable (below). |

An object can have several Script Machines, each running its own graph.

## Your first graph: say hello

1. Create an empty object: `GameObject > Create Empty`, and name it **Hello**.
2. With it selected, click `Add Component > Visual Scripting > Script Machine`.
3. Set **Source** to **Embed**, then click **Edit Graph**. The Script Graph window opens with two event nodes already in it: **On Start** and **On Update**.
4. Drag a wire out of **On Start**'s arrow and let go on an empty spot. The fuzzy finder opens: type `Debug Log` and choose **Debug: Log (Message)**.
5. The node's **Message** box starts as a dropdown showing **(Null)**: set it to **String**, then type `Hello from my first graph!` into it.
6. Press **Play**. The Console shows the message.

You can leave **On Update** where it is: an event node with nothing wired to it does nothing.

## Make it clickable: rotate on click

A cube that turns a little each time a player clicks it.

![On Click wired to Transform: Rotate with a Y Angle of 15](../images/visual-scripting/vs-click-rotate.png)

1. Create a cube: `GameObject > 3D Object > Cube`. It comes with a Box Collider, and clicks need a collider.
2. In the Inspector, set the cube's **Layer** to **UI**. Clicks reach only the UI and Menu layers, in the headset and in Play mode (see [Layers](../building-in-unity/layers.md)).
3. Add a **Script Machine**, set **Source** to **Embed**, then click **Edit Graph**.
4. Right-click an empty spot and search for `On Click`. That's the SDK's node (it's under `Events > BS > PlayerEvents` if you browse). Leave its object input on **This**.
5. Drag a wire out of **On Click**'s arrow, search for `Transform Rotate` and pick **Transform: Rotate (X Angle, Y Angle, Z Angle)**.
6. Set **Y Angle** to `15`. The Rotate node's own input reads **This**, so it turns the cube.
7. Press **Play** and left-click the cube: it turns 15° per click. See [Clicking, grabbing and typing](../getting-started/testing-in-play-mode.md#clicking-grabbing-and-typing) for the Play mode controls.

## The graph window

- **Adding nodes:** right-click an empty spot, or drag a wire out of a port and let go, to open the **fuzzy finder**. Search by the node's own name, such as `On Click`; the search doesn't look at category names. Dragging from a port lists only nodes that fit that port.
- **The SDK's nodes** are under `BS` and `Events > BS`. If they aren't there, press **Run** on **Configure Visual Scripting** in the Setup panel's Tools (`Creator SDK > Setup`).
- **Inputs that take any object,** such as Debug: Log's **Message** or Equal's **A** and **B**, show a type dropdown, **(Null)** at first. Choose **String**, **Integer** or another type to type a value in.
- **Member nodes** such as **Transform: Rotate** or **Light: Set Enabled** read, write or call something on a Unity object. Their input with the object's icon says which object; **This** means the graph's own object. Only some of them run in the app: see [Codebase Member Nodes](overview.md#codebase-member-nodes).
- **Panels:** the toolbar's buttons show and hide the **Graph Inspector**, which describes the selected node, and the **Blackboard**, which holds variables.
- **Finding your way:** scroll, or drag with the middle mouse button, to move around; hold Ctrl (Cmd on a Mac) and scroll to zoom. **Overview** in the toolbar fits the whole graph in the window.
- **Dim** in the toolbar greys out nodes that no event seems to reach. It's only a hint: after many of the SDK's nodes it greys out the next node even though it runs. Turn Dim off if that's confusing.

## Variables

Variables keep values between flows: a score, whether a door is open, an object to act on. Create them in the Blackboard, and read and write them with **Get Variable** and **Set Variable** nodes (dragging a variable from the Blackboard into the graph makes one).

| Kind | Belongs to | Use it for |
|---|---|---|
| Graph | One graph on one object | Values only this graph uses |
| Object | A GameObject (shown on its **Variables** component) | Values every graph on that object shares, and scene objects a graph asset needs: drag the object into the variable's field in the Inspector |
| Scene | The scene | Values every graph in the scene shares |

Variables belong to each player's copy of the world: one player's score isn't another's. To share a value with everyone, use [space state](triggers.md#multiplayer-messages-and-shared-values).

## Testing your graph

- **Play mode** runs your graphs, page and scene in the Editor, with you as the player. Click with the left mouse button; [Testing in Play Mode](../getting-started/testing-in-play-mode.md) lists the other keys. A few nodes are marked **app only** in the [node reference](overview.md): they do nothing in Play mode.
- **Debug: Log** prints to the Console in Play mode, and to the app's log in the app.
- **Watch it run:** with the graph window open during Play mode, the wires light up as flows go through them.
- **Before you publish,** the Builder's checklist checks every graph for nodes the app doesn't run. The app skips a graph that uses one, even though it works in Play mode. See [Build Validation](overview.md#build-validation).

## When nothing happens

| What you see | Why | Fix |
|---|---|---|
| Clicking does nothing | The object has no collider, or isn't on the UI layer | Add a collider and set the Layer to UI |
| The event node never runs | Its arrow isn't wired to anything, or the Script Machine is on another object | Wire it, and check which object the graph is on |
| `Port 'enter' on '...' can only be triggered in a coroutine.` in the Console | A **Wait** node in a flow that can't wait | Tick **Coroutine** on the event node that starts the flow; see [Waiting and timers](triggers.md#waiting-and-timers) |
| An SDK node isn't in the fuzzy finder | The node list wasn't generated, or is older than your SDK | Press **Run** on **Configure Visual Scripting** in the Setup panel's Tools |
| It works in Play mode but not in the app | A node isn't on the app's allow list | Fix what the Builder's checklist lists; see [Build Validation](overview.md#build-validation) |
| It works in the app but not in Play mode | The node is marked **app only** in the [node reference](overview.md) | Test that part in the app |

## Next

- [Triggering Things](triggers.md): every way to start a graph, with a picture of each.
- [JavaScript and Graphs](javascript.md): a world can use both, and they can call each other.
- [Node Reference](overview.md): every node the SDK adds.
