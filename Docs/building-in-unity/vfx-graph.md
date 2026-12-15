# VFX Graph

Worlds can use Unity's VFX Graph for GPU particle effects: thousands of particles, collisions against depth, trails and effects driven by events. It runs on PC and on Quest 3 (Vulkan with compute shaders). The SDK brings the package (`com.unity.visualeffectgraph`), so there is nothing to install.

VFX Graph is for **worlds only**. Inventory objects and custom avatars can't carry a Visual Effect; use a Particle System there.

## Adding an effect

1. **Assets > Create > Visual Effects > Visual Effect Graph**, then open it and build the effect.
2. Drag the `.vfx` asset into the scene. Unity adds a GameObject with a **Visual Effect** component.
3. Build and publish as usual. The effect's compiled shaders travel in the world bundle.

If a `.vfx` asset shows no preview or is tiny on disk after you updated the SDK, right-click it and choose **Reimport**: an effect imported while the package was missing stays empty until it is imported again.

## Driving it from Visual Scripting

The **Visual Effect** node set is available in script graphs:

| What | Nodes |
|---|---|
| Start and stop | `Play`, `Stop`, `Reinit`, `pause`, `playRate`, `AdvanceOneFrame` |
| Events | `SendEvent` (by name or id, with or without a `VFXEventAttribute`), `CreateVFXEventAttribute`, `initialEventName` |
| Exposed properties | `SetFloat`, `SetInt`, `SetUInt`, `SetBool`, `SetVector2/3/4`, `SetMatrix4x4`, `SetTexture`, `SetMesh`, `SetSkinnedMeshRenderer`, `SetGradient`, `SetAnimationCurve`, the matching `Get` and `Has` nodes, `ResetOverride` |
| Reading state | `aliveParticleCount`, `culled`, `HasAnySystemAwake`, `HasSystem`, `GetSystemNames`, `GetOutputEventNames` |
| Seeds and assets | `startSeed`, `resetSeedOnPlay`, `visualEffectAsset` |
| Event payloads | `VFXEventAttribute`: `SetFloat`, `SetVector3`, `SetBool` and the other `Set`, `Get` and `Has` nodes |

A very large `playRate` (a million or more) makes the effect stop emitting until you call `Reinit`; it doesn't slow the world.

Not available: `Simulate` (it can run any number of steps in one call) and `VFXManager`, which sets VFX timing for the whole app.

**Property Binders are not supported.** The binder components (`VFX Property Binder` and its binders) are app scripts, and the world check refuses a bundle that carries them. Set the properties from a script graph instead, for example `SetVector3` with a target's position every frame.

## Cost

Measured on Quest 3 in an empty scene, at 72 Hz (a 13.9 ms frame), as extra GPU time per frame:

| Effect | Live particles | Extra GPU time |
|---|---|---|
| A small looping effect | ~60 | 0.2 ms |
| A firework burst | 100-200 | 0.4 ms |
| A 10,000-particle effect | ~9,800 | 2.3 ms |

Cost grows with live particles, overdraw (large, transparent particles that cover the view) and the number of effects playing. Keep **Capacity** no higher than the effect needs, set tight **Bounds** so effects out of view are culled, and test on a Quest before you publish. Quest 2 has not been measured.
