using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BS
{
    /*
    #### Banter Player Physics
    Changes how the local player moves while it is enabled: gravity, speeds, jumping, the grapple and the abilities that
    can change in play (Settings > Every Setting in the docs). It works when the world's settings on altvr.app say
    "Scripts may change physics: Any script", or the world has no settings there; otherwise it does nothing and logs one
    warning. `ApplySigned` takes a change signed by the owner's server whenever the world takes signed changes.

    Local: it changes the player whose app runs it, and only there. With several, the one enabled last wins for a
    setting both change; when one ends, what was under it is back.

    **Properties**
    - `changes` - Settings by key, as an object (`{ physics_gravity: 1.6, enable_spider_man: true }`) or text (`physics_gravity=1.6;enable_spider_man=on`). A key that can't change in play, or a value outside its limits, is left out with a warning.

    **Methods**
    - `ApplySigned(grant)` - Hands a signed change to the app. Resolves with `{ ok, reason, expires }`.

    **Code Example**
    ```js
        const boost = new BS.GameObject("Boost");
        const physics = await boost.AddComponent(new BS.PlayerPhysics({ changes: { physics_move_speed: 12 } }));
        physics.changes = { physics_move_speed: 6 };
        await boost.SetActive(false); // the world's own values are back
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    [AddComponentMenu("BS/Player Physics")]
    public partial class BSPlayerPhysics : BSComponentBase
    {
        [Tooltip("Settings by key while this is enabled, for example: physics_gravity=1.6; physics_move_speed=6; enable_spider_man=on. See Every Setting in the docs.")]
        [See(initial = "")][SerializeField] internal string changes = "";

        /// <summary>
        /// The app's check of a signed change: the grant, then the answer as JSON ({"ok":..,"reason":..,"expires":..}).
        /// Null where nothing can check one (the SDK's Play Mode): every grant is then not_allowed.
        /// </summary>
        public static Func<string, string> SignedHandler;

        BSPhysicsChanges _changes = BSPhysicsChanges.None;
        // The settings object whose layers hold this one's changes, and its place there.
        BSSceneSettings _heldIn;
        object _handle;
        bool _started;
        static BSSceneSettings _warnedFor;

        /// <summary>What it changes now, all of it valid.</summary>
        public BSPhysicsChanges InPlayChanges => _changes;

        /// <summary>Whether its changes are in force for the local player.</summary>
        public bool InForce => _handle != null;

        internal override void StartStuff()
        {
            _started = true;
            SetLoadedIfNot();
            Read();
            Refresh();
        }

        internal override void UpdateStuff() { }

        internal override void DestroyStuff() => Release();

        void OnEnable()
        {
            if (_started) Refresh();
        }

        void OnDisable() => Release();

        // The world may only now have joined its room and learned what the site allows; a page reload gives the world a
        // new settings object. Either way what this holds has to follow.
        void Update()
        {
            if (!_started) return;
            var settings = scene.settings;
            bool allowed = settings != null && settings.ScriptsMayChangePhysics;
            if ((_handle != null) != (allowed && _changes.Count > 0) || (_handle != null && _heldIn != settings)) Refresh();
        }

        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            if (changedProperties == null || !changedProperties.Contains(PropertyName.changes)) return;
            Read();
            if (_started) Refresh();
        }

        void Read()
        {
            _changes = BSPhysicsChanges.ParseAny(changes, out var bad);
            foreach (var key in bad)
                Debug.LogWarning($"[PlayerPhysics] '{name}': \"{key}\" can't change in play, or not to that value. It is left out.", this);
        }

        /// <summary>Puts its changes in force, or takes them out, as the world and the component now are.</summary>
        void Refresh()
        {
            var settings = scene.settings;
            bool want = isActiveAndEnabled && settings != null && _changes.Count > 0;
            if (want && !settings.ScriptsMayChangePhysics)
            {
                want = false;
                if (_warnedFor != settings)
                {
                    _warnedFor = settings;
                    Debug.LogWarning($"[PlayerPhysics] '{name}' does nothing: {BSScene.NeedsAnyScript}. Use a BS Settings Zone, " +
                                     "or a change signed by your server (ApplySigned).", this);
                }
            }
            if (!want)
            {
                Release();
                return;
            }
            if (_handle != null && _heldIn == settings)
            {
                settings.PhysicsLayers.Set(_handle, _changes);
                return;
            }
            Release();
            _heldIn = settings;
            _handle = settings.PhysicsLayers.Add(BSPhysicsLayers.Source.Script, _changes);
        }

        void Release()
        {
            if (_handle != null && _heldIn != null) _heldIn.PhysicsLayers.Remove(_handle);
            _handle = null;
            _heldIn = null;
        }

        /// <summary>Visual Scripting's Set Player Physics: one setting changed, the rest as they are.</summary>
        public bool SetOne(string key, object value)
        {
            if (!BSPhysicsSetting.TryGet(key, out var setting) || !setting.TryRead(value, out _))
            {
                Debug.LogWarning($"[PlayerPhysics] '{name}': \"{key}\" can't change in play, or not to {value}.", this);
                return false;
            }
            var all = new List<KeyValuePair<string, object>>();
            foreach (var pair in _changes.Values)
                if (pair.Key != key) all.Add(new KeyValuePair<string, object>(pair.Key, Boxed(pair.Key, pair.Value)));
            all.Add(new KeyValuePair<string, object>(key, value));
            Store(BSPhysicsChanges.Read(all, out _));
            return true;
        }

        /// <summary>Visual Scripting's Clear Player Physics: one setting no longer changed by this.</summary>
        public void ClearOne(string key)
        {
            if (!_changes.TryGet(key ?? "", out _)) return;
            var all = new List<KeyValuePair<string, object>>();
            foreach (var pair in _changes.Values)
                if (pair.Key != key) all.Add(new KeyValuePair<string, object>(pair.Key, Boxed(pair.Key, pair.Value)));
            Store(BSPhysicsChanges.Read(all, out _));
        }

        static object Boxed(string key, float value) =>
            BSPhysicsSetting.TryGet(key, out var setting) && setting.IsSwitch ? (object)(value > 0.5f) : value;

        void Store(BSPhysicsChanges next)
        {
            _changes = next;
            changes = next.ToString();
            if (alreadyStarted) SyncProperties(true);
            if (_started) Refresh();
        }

        [Method]
        public string _ApplySigned(string grant)
        {
            string answer = null;
            var handler = SignedHandler;
            if (handler != null)
            {
                try { answer = handler(grant); }
                catch (Exception e) { Debug.LogException(e); }
            }
            // "Json|": the page's ParseMethodReturn hands it over as an object.
            return "Json" + MessageDelimiters.TERTIARY + (answer ?? SignedAnswer(false, "not_allowed", 0d));
        }

        /// <summary>What ApplySigned resolves with, as JSON.</summary>
        public static string SignedAnswer(bool ok, string reason, double expires) =>
            "{\"ok\":" + (ok ? "true" : "false") + ",\"reason\":\"" + (reason ?? "") + "\",\"expires\":" +
            expires.ToString("R", CultureInfo.InvariantCulture) + "}";
    }
}
