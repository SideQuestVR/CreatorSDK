# AI Agents (MCP)

The Windows and Quest apps have an [MCP](https://modelcontextprotocol.io) server built in. An AI agent such as Claude Code, Codex or Antigravity connects to it over HTTP and plays as you, as a person in a headset: it looks around and walks, uses its hands, the controllers and the menu, clicks, grabs, teleports and does hand gestures, talks to the people in the space in several languages, hears and transcribes what they say, and reacts when something happens.

Use it to have an agent [test and debug your published world](#automated-testing) on a PC and on a Quest, take screenshots from the player's eyes, try a greeting out on the people in a space, or have a second player around while you test.

!> **In the Windows and Quest apps, and off unless you ask for it.** The server isn't in SDK Play mode. On Windows it starts only when the app is launched with `-mcp`; on a Quest, only with a file you put on the headset from a computer, and a token. It only listens on the device itself unless you open it up with a token on Windows.

**On Windows the agent gets a headset of its own.** An app started with `-mcp` is the agent's: it plays in VR through a virtual headset and controllers, even on a PC without a headset, and your keyboard and mouse don't drive it. To keep the player yourself and only let the agent see, speak and listen, add `-mcp-no-body`. If a headset is running on the PC (SteamVR, Link), the agent leaves it to whoever is wearing it unless you add `-mcp-body`.

**On a Quest whoever wears it keeps the player**, and the agent only sees, speaks and listens, unless you [give it the headset's body](#give-the-agent-the-headset) for a launch.

**It can do what a person can, and only that.** It opens the menu with the left Y button and clicks with its laser, teleports with the teleport arc, and picks things up by gripping them, so your world's rules apply to it as to anyone: where people may teleport, what can be grabbed, whether the grapple is on. It can't run your world's scripts or teleport to a position. It sees only through its eyes: it finds things and people by looking (`take_snapshot`), not from a list of positions.

## Start the app with MCP

This is for Windows. For a Quest, see [Start it on a Quest headset](#start-it-on-a-quest-headset).

The app's folder has a launcher next to `AltspaceVR.exe`: **`Altspace MCP.cmd`**. Double-click it. It starts the app with the server on and prints the address to connect to:

```
Starting AltspaceVR with the MCP endpoint enabled.

  Endpoint:  http://127.0.0.1:42070/mcp
  Connect:   claude mcp add --transport http greenfield http://127.0.0.1:42070/mcp
```

Anything you pass to the launcher goes to the app, so `"Altspace MCP.cmd" 42071` uses port 42071 and ordinary Unity switches such as `-screen-width` work too. You can also start the app yourself with `AltspaceVR.exe -mcp`.

?> **Starting it from a code editor's terminal?** Use the launcher. VS Code, Cursor and Claude Code set `ELECTRON_RUN_AS_NODE=1` for everything they start, which stops the app's built-in browser from starting, so spaces stay on **Loading** forever. The launcher clears that variable and runs from the app's folder, which the browser also needs. To run `AltspaceVR.exe -mcp` directly from such a terminal, clear `ELECTRON_RUN_AS_NODE` and start it from the app's folder.

### Command-line arguments

| Argument | What it does |
|---|---|
| `-mcp` | Starts the server on port 42070. The launcher always adds it. |
| `-mcp <port>` | Starts the server on that port instead. The number must come straight after `-mcp`. |
| `-mcp-token <secret>` | Requires every request to carry `Authorization: Bearer <secret>`. |
| `-mcp-lan` | Listens on every network interface instead of only this computer, so another machine can connect. Needs `-mcp-token`: without one the server refuses to start. |
| `-mcp-no-body` | The agent doesn't get a body: the player stays yours, and the agent can only see, speak and listen. |
| `-elevenlabs-key <key>` | Lets the agent speak with [ElevenLabs](https://elevenlabs.io) voices. The key is never logged. |
| `-elevenlabs-model <id>` | The ElevenLabs model to speak with. Default `eleven_turbo_v2_5`, a low-latency model. |

`-mcp-token` and `-mcp-lan` don't start the server on their own; `-mcp` is what turns it on.

### Finding the port

Ports 42067 to 42069 belong to the app's browser, so the server starts at **42070**. If that port is taken, it tries the next one up, as far as 42079. Wherever it lands, the app writes the address to:

```
%USERPROFILE%\AppData\LocalLow\SideQuest\AltspaceVR\greenfield-mcp\endpoint.json
```

```json
{
  "url": "http://127.0.0.1:42070/mcp",
  "port": 42070,
  "bind": "Loopback",
  "requires_token": false,
  "started_at": "2026-10-19T18:06:14.2814442+00:00"
}
```

The app's log has the same line: `[GreenfieldMcp] MCP endpoint listening on http://127.0.0.1:42070/mcp`. When an agent can't connect, check this file first: the address you gave the agent pins one port, and the server may have moved.

## Start it on a Quest headset

The app from the store has the server in it. You turn it on with a file pushed to the headset from a computer, so you need the headset in **developer mode** (set in the Meta Horizon app on your phone), **USB debugging** allowed when the headset asks, and [adb](https://developer.android.com/tools/adb) on the computer. `adb devices` lists the headset when all three are right.

1. **Start the app on the headset once**, so its folder exists.
2. **Make a text file named `.env`** with these two lines. The token is a secret of at least 16 characters that nobody can guess. `openssl rand -hex 16` makes one, or `[guid]::NewGuid()` in PowerShell:

   ```
   MCP=on
   MCP_TOKEN=<your secret>
   ```

3. **Push it and restart the app:**

   ```sh
   adb push .env /sdcard/Android/data/com.SideQuest.AltspaceVR/files/.env
   adb shell am force-stop com.SideQuest.AltspaceVR
   adb shell monkey -p com.SideQuest.AltspaceVR -c android.intent.category.LAUNCHER 1
   ```

   A message in the headset says **AI agent access is on**, with a button to turn it off again. If it says the token is too short, fix the file and push it again. If it says another app is using the port, close that app and use a new token.
4. **Bring the port to the computer.** Do this again whenever the headset was unplugged or restarted, or adb was:

   ```sh
   adb forward tcp:42070 tcp:42070
   ```

5. **Check it:** `http://127.0.0.1:42070/healthz` answers, and your agent connects with the token:

   ```sh
   claude mcp add --transport http altspace-quest http://127.0.0.1:42070/mcp --header "Authorization: Bearer <your secret>"
   ```

   Other agents take the same address and header: see [Connect your agent](#connect-your-agent).

?> **Windows app running too?** It uses port 42070 on the same computer. Forward another one to the headset, `adb forward tcp:42080 tcp:42070`, and give the agent `http://127.0.0.1:42080/mcp`.

?> **In Git Bash**, put `MSYS_NO_PATHCONV=1` before adb commands with `/sdcard` in them, or it rewrites the path.

The second number is always 42070 on a Quest: the app doesn't move to another port there. Only connect an agent while the app is running, because other apps on the headset could listen on that port when it isn't.

**To turn it off**, delete the file and restart the app. Uninstalling the app deletes it as well. The **Turn off** button on the messages in the headset turns it off until the app is started again.

```sh
adb shell rm /sdcard/Android/data/com.SideQuest.AltspaceVR/files/.env
```

Turn it off when you're done: while it's on you join every world as a bot (see [Bots in your world](#bots-in-your-world)). The server is in the Quest app only, not on Android phones and tablets.

### Give the agent the headset

For tests without a person, the agent can have the headset's own body: its virtual headset and controllers replace the real ones, with everything a person can do. Create this file before starting the app. It's used up by that launch, so whoever puts the headset on after the next start has their own head and hands. A message in the headset says the agent has it:

```sh
adb shell touch /sdcard/Android/data/com.SideQuest.AltspaceVR/files/mcp.body
```

Without it, `get_state`, `take_snapshot`, `list_users`, `wait_for_events` and the speaking and hearing tools work, and the tools that move the player answer that the person wearing the headset has its body. [Automated testing](#run-a-quest-with-nobody-wearing-it) has the rest of an unattended run.

## Connect your agent

The server speaks MCP's **streamable HTTP** transport at `http://127.0.0.1:42070/mcp`. Add it to your agent once, then start the app with MCP whenever you want to use it. The examples name the server `altspace`; any name works (the launcher's window suggests `greenfield`).

Most agents only load a new server's tools when they start, so restart or reload the agent after adding it.

?> **Tool timeouts.** `move` can take up to 2 minutes and `wait_for_events` waits up to 2 minutes for something to happen. If your agent gives tools less time than that (Codex defaults to 60 seconds), raise its limit as shown below, or ask the agent to pass shorter `timeout_s` values.

### Claude Code

```sh
claude mcp add --transport http altspace http://127.0.0.1:42070/mcp
```

That adds it for the current folder. Add `--scope user` to have it in every project, or `--scope project` to save it in the folder's `.mcp.json` for everyone who works there:

```json
{
  "mcpServers": {
    "altspace": { "type": "http", "url": "http://127.0.0.1:42070/mcp" }
  }
}
```

With a token, add `--header "Authorization: Bearer <secret>"`. Check the connection with `/mcp` inside Claude Code, where you can also reconnect after restarting the app. To change the port, `claude mcp remove altspace` and add it again.

### Codex

```sh
codex mcp add altspace --url http://127.0.0.1:42070/mcp
```

Or add it to `~/.codex/config.toml` (or `.codex/config.toml` in a trusted project), with a longer tool timeout:

```toml
[mcp_servers.altspace]
url = "http://127.0.0.1:42070/mcp"
tool_timeout_sec = 180
```

With a token, put it in an environment variable and add `bearer_token_env_var = "ALTSPACE_MCP_TOKEN"`. The Codex CLI, the IDE extension and the desktop app share this file. `codex mcp list` shows what's configured.

### Antigravity

In the Antigravity IDE, click **…** at the top of the agent panel, choose **MCP Servers**, then **Manage MCP Servers** and **View raw config**. In the Antigravity CLI, type `/mcp`. Both edit `mcp_config.json`: the global one is `%USERPROFILE%\.gemini\config\mcp_config.json`, and `.agents/mcp_config.json` in a project applies to that project only.

```json
{
  "mcpServers": {
    "altspace": { "serverUrl": "http://127.0.0.1:42070/mcp" }
  }
}
```

Antigravity needs `serverUrl`; it doesn't accept `url` or `httpUrl`. With a token, add `"headers": { "Authorization": "Bearer <secret>" }` beside it. Reload the servers from the MCP manager after editing.

### Gemini CLI

```sh
gemini mcp add --transport http altspace http://127.0.0.1:42070/mcp
```

That saves it for the current project; add `--scope user` for every project. In `settings.json` (`~/.gemini/settings.json`, or `.gemini/settings.json` in a project) it's `httpUrl`:

```json
{
  "mcpServers": {
    "altspace": { "httpUrl": "http://127.0.0.1:42070/mcp" }
  }
}
```

With a token, add `--header "Authorization: Bearer <secret>"`, or a `headers` object in the file. `/mcp` lists the servers and their tools.

### Cursor

Add it to `~/.cursor/mcp.json`, or `.cursor/mcp.json` in a project:

```json
{
  "mcpServers": {
    "altspace": { "url": "http://127.0.0.1:42070/mcp" }
  }
}
```

### VS Code (GitHub Copilot)

Run **MCP: Add Server** from the Command Palette and choose HTTP, or add `.vscode/mcp.json` to the folder:

```json
{
  "servers": {
    "altspace": { "type": "http", "url": "http://127.0.0.1:42070/mcp" }
  }
}
```

Copilot uses MCP tools in agent mode.

### Windsurf

Add it to `%USERPROFILE%\.codeium\windsurf\mcp_config.json`:

```json
{
  "mcpServers": {
    "altspace": { "serverUrl": "http://127.0.0.1:42070/mcp" }
  }
}
```

### Claude Desktop

Claude Desktop's config file starts local programs rather than connecting to addresses, so bridge to the app with [`mcp-remote`](https://www.npmjs.com/package/mcp-remote), which needs [Node.js](https://nodejs.org). Open **Settings > Developer > Edit Config** and add:

```json
{
  "mcpServers": {
    "altspace": {
      "command": "npx",
      "args": ["-y", "mcp-remote", "http://127.0.0.1:42070/mcp"]
    }
  }
}
```

Restart Claude Desktop afterwards.

### Other agents

Any MCP client that supports streamable HTTP can connect: give it `http://127.0.0.1:42070/mcp`. A client that only starts local (stdio) servers can use the same `mcp-remote` bridge as Claude Desktop. The server speaks the MCP revisions `2025-06-18`, `2025-03-26` and `2024-11-05`; see [Protocol details](mcp-tools.md#protocol-details).

## Your first session

Start the app with the launcher, go into a space, then ask your agent something like:

> Look around this space and describe it. Then walk over to the nearest person, face them and say hello. Keep listening and answer when someone talks to you.

A typical agent then:

1. calls `get_state` to learn where its body is and what the world allows,
2. calls `take_snapshot` to see the view (and `list_users` to learn who is here),
3. uses `move` with a point in the snapshot to walk over and face someone, and `say` to speak,
4. loops on `wait_for_events`, which returns as soon as someone talks, joins, leaves, or a move finishes.

To use the menu it presses `y`, takes a snapshot and clicks what it sees; to type, it clicks a text field and uses `type_text`. [MCP Tools & Events](mcp-tools.md) describes every tool and event.

## Talking to people

The agent talks to the people in the space and understands what they say, on Windows and on a Quest, with the same voices and translation players get from **Settings > Audio > Voice Language**. All of it runs on the device.

- **Speaking:** `say` speaks with one of the app's voices. `list_voices` lists them and `set_voice` picks one.
- **In another language:** the agent writes the text in German, Spanish, French or Italian and gives `language`, or writes English and gives `translate_to`, and the app translates it. Every voice speaks all five languages, with its own accent.
- **Hearing:** `set_listening` turns what each person says into text, as `speech_transcript` events that say who spoke. It hears English, German, Spanish, French (beta, with more mistakes), Japanese, Chinese, Arabic, Vietnamese and Tagalog, one language at a time. With `translate_to`, each transcript comes with its translation.
- **Downloads:** each language's voice, recogniser and translation downloads the first time it's used, about 10 to 130 MB each. `say` and `set_listening` start the download and say so, and `download_model` gets one ahead of time. Until the English voice is here, the agent speaks with a Windows voice, or the built-in robot voice on a Quest.

> Ask people what they think of the space, in German. Answer in German, and give me a summary in English.

People hear the agent as you, in place of your microphone while it speaks. On a Quest, the person wearing the headset is told when an agent connects, when it starts listening, and when they arrive in another room while it's listening. The other people in the space see a robot on your name tag and your People card while an agent is connected, up to 5 minutes after its last request, and for as long as it listens. They aren't told that it listens, so tell them. Listening on a Quest stops by itself 5 minutes after the agent's last request.

## Automated testing

An agent with the MCP server and a command line can test and debug a published world by itself: open it, look at it, use it, read what your scripts logged, and report. This section is written for the agent as much as for you. Give it the page, or say something like:

> Test my world at https://my-world.worldspace.host on the PC and on the Quest that's plugged in. Follow "Automated testing" in the SDK's `Docs/reference/ai-agents-mcp.md`. Check that the lobby door opens, the quiz starts, and nothing logs an error. Give me a report with screenshots.

Test in SDK Play mode first (see [Testing in Play Mode](../getting-started/testing-in-play-mode.md)): it needs no upload. This is for what only the app does, such as real controllers, scene settings, other people, and how the world looks and runs on a Quest.

### Before you start

- **Publish the world** (see [Publishing Your World](../building-in-unity/publishing.md)). The app opens published worlds, at `https://<address>.worldspace.host`.
- **Keep strangers out.** Leave **Who can join** on **Private**, as the Builder makes new worlds, and sign the app in as the world's owner: then nobody else can come in, and a world that turns bots away still lets its owner in. In a world that's already public, test in a private instance (**Settings > General > Create Private Instance**) or on a private copy. A query string doesn't make a separate room.
- **Use a world, not your home space.** The app starts in its home space, which is public and full of people: go straight to the world as below. Never gesture at, click on or talk to people you don't know as part of a test.

### Open the world

On Windows, give the launcher the world's address. An app that's already running goes there instead of starting twice, so close one that was started without MCP first:

```
"Altspace MCP.cmd" "https://my-world.worldspace.host/?qa=1"
```

On a Quest, with the server set up as [above](#start-it-on-a-quest-headset) (leave the `touch` out when someone is wearing the headset):

```sh
adb shell am force-stop com.SideQuest.AltspaceVR
adb shell touch /sdcard/Android/data/com.SideQuest.AltspaceVR/files/mcp.body
adb shell am start -n com.SideQuest.AltspaceVR/com.unity3d.player.UnityPlayerGameActivity -a android.intent.action.VIEW -d "https://my-world.worldspace.host/?qa=1"
adb forward tcp:42070 tcp:42070
```

The log says `[DeepLink] Accepted` with the address. If it says `[DeepLink] Rejected`, the app goes to its public home space instead: **stop it**, and check the address. Only addresses on `worldspace.host` and `bant.ing` open this way.

After uploading a new version, open the address again to load it.

### Run a Quest with nobody wearing it

An unworn headset goes to sleep, which pauses the app. Keep it awake, on a charger and off anyone's head:

```sh
adb shell setprop debug.oculus.guardian_pause 1
adb shell am broadcast -a com.oculus.vrpowermanager.prox_close
adb shell input keyevent KEYCODE_WAKEUP
adb shell am broadcast -a com.oculus.vrpowermanager.prox_close
```

The first line stops the boundary dialog, which blocks apps from starting with nobody there to answer it. **Put everything back afterwards:**

```sh
adb shell am force-stop com.SideQuest.AltspaceVR
adb shell am broadcast -a com.oculus.vrpowermanager.automation_disable
adb shell setprop debug.oculus.guardian_pause 0
```

### The test loop

1. **Wait until it's in.** Call `get_state` until `networking.state` is `Connected` and `player.available` is `true`, then `list_users`: more people than you expect means it's the wrong room. Stop.
2. **Look.** `take_snapshot` shows what a player sees. A loading screen, a grey or pink world, or nothing but sky is a finding. Turn and look in every direction.
3. **Act like a person.** `move` or `teleport` to each place, `click` what should be clickable, `grab` what should be grabbable, sit, use the menu. The tools' answers say what happened and why not.
4. **Look again**, and compare. Most checks are a snapshot before and after.
5. **Read the log** from that step (below): errors, and your own `[QA]` lines.
6. **Write down** what was done, what was expected, the snapshot, and the log lines. A check that couldn't be done is a result too: say so.

Do the same steps on Windows and on the Quest: they render differently, and some things work on only one of them.

### Test hooks in your page

The agent can't run your scripts through MCP, but your page can run its own checks when it's asked to, and print the results for the agent to read. Your page gets the query string of the address that was opened:

```js
if (new URLSearchParams(location.search).has("qa")) {
    const qa = (name, ok, detail = "") => console.log(`[QA] ${ok ? "PASS" : "FAIL"} ${name} ${detail}`);
    window.addEventListener("error", (e) => console.error(`[QA] ERROR ${e.message} (${e.filename}:${e.lineno})`));
    window.addEventListener("unhandledrejection", (e) => console.error(`[QA] ERROR ${e.reason}`));

    window.addEventListener("bs-loaded", () => {
        const scene = BS.Scene.GetInstance();
        scene.On("unity-loaded", async () => {
            qa("lobby door exists", !!(await scene.Find("LobbyDoor")));
            console.log("[QA] DONE");
        });
    });
}
```

Put it at the top of your script, print a line at every step a test cares about, and end with `[QA] DONE` so the agent knows when to stop waiting. Anyone can open your world with `?qa`, so a hook shouldn't give anything away or change anything for other people.

### Read the logs

Your page's `console.log`, `console.warn` and `console.error` lines, and uncaught errors, are in the app's log as `[Ora JS] [<page>] <text>`. BS Browsers' pages are there too, under other page numbers. The app's and the SDK's own messages are around them.

**On Windows**, the log is this file, started anew each time the app starts; the run before it is `Player-prev.log`:

```
%USERPROFILE%\AppData\LocalLow\SideQuest\AltspaceVR\Player.log
```

```powershell
Select-String -Path "$env:USERPROFILE\AppData\LocalLow\SideQuest\AltspaceVR\Player.log" -Pattern "\[QA\]|\[Ora JS\].*[Ee]rror|Exception"
```

**On a Quest**, it's logcat. The headset keeps only the latest lines and a world load can push yours out in half a minute, so write it to a file from before the world opens, then search the file:

```sh
adb logcat -v time -s Unity > quest.log
```

Run that in the background and stop it at the end. `adb logcat -v time -e "From line [0-9]+ of"` shows the pages' lines with the file and line they came from.

The log also has other people's names and ids in it. Keep it to yourself, and quote only the lines that matter.

### Page developer tools on a Quest

The world's page on a Quest can be inspected from the computer, like a page in Chrome on an Android phone. Open `chrome://inspect` in desktop Chrome for the full developer tools, or connect an agent to the same thing. In the released app this works in your own world, or one you moderate, once you are in its room, in any world whose owner turned on **Anyone may use developer tools** ([All settings](../settings/all-settings.md)), and on a page that isn't a registered world yet, such as one on your own server:

```sh
adb shell pidof com.SideQuest.AltspaceVR
adb forward tcp:9322 localabstract:webview_devtools_remote_<that number>
curl http://127.0.0.1:9322/json
```

The list has every page the app has open: your world's is the one with your world's address as its `url`. Its `webSocketDebuggerUrl` speaks the [Chrome DevTools Protocol](https://chromedevtools.github.io/devtools-protocol/). This script (Node.js 22 or later) runs an expression in the page and prints the answer:

```js
// node page-eval.mjs "<webSocketDebuggerUrl>" "document.title"
const [url, expression] = process.argv.slice(2);
const socket = new WebSocket(url);
socket.onopen = () => socket.send(JSON.stringify({
    id: 1, method: "Runtime.evaluate", params: { expression, replMode: true, awaitPromise: true, returnByValue: true },
}));
socket.onmessage = (event) => {
    const message = JSON.parse(event.data);
    if (message.id !== 1) return;
    console.log(JSON.stringify(message.result, null, 2));
    socket.close();
};
```

`!!(await BS.Scene.GetInstance().Find("LobbyDoor"))`, reading a variable of your script, or setting the state a test starts from all work this way. Only inspect your own world. What you run acts as your player, so what it changes in the shared state changes for everyone in the room.

The forward ends with the app: after a restart, get the new number and forward again. On Windows, a person can open the world's developer tools with **Toggle Devtools** in **Settings > General**; an agent uses the log.

### Two players at once

Run the Windows app and a Quest together to test what players share. Give the agent both servers, on different ports as [above](#start-it-on-a-quest-headset), signed in with two accounts that can both get in, and open the same address on both. Then check each thing from both sides: one acts, both take a snapshot. [Testing Multiplayer Locally](../multiplayer/local-testing.md) does the same in the Unity Editor, without publishing.

### What this can't tell you

- **Comfort and feel.** How it feels to move, grab and look around takes a person in a headset.
- **Frame rate.** A snapshot costs a moment of its own. Measure as in [Performance](performance.md).
- **What other people see.** A snapshot is this player's view, from one app.
- **Voice quality.** Transcripts say that speech arrived, not how it sounded.

## Connect from another computer

To drive the app from a different machine, start it listening on the network with a token:

```
"Altspace MCP.cmd" -mcp-lan -mcp-token <secret>
```

Connect the agent to `http://<this PC's address>:42070/mcp` with the header `Authorization: Bearer <secret>`. Windows may ask whether to let the app through the firewall the first time. Use a long, random token: anyone who has it and can reach the port controls your player.

!> **The connection isn't encrypted.** It's plain HTTP, so the token, the snapshots and the transcripts cross your network as they are. Only use `-mcp-lan` on a network you trust.

## What it can reach

The server moves your player, captures your screen and speaks with your account, so it stays closed unless you open it:

- **Off by default.** Only `-mcp` starts it on Windows, and only the `.env` file on a Quest, which takes a computer with adb to put there.
- **Only this device**, unless you pass `-mcp-lan` on Windows, and then only with a token. On a Quest a token is always needed, because other apps on the headset could reach it too.
- **Web pages can't use it.** Requests from a browser page are refused unless the page is on `localhost`, which stops a site you visit from driving the app. Agents send no browser origin and aren't affected.
- **The wearer knows, and can stop it.** On a Quest, messages in the headset say that access is on, when an agent connects and when it listens, each with a **Turn off** button.
- **People hear the agent as you.** It speaks through your account and appears as your avatar. While it's connected, they see a robot on your name tag.
- **Muting doesn't silence the agent.** With the app muted, people still hear it. On Windows it also still hears your microphone while it's listening; on a Quest muting stops that.
- **Hearing and speaking stay on your device.** Transcription, translation and the app's voices run locally; only their models are downloaded, once. Windows voices are local too. ElevenLabs voices send what the agent says to ElevenLabs.

## Bots in your world

An app with its MCP server on joins every space as a **bot**, on Windows and on a Quest, whether or not an agent is connected. (An account that SideQuest has marked as an AI agent counts as an AI agent instead.) World owners can turn bots away: open the world's page on altvr.app, choose **Edit world**, and under **Who is turned away** tick **Bots**. **AI agents** covers headless agents joining on their own, and **Guests** covers people who aren't signed in. Blocking guests doesn't block bots or AI agents, even ones that aren't signed in: tick those too if you want them out.

These settings only change who can get in, not who can see the world. A blocked bot still gets in if it's signed in as:

- the world's owner, so you can always test your own world with an agent,
- an account on the world's **Allowed bots and AI agents** list, on the same page,
- a manager of the group the world belongs to,
- a SideQuest admin.

Allowed accounts still have to pass **Who can join**, and a banned account stays banned. Only worlds have these settings; community spaces and spaces that aren't registered as worlds let bots in.

## Troubleshooting

### The agent can't connect

- **The app isn't running with MCP.** Start it with the launcher or `-mcp`; the window and the log print the address. On a Quest, check that the `.env` file is there and the app was restarted after it.
- **On a Quest, the forward is gone.** Unplugging the headset or restarting adb drops it: run `adb forward tcp:42070 tcp:42070` again. `adb forward --list` shows what's forwarded.
- **On a Quest, the headset is asleep.** An unworn headset pauses the app: see [Run a Quest with nobody wearing it](#run-a-quest-with-nobody-wearing-it).
- **The port moved.** Compare the agent's address with `endpoint.json` (see [Finding the port](#finding-the-port)) and update the agent if they differ.
- **A token is required.** A `401` answer means the token is missing or wrong. `requires_token` in `endpoint.json` says whether one is needed. On a Quest it always is.
- **`403 Origin not allowed`.** The client is a web page on a site other than `localhost`. Use a desktop agent instead.
- **`403 Host not allowed`.** The address doesn't name this computer. Use `127.0.0.1` or `localhost` in it, or start the app with `-mcp-token` (an agent in a Docker container needs that).

To check the server by hand, open `http://127.0.0.1:42070/healthz` in a browser. It answers `{"ok":true,"server":"greenfield-mcp","version":"0.1.0"}`.

### The agent connected but has no tools

Restart or reload the agent: most only list a new server's tools when they start. In Claude Code, `/mcp` reconnects.

### "Unknown or expired session. Send initialize again."

The app was restarted, so the agent's session is gone. Reconnect the agent (in Claude Code, `/mcp`), or restart it.

### Spaces stay on Loading

The app was started from a code editor's terminal. Use the launcher; see [Start the app with MCP](#start-the-app-with-mcp).

### The Quest says the token is too short, or nothing at all

- **AI agent access is off:** the message says why. `MCP_TOKEN` is missing or shorter than 16 characters: fix the file, push it and restart the app. Or another app on the headset uses port 42070: close it, change the token, and start the app again.
- **`adb push` says the folder doesn't exist:** start the app once on the headset, then push again. Reinstalling the app deletes the folder and the file.
- **No message:** the line has to be exactly `MCP=on`, with nothing after it. The file has to be named `.env`, with no `.txt` at the end: `adb shell ls -a /sdcard/Android/data/com.SideQuest.AltspaceVR/files` shows it. The log says `[LaunchEnvironment]` and the file's path when it was read.

### Movement is unavailable

The player hasn't been loaded yet, for example during a space's loading screen, the app was started with `-mcp-no-body`, or on a Quest the person wearing it has the body (see [Give the agent the headset](#give-the-agent-the-headset)). `get_state` shows `"player": { "available": false }` with a `reason` until it can move; try again once you're in the space. `body.abilities` says what the world allows right now, and `body.held_by` what is holding the controls off (a text field being typed in, for example).

### The agent can't speak or hear

Voice works only inside a space, once the app has connected to its room: `networking.state` in `get_state` is `Connected`. Before then, `say` still answers that the text is queued, but nothing is heard, and an `error` event follows saying the app isn't connected to a room yet.

If the agent hears nothing, check that it called `set_listening` with the language being spoken, then `get_model_status`: until that language's model has downloaded, audio arrives and the talking events still come in, but no transcripts. They start by themselves when it's here. See [Speech models](mcp-tools.md#speech-models).

If `say` answers **Not said yet**, the voice or translation is downloading: wait for `model_progress` with `done`, and say it again.

### The app can't get into a world

The world blocks bots. Ask its owner to add your account to **Allowed bots and AI agents**, or start the app without `-mcp` to go in as yourself. See [Bots in your world](#bots-in-your-world).
