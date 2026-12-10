# JavaScript and Graphs

A world can use graphs and JavaScript together. Your world's page, `Assets/WebRoot/index.html`, runs your JavaScript (see [The Space Browser](../browser/space-browser.md)), and the graphs run in the scene. Each side has its strengths: graphs are quick to wire up in the Editor, and JavaScript can fetch from the web, keep complex data and build objects at runtime. This page shows how each side starts the other, and how to pass values between them.

| From | To | Use | Section |
|---|---|---|---|
| Page | Graph | `scene.SendToVisualScripting(id, data)` and **On BullSchript Callback Received** | [Your page starts a graph](#your-page-starts-a-graph) |
| Graph | Page | **Inject BullSchript**, calling a function of your page | [A graph calls your page](#a-graph-calls-your-page) |
| Graph | Page, and back | **Inject BullSchript** with a **Return ID** | [A graph asks your page a question](#a-graph-asks-your-page-a-question) |
| Graph | Page | **Send Page Message** and the object's `browser-message` event | [A graph sends text to your page](#a-graph-sends-text-to-your-page) |
| Either | Both, on every player's device | Space state | [Shared values](#shared-values) |

All of these stay on one player's device, except space state: the page and the graphs on a device talk to each other, not to other players. They all work in Play mode, with one difference: there the page loads a moment after the scene starts, so a graph's **On Start** can run before your page's functions exist. Start calls into the page from a click or another later event, or from a message the page sends once it's ready.

## Your page starts a graph

`scene.SendToVisualScripting(id, data)` fires every **On BullSchript Callback Received** node whose **Return ID** is `id`, in any graph. The node is under `Events > BS > Browser`, and the graph shows it as **On BS Callback**.

![On BS Callback with Return ID lights; its Data equals true sets Light: Set Enabled](../images/visual-scripting/vs-js-to-graph.png)

This graph turns the light on when the page sends `true` with the ID `lights`, and off for anything else. The page decides, here from a status file on a web server:

```js
scene.On("unity-loaded", async () => {
    const response = await fetch("https://example.com/venue-status.json");
    const status = await response.json();
    scene.SendToVisualScripting("lights", status.open === true); // the graph's Data is "true" or "false"
});
```

- **Data is JSON text.** The page sends `JSON.stringify(data)`, so the graph gets `true`, `42` or `{"a":1}`, and a string arrives with its quotes: `"on"`, not `on`. Send booleans and numbers where you can, compare with the quotes, or take them off with **String: Replace** as in [A graph asks your page a question](#a-graph-asks-your-page-a-question).
- **Send it once the scene has loaded.** Graphs are listening by `unity-loaded`; a message sent before the world's graphs have started reaches nothing.

## A graph calls your page

**Inject BullSchript** (`BS > Browser`, shown as **Inject BS**) runs the JavaScript in its **BullSchript** input in your page. Keep the code in your page, and have the graph call it.

![On Click wired to Inject BS, whose BullSchript is lampClicked()](../images/visual-scripting/vs-graph-to-js.png)

In your page:

```js
window.lampClicked = () => {
    console.log("The lamp was clicked");
    // Anything your page can do: tell your server, change other objects, start a video.
};
```

- **Put the function on `window`.** The code runs in the page's global scope, which can't see functions declared inside a module or another function.
- With no **Return ID**, the graph doesn't wait and isn't told what happened, even if the function doesn't exist or throws. To see what went wrong, give it a Return ID (below), or open the page's [developer tools](../browser/space-browser.md#debugging).
- Each Inject BullSchript runs its code afresh, which is slower than a message. For something that happens every frame, use [Send Page Message](#a-graph-sends-text-to-your-page).

## A graph asks your page a question

Give **Inject BullSchript** a **Return ID**, and the value its code ends with comes back to the **On BS Callback** nodes with that Return ID.

![On Click to Inject BS calling getGreeting() with Return ID greeting; On BS Callback greeting goes through String: Replace into Add Toast Message](../images/visual-scripting/vs-graph-asks-js.png)

In your page:

```js
window.getGreeting = () => "Welcome! Today is " + new Date().toLocaleDateString();
```

When the player clicks the object, the graph calls `getGreeting()`, and the answer shows as a toast. The answer comes back as JSON text, `"Welcome! Today is …"` with quotes, so **String: Replace** replaces `"` with nothing before the toast shows it. Leave its **New Value** empty.

- Toasts show only in the app. To see the answer in Play mode, wire **Data** into a **Debug: Log** as well.
- The answer arrives later, in a new flow: the flow that ran Inject BullSchript has carried on without it. Put what uses the answer after **On BS Callback**.
- Return a plain value: text, a number, true or false, or an object. `undefined` comes back as empty text. If the code throws, **Data** is `error: ` and the reason.
- For an answer that takes time, such as a `fetch`, don't return a Promise: start the work, and have it call `scene.SendToVisualScripting` with the same ID when it's done.

```js
window.loadScores = () => {
    fetch("https://example.com/scores.json")
        .then(r => r.json())
        .then(scores => scene.SendToVisualScripting("scores", scores.best));
};
```

The graph runs `loadScores()` with no Return ID, and its **On BS Callback** for `scores` gets the best score as text, such as `42`. To use it as a number, put it through **String To Float Invariant Culture** (`BS > Utils`).

## A graph sends text to your page

**Send Page Message** (`BS > Browser`) sends text to the page as a `browser-message` event on its **Target** object (this object, when Target is empty). It runs no code and waits for nothing, so it is cheap enough for every frame.

![On Click wired to Send Page Message with Message clicked and an empty Target](../images/visual-scripting/vs-send-page-message.png)

The page listens on the same object:

```js
scene.On("unity-loaded", async () => {
    const lamp = await scene.Find("Lamp");
    lamp.On("browser-message", (e) => {
        console.log("The lamp says", e.detail); // "clicked"
    });
});
```

- **The page has to know the object.** It knows objects it created and scene objects with a **BS Object Id**; any BS component adds one, or add the BS Object Id component yourself. See [Finding Objects](../javascript-api/scene-api.md#finding-objects).
- The text arrives as it was sent, not as JSON.
- To send values, join them into the text (`score:12`) and split them in the page, or build JSON text in the graph.

## Shared values

Space state is shared by everyone in the space, and both sides can read and write it. A value one side writes reaches the other side on every player's device, the writer's own included.

```js
// The page writes the lamp value that the shared switch graph listens for
await scene.SpaceStateSet("lamp", "on");

// The page follows the value, whoever wrote it
scene.On("space-state", (e) => {
    for (const c of e.detail.changes) {
        if (c.path === "lamp") console.log("The lamp is", c.value); // "on" or "off"
    }
});
```

The graphs in [the shared switch](triggers.md#space-state-a-shared-switch) read and write the same `lamp` value. A text value written by the page reaches graphs as plain text (`on`). Use the JSON calls (`SpaceStateSet`) rather than the older `SetPublicSpaceProps` for values graphs also use; see [State Management](../javascript-api/scene-api.md#state-management).

## Keeping it safe

- **Never build Inject BullSchript code from text another player sent you**, such as a one-shot's Data or a space state value. The code would run in your page with everything your page can do. Pass such text to the page with **Send Page Message**, or have the page read space state itself.
- Everyone can read space state, and a modified app can write any public value. Check values before you act on them, and use protected values for anything only the world's owner and moderators should change.

## Graphs from JavaScript

The `BS.ScriptGraph` component lists an object's Script Machines in JavaScript, and can add and remove them.

```js
const obj = await scene.Find("MyButton");
const graphs = obj.GetComponent(BS.CT.ScriptGraph);

console.log(graphs.machineCount);   // number of Script Machines on the object
console.log(graphs.graphTitles);    // comma-separated titles of their graphs (in the app; empty in Play mode)

graphs.CreateMachine();             // add a new Script Machine (fresh graph with Start/Update events)
graphs.RemoveMachine(0);            // remove the machine at index 0
graphs.RefreshMachines();           // re-sync machineCount / graphTitles
```

To read and change the nodes of a graph from JavaScript (in the app only), see [Advanced: ScriptGraphBridge](script-graph-bridge.md).
