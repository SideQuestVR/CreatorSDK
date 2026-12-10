# Encrypted Bundles

An encrypted bundle is one `.bee` file that holds one prefab for both Windows and Quest. Each player downloads only their own platform's part of it. The file is encrypted, and the app checks what's inside before any of it is used.

Inventory objects and snippets load encrypted bundles. Your world itself is built the same way when you publish it.

| Used by | How the file is made | Where it lives |
|---|---|---|
| [Inventory objects](inventory-objects.md) | The Builder's **Inventory** tab builds it | It uploads the file to your account for you |
| [Snippets](snippets.md) | The Builder's **Snippet bundles** tab builds it | You host it, and put its address in the snippet's `asset` |

## Building a Snippet Bundle

1. **Make a prefab** and save it. A bundle holds exactly one prefab.
2. **Open the Builder** (**Creator SDK > Builder**) and pick the **Snippet bundles** tab. Right-clicking the prefab in the Project window and choosing **BS > Build Snippet Bundle** opens it there with the prefab picked.
3. **Pick the prefab** (or drop it on the field) and press **Build**.
4. **Find the file** in the `SnippetBundles` folder beside `Assets`, named after the prefab: `lamp-1a2b3c4d.bee`. **Show folder** opens it.

Each build takes a few minutes: Unity switches to Android and back while it builds, and scripts reload when it's done. Both **Android** and **Windows** Build Support have to be installed (see [Installation](../getting-started/installation.md)).

Building the same prefab again replaces its file under the same name, so the copy you host can be replaced without changing any snippet.

## Hosting

- **Use an https address**, and keep the `.bee` at the end of the file name. That name is how the app tells an encrypted bundle from a plain one.
- **To update a file**, upload the new build over the old one. A player who already has it notices the new one the next time they load it, at most every 5 minutes: by your host's `ETag` or `Last-Modified` header, or, without either, by a change in the file's size. Players already in the world keep what they loaded until they join again. A new file name is picked up at once.
- Players keep a downloaded file and load it from their own storage next time, as long as it hasn't changed.

## In Snippets

Give the snippet's `asset` the `.bee` file's address:

```html
<bs-snippet name="lamp" title="Lamp" asset="https://example.com/lamp-1a2b3c4d.bee" position="0 0 2"></bs-snippet>
```

It loads like any asset snippet: the prefab appears under the snippet's object, and removing the snippet removes it.

**Older snippets still work.** An `asset` whose file name doesn't end in `.bee` is loaded as a plain asset bundle, as before. A plain asset bundle only loads on the platform it was built for, so a snippet built for Windows shows nothing on Quest. Build those prefabs again as snippet bundles and change the snippet's `asset` to the new file.

## What Can Be In One

Snippet bundles are checked like the rest of your world. Inventory objects follow their own, stricter list: see [What It Can Be Made Of](inventory-objects.md#what-it-can-be-made-of).
