using System;
using System.Collections.Generic;

namespace BS
{
    /// <summary>
    /// Which settings zones are in force for the local player. Fed once a frame with whether the player is inside each;
    /// the zones, their shapes and their rules are copied when the world loads and never change.
    /// </summary>
    public sealed class BSZoneTracker
    {
        public enum Applies { WhileInside, ForATime, UntilAnother }

        public sealed class Zone
        {
            public BSPhysicsChanges Changes = BSPhysicsChanges.None;
            public Applies Applies;
            public float Seconds = 5f, Cooldown;
            public string Group = "";

            internal bool Inside;
            internal object Handle;
            internal double EndsAt, ReadyAt = double.NegativeInfinity;
        }

        readonly BSPhysicsLayers _layers;
        readonly List<Zone> _zones = new List<Zone>();

        public BSZoneTracker(BSPhysicsLayers layers) => _layers = layers ?? throw new ArgumentNullException(nameof(layers));

        public IReadOnlyList<Zone> Zones => _zones;
        public bool IsActive(Zone zone) => zone.Handle != null;

        public void Add(Zone zone) => _zones.Add(zone);

        /// <summary>The world has gone: all of them end.</summary>
        public void Clear()
        {
            foreach (var zone in _zones) End(zone);
            _zones.Clear();
        }

        /// <param name="inside">Whether the player is inside the zone at that index.</param>
        /// <param name="now">Seconds that only go forward.</param>
        public void Step(Func<int, bool> inside, double now)
        {
            for (int i = 0; i < _zones.Count; i++)
            {
                var zone = _zones[i];
                bool was = zone.Inside;
                zone.Inside = inside(i);
                bool entered = zone.Inside && !was;

                switch (zone.Applies)
                {
                    case Applies.WhileInside:
                        if (entered) Begin(zone);
                        else if (!zone.Inside) End(zone);
                        break;
                    case Applies.ForATime:
                        if (zone.Handle != null && now >= zone.EndsAt) End(zone);
                        // Standing in one that has just ended does not begin it again: it takes another entrance.
                        if (entered && zone.Handle == null && now >= zone.ReadyAt)
                        {
                            Begin(zone);
                            zone.EndsAt = now + Math.Max(0f, zone.Seconds);
                            zone.ReadyAt = now + Math.Max(0f, Math.Max(zone.Seconds, zone.Cooldown));
                        }
                        break;
                    case Applies.UntilAnother:
                        if (!entered) break;
                        foreach (var other in _zones)
                            if (other != zone && other.Applies == Applies.UntilAnother && other.Group == zone.Group) End(other);
                        if (zone.Changes.Count > 0) Begin(zone);
                        break;
                }
            }
        }

        void Begin(Zone zone)
        {
            if (zone.Handle == null) zone.Handle = _layers.Add(BSPhysicsLayers.Source.Zone, zone.Changes);
        }

        void End(Zone zone)
        {
            if (zone.Handle == null) return;
            _layers.Remove(zone.Handle);
            zone.Handle = null;
        }
    }
}
