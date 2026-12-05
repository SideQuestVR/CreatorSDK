using System;
using System.Collections.Generic;

namespace BS
{
    /// <summary>
    /// What is in force over the world's own settings. Zones lie under scripts, and scripts under a signed change; among
    /// zones, or among scripts, the one that began last is on top. For each setting the topmost that has it wins, and
    /// when that one ends the next is back.
    /// </summary>
    public sealed class BSPhysicsLayers
    {
        public enum Source { Zone, Script, Signed }

        sealed class Layer
        {
            public Source Source;
            public BSPhysicsChanges Changes;
        }

        // Bottom first.
        readonly List<Layer> _layers = new List<Layer>();
        readonly Dictionary<string, float> _effective = new Dictionary<string, float>(StringComparer.Ordinal);

        /// <summary>The keys whose value over the world's own changed. Raised once for each change made here.</summary>
        public event Action<IReadOnlyList<string>> Changed;

        /// <summary>The value in force over the world's own, if any.</summary>
        public bool TryGet(string key, out float value) => _effective.TryGetValue(key, out value);

        public int Count => _layers.Count;

        /// <summary>Begins one, on top of its own kind. The answer stands for it in <see cref="Set"/> and <see cref="Remove"/>.</summary>
        public object Add(Source source, BSPhysicsChanges changes)
        {
            var layer = new Layer { Source = source, Changes = changes ?? BSPhysicsChanges.None };
            int at = _layers.Count;
            while (at > 0 && _layers[at - 1].Source > source) at--;
            _layers.Insert(at, layer);
            Resolve();
            return layer;
        }

        /// <summary>Gives one other changes, in its place.</summary>
        public void Set(object handle, BSPhysicsChanges changes)
        {
            if (!(handle is Layer layer) || !_layers.Contains(layer)) return;
            layer.Changes = changes ?? BSPhysicsChanges.None;
            Resolve();
        }

        public void Remove(object handle)
        {
            if (handle is Layer layer && _layers.Remove(layer)) Resolve();
        }

        public void RemoveAll(Source source)
        {
            if (_layers.RemoveAll(layer => layer.Source == source) > 0) Resolve();
        }

        public void Clear()
        {
            if (_layers.Count == 0) return;
            _layers.Clear();
            Resolve();
        }

        void Resolve()
        {
            var now = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var layer in _layers)
                foreach (var pair in layer.Changes.Values) now[pair.Key] = pair.Value;

            var changed = new List<string>();
            foreach (var setting in BSPhysicsSetting.All)
            {
                bool was = _effective.TryGetValue(setting.Key, out float before), @is = now.TryGetValue(setting.Key, out float after);
                if (was != @is || (was && !before.Equals(after))) changed.Add(setting.Key);
            }
            if (changed.Count == 0) return;
            _effective.Clear();
            foreach (var pair in now) _effective.Add(pair.Key, pair.Value);
            Changed?.Invoke(changed);
        }
    }
}
