# XP

Your world can give players XP for things they do in it, like winning a round, finding a secret or finishing a course. It can also check what a player can still earn, so you can show which rewards are left.

!> **Only in the app.** In SDK Play Mode a grant only logs, and the status is never loaded, so `canEarn` is always false. Publish your world to try it.

How it works:

- **Your world sends only a name for what happened**, called an event key, like `mochi_matched`. The XP itself is set on altvr.app: an admin links XP hooks to your world, then writes a rule for each key with how much XP it gives and how often (once only, twice a week, once a day...). A key with no rule gives nothing.
- **XP goes to the player whose client sends it.** Grant it only on the client of the player who did the thing. Granting on every client pays everyone present: right for a shared moment, wrong for a personal one.
- **XP is paid out about once a minute.** The app counts a grant straight away (see [Right after a grant](#right-after-a-grant)), and the XP shows up in the player's level a little later.
- **Everyone has a weekly XP limit.** It is one count of all the XP a player earns, in every world and on SideQuest. Once a player reaches it, nothing gives them XP until the week ends (Monday 00:00 UTC). A reward they collect in that time still counts as collected, but gives no XP. Your world can check for this (`xpLimitReached`), for example to say "come back next week" instead of handing out a reward that pays nothing.
- **Your world only sees the player on this client.** It can't read anyone else's XP or rewards.

## Grant XP

Add a **Grant XP** component (`BSGrantXP`) to an object with a **BS Object Id**, and set its **Event Key**. Then call `Grant()`. You can call it from a UnityEvent such as a button's click, from the **Grant XP** Visual Scripting unit, or from a page script:

```js
const scene = BS.Scene.GetInstance();
const xpObject = await scene.Find("XP"); // the object with the Grant XP component
const xp = await xpObject.GetComponentAsync(BS.Unity.GrantXP);

// When this player matches some mochis:
await xp.GrantKey("mochi_matched");
```

`GrantKey(key)` sends any key, so one component can serve all your rewards. Keys are 1 to 64 characters long and may contain lowercase letters, digits and `_ . -`. Grant XP's **Minimum Seconds** stops a key that fires every frame from flooding.

## What can the player still earn?

Ask the app about the keys your world uses, and listen for changes. Start listening first, so you don't miss a change that arrives while you wait for the reply:

```js
const MY_KEYS = ["mochi_matched", "found_egg"];
let xpStatus = null;

scene.On("host-ext", (e) => {
    if (e.detail.command === "xp" && e.detail.evt === "status") {
        xpStatus = e.detail.data;
        updateRewardBoard();
    }
});

const reply = await scene.HostExtension("xp", "status", { keys: MY_KEYS });
if (reply.ok && !xpStatus?.loaded) {
    xpStatus = reply;
    updateRewardBoard();
}

function canEarn(key) {
    return !!xpStatus?.keys?.[key]?.canEarn;
}

function updateRewardBoard() {
    if (!xpStatus?.loaded) return; // not read yet
    if (xpStatus.xpLimitReached) {
        showMessage("You've reached this week's XP limit. Come back next week!");
        return;
    }
    const mochi = xpStatus.keys?.["mochi_matched"]; // missing until the app has looked the key up
    if (mochi?.state === "claimed") {
        showMessage("You've had your mochi XP this week.");
    }
}
```

**Name your keys.** The status only covers keys your world has named: the ones you pass in `keys`, and any key you grant. The server never hands a world's keys to anyone, so the app can't list keys you haven't named. Instead it asks the server about each key you name, once, and the key joins `keys` a moment later, with a new status. Until then it is missing, so check for it before you read it. You can ask again with more keys at any time. A world can name up to 64 keys.

The app sends a new status whenever it changes. This happens when:

- the player's status is first read, after the world loads;
- a key your world named joins the status;
- a reward is collected;
- a limit refills;
- the player reaches their weekly XP limit, or it refills.

Read `canEarn` again each time.

A status looks like this:

```json
{
  "signedIn": true,
  "loaded": true,
  "worldsId": 2831,
  "xpLimitReached": false,
  "weeklyLimit": { "reached": false, "earned": 412, "max": 1000, "remaining": 588, "resetsAt": "2026-12-14T00:00:00Z" },
  "keys": {
    "found_egg": {
      "state": "claimed",
      "canEarn": false,
      "xp": 0,
      "claimed": 1,
      "limit": 1,
      "resetsAt": null,
      "periodEndsAt": null
    },
    "mochi_matched": {
      "state": "available",
      "canEarn": true,
      "xp": 15,
      "claimed": 1,
      "limit": 2,
      "resetsAt": null,
      "periodEndsAt": "2026-12-14T00:00:00Z"
    }
  }
}
```

| Field | Meaning |
| --- | --- |
| `signedIn` | False for a signed-out visitor, who earns no XP. |
| `loaded` | True once the app has read the player's status in this world. Until then, `keys` is empty. |
| `xpLimitReached` | True while the player is at their weekly XP limit, so no grant gives XP. |
| `weeklyLimit` | `earned` and `max` are XP for this week, `remaining` is what's left before the limit, and `resetsAt` is when the week ends (UTC). It is `null` when unknown. |
| `keys` | One entry for each event key your world has named, once the app has looked it up. A key no rule pays for has `state` `"none"`. |

For each key:

| Field | Meaning |
| --- | --- |
| `canEarn` | **The one to check.** True when the next grant of this key would give the player XP: its limit isn't used up and the weekly XP limit isn't reached. |
| `state` | `"available"`: the next grant pays.<br>`"claimed"`: used up, until `resetsAt`, or for good when `resetsAt` is `null` (a once-only reward the player already has).<br>`"not_yet"`: the rule needs more tries first, or only pays at certain hours or on certain days.<br>`"unknown"`: the app can't tell for this key.<br>`"none"`: no rule in this world pays for the key. |
| `xp` | XP the next grant gives, before the weekly XP limit. |
| `claimed`, `limit` | How many times it has paid this period (this week, today...), and the limit for that period. For a reward without a period, these count all time. `limit` is `null` when there is none. |
| `resetsAt` | When a claimed key pays again (UTC), or `null`. |
| `periodEndsAt` | When the rule's current period ends (UTC), or `null` for a rule without one. |

A rule's period is the one the admin chose for it, and `periodEndsAt` tells you exactly when it ends. The weekly XP limit always runs from Monday 00:00 UTC.

## Right after a grant

XP is paid out about once a minute, so the app doesn't wait for it. As soon as a grant has been sent, the app counts it: a twice-a-week reward collected for the second time shows as `"claimed"` at once, and a status event goes out. About a minute later, once the payout has happened, the app checks with the server and sends the status again if it differs. This can happen if, say, the player collected the same reward in another world in the meantime.

## Visual Scripting

- **Get XP Status** (BS › User): give it an **Event Key**. Its outputs:
  - **Can Earn**, **State**, **XP**, **Claimed**, **Limit** and **Resets At**, for that key;
  - **XP Limit Reached** and **Weekly Limit Resets At**, for the player's weekly XP limit;
  - **Loaded**.
- **On XP Status Changed** (Events › BS › User): fires whenever the status changes, with **Loaded** and **XP Limit Reached**. Follow it with Get XP Status.

Get XP Status names its key to the app the first time it runs with it. Until the answer comes back, **Can Earn** is false, and then On XP Status Changed fires. A Grant XP component names its own Event Key when it is enabled.

For example, a reward chest that only opens while the player can still earn from it:

1. **On Start** → **Get XP Status** with Event Key `found_egg`. This names the key.
2. **On XP Status Changed** → **Get XP Status** with Event Key `found_egg` → **If** on **Can Earn**:
   - True: **Set Active** the chest's glow to true.
   - False: **Set Active** the glow to false. Then **If** on **XP Limit Reached**, true: set a sign's text to "Weekly XP limit reached. Back on Monday!".
3. The chest's **On Click** → **Get XP Status** `found_egg` → **If** on **Can Earn**, true: **Grant XP** (the chest's Grant XP component) → **Set Active** the glow to false.

## C# and UnityEvents

The **Grant XP** component also tells you what can still be earned:

| Member | Meaning |
| --- | --- |
| `CanEarn` | `canEarn` for the component's Event Key. |
| `CanEarnKey(key)` | `canEarn` for any key. |
| `GetKeyState(key)` | `state`, or `"none"` when no rule pays for the key (or the app hasn't answered for it yet). |
| `GetClaimCount(key)`, `GetClaimLimit(key)` | `claimed` and `limit` (0 for none). |
| `XpLimitReached` | `xpLimitReached`. |
| **On Status Changed** | A UnityEvent raised whenever the status changes. |

The component names its own Event Key when enabled. Checking another key with `CanEarnKey` names it too, and the answer follows with On Status Changed. The static class `BS.WorldXp` gives you the whole status (`WorldXp.Current`), a C# event (`WorldXp.Changed`), and `WorldXp.Watch(keys)` to name keys up front.
