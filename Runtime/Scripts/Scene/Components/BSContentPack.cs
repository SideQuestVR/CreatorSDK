using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace BS
{
    /// <summary>When a <see cref="BSContentPack"/> loads its prefab.</summary>
    public enum ContentPackLoadWhen
    {
        /// <summary>As soon as the world has opened, in the background.</summary>
        WorldOpened = 0,
        /// <summary>When the player's head is inside one of this object's colliders.</summary>
        PlayerInside = 1,
        /// <summary>When the player's head is within <c>distance</c> of this object.</summary>
        PlayerNear = 2,
        /// <summary>Only when <c>Load()</c> is called.</summary>
        Called = 3,
    }

    /// <summary>When a <see cref="BSContentPack"/> lets its prefab go again.</summary>
    public enum ContentPackUnloadWhen
    {
        /// <summary>It stays until the player leaves the world or <c>Unload()</c> is called.</summary>
        Never = 0,
        /// <summary><c>unloadDelay</c> seconds after the player has left the collider or gone out of range.</summary>
        PlayerAway = 1,
    }

    /*
    #### Banter Content Pack
    Loads a prefab from an asset bundle after the world has opened, so the world itself can stay small and open fast,
    and its content can be replaced by uploading a new bundle without building the world again. The world's loading
    screen never waits for a content pack, and a pack that fails to load doesn't stop the world.

    The prefab appears under a child of this object named Content. Load it when the world opens, when the player walks into this
    object's colliders, when the player comes near, or only when `Load()` is called. Unloading removes the prefab and
    frees what it used (once no other pack uses the same bundle).

    Content in a pack is local to each player and loads at a different moment for each of them: don't put networked
    objects (synced objects, held props) in it. Baked lighting from the world doesn't reach it; light it with light
    probes or realtime lights.

    **Properties**
    - `windowsUrl` - The bundle for Windows.
    - `androidUrl` - The bundle for Android (Quest).
    - `prefabPath` - The prefab in the bundle, as Unity names it (lower case, e.g. `assets/props/lamp.prefab`). Empty takes the first prefab.
    - `loadWhen` - 0 when the world has opened, 1 when the player is inside one of this object's colliders, 2 when the player is within `distance`, 3 only when `Load()` is called.
    - `distance` - For `loadWhen` 2: how near the player has to come, in metres.
    - `unloadWhen` - 0 never, 1 `unloadDelay` seconds after the player has left the colliders or gone further than `distance` (only with `loadWhen` 1 or 2).
    - `unloadDelay` - For `unloadWhen` 1: how long the player has to be away, in seconds.
    - `state` - Read only: "waiting", "loading", "loaded", "failed" or "unloaded".

    **Methods**
    - `Load()` - Load the prefab now, whatever `loadWhen` says.
    - `Unload()` - Remove the prefab. It loads again when its `loadWhen` next applies, or on `Load()`.

    **Code Example**
    ```js
        const pack = await new BS.GameObject("Furniture").AddComponent(new BS.ContentPack({
            windowsUrl: "https://example.com/furniture_windows.banter",
            androidUrl: "https://example.com/furniture_android.banter",
            loadWhen: 3
        }));
        pack.Load();
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    [AddComponentMenu("BS/Content Pack")]
    public partial class BSContentPack : BSComponentBase
    {
        public const string StateWaiting = "waiting";
        public const string StateLoading = "loading";
        public const string StateLoaded = "loaded";
        public const string StateFailed = "failed";
        public const string StateUnloaded = "unloaded";

        const float CheckInterval = 0.25f;
        // Coming back within this much more than `distance` doesn't count as having left.
        const float LeaveMargin = 1.1f;

        [Tooltip("The bundle for Windows.")]
        [See(initial = "")][SerializeField] internal string windowsUrl = "";

        [Tooltip("The bundle for Android (Quest).")]
        [See(initial = "")][SerializeField] internal string androidUrl = "";

        [Tooltip("The prefab in the bundle, as Unity names it (lower case, e.g. assets/props/lamp.prefab). Empty takes the first prefab.")]
        [See(initial = "")][SerializeField] internal string prefabPath = "";

        [Tooltip("When the prefab loads. The world's loading screen never waits for it.")]
        [ShowAsEnum(typeof(ContentPackLoadWhen))]
        [See(initial = "0")][SerializeField] internal int loadWhen = (int)ContentPackLoadWhen.WorldOpened;

        [Tooltip("Player Near only: how near the player has to come, in metres.")]
        [See(initial = "20")][SerializeField] internal float distance = 20f;

        [Tooltip("When the prefab goes again. Player Away works with Player Inside and Player Near.")]
        [ShowAsEnum(typeof(ContentPackUnloadWhen))]
        [See(initial = "0")][SerializeField] internal int unloadWhen = (int)ContentPackUnloadWhen.Never;

        [Tooltip("Player Away: how long the player has to be away before the prefab goes, in seconds.")]
        [HideWhen(nameof(unloadWhen), ContentPackUnloadWhen.Never)]
        [See(initial = "5")][SerializeField] internal float unloadDelay = 5f;

        [Tooltip("Read only: waiting, loading, loaded, failed or unloaded.")]
        [See(initial = "\"waiting\"")][SerializeField] internal string state = StateWaiting;

        [Tooltip("The prefab the Builder's Build Content Packs makes this pack's bundles from. Kept by id, so the world's own build doesn't include it.")]
        [PrefabByGuid][SerializeField] internal string sourcePrefab = "";

        [Tooltip("Shown until the prefab has loaded, and again once it has gone. Optional.")]
        public GameObject placeholder;

        [Tooltip("Raised when the prefab has appeared.")]
        public UnityEvent onLoaded = new UnityEvent();

        [Tooltip("Raised when the prefab could not be loaded.")]
        public UnityEvent onFailed = new UnityEvent();

        [Tooltip("Raised when the prefab has been removed.")]
        public UnityEvent onUnloaded = new UnityEvent();

        string _state = StateWaiting;
        GameObject _content;
        // Load() and Unload() override loadWhen until the condition changes again.
        bool _calledLoad;
        bool _calledUnload;
        bool _wasWanted;
        // The first check takes the condition as it finds it, so a Load() or Unload() from before the world opened stays.
        bool _checkedOnce;
        float _nextCheck;
        float _awaySince = -1f;
        bool _warnedNoCollider;
        readonly List<Collider> _colliders = new List<Collider>();

        /// <summary>The setting as the pack uses it: an unknown number (a page can write anything) loads when the world opens.</summary>
        public ContentPackLoadWhen EffectiveLoadWhen =>
            loadWhen >= 0 && loadWhen <= (int)ContentPackLoadWhen.Called ? (ContentPackLoadWhen)loadWhen : ContentPackLoadWhen.WorldOpened;

        public ContentPackUnloadWhen EffectiveUnloadWhen =>
            unloadWhen == (int)ContentPackUnloadWhen.PlayerAway ? ContentPackUnloadWhen.PlayerAway : ContentPackUnloadWhen.Never;

#if UNITY_EDITOR
        /// <summary>SDK Play mode: the pack's local build (Windows and Android URLs) to load instead of its URLs, or null.</summary>
        internal static Func<BSContentPack, (string windows, string android)?> LocalBuildFor;
#endif

        /// <summary>The prefab's GUID in the project; empty when none is set.</summary>
        internal string SourcePrefabGuid => sourcePrefab ?? "";

        /// <summary>The prefab's copy while loading or loaded; null otherwise.</summary>
        public GameObject Content => _content;

        internal override void StartStuff()
        {
            // Never holds the space's load: the pack waits for the world to open by itself.
            SetLoadedIfNot();
            if (placeholder != null) placeholder.SetActive(true);
        }

        internal override void UpdateStuff() { }

        internal override void DestroyStuff()
        {
            // Going away: the placeholder isn't shown again.
            if (_content != null) Destroy(_content);
            _content = null;
        }

        void OnEnable()
        {
            // Time spent disabled doesn't count as away.
            _awaySince = -1f;
            _nextCheck = 0f;
        }

        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            // Read only: put back what the pack knows.
            if (state != _state)
            {
                state = _state;
                if (alreadyStarted) SyncProperties(true);
            }
            // New bundle or prefab: a failed pack tries again. A loaded one keeps its prefab until it next loads.
            if (_state == StateFailed && (changedProperties.Contains(PropertyName.windowsUrl)
                || changedProperties.Contains(PropertyName.androidUrl) || changedProperties.Contains(PropertyName.prefabPath)))
                SetState(StateWaiting);
            _nextCheck = 0f;
        }

        [Method]
        public void _Load()
        {
            _calledLoad = true;
            _calledUnload = false;
            _nextCheck = 0f;
            if (_state == StateFailed) SetState(StateWaiting);
        }

        [Method]
        public void _Unload()
        {
            _calledUnload = true;
            _calledLoad = false;
            Drop(StateUnloaded);
        }

        void Update()
        {
            if (!alreadyStarted || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + CheckInterval;
            // A bundle made before the world has opened would hold its loading screen.
            if (!scene.loaded) return;

            // The prefab was destroyed by something else: counts as unloaded.
            if (_state == StateLoaded && _content == null)
            {
                _calledLoad = false;
                Drop(StateUnloaded);
            }

            var wanted = Wanted(out var away);
            if (!_checkedOnce)
            {
                _checkedOnce = true;
                _wasWanted = wanted;
            }
            // A changed condition ends what Load() or Unload() asked for.
            else if (wanted != _wasWanted)
            {
                _wasWanted = wanted;
                _calledLoad = _calledUnload = false;
                // A failed load is tried again when the condition next asks for it.
                if (wanted && _state == StateFailed) SetState(StateWaiting);
            }
            if (_calledUnload) return;
            if ((wanted || _calledLoad) && _content == null && _state != StateFailed)
            {
                StartLoad();
                return;
            }
            if (_content == null || _calledLoad || EffectiveUnloadWhen != ContentPackUnloadWhen.PlayerAway) return;
            if (!away)
            {
                _awaySince = -1f;
                return;
            }
            if (_awaySince < 0f) _awaySince = Time.unscaledTime;
            if (Time.unscaledTime - _awaySince >= Mathf.Max(0f, unloadDelay)) Drop(StateUnloaded);
        }

        /// <summary>Whether loadWhen asks for the prefab now; <paramref name="away"/>: the player has left (for unloadWhen).</summary>
        bool Wanted(out bool away)
        {
            away = false;
            switch (EffectiveLoadWhen)
            {
                case ContentPackLoadWhen.WorldOpened:
                    return true;
                case ContentPackLoadWhen.PlayerInside:
                {
                    var inside = PlayerInside(BSLargeWorld.LocalPlayerPosition);
                    away = !inside;
                    return inside;
                }
                case ContentPackLoadWhen.PlayerNear:
                {
                    var range = Mathf.Max(0f, distance);
                    var d = Vector3.Distance(transform.position, BSLargeWorld.LocalPlayerPosition);
                    away = d > range * LeaveMargin;
                    return d <= range;
                }
                default:
                    return false;
            }
        }

        bool PlayerInside(Vector3 p)
        {
            var any = false;
            GetComponents(_colliders);
            foreach (var c in _colliders)
            {
                if (c == null || !c.enabled) continue;
                any = true;
                if (!c.bounds.Contains(p)) continue;
                // ClosestPoint needs a convex shape; a concave mesh counts by its bounds.
                if (c is MeshCollider mesh && !mesh.convex) return true;
                if ((c.ClosestPoint(p) - p).sqrMagnitude < 1e-6f) return true;
            }
            if (!any && !_warnedNoCollider)
            {
                _warnedNoCollider = true;
                Debug.LogWarning($"[ContentPack] '{BSLoadGate.Printable(name)}' loads when the player is inside, but has no collider.");
            }
            return false;
        }

        void StartLoad()
        {
            _awaySince = -1f;
            _content = new GameObject("Content");
            _content.transform.SetParent(transform, false);
            // Set before their Start, which is when they load what they were given.
            var bundle = _content.AddComponent<BSAssetBundle>();
            bundle.windowsUrl = windowsUrl ?? "";
            bundle.androidUrl = androidUrl ?? "";
#if UNITY_EDITOR
            var local = LocalBuildFor?.Invoke(this);
            if (local.HasValue)
            {
                bundle.windowsUrl = local.Value.windows;
                bundle.androidUrl = local.Value.android;
                Debug.Log($"[ContentPack] '{BSLoadGate.Printable(name)}' loads its local build (SDK Play mode).");
            }
#endif
            var item = _content.AddComponent<BSKitItem>();
            item.fromOwnBundle = true;
            item.path = string.IsNullOrWhiteSpace(prefabPath) ? BSKitItem.FirstPrefabPath : prefabPath.Trim().ToLowerInvariant();
            var content = _content;
            item.loaded.AddListener((success, message) => ItemLoaded(content, success, message));
            SetState(StateLoading);
        }

        void ItemLoaded(GameObject content, bool success, string message)
        {
            if (this == null || content != _content) return;
            if (!success)
            {
                Debug.LogWarning($"[ContentPack] '{BSLoadGate.Printable(name)}' failed: {BSLoadGate.Printable(message)}");
                DropContent();
                SetState(StateFailed);
                onFailed?.Invoke();
                return;
            }
            if (placeholder != null) placeholder.SetActive(false);
            SetState(StateLoaded);
            onLoaded?.Invoke();
        }

        void Drop(string newState)
        {
            var had = _state == StateLoaded;
            DropContent();
            SetState(newState);
            if (had) onUnloaded?.Invoke();
        }

        void DropContent()
        {
            if (_content != null) Destroy(_content);
            _content = null;
            _awaySince = -1f;
            if (placeholder != null) placeholder.SetActive(true);
        }

        void SetState(string value)
        {
            if (_state == value && state == value) return;
            _state = state = value;
            if (alreadyStarted) SyncProperties(true);
        }
    }
}
