# Encrypted Bundles

An encrypted bundle is one `.bee` file that holds one prefab for both Windows and Quest. Each player downloads only their own platform's part of it. The file is encrypted, and the app checks what's inside before any of it is used.

Inventory objects, content packs and snippets all load encrypted bundles. Your world itself is built the same way when you publish it.

| Used by | How the file is made | Where it lives |
|---|---|---|
| [Inventory objects](inventory-objects.md) | The **Inventory Builder** builds it | It uploads the file to your account for you |
| [Content packs](../components/special.md#contentpack) | **Build content packs** in the Builder's **Content packs** section | You host it, and paste its address into the pack's **Url** |
| [Snippets](snippets.md) | The same build as a content pack | You host it, and put its address in the snippet's `asset` |

## Building One

1. **Make a prefab** and save it. A bundle holds exactly one prefab.
2. **Open the Builder** (**Creator SDK > World Builder**) and find its **Content packs** section.
3. **Drop the prefab** on the prefab field there and press **Build prefab**. Right-clicking the prefab in the Project window and choosing **BS > Build Content Pack** opens the Builder with it picked. Content packs in an open scene are built with **Build content packs**.
4. **Find the file** in the `ContentPacks` folder beside `Assets`, named after the prefab: `lamp-1a2b3c4d.bee`.

Each build takes a few minutes: Unity switches to Android and back while it builds, and scripts reload when it's done. Both **Android** and **Windows** Build Support have to be installed (see [Installation](../getting-started/installation.md)).

**Updating:** the Content packs section marks the prefabs that have changed since their build. **Rebuild changed prefabs** builds them again under the same file names.

## Hosting

- **Use an https address**, and keep the `.bee` at the end of the file name. Snippets go by that name to tell an encrypted bundle from a plain one.
- **To update a file**, upload the new build over the old one. A player who already has it notices the new one the next time they load it, at most every 5 minutes: by your host's `ETag` or `Last-Modified` header, or, without either, by a change in the file's size. Players already in the world keep what they loaded until they join again. A new file name is picked up at once.
- Players keep a downloaded file and load it from their own storage next time, as long as it hasn't changed.

## In Snippets

Give the snippet's `asset` the `.bee` file's address:

```html
<bs-snippet name="lamp" title="Lamp" asset="https://example.com/lamp-1a2b3c4d.bee" position="0 0 2"></bs-snippet>
```

The prefab loads once the world has opened (the loading screen doesn't wait for it) and appears under a child named `Content` of the snippet's object. If it fails to load, the Console says why and the world carries on.

**Older snippets still work.** An `asset` whose file name doesn't end in `.bee` is loaded as a plain asset bundle, as before. A plain asset bundle only loads on the platform it was built for, so a snippet built for Windows shows nothing on Quest. Build those prefabs again as encrypted bundles and change the snippet's `asset` to the new file.

## What Can Be In One

Content packs and snippets are checked like the rest of your world. Inventory objects follow their own, stricter list: see [What It Can Be Made Of](inventory-objects.md#what-it-can-be-made-of).
