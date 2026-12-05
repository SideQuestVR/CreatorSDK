using System;
using System.Collections.Generic;

namespace BS
{
    /// <summary>
    /// A setting that a zone, a BS Player Physics component or a signed change may change while people play, by the name
    /// altvr.app gives it. The API's WorldSpaceSettings.ts and BSSceneSettings have the same defaults and limits.
    /// </summary>
    public sealed class BSPhysicsSetting
    {
        public readonly string Key, Label;
        public readonly bool IsSwitch;
        /// <summary>A switch is 1 (on) or 0 (off).</summary>
        public readonly float Default, Min, Max;

        BSPhysicsSetting(string key, string label, bool isSwitch, float @default, float min, float max)
        {
            Key = key;
            Label = label;
            IsSwitch = isSwitch;
            Default = @default;
            Min = min;
            Max = max;
        }

        const float PhysicsMax = 10000f, DistanceMax = 1000000f;

        static BSPhysicsSetting Switch(string key, string label, bool on) => new BSPhysicsSetting(key, label, true, on ? 1f : 0f, 0f, 1f);
        static BSPhysicsSetting Number(string key, string label, float @default, float min = 0f, float max = PhysicsMax) =>
            new BSPhysicsSetting(key, label, false, @default, min, max);

        public static readonly IReadOnlyList<BSPhysicsSetting> All = new[]
        {
            Switch("enable_teleport", "Teleport", true),
            Number("teleport_max_range", "Teleport Range", 0f, 0f, 100f),
            Switch("enable_run", "Run", true),
            Switch("enable_jump", "Jump", true),
            Switch("enable_crouch", "Crouch", true),
            Switch("enable_grab", "Grab", true),
            Switch("enable_force_grab", "Distance Grab", true),
            Switch("enable_spider_man", "Grapple", false),
            Switch("enable_bird_flight", "Wing Flight", true),
            Number("physics_gravity", "Gravity", 9.8f, -100f, 100f),
            Number("physics_move_speed", "Walking Speed", 3.25f),
            Number("physics_move_acceleration", "Walking Acceleration", 4.6f, 2.2f),
            Number("physics_air_control_speed", "Air Control Speed", 2.4f),
            Number("physics_air_control_acceleration", "Air Control Acceleration", 6f),
            Number("physics_drag", "Drag", 0f),
            Number("physics_jump_strength", "Jump Strength", 1f),
            Number("physics_hand_position_strength", "Hand Strength", 1f),
            Number("physics_hand_rotation_strength", "Hand Turning Strength", 1f),
            Number("physics_hand_springiness", "Hand Springiness", 10f, 0.01f),
            Number("physics_grapple_range", "Grapple Range", 512f, 0f, DistanceMax),
            Number("physics_grapple_reel_speed", "Grapple Reel Speed", 1f),
            Number("physics_grapple_springiness", "Grapple Springiness", 10f, 0.01f),
            Switch("physics_gorilla_mode", "Gorilla Movement", false),
        };

        static readonly Dictionary<string, BSPhysicsSetting> ByKey = Index();

        static Dictionary<string, BSPhysicsSetting> Index()
        {
            var index = new Dictionary<string, BSPhysicsSetting>(StringComparer.Ordinal);
            foreach (var setting in All) index.Add(setting.Key, setting);
            return index;
        }

        public static bool TryGet(string key, out BSPhysicsSetting setting)
        {
            setting = null;
            return key != null && ByKey.TryGetValue(key, out setting);
        }

        /// <summary>The value as it is kept, or false for one of the wrong type or outside the limits. A switch takes only a bool.</summary>
        public bool TryRead(object value, out float read)
        {
            read = 0f;
            if (IsSwitch)
            {
                if (!(value is bool on)) return false;
                read = on ? 1f : 0f;
                return true;
            }
            double number;
            switch (value)
            {
                case double d: number = d; break;
                case float f: number = f; break;
                case long l: number = l; break;
                case int i: number = i; break;
                default: return false;
            }
            read = (float)number;
            // Compared as floats, so a limit that has no exact float is inside its own range. False for NaN.
            return read >= Min && read <= Max;
        }
    }
}
