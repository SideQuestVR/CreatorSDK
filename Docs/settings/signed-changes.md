# Signed Changes

With **Scripts may change physics** set to **Only when signed by your server**, your own server can change one player's physics for a while, and nothing else can. It signs each change with a key only it has. Your page carries the signed change to the app, and the app checks it.

Injected code can carry one too, but it can't make one, alter one or use another player's.

## Set it up

1. On altvr.app, open **Settings > Developer**. Make a client ID if you have none (bots use the same ones).
2. Press **Create signing key** on it. Your browser makes the key; we only store its public half. **Copy the private key now:** it isn't shown again.
3. Put it on your server, for example as `ALTSPACE_SIGNING_KEY`. Never in your world's page, a snippet or a Visual Scripting graph.
4. On your world, **Edit world > Settings > Scripts**: choose **Only when signed by your server**.

A key signs for every world you own.

## Sign a change (Node.js)

```js
import { createPrivateKey, createPublicKey, createHash, sign } from 'node:crypto';

const privateKey = createPrivateKey({
  key: Buffer.from(process.env.ALTSPACE_SIGNING_KEY, 'base64'), format: 'der', type: 'pkcs8',
});
const publicKey = Buffer.from(createPublicKey(privateKey).export({ format: 'jwk' }).x, 'base64url');
const kid = createHash('sha256').update(publicKey).digest('hex').slice(0, 16);
const part = (value) => Buffer.from(JSON.stringify(value)).toString('base64url');

let last = 0;

export function signPhysics({ world, session, set, seconds }) {
  const seq = last = Math.max(last + 1, Date.now());   // two in one millisecond would share a Date.now()
  const iat = Date.now() / 1000;
  const body = `${part({ alg: 'EdDSA', typ: 'altvr-physics+jwt', kid })}.${part({
    aud: `sq-world:${world}`, session, set, seq, iat, exp: iat + Math.min(seconds, 300),
  })}`;
  return `${body}.${sign(null, Buffer.from(body), privateKey).toString('base64url')}`;
}

// ten seconds of speed for one player
const grant = signPhysics({ world: 2411, session, set: { physics_move_speed: 12 }, seconds: 10 });
```

Any JWT library that supports EdDSA does the same.

| Part | What it is |
|---|---|
| Header | `alg` `EdDSA`, `typ` `altvr-physics+jwt`, `kid` the first 8 bytes of the public key's SHA-256, in hex (the Developer page shows it) |
| `aud` | `sq-world:` and your world's number, from its altvr.app address |
| `session` | The player's session: `scene.localUser.id` on their page, `roomSessionId` in altspace.js |
| `set` | What to change, by key. See [Every Setting](all-settings.md). Empty ends the one in force |
| `iat`, `exp` | Seconds since 1970, fractions allowed. At most 300 apart |
| `seq` | A whole number, higher than in the change before for that session. Servers that sign for the same session have to share the count |

## Hand it to the app

```js
const holder = new BS.GameObject("Signed");
const physics = await holder.AddComponent(new BS.PlayerPhysics());

const result = await physics.ApplySigned(grant);   // whether or not the component is enabled
if (!result.ok) console.warn("Not taken:", result.reason);
```

| `reason` | What it means |
|---|---|
| `not_allowed` | The world doesn't take signed changes |
| `malformed` | Not a signed change, or the wrong `alg` or `typ` |
| `unknown_key` | Not signed with a key of the world's owner that this player was given when they joined |
| `bad_signature` | Altered, or signed with another key |
| `wrong_world`, `wrong_session` | Made for another world or player |
| `too_long` | More than 300 seconds between `iat` and `exp` |
| `expired`, `not_yet` | By the room's clock, which every player shares |
| `out_of_order` | Its `seq` isn't above the last one taken |
| `bad_setting` | A key that can't change in play, or a value outside its limits. Nothing of it is applied |
| `no_clock` | The room's clock isn't ready, or the app hasn't looked your world up yet; try again in a moment |

One is in force at a time. It ends at `exp`, when a newer one is taken, or when the player's session ends. Send a new one before `exp` for what should last longer.

## Deciding on your server

**A server that signs whatever the page asks for is as open as *Any script*.** Decide by your own rules:

- **Best: a referee bot.** A bot made with [altspace.js](https://altvr.app/bots) joins the room like a player. It sees everyone's session and movement, so it can see the checkpoint, the pickup or the start line itself and sign without asking anyone's page.
- **Who is playing?** A page can send any session number. That doesn't matter for the change (it only works in the session it names), but it does for progress and scores. Check a [world role token](../javascript-api/world-roles.md), which says which account it is (`sub`, the same number a bot sees as `peer.userId`) and which player your page sees (`uid`, their `user.uid`).
- **Grants give abilities and never take them away.** An `enable_` setting in a grant has to be `true`; one with `false` is refused whole. The numbers can go either way within their limits, but a player's page delivers the change, so a player can always throw one away. Set the world's own settings on altvr.app to the slowest a player should be, and let signed changes give them more. A change that slows someone who doesn't want it will not hold.
- **Ten keys at most.** If your bot client IDs have more than ten signing keys, the app knows the ten set most recently.
- **Keep them short.** `exp` is the only end a player can't avoid.

### A referee bot

```js
import { createRoomClient } from 'altspace.js';
import { signPhysics } from './sign.js';

const world = 2411;
const { client } = await createRoomClient({ clientId: process.env.ALTSPACE_CLIENT_ID, displayName: 'Referee' });
await client.joinRoom({ roomId: 'https://my-race.worldspace.host' });

const pad = { x: 10, y: 0, z: 25, radius: 2 };
const nextBoost = new Map();

setInterval(() => {
  for (const peer of client.getPeers()) {
    if (peer.isLocal || !peer.roomSessionId) continue;
    const pose = client.transforms.view({ kind: 'participant', roomSessionId: peer.roomSessionId, transformKey: 'root' })
      ?.sample(Number.MAX_SAFE_INTEGER, 0);
    if (!pose) continue;

    const [x, , z] = pose.position;
    if (Math.hypot(x - pad.x, z - pad.z) > pad.radius) continue;
    if (Date.now() < (nextBoost.get(peer.roomSessionId) ?? 0)) continue;

    nextBoost.set(peer.roomSessionId, Date.now() + 15000);
    deliver(peer.roomSessionId, signPhysics({ world, session: peer.roomSessionId, set: { physics_move_speed: 12 }, seconds: 5 }));
  }
}, 100);
```

`deliver` is your own: a web socket the player's page opened to your server, for example. The grant is no secret, so any way that reaches the page will do.

## Changing or losing a key

- **Players get your keys when they join.** After **Replace signing key**, people already inside only accept the old one and new arrivals only the new one. To change without a break, make a key on a second client ID, sign each change with both until everyone has rejoined, then remove the first.
- **If a private key leaks,** remove it on the Developer page. People already in a room accept it until they leave.
- Revoking a client ID removes its key.
