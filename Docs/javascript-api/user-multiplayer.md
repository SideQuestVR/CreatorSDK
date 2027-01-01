# User & Multiplayer

Who's in the space, attaching objects to players, and keeping state in sync for everyone.

## UserData

Information about connected users:

```js
const user = scene.localUser;

user.uid;       // The player's id: the same on every visit, and the key of scene.users
user.id;        // The player's session id for this visit (one-shots name their sender by it)
user.name;      // Display name
user.color;     // A colour as hex text: "4488FF" for you, "AAAAAA" for everyone else
user.isLocal;   // Is this the local player
user.isSpaceAdmin; // The space's owner, a SideQuest admin, or an Owner/Moderator of the world's group or community
user.props;     // Their user state, as strings
user.state;     // The same user state as real JSON values
```

`isSpaceAdmin` is for deciding what to show. It doesn't separate the owner from staff or moderators, and a
modified app can claim it. To prove to your own server who owns the world, or which player someone is, use a
[role token](world-roles.md).

Use `uid` to tell players apart. On your own page, your `id` can read `"local"` until you've joined the
room. `color` isn't the avatar's colour. [Multiplayer](../multiplayer/overview.md#players) has more on
players.

## Attaching Objects to Users

Attach objects to the player with the `AttachedObject` component (see [AttachedObject](../components/vr-interaction.md#attachedobject)).
An attachment always goes on the **local player**, whatever `uid` you give it: `Attach()` on a player's
own page attaches to that player. Pass `"me"` (or `scene.localUser.uid`).

```js
// A hat in your scene that whoever clicks it puts on
// (it needs a BS Object Id to be found, and a collider on the UI layer to be clicked)
const hat = await scene.Find("Hat");
const attached = await hat.AddComponent(new BS.AttachedObject({
    uid: "me",
    avatarAttachmentPoint: BS.AvatarBoneName.HEAD,
    attachmentPosition: new BS.Vector3(0, 0.15, 0), // offset from the head
    autoSync: true                                  // show it on your avatar for everyone else too
}));

let wearing = false;
hat.On("click", async () => {
    if (wearing) return;
    wearing = true;
    await attached.Attach("me");
});

// Take it off again
async function takeOffHat() {
    wearing = false;
    await attached.Detach("me");
}
```

| Setting | What it does |
|---|---|
| `avatarAttachmentPoint` | Where the object goes: a `BS.AvatarBoneName`. `HEAD` and `NECK` follow the head, the hand, forearm and finger bones follow that hand, and every other bone follows the body. The object follows it exactly. |
| `attachmentPosition`, `attachmentRotation` | The object's offset from that point. |
| `avatarAttachmentType` | `BS.AvatarAttachmentType.AttachToAvatar` (the default) puts the object on the player; `AvatarAttachTo` puts the player on the object, like a seat (leave `attachmentType` at its default for that). |
| `autoSync` | Others see the object on your avatar too. Their copy of the object is moved, so it has to exist for every player with the same [BS Object Id](../multiplayer/overview.md#bsobjectid). |
| `autoAttach` | Attach as soon as the component starts. |

Attaching an object that is already attached moves it to the new settings.

In Play mode without local multiplayer, only head attachments and seats are shown; other attachment points
leave the object where it is.

## State Synchronization

```js
// Set shared public state (strings)
scene.SetPublicSpaceProps({
    "gameScore": "100",
    "currentRound": "3"
});

// ...or as real JSON, with nesting and awaited errors
await scene.SpaceStateSet("game", { score: 100, round: 3 });

// Listen for changes
scene.On("space-state-changed", (e) => {
    e.detail.changes.forEach(change => {
        console.log(change.property, "changed to", change.newValue);
    });
});

// Same updates, real values, with the full path and a delete flag
scene.On("space-state", (e) => {
    e.detail.changes.forEach(c => console.log(c.path, "=", c.value));
});

// Send a message to everyone else in the space (an object is sent as JSON)
await scene.OneShot({
    type: "player-action",
    data: { x: 1, y: 2 }
});

// Receive messages
scene.On("one-shot", (e) => {
    const sender = Object.values(scene.users).find(u => u.id === e.detail.fromId);
    const message = JSON.parse(e.detail.data); // always a string
    console.log("From:", sender ? sender.name : e.detail.fromId);
    console.log("Data:", message.data);
});
```

A one-shot never comes back to the player who sent it, and `fromId` is the sender's `id`, not their
`uid`. See [One-Shot Events](scene-events.md#one-shot-events) and [Scene API: State Management](scene-api.md#state-management).

## World State

World state is a set of JSON values shared by your whole world: its public instance and every overflow of it. Space state is kept separately in each instance, so players in an overflow don't see the first instance's space state. World state is the same in all of them. Use it for what every instance should agree on, such as an event's title or whether the stage is open.

| | Space state | World state |
|---|---|---|
| Shared by | One instance | The public instance and all its overflows |
| Calls | The JSON calls and the older string calls | JSON calls only |
| Change event | `space-state` | `world-state` |
| In SDK Play Mode | Works | Calls reject with `app_unavailable`, with or without local multiplayer |

| Call | What it does |
|---|---|
| `scene.WorldStateGet(path)` | Reads one value, or `undefined` |
| `scene.WorldStateGetAll()` | Reads every value: `{resetId, revision, public, protected}` |
| `scene.WorldStateSet(path, value, {protected})` | Replaces the value at `path` |
| `scene.WorldStateMerge(path, object, {protected})` | Sets only the keys you pass; the others stay |
| `scene.WorldStateDelete(path, {protected})` | Removes `path` and everything under it |
| `scene.GetWorldStateTree(scope)` | A nested view of the values you have. `scope` is `"public"` or `"protected"`; leave it out for both |
| `scene.worldStateJson` | The values you have now, as `{public, protected}`, without waiting |
| `scene.worldStateRevision` | Goes up with every change |
| `scene.worldStateResetId` | Changes when the world state starts again, empty |

```js
scene.On("world-state", (e) => {
    // e.detail: { resetId, revision, full, canProtect, changes: [...] }
    e.detail.changes.forEach(c => {
        // c: { path, value, oldValue, scope: "public"|"protected", deleted }
        console.log(c.path, "=", c.value, c.deleted ? "(deleted)" : "");
    });
});

try {
    await scene.WorldStateSet("stage.title", "Friday Open Mic", { protected: true });
} catch (e) {
    console.warn(e.code, e.message); // e.g. "not_authorized", "world_state_unavailable"
}
```

| `world-state` field | What it holds |
|---|---|
| `resetId` | Which run of the world state this is. A new one means everything before it is gone |
| `revision` | Goes up with every change |
| `full` | `true` for a whole snapshot: when you arrive, after a reconnect or a reset, and when a value turns protected or public. You can get more than one |
| `canProtect` | In a full snapshot. `false` means protected writes from you will be refused, for example when you're not signed in. `true` doesn't promise they'll be accepted |
| `changes` | One entry per change. A full snapshot also lists every value that went away, with `deleted: true` |

- **An object is kept as its members.** `WorldStateSet("stage", { title: "A", open: true })` stores `stage.title` and `stage.open`, so `WorldStateGet("stage")` finds nothing: read a member, or use `GetWorldStateTree()`.
- **Protected works as it does for space state**: the same people can write it (see [What "protected" means](scene-api.md#what-quotprotectedquot-means)), a key stays protected once it is, and everyone can read it. Never put a secret in one.
- **It is kept while anyone is in the world**, in any of its instances. Once the world has been empty for a while it is cleared: it starts again empty, with a new `resetId`, and you get a full snapshot in which every old value is deleted.
- **Limits** are the same as space state's (see [Limits](scene-api.md#limits)), and world-state writes count toward the same rate limit. Each call is sent at once, so don't call it in a tight loop.
- **Before it arrives**, and while the connection is being made again, every call, reads included, rejects with `world_state_unavailable`. `scene.worldStateJson` keeps the last values meanwhile, so read that or listen for `world-state` instead of retrying.
- **Errors** reject the call with a `BSStateError`, as for JSON space state. `world-state-error` (`{key, code, message}`) reports only writes the app makes itself, never your own calls.
- **Use a prefix of your own** for your keys, such as `myGame.`: the app keeps a few values of its own in world state.

In Visual Scripting, **Set World State Value**, **Delete World State Value** and **Get World State Value** are under `BS > Networking`, and **On World State Value Changed**, **On World State Result** and **On World State Error** under `Events > BS > Networking`. They work like the space state value nodes; untick `Is Public Property?` to write a protected value. A refused write reaches a graph only on **On World State Result**, when you gave it a `Request Id`. See [Event Nodes](../visual-scripting/overview.md#event-nodes).
