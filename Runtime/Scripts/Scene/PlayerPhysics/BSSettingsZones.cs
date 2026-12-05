using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS
{
    /// <summary>
    /// Runs the world's settings zones for the local player, in the app and in the SDK's Play Mode alike. A world scene's
    /// zones are copied the moment it has loaded, before any page code can reach them: moving, hiding or cloning one
    /// later, or a script making one, changes nothing. The player's head is what counts.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class BSSettingsZones : MonoBehaviour
    {
        static BSSettingsZones _instance;

        struct Captured
        {
            public BSZoneTracker.Zone Rules;
            public BSSettingsZone.Area Area;
        }

        // Each loaded world scene's zones, as they were when it loaded.
        readonly Dictionary<Scene, List<Captured>> _byScene = new Dictionary<Scene, List<Captured>>();
        BSSceneSettings _settings;
        bool _stale = true;
        BSZoneTracker _tracker;
        readonly List<BSSettingsZone.Area> _areas = new List<BSSettingsZone.Area>();
        Vector3 _head;
        Func<int, bool> _isInside;

        /// <summary>How many zones are in force for the world now.</summary>
        public static int Count => _instance != null ? _instance._areas.Count : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (_instance != null) return;
            var go = new GameObject("BS Settings Zones") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<BSSettingsZones>();
            // Scenes that were there before this (the SDK's Play Mode: the creator's own scene).
            for (int i = 0; i < SceneManager.sceneCount; i++) _instance.Capture(SceneManager.GetSceneAt(i));
        }

        void Awake() => _isInside = IsInside;

        void OnEnable()
        {
            WorldOrigin.Shifted += OnShifted;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        void OnDisable()
        {
            WorldOrigin.Shifted -= OnShifted;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _tracker?.Clear();
            _tracker = null;
            _areas.Clear();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Capture(scene);

        void OnSceneUnloaded(Scene scene)
        {
            if (_byScene.Remove(scene)) _stale = true;
        }

        void Capture(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || _byScene.ContainsKey(scene)) return;
            var found = new List<Captured>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var zone in root.GetComponentsInChildren<BSSettingsZone>(false))
                {
                    if (zone == null || !zone.enabled || !BSWorldScope.Contains(zone)) continue;
                    found.Add(new Captured { Rules = zone.CaptureRules(out var bad), Area = zone.CaptureArea() });
                    foreach (string key in bad)
                        Debug.LogWarning($"[SettingsZone] '{zone.name}': \"{key}\" can't change in play, or not to that value. It is left out.", zone);
                }
            }
            if (found.Count == 0) return;
            _byScene[scene] = found;
            _stale = true;
            Debug.Log($"[SettingsZone] {found.Count} in '{scene.name}'.");
        }

        void Update()
        {
            var settings = BSScene.Current?.settings;
            if (settings != _settings || _stale) Rebuild(settings);
            if (settings == null || settings.isDestroying || _areas.Count == 0) return;
            _head = BSLargeWorld.LocalPlayerPosition;
            _tracker.Step(_isInside, Time.realtimeSinceStartupAsDouble);
        }

        // Another world, a page reload or a scene coming or going: the zones start again on the settings in force.
        void Rebuild(BSSceneSettings settings)
        {
            _tracker?.Clear();
            _tracker = null;
            _areas.Clear();
            _settings = settings;
            _stale = false;
            if (settings == null) return;
            _tracker = new BSZoneTracker(settings.PhysicsLayers);
            foreach (var scene in _byScene.Values)
            {
                foreach (var captured in scene)
                {
                    var rules = captured.Rules;
                    _tracker.Add(new BSZoneTracker.Zone
                    {
                        Changes = rules.Changes, Applies = rules.Applies, Seconds = rules.Seconds, Cooldown = rules.Cooldown, Group = rules.Group,
                    });
                    _areas.Add(captured.Area);
                }
            }
        }

        bool IsInside(int index) => _areas[index].Contains(_head);

        // The world moves its content by this much, and the zones' copies are no longer part of it.
        void OnShifted(Vector3 delta)
        {
            for (int i = 0; i < _areas.Count; i++) _areas[i] = _areas[i].Moved(delta);
            foreach (var scene in _byScene.Values)
                for (int i = 0; i < scene.Count; i++)
                    scene[i] = new Captured { Rules = scene[i].Rules, Area = scene[i].Area.Moved(delta) };
        }
    }
}
