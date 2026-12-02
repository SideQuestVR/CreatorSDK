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
    public static class BSSiteSettings
    {
        public const string MegaphoneModerators = "moderators";
        public const string MegaphoneVolumes = "volumes";
        public const string MegaphoneEveryone = "everyone";

        // By their SetSettings names. Case is ignored so that BSSettings' property names (enableTeleport) match too;
        // its isMegaphoneLocked is the one that doesn't.
        static readonly HashSet<string> Owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SettingsMap.EnableTeleport, SettingsMap.TeleportMaxRange, SettingsMap.EnableRun, SettingsMap.EnableForceGrab,
            SettingsMap.EnableSpiderMan, SettingsMap.EnableBirdFlight, SettingsMap.EnableNametags, SettingsMap.EnableRadar,
            SettingsMap.EnableHandHold, SettingsMap.EnableAvatars, SettingsMap.EnableUserUICollider,
            SettingsMap.EnableBrowserStreaming, SettingsMap.VoiceDistanceMultiplier, SettingsMap.EnableMegaphone,
            SettingsMap.MegaphoneLocked, SettingsMap.MegaphoneDistanceMultiplier, SettingsMap.EnableSafetyNet,
            SettingsMap.SafetyNetHeight, SettingsMap.EnableDistanceLimit, SettingsMap.RefreshRate,
            SettingsMap.ClippingPlane, SettingsMap.AvatarSyncMode, SettingsMap.PhysicsMoveSpeed,
            SettingsMap.PhysicsMoveAcceleration, SettingsMap.PhysicsAirControlSpeed,
            SettingsMap.PhysicsAirControlAcceleration, SettingsMap.PhysicsDrag, SettingsMap.PhysicsJumpStrength,
            SettingsMap.PhysicsHandPositionStrength, SettingsMap.PhysicsHandRotationStrength,
            SettingsMap.PhysicsHandSpringiness, SettingsMap.PhysicsGrappleRange, SettingsMap.PhysicsGrappleReelSpeed,
            SettingsMap.PhysicsGrappleSpringiness, SettingsMap.PhysicsGorillaMode,
        };

        /// <summary>
        /// Whether the website sets this one, so nothing in the world may once its settings come from there. The rest
        /// (the spawn point, guests, object spawning...) stay the world's own.
        /// </summary>
        internal static bool Owns(string setting) => Owned.Contains(setting);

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
