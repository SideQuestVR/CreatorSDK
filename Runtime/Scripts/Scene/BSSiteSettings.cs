using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The settings a world's owner chose for it on altvr.app, by the names the website's API gives them. The app hands
    /// them over as it joins the world's room (<see cref="BSSceneSettings.ApplySite"/>). The list is sparse: a setting
    /// that isn't in it has its default. The API's WorldSpaceSettings.ts repeats the names, defaults and limits.
    /// </summary>
    /// <remarks>
    /// Every setting a page's SetSettings sends is on the site, apart from ones that aren't rules for players: the
    /// spawn point, how much colour avatars keep, the locks (nothing in the world changes the site's values anyway), the A-Frame pose extras and
    /// Visual Scripting acceleration. Guests, capacity and object spawning are the site's own switches, which the
    /// server checks, so a world's own values for those still apply as well.
    /// </remarks>
    public static class BSSiteSettings
    {
        public const string MegaphoneModerators = "moderators";
        public const string MegaphoneVolumes = "volumes";
        public const string MegaphoneEveryone = "everyone";

        // By their SetSettings names. Case is ignored so that BSSettings' property names (enableTeleport) match too;
        // the locks' (isMegaphoneLocked, isCustomAvatarsLocked) don't, so the custom avatar ones are listed by both.
        static readonly HashSet<string> Owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SettingsMap.CustomAvatarsAllowed, SettingsMap.CustomAvatarsLocked, "isCustomAvatarsLocked",
            SettingsMap.CustomAvatarScriptingAllowed, SettingsMap.CustomAvatarScriptingLocked, "isCustomAvatarScriptingLocked",
            SettingsMap.PhysicsFreeFallAngularDrag,
            SettingsMap.EnableTeleport, SettingsMap.TeleportMaxRange, SettingsMap.EnableRun, SettingsMap.EnableForceGrab,
            SettingsMap.EnableSpiderMan, SettingsMap.EnableBirdFlight, SettingsMap.EnableNametags, SettingsMap.EnableRadar,
            SettingsMap.EnableHandHold, SettingsMap.EnableAvatars, SettingsMap.EnableUserUICollider,
            SettingsMap.EnableBrowserStreaming, SettingsMap.EnablePortals, SettingsMap.VoiceDistanceMultiplier, SettingsMap.EnableMegaphone,
            SettingsMap.MegaphoneLocked, SettingsMap.MegaphoneDistanceMultiplier, SettingsMap.EnableSafetyNet,
            SettingsMap.SafetyNetHeight, SettingsMap.EnableDistanceLimit, SettingsMap.RefreshRate,
            SettingsMap.ClippingPlane, SettingsMap.AvatarSyncMode, SettingsMap.PhysicsMoveSpeed,
            SettingsMap.PhysicsMoveAcceleration, SettingsMap.PhysicsAirControlSpeed,
            SettingsMap.PhysicsAirControlAcceleration, SettingsMap.PhysicsDrag, SettingsMap.PhysicsJumpStrength,
            SettingsMap.PhysicsHandPositionStrength, SettingsMap.PhysicsHandRotationStrength,
            SettingsMap.PhysicsHandSpringiness, SettingsMap.PhysicsGrappleRange, SettingsMap.PhysicsGrappleReelSpeed,
            SettingsMap.PhysicsGrappleSpringiness, SettingsMap.PhysicsGorillaMode,
            SettingsMap.PlayerScale,
        };

        /// <summary>
        /// Whether the website sets this one, so nothing in the world may once its settings come from there (unless the
        /// owner chose <see cref="ScriptPhysicsAny"/>). The rest (the spawn point, guests, object spawning...) stay the
        /// world's own.
        /// </summary>
        internal static bool Owns(string setting) => Owned.Contains(setting);

        /// <summary>"Scripts may change physics" (script_physics): only zones built into the world.</summary>
        public const string ScriptPhysicsOff = "off";
        /// <summary>Zones, and changes the owner's server signed.</summary>
        public const string ScriptPhysicsSigned = "signed";
        /// <summary>Zones, signed changes and any script: BS Player Physics, and SetSettings and BS Settings as before.</summary>
        public const string ScriptPhysicsAny = "any";

        // A SetSettings name (or a BS Settings property, by case) and the site key it is kept under. MegaphoneLocked and
        // EnableMegaphone are both the site's one choice, and each custom avatar switch takes its lock with it;
        // ClippingPlane is both clipping keys, filed under the near one.
        static readonly Dictionary<string, string> SiteKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { SettingsMap.CustomAvatarsAllowed, "allow_custom_avatars" }, { SettingsMap.CustomAvatarsLocked, "allow_custom_avatars" },
            { "isCustomAvatarsLocked", "allow_custom_avatars" },
            { SettingsMap.CustomAvatarScriptingAllowed, "allow_custom_avatar_scripting" },
            { SettingsMap.CustomAvatarScriptingLocked, "allow_custom_avatar_scripting" }, { "isCustomAvatarScriptingLocked", "allow_custom_avatar_scripting" },
            { SettingsMap.PhysicsFreeFallAngularDrag, "physics_free_fall_angular_drag" },
            { SettingsMap.EnableTeleport, "enable_teleport" }, { SettingsMap.TeleportMaxRange, "teleport_max_range" },
            { SettingsMap.EnableRun, "enable_run" }, { SettingsMap.EnableForceGrab, "enable_force_grab" },
            { SettingsMap.EnableSpiderMan, "enable_spider_man" }, { SettingsMap.EnableBirdFlight, "enable_bird_flight" },
            { SettingsMap.EnableNametags, "enable_nametags" }, { SettingsMap.EnableRadar, "enable_radar" },
            { SettingsMap.EnableHandHold, "enable_hand_hold" }, { SettingsMap.EnableAvatars, "enable_avatars" },
            { SettingsMap.EnableUserUICollider, "enable_user_ui_collider" }, { SettingsMap.EnableBrowserStreaming, "enable_browser_streaming" },
            { SettingsMap.EnablePortals, "enable_portals" },
            { SettingsMap.VoiceDistanceMultiplier, "voice_distance_multiplier" }, { SettingsMap.EnableMegaphone, "megaphone" },
            { SettingsMap.MegaphoneLocked, "megaphone" }, { "isMegaphoneLocked", "megaphone" },
            { SettingsMap.MegaphoneDistanceMultiplier, "megaphone_distance_multiplier" },
            { SettingsMap.EnableSafetyNet, "enable_safety_net" }, { SettingsMap.SafetyNetHeight, "safety_net_height" },
            { SettingsMap.EnableDistanceLimit, "enable_distance_limit" }, { SettingsMap.RefreshRate, "refresh_rate" },
            { SettingsMap.ClippingPlane, "clipping_near" }, { SettingsMap.AvatarSyncMode, "avatar_sync_mode" },
            { SettingsMap.PhysicsMoveSpeed, "physics_move_speed" }, { SettingsMap.PhysicsMoveAcceleration, "physics_move_acceleration" },
            { SettingsMap.PhysicsAirControlSpeed, "physics_air_control_speed" },
            { SettingsMap.PhysicsAirControlAcceleration, "physics_air_control_acceleration" }, { SettingsMap.PhysicsDrag, "physics_drag" },
            { SettingsMap.PhysicsJumpStrength, "physics_jump_strength" },
            { SettingsMap.PhysicsHandPositionStrength, "physics_hand_position_strength" },
            { SettingsMap.PhysicsHandRotationStrength, "physics_hand_rotation_strength" },
            { SettingsMap.PhysicsHandSpringiness, "physics_hand_springiness" }, { SettingsMap.PhysicsGrappleRange, "physics_grapple_range" },
            { SettingsMap.PhysicsGrappleReelSpeed, "physics_grapple_reel_speed" },
            { SettingsMap.PhysicsGrappleSpringiness, "physics_grapple_springiness" }, { SettingsMap.PhysicsGorillaMode, "physics_gorilla_mode" },
            { SettingsMap.PlayerScale, "player_scale" },
        };

        /// <summary>The site key a SetSettings name or BS Settings property is kept under, or null.</summary>
        internal static string SiteKey(string setting) => setting != null && SiteKeys.TryGetValue(setting, out var key) ? key : null;

        // What a page's SceneSettings and a BS Settings component start with (scene.ts and BSSettings repeat them), by
        // SetSettings name: a value that equals it is one the world never chose.
        static readonly Dictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
        {
            { SettingsMap.CustomAvatarsAllowed, true }, { SettingsMap.CustomAvatarsLocked, false }, { "isCustomAvatarsLocked", false },
            { SettingsMap.CustomAvatarScriptingAllowed, false }, { SettingsMap.CustomAvatarScriptingLocked, false },
            { "isCustomAvatarScriptingLocked", false },
            { SettingsMap.PhysicsFreeFallAngularDrag, BSSceneSettings.Defaults.PhysicsFreeFallAngularDrag },
            { SettingsMap.EnableTeleport, true }, { SettingsMap.TeleportMaxRange, 0f }, { SettingsMap.EnableRun, true },
            { SettingsMap.EnableForceGrab, true }, { SettingsMap.EnableSpiderMan, false }, { SettingsMap.EnableBirdFlight, true },
            { SettingsMap.EnableNametags, true }, { SettingsMap.EnableRadar, true }, { SettingsMap.EnableHandHold, true },
            { SettingsMap.EnableAvatars, true }, { SettingsMap.EnableUserUICollider, true }, { SettingsMap.EnableBrowserStreaming, true },
            { SettingsMap.EnablePortals, true },
            { SettingsMap.VoiceDistanceMultiplier, 1f }, { SettingsMap.EnableMegaphone, false }, { SettingsMap.MegaphoneLocked, false },
            { "isMegaphoneLocked", false }, { SettingsMap.MegaphoneDistanceMultiplier, 0f }, { SettingsMap.EnableSafetyNet, true },
            { SettingsMap.SafetyNetHeight, -250f }, { SettingsMap.EnableDistanceLimit, true }, { SettingsMap.RefreshRate, 72f },
            { SettingsMap.ClippingPlane, new Vector2(0.02f, 1500f) }, { SettingsMap.AvatarSyncMode, "social" },
            { SettingsMap.PhysicsMoveSpeed, BSSceneSettings.Defaults.PhysicsMoveSpeed },
            { SettingsMap.PhysicsMoveAcceleration, BSSceneSettings.Defaults.PhysicsMoveAcceleration },
            { SettingsMap.PhysicsAirControlSpeed, BSSceneSettings.Defaults.PhysicsAirControlSpeed },
            { SettingsMap.PhysicsAirControlAcceleration, BSSceneSettings.Defaults.PhysicsAirControlAcceleration },
            { SettingsMap.PhysicsDrag, BSSceneSettings.Defaults.PhysicsDrag },
            { SettingsMap.PhysicsJumpStrength, BSSceneSettings.Defaults.PhysicsJumpStrength },
            { SettingsMap.PhysicsHandPositionStrength, BSSceneSettings.Defaults.PhysicsHandPositionStrength },
            { SettingsMap.PhysicsHandRotationStrength, BSSceneSettings.Defaults.PhysicsHandRotationStrength },
            { SettingsMap.PhysicsHandSpringiness, BSSceneSettings.Defaults.PhysicsHandSpringiness },
            { SettingsMap.PhysicsGrappleRange, BSSceneSettings.Defaults.PhysicsGrappleRange },
            { SettingsMap.PhysicsGrappleReelSpeed, BSSceneSettings.Defaults.PhysicsGrappleReelSpeed },
            { SettingsMap.PhysicsGrappleSpringiness, BSSceneSettings.Defaults.PhysicsGrappleSpringiness },
            { SettingsMap.PhysicsGorillaMode, false }, { SettingsMap.PlayerScale, 1f },
            // Not the site's: here so that a page's SetSettings for something else leaves a BS Settings object's value alone.
            { SettingsMap.AvatarSaturation, 1f },
        };

        /// <summary>Whether a value of a BS Settings property (or a parsed SetSettings value) is what everything starts with.</summary>
        internal static bool IsDefault(string setting, object value)
        {
            if (setting == null || !Defaults.TryGetValue(setting, out var start)) return false;
            switch (start)
            {
                case bool on: return value is bool b && b == on;
                case float number: return value is float f && f.Equals(number);
                case Vector2 pair: return value is Vector2 v && v.Equals(pair);
                case string text: return value is string s && s == text;
            }
            return false;
        }

        /// <summary>A SetSettings value as the page sent it, read as <see cref="IsDefault"/> wants it; null when it can't be read.</summary>
        internal static object ReadPageValue(string setting, string raw)
        {
            if (setting == null || raw == null || !Defaults.TryGetValue(setting, out var start)) return null;
            try
            {
                switch (start)
                {
                    case bool _: return raw == "1";
                    case float _: return NumberFormat.Parse(raw);
                    case string _: return raw;
                    case Vector2 _:
                        var parts = raw.Split(MessageDelimiters.TERTIARY);
                        return parts.Length < 3 ? null : (object)new Vector2(NumberFormat.Parse(parts[1]), NumberFormat.Parse(parts[2]));
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>Reads the list; a value of the wrong type or out of range counts as not there.</summary>
        internal readonly struct Reader
        {
            readonly IReadOnlyDictionary<string, object> _site;

            public Reader(IReadOnlyDictionary<string, object> site) => _site = site;

            public bool On(string key, bool otherwise) =>
                _site.TryGetValue(key, out var value) && value is bool on ? on : otherwise;

            public float Number(string key, float otherwise, float min, float max)
            {
                if (!_site.TryGetValue(key, out var value)) return otherwise;
                double number;
                switch (value)
                {
                    case double d: number = d; break;
                    case float f: number = f; break;
                    case long l: number = l; break;
                    case int i: number = i; break;
                    default: return otherwise;
                }
                // Compared as floats, so a limit that has no exact float (0.1) is inside its own range. False for NaN.
                float given = (float)number;
                return given >= min && given <= max ? given : otherwise;
            }

            public string Choice(string key, string otherwise, params string[] choices) =>
                _site.TryGetValue(key, out var value) && value is string text && Array.IndexOf(choices, text) >= 0 ? text : otherwise;
        }
    }
}
