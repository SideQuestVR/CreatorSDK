using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;
using Unity.VisualScripting;

namespace BS
{
    /// <summary>The values of <see cref="BSSceneSettings.AvatarSyncMode"/> (BS Settings' Avatar Sync Mode).</summary>
    public static class AvatarSyncModes
    {
        /// <summary>Full rate nearby, thinning to once a second far away: big gatherings.</summary>
        public const string Social = "social";
        /// <summary>Distant players still update several times a second: games and flight.</summary>
        public const string Action = "action";
    }

    /// <summary>
    /// What a world asks for the app's Visual Scripting acceleration (<see cref="BSSceneSettings.VisualScriptingAcceleration"/>).
    /// It covers the whole set of switches the app exposes; there is no per-switch request. The numbers are sent
    /// over the bridge and must not change.
    /// </summary>
    public enum VisualScriptingAcceleration
    {
        /// <summary>No preference: the app uses the player's own default.</summary>
        Default = 0,
        /// <summary>The world asks for acceleration on.</summary>
        ForceOn = 1,
        /// <summary>The world asks for acceleration off.</summary>
        ForceOff = 2,
    }

    [RenamedFrom("Banter.SDK.BanterSceneSettings")]
    public class BSSceneSettings
    {
        // TODO(not wired up in the app yet): whether players may open the page's developer tools from inside the
        // app (Banter's in-space debugger). Nothing in the client reads it; SDK Play Mode has its own dev tools button.
        private bool _EnableDevTools = true;
        public bool EnableDevTools { get { return _EnableDevTools; } set { _EnableDevTools = value; scene.events.OnEnableDevToolsChanged.Invoke(value); } }
        private bool _EnableTeleport = true;
        public bool EnableTeleport { get { return _EnableTeleport; } set { _EnableTeleport = value; scene.events.OnEnableTeleportChanged.Invoke(value); } }
        // On unless the space turns it off (it was off unless the space turned it on until Nov 2026). Each player can
        // still switch their own distance grab off in Controls.
        private bool _EnableForceGrab = true;
        public bool EnableForceGrab { get { return _EnableForceGrab; } set { _EnableForceGrab = value; scene.events.OnEnableForceGrabChanged.Invoke(value); } }
        private bool _EnableSpiderMan = false;
        public bool EnableSpiderMan { get { return _EnableSpiderMan; } set { _EnableSpiderMan = value; scene.events.OnEnableSpiderManChanged.Invoke(value); } }
        private bool _EnableBirdFlight = true;
        public bool EnableBirdFlight { get { return _EnableBirdFlight; } set { _EnableBirdFlight = value; scene.events.OnEnableBirdFlightChanged.Invoke(value); } }
        /// <summary>How often distant players' movement is sent: <see cref="AvatarSyncModes.Social"/> (the default) or
        /// <see cref="AvatarSyncModes.Action"/>. A string so more modes can follow; the client treats one it doesn't
        /// know as Social.</summary>
        private string _AvatarSyncMode = AvatarSyncModes.Social;
        public string AvatarSyncMode { get { return _AvatarSyncMode; } set { _AvatarSyncMode = value; scene.events.OnAvatarSyncModeChanged.Invoke(value); } }
        /// <summary>Scales how far voices carry in this space, on top of each player's own Voice Distance (1 = unchanged).
        /// Stored as given; the app clamps it when it applies it.</summary>
        private float _VoiceDistanceMultiplier = 1f;
        public float VoiceDistanceMultiplier { get { return _VoiceDistanceMultiplier; } set { _VoiceDistanceMultiplier = value; scene.events.OnVoiceDistanceMultiplierChanged.Invoke(value); } }
        /// <summary>Scales how far megaphones and walkie-talkies carry in this space, apart from normal voices (their fade
        /// is 40-100 m times it). 0 = unset: they follow <see cref="VoiceDistanceMultiplier"/>, as before this setting
        /// existed. Stored as given; the app clamps it when it applies it.</summary>
        private float _MegaphoneDistanceMultiplier = 0f;
        public float MegaphoneDistanceMultiplier { get { return _MegaphoneDistanceMultiplier; } set { _MegaphoneDistanceMultiplier = value; scene.events.OnMegaphoneDistanceMultiplierChanged.Invoke(value); } }
        /// <summary>A player who falls below <see cref="SafetyNetHeight"/> is put back at their spawn point (or
        /// wherever the world last moved them). On unless the space turns it off; off, players fall as far as the world goes (one flung 100 km or
        /// more away is still brought back while <see cref="EnableDistanceLimit"/> is on).</summary>
        private bool _EnableSafetyNet = true;
        public bool EnableSafetyNet { get { return _EnableSafetyNet; } set { _EnableSafetyNet = value; scene.events.OnEnableSafetyNetChanged.Invoke(value); } }
        /// <summary>The height (world Y, metres) below which the safety net catches a falling player. -250 unless the
        /// space sets it. Stored as given; the app ignores a value that is not a finite number.</summary>
        private float _SafetyNetHeight = -250f;
        public float SafetyNetHeight { get { return _SafetyNetHeight; } set { _SafetyNetHeight = value; scene.events.OnSafetyNetHeightChanged.Invoke(value); } }
        /// <summary>A player 100 km or more from the world's origin is taken to be lost and put back at their spawn point
        /// (or wherever the world last moved them). On unless the space turns it off; off, players may go as far as the
        /// world takes them (fast vehicles, space flight). One whose physics breaks (not a number) or who is 10,000 km
        /// or more out is still brought back.</summary>
        private bool _EnableDistanceLimit = true;
        public bool EnableDistanceLimit { get { return _EnableDistanceLimit; } set { _EnableDistanceLimit = value; scene.events.OnEnableDistanceLimitChanged.Invoke(value); } }
        /// <summary>Players can run (hold Shift on desktop, click the left stick in VR). On unless the space turns it off;
        /// off, everyone moves at the space's walking speed only.</summary>
        private bool _EnableRun = true;
        public bool EnableRun { get { return _EnableRun; } set { _EnableRun = value; scene.events.OnEnableRunChanged.Invoke(value); } }
        /// <summary>The furthest players can teleport in this space, in metres along the ground. 0 = the space sets no
        /// limit and each player's own Teleport Range applies (8 m unless they change it, up to 100 m). Above 0 it
        /// caps every player's range; it never lengthens one. Stored as given; the app ignores negative values.</summary>
        private float _TeleportMaxRange = 0f;
        public float TeleportMaxRange { get { return _TeleportMaxRange; } set { _TeleportMaxRange = value; scene.events.OnTeleportMaxRangeChanged.Invoke(value); } }
        /// <summary>Players can stream their menu browser into the space for everyone to see and hear. On unless the
        /// space turns it off; off, the menu browser's stream controls are hidden, a running stream is stopped, and
        /// streams shared by other players are not shown. Browsers placed in the scene are not affected.</summary>
        private bool _EnableBrowserStreaming = true;
        public bool EnableBrowserStreaming { get { return _EnableBrowserStreaming; } set { _EnableBrowserStreaming = value; scene.events.OnEnableBrowserStreamingChanged.Invoke(value); } }
        /// <summary>Players can point at other players: the pointer lands on them and clicking one opens their profile.
        /// On unless the space turns it off; off, pointers pass through players (for a world that aims at them itself,
        /// such as with a gun), and their profiles open only from the People list.</summary>
        private bool _EnableUserUICollider = true;
        public bool EnableUserUICollider { get { return _EnableUserUICollider; } set { _EnableUserUICollider = value; scene.events.OnEnableUserUIColliderChanged.Invoke(value); } }
        /// <summary>Anyone in the space can turn their own megaphone on from the radial menu (heard across the room).
        /// Off unless the space turns it on; off, only moderators can megaphone people. Megaphone Volumes
        /// (<see cref="BSMegaphoneVolume"/>) work either way. <see cref="IsMegaphoneLocked"/> overrides it.</summary>
        private bool _EnableMegaphone = false;
        public bool EnableMegaphone { get { return _EnableMegaphone; } set { _EnableMegaphone = value; scene.events.OnEnableMegaphoneChanged.Invoke(value); } }
        /// <summary>The megaphone is locked: only moderators can megaphone people, and Megaphone Volumes and
        /// <see cref="EnableMegaphone"/> stop working. Players can still turn their own megaphone off.
        /// A latch: setting it false does nothing once it is true, and OnIsMegaphoneLockedChanged fires only on the
        /// false-to-true flip. Only <see cref="Reset"/> (the space is left, reloaded or rejoined) clears it.</summary>
        private bool _IsMegaphoneLocked = false;
        public bool IsMegaphoneLocked
        {
            get { return _IsMegaphoneLocked; }
            set
            {
                if (!value || _IsMegaphoneLocked) return;
                _IsMegaphoneLocked = true;
                scene.events.OnIsMegaphoneLockedChanged.Invoke(true);
            }
        }
        /// <summary>Players can spawn objects from their inventory in this space. On unless the space turns it off; the
        /// space's moderators always can. <see cref="IsObjectSpawningLocked"/> overrides it.</summary>
        private bool _EnableObjectSpawning = true;
        public bool EnableObjectSpawning { get { return _EnableObjectSpawning; } set { _EnableObjectSpawning = value; scene.events.OnEnableObjectSpawningChanged.Invoke(value); } }
        /// <summary>Object spawning is locked: only moderators (the owner, moderators and staff) can spawn objects, whatever
        /// <see cref="EnableObjectSpawning"/> says. A latch, like <see cref="IsMegaphoneLocked"/>: setting it false does
        /// nothing once it is true, OnIsObjectSpawningLockedChanged fires only on the false-to-true flip, and only
        /// <see cref="Reset"/> (the space is left, reloaded or rejoined) clears it.</summary>
        private bool _IsObjectSpawningLocked = false;
        public bool IsObjectSpawningLocked
        {
            get { return _IsObjectSpawningLocked; }
            set
            {
                if (!value || _IsObjectSpawningLocked) return;
                _IsObjectSpawningLocked = true;
                scene.events.OnIsObjectSpawningLockedChanged.Invoke(true);
            }
        }
        // TODO(not wired up in the app yet): custom avatars and their scripts. Nothing in the client reads these four; the
        // locks already latch, like IsMegaphoneLocked.
        private bool _CustomAvatarsAllowed = true;
        public bool CustomAvatarsAllowed { get { return _CustomAvatarsAllowed; } set { _CustomAvatarsAllowed = value; scene.events.OnCustomAvatarsAllowedChanged.Invoke(value); } }
        private bool _IsCustomAvatarsLocked = false;
        public bool IsCustomAvatarsLocked
        {
            get { return _IsCustomAvatarsLocked; }
            set
            {
                if (!value || _IsCustomAvatarsLocked) return;
                _IsCustomAvatarsLocked = true;
                scene.events.OnIsCustomAvatarsLockedChanged.Invoke(true);
            }
        }
        private bool _CustomAvatarScriptingAllowed = false;
        public bool CustomAvatarScriptingAllowed { get { return _CustomAvatarScriptingAllowed; } set { _CustomAvatarScriptingAllowed = value; scene.events.OnCustomAvatarScriptingAllowedChanged.Invoke(value); } }
        private bool _IsCustomAvatarScriptingLocked = false;
        public bool IsCustomAvatarScriptingLocked
        {
            get { return _IsCustomAvatarScriptingLocked; }
            set
            {
                if (!value || _IsCustomAvatarScriptingLocked) return;
                _IsCustomAvatarScriptingLocked = true;
                scene.events.OnIsCustomAvatarScriptingLockedChanged.Invoke(true);
            }
        }
        // TODO(not wired up in the app yet): let players grab and hold other players' hands (remote players' hands get
        // grabbable colliders, also gated by the player's own Hand Holding comfort option). Remote players have no hand
        // colliders in the client yet.
        private bool _EnableHandHold = true;
        public bool EnableHandHold { get { return _EnableHandHold; } set { _EnableHandHold = value; scene.events.OnEnableHandHoldChanged.Invoke(value); } }
        // TODO(not wired up in the app yet): show a radar marker over other players so they can be found through walls
        // (with the player's own Radar option). The client has no radar marker.
        private bool _EnableRadar = true;
        public bool EnableRadar { get { return _EnableRadar; } set { _EnableRadar = value; scene.events.OnEnableRadarChanged.Invoke(value); } }
        private bool _EnableNametags = true;
        public bool EnableNametags { get { return _EnableNametags; } set { _EnableNametags = value; scene.events.OnEnableNametagsChanged.Invoke(value); } }
        // TODO(not wired up in the app yet): let players drop portals to other spaces from the menu (Banter's Drop Portal
        // button). The client's menu has no drop-portal action; portals placed in the scene work regardless.
        private bool _EnablePortals = true;
        public bool EnablePortals { get { return _EnablePortals; } set { _EnablePortals = value; scene.events.OnEnablePortalsChanged.Invoke(value); } }
        private bool _EnableGuests = true;
        public bool EnableGuests { get { return _EnableGuests; } set { _EnableGuests = value; scene.events.OnEnableGuestsChanged.Invoke(value); } }
        private bool _EnableAvatars = true;
        public bool EnableAvatars { get { return _EnableAvatars; } set { _EnableAvatars = value; scene.events.OnEnableAvatarsChanged.Invoke(value); } }
        // Not acted on, by design: how many players share an instance is decided by the server when they join (the
        // world's Capacity on altvr.app, else the page's sq-maxoccupancy meta tag, else 20), before the page runs.
        private int _MaxOccupancy = 20;
        public int MaxOccupancy { get { return _MaxOccupancy; } set { _MaxOccupancy = value; scene.events.OnMaxOccupancyChanged.Invoke(value); } }
        private float _RefreshRate = 72.0f;
        public float RefreshRate { get { return _RefreshRate; } set { _RefreshRate = value; scene.events.OnRefreshRateChanged.Invoke(value); } }
        /// <summary>The world's request for the app's Visual Scripting acceleration; Default (no preference) unless the
        /// page sets it (SetSettings key "VisualScriptingAcceleration", see <see cref="TryParseVisualScriptingAcceleration"/>).
        /// The SDK only stores it and raises OnVisualScriptingAccelerationChanged: the app decides what is in force (the
        /// player's choice for this world, then this request, then their default) and writes the switches
        /// (<see cref="SdkPerf"/> and the Visual Scripting package's). Not covered by SettingsLocked, so a snippet can ask
        /// in a world that locked its settings. Back to Default when the player leaves.</summary>
        private VisualScriptingAcceleration _VisualScriptingAcceleration = global::BS.VisualScriptingAcceleration.Default;
        public VisualScriptingAcceleration VisualScriptingAcceleration { get { return _VisualScriptingAcceleration; } set { _VisualScriptingAcceleration = value; scene.events.OnVisualScriptingAccelerationChanged.Invoke(value); } }

        /// <summary>
        /// Reads the value a page sent for "VisualScriptingAcceleration": "default", "on" or "off", the enum names
        /// ("ForceOn", "ForceOff"), or the numbers 0, 1 and 2; case and surrounding spaces are ignored. False for
        /// anything else, and the setting is then left as it was.
        /// </summary>
        public static bool TryParseVisualScriptingAcceleration(string text, out VisualScriptingAcceleration value)
        {
            value = global::BS.VisualScriptingAcceleration.Default;
            if (text == null) return false;
            switch (text.Trim().ToLowerInvariant())
            {
                case "0":
                case "default":
                    value = global::BS.VisualScriptingAcceleration.Default;
                    return true;
                case "1":
                case "on":
                case "forceon":
                    value = global::BS.VisualScriptingAcceleration.ForceOn;
                    return true;
                case "2":
                case "off":
                case "forceoff":
                    value = global::BS.VisualScriptingAcceleration.ForceOff;
                    return true;
            }
            return false;
        }

        private Vector2 _ClippingPlane = new Vector2(0.02f, 1500.0f);
        public Vector2 ClippingPlane { get { return _ClippingPlane; } set { _ClippingPlane = value; scene.events.OnClippingPlaneChanged.Invoke(value); } }
        private Vector4 _SpawnPoint = Vector4.zero;
        // Large worlds: the shifts this world had made when the spawn point was set. It moves with the ones made since; a
        // point set before its world loaded (a page sends it early) moves with all of them.
        private GlobalPosition _spawnPointShift = WorldOrigin.ShiftSum;
        private int _spawnPointWorld = WorldOrigin.WorldCount;
        private GlobalPosition _spawnPointGlobal; // where those numbers were in the world then (SetPageSpawnPoint)
        /// <summary>Where players arrive, as a Unity position now (w = Y rotation): origin shifts move it with the world.
        /// With none chosen it is where the world's zero is now.</summary>
        public Vector4 SpawnPoint
        {
            get
            {
                Vector3 moved = WorldOrigin.ShiftSum - (_spawnPointWorld == WorldOrigin.WorldCount ? _spawnPointShift : default);
                return _SpawnPoint + new Vector4(moved.x, moved.y, moved.z, 0f);
            }
            set
            {
                _SpawnPoint = value;
                _spawnPointShift = WorldOrigin.ShiftSum;
                _spawnPointWorld = WorldOrigin.WorldCount;
                _spawnPointGlobal = WorldOrigin.ToGlobal(value);
                scene.events.OnSpawnPointChanged.Invoke(value);
            }
        }

        /// <summary>
        /// Whether something chose this space's spawn point: the page's settings, or the first BS Spawn arrival the client
        /// recorded. The origin with no rotation reads as not chosen, which puts a player in the same place, and leaves a
        /// later scripted teleport free to set the spawn point.
        /// </summary>
        public bool HasSpawnPoint => _SpawnPoint != Vector4.zero && _SpawnPoint != UnsetPageSpawnPoint;

        /// <summary>
        /// What a page sends when it never set a spawn point: SetSettings sends every field, and scene.ts starts SpawnPoint
        /// as new Vector4(), whose w defaults to 1. Every uploaded page sends this, so it can't change.
        /// </summary>
        public static readonly Vector4 UnsetPageSpawnPoint = new Vector4(0, 0, 0, 1);

        /// <summary>
        /// A spawn point from the page's settings. Re-sending defaults doesn't wipe one already recorded, and re-sending the
        /// same numbers after a shift (SetSettings sends every field) leaves the point where the shift took it. The same
        /// numbers for the same place are a page keeping the point in step itself.
        /// </summary>
        internal void SetPageSpawnPoint(Vector4 spawn)
        {
            if (spawn.Equals(_SpawnPoint) && !WorldOrigin.ToGlobal(spawn).Equals(_spawnPointGlobal)) return;
            if (spawn != UnsetPageSpawnPoint && spawn != Vector4.zero) SpawnPoint = spawn;
        }

        /// <summary>
        /// The physics settings every space starts from. They are the Greenfield client's own FlexaBody tuning, so a
        /// space that never sets them (or a SetSettings that resends them untouched) changes nothing. scene.ts
        /// SceneSettings and the BS Settings component repeat these values and must stay equal; Greenfield's
        /// ScenePhysicsDefaultsTests checks all three against the FlexaBody assets.
        /// </summary>
        public static class Defaults
        {
            public const float PhysicsMoveSpeed = 3.25f;
            public const float PhysicsMoveAcceleration = 4.6f;
            public const float PhysicsAirControlSpeed = 2.4f;
            public const float PhysicsAirControlAcceleration = 6f;
            public const float PhysicsDrag = 0f;
            public const float PhysicsFreeFallAngularDrag = 6f;
            public const float PhysicsJumpStrength = 1f;
            public const float PhysicsHandPositionStrength = 1f;
            public const float PhysicsHandRotationStrength = 1f;
            public const float PhysicsHandSpringiness = 10f;
            public const float PhysicsGrappleRange = 512f;
            public const float PhysicsGrappleReelSpeed = 1f;
            public const float PhysicsGrappleSpringiness = 10f;
        }

        // Physics settings
        private float _physicsMoveSpeed = Defaults.PhysicsMoveSpeed;
        public float PhysicsMoveSpeed { get { return _physicsMoveSpeed; } set { _physicsMoveSpeed = value; scene.events.OnPhysicsMoveSpeedChanged.Invoke(value); } }
        private float _physicsMoveAcceleration = Defaults.PhysicsMoveAcceleration;
        public float PhysicsMoveAcceleration { get { return _physicsMoveAcceleration; } set { _physicsMoveAcceleration = value; scene.events.OnPhysicsMoveAccelerationChanged.Invoke(value); } }
        private float _physicsAirControlSpeed = Defaults.PhysicsAirControlSpeed;
        public float PhysicsAirControlSpeed { get { return _physicsAirControlSpeed; } set { _physicsAirControlSpeed = value; scene.events.OnPhysicsAirControlSpeedChanged.Invoke(value); } }
        private float _physicsAirControlAcceleration = Defaults.PhysicsAirControlAcceleration;
        public float PhysicsAirControlAcceleration { get { return _physicsAirControlAcceleration; } set { _physicsAirControlAcceleration = value; scene.events.OnPhysicsAirControlAccelerationChanged.Invoke(value); } }
        private float _physicsDrag = Defaults.PhysicsDrag;
        public float PhysicsDrag { get { return _physicsDrag; } set { _physicsDrag = value; scene.events.OnPhysicsDragChanged.Invoke(value); } }
        // TODO(not wired up in the app yet): angular drag while the player's body tumbles freely (zero gravity, ragdoll
        // falls). The client applies it to the torso (ScenePhysicsApplier), but the torso's rotation is always frozen,
        // so it has no effect until free rotation is used.
        private float _physicsFreeFallAngularDrag = Defaults.PhysicsFreeFallAngularDrag;
        public float PhysicsFreeFallAngularDrag { get { return _physicsFreeFallAngularDrag; } set { _physicsFreeFallAngularDrag = value; scene.events.OnPhysicsFreeFallAngularDragChanged.Invoke(value); } }
        private float _physicsJumpStrength = Defaults.PhysicsJumpStrength;
        public float PhysicsJumpStrength { get { return _physicsJumpStrength; } set { _physicsJumpStrength = value; scene.events.OnPhysicsJumpStrengthChanged.Invoke(value); } }
        private float _physicsHandPositionStrength = Defaults.PhysicsHandPositionStrength;
        public float PhysicsHandPositionStrength { get { return _physicsHandPositionStrength; } set { _physicsHandPositionStrength = value; scene.events.OnPhysicsHandPositionStrengthChanged.Invoke(value); } }
        private float _physicsHandRotationStrength = Defaults.PhysicsHandRotationStrength;
        public float PhysicsHandRotationStrength { get { return _physicsHandRotationStrength; } set { _physicsHandRotationStrength = value; scene.events.OnPhysicsHandRotationStrengthChanged.Invoke(value); } }
        private float _physicsHandSpringiness = Defaults.PhysicsHandSpringiness;
        public float PhysicsHandSpringiness { get { return _physicsHandSpringiness; } set { _physicsHandSpringiness = value; scene.events.OnPhysicsHandSpringinessChanged.Invoke(value); } }
        private float _physicsGrappleRange = Defaults.PhysicsGrappleRange;
        public float PhysicsGrappleRange { get { return _physicsGrappleRange; } set { _physicsGrappleRange = value; scene.events.OnPhysicsGrappleRangeChanged.Invoke(value); } }
        private float _physicsGrappleReelSpeed = Defaults.PhysicsGrappleReelSpeed;
        public float PhysicsGrappleReelSpeed { get { return _physicsGrappleReelSpeed; } set { _physicsGrappleReelSpeed = value; scene.events.OnPhysicsGrappleReelSpeedChanged.Invoke(value); } }
        private float _physicsGrappleSpringiness = Defaults.PhysicsGrappleSpringiness;
        public float PhysicsGrappleSpringiness { get { return _physicsGrappleSpringiness; } set { _physicsGrappleSpringiness = value; scene.events.OnPhysicsGrappleSpringinessChanged.Invoke(value); } }
        private bool _physicsGorillaMode = false;
        public bool PhysicsGorillaMode { get { return _physicsGorillaMode; } set { _physicsGorillaMode = value; scene.events.OnPhysicsGorillaModeChanged.Invoke(value); } }


        public bool IsSettingsLocked = false;
        public bool IsPhysicsSettingsLocked = false;

        /// <summary>The settings on the world's edit page on altvr.app are in force (<see cref="ApplySite"/>): the page,
        /// a BS Settings component and the locks no longer change those. False until the space is joined.</summary>
        public bool IsSiteControlled { get; private set; }

        /// <summary>
        /// Puts the owner's settings from altvr.app in force, over anything the world set while it loaded: each one the
        /// website has (<see cref="BSSiteSettings"/>) takes its value in <paramref name="site"/>, or its default. Values
        /// are bool, number or string. Nothing is raised for a setting that is already right.
        /// </summary>
        public void ApplySite(IReadOnlyDictionary<string, object> site)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));
            var from = new BSSiteSettings.Reader(site);
            const float physicsMax = 10000f, distanceMax = 1000000f;
            IsSiteControlled = true;

            Change(EnableTeleport, from.On("enable_teleport", true), v => EnableTeleport = v);
            Change(TeleportMaxRange, from.Number("teleport_max_range", 0f, 0f, 100f), v => TeleportMaxRange = v);
            Change(EnableRun, from.On("enable_run", true), v => EnableRun = v);
            Change(EnableForceGrab, from.On("enable_force_grab", true), v => EnableForceGrab = v);
            Change(EnableSpiderMan, from.On("enable_spider_man", false), v => EnableSpiderMan = v);
            Change(EnableBirdFlight, from.On("enable_bird_flight", true), v => EnableBirdFlight = v);

            Change(EnableNametags, from.On("enable_nametags", true), v => EnableNametags = v);
            Change(EnableRadar, from.On("enable_radar", true), v => EnableRadar = v);
            Change(EnableHandHold, from.On("enable_hand_hold", true), v => EnableHandHold = v);
            Change(EnableAvatars, from.On("enable_avatars", true), v => EnableAvatars = v);
            Change(EnableUserUICollider, from.On("enable_user_ui_collider", true), v => EnableUserUICollider = v);
            Change(EnableBrowserStreaming, from.On("enable_browser_streaming", true), v => EnableBrowserStreaming = v);

            Change(VoiceDistanceMultiplier, from.Number("voice_distance_multiplier", 1f, 0.1f, 10f), v => VoiceDistanceMultiplier = v);
            string megaphone = from.Choice("megaphone", BSSiteSettings.MegaphoneVolumes,
                BSSiteSettings.MegaphoneModerators, BSSiteSettings.MegaphoneVolumes, BSSiteSettings.MegaphoneEveryone);
            Change(EnableMegaphone, megaphone == BSSiteSettings.MegaphoneEveryone, v => EnableMegaphone = v);
            // Past the latch: the world's lock doesn't hold against its owner's choice.
            bool megaphoneLocked = megaphone == BSSiteSettings.MegaphoneModerators;
            if (_IsMegaphoneLocked != megaphoneLocked)
            {
                _IsMegaphoneLocked = megaphoneLocked;
                scene.events.OnIsMegaphoneLockedChanged.Invoke(megaphoneLocked);
            }
            // 0 (follow voices) is below its range, and what it falls back to.
            Change(MegaphoneDistanceMultiplier, from.Number("megaphone_distance_multiplier", 0f, 0.1f, 100f), v => MegaphoneDistanceMultiplier = v);

            Change(EnableSafetyNet, from.On("enable_safety_net", true), v => EnableSafetyNet = v);
            Change(SafetyNetHeight, from.Number("safety_net_height", -250f, -distanceMax, distanceMax), v => SafetyNetHeight = v);
            Change(EnableDistanceLimit, from.On("enable_distance_limit", true), v => EnableDistanceLimit = v);

            Change(RefreshRate, from.Number("refresh_rate", 72f, 60f, 144f), v => RefreshRate = v);
            var clipping = new Vector2(from.Number("clipping_near", 0.02f, 0.001f, 10f), from.Number("clipping_far", 1500f, 1f, distanceMax));
            Change(ClippingPlane, clipping.x < clipping.y ? clipping : new Vector2(0.02f, 1500f), v => ClippingPlane = v);
            Change(AvatarSyncMode, from.Choice("avatar_sync_mode", AvatarSyncModes.Social, AvatarSyncModes.Social, AvatarSyncModes.Action), v => AvatarSyncMode = v);

            Change(PhysicsMoveSpeed, from.Number("physics_move_speed", Defaults.PhysicsMoveSpeed, 0f, physicsMax), v => PhysicsMoveSpeed = v);
            Change(PhysicsMoveAcceleration, from.Number("physics_move_acceleration", Defaults.PhysicsMoveAcceleration, 2.2f, physicsMax), v => PhysicsMoveAcceleration = v);
            Change(PhysicsAirControlSpeed, from.Number("physics_air_control_speed", Defaults.PhysicsAirControlSpeed, 0f, physicsMax), v => PhysicsAirControlSpeed = v);
            Change(PhysicsAirControlAcceleration, from.Number("physics_air_control_acceleration", Defaults.PhysicsAirControlAcceleration, 0f, physicsMax), v => PhysicsAirControlAcceleration = v);
            Change(PhysicsDrag, from.Number("physics_drag", Defaults.PhysicsDrag, 0f, physicsMax), v => PhysicsDrag = v);
            Change(PhysicsJumpStrength, from.Number("physics_jump_strength", Defaults.PhysicsJumpStrength, 0f, physicsMax), v => PhysicsJumpStrength = v);
            Change(PhysicsHandPositionStrength, from.Number("physics_hand_position_strength", Defaults.PhysicsHandPositionStrength, 0f, physicsMax), v => PhysicsHandPositionStrength = v);
            Change(PhysicsHandRotationStrength, from.Number("physics_hand_rotation_strength", Defaults.PhysicsHandRotationStrength, 0f, physicsMax), v => PhysicsHandRotationStrength = v);
            Change(PhysicsHandSpringiness, from.Number("physics_hand_springiness", Defaults.PhysicsHandSpringiness, 0.01f, physicsMax), v => PhysicsHandSpringiness = v);
            Change(PhysicsGrappleRange, from.Number("physics_grapple_range", Defaults.PhysicsGrappleRange, 0f, distanceMax), v => PhysicsGrappleRange = v);
            Change(PhysicsGrappleReelSpeed, from.Number("physics_grapple_reel_speed", Defaults.PhysicsGrappleReelSpeed, 0f, physicsMax), v => PhysicsGrappleReelSpeed = v);
            Change(PhysicsGrappleSpringiness, from.Number("physics_grapple_springiness", Defaults.PhysicsGrappleSpringiness, 0.01f, physicsMax), v => PhysicsGrappleSpringiness = v);
            Change(PhysicsGorillaMode, from.On("physics_gorilla_mode", false), v => PhysicsGorillaMode = v);
        }

        static void Change<T>(T now, T wanted, Action<T> set)
        {
            if (!EqualityComparer<T>.Default.Equals(now, wanted)) set(wanted);
        }

        public Transform LeftHand = null;
        public Transform RightHand = null;
        public Transform Head = null;
        public Transform Body = null;
        public Transform Cockpit = null;
        public Transform parentTransform = null;
        public AudioMixerGroup SpaceAudioGroup;

        // Optional per-source override for routing a loaded space's AudioSources. The app sets this
        // (see Greenfield's AudioMixerApplier) to apply its own policy — e.g. music vs. gameplay
        // buses — while the SDK stays app-agnostic. When null, or when it returns null for a given
        // source, BSAssetBundle falls back to SpaceAudioGroup. Set on each space load, since these
        // settings are rebuilt per load.
        public System.Func<UnityEngine.AudioSource, AudioMixerGroup> AudioGroupSelector;
        public BSAssetBundle SceneAssetBundle;
        public List<BSAssetBundle> KitBundles = new List<BSAssetBundle>();
        public Dictionary<string, BSAssetBundle> KitPaths = new Dictionary<string, BSAssetBundle>();
        // public Dictionary<string, string> CachedFiles = new Dictionary<string, string>();
        public bool isDestroying { get; private set; } = false;
        public DateTime? destroyedAt { get; private set; } = null;
        private BSScene scene;

        public BSSceneSettings(string instanceId)
        {
            this.instanceId = instanceId;
            var newParent = new GameObject(instanceId);
            newParent.AddComponent<DontDestroyOnLoad>();
            parentTransform = newParent.transform;
            scene = BSScene.Instance();
            LogLine.Do(LogLine.banterColor, LogTag.Banter, "Creating instance: " + instanceId);
        }
        public string instanceId { get; private set; }
        public void Destroy()
        {
            LogLine.Do(LogLine.banterColor, LogTag.Banter, "Destroying instance: " + instanceId);
            if (parentTransform == null)
            {
                return;
            }
            parentTransform.gameObject.name = "[Destroying] " + parentTransform.gameObject.name;
            GameObject.Destroy(parentTransform.gameObject);
            if (LeftHand != null)
            {
                GameObject.Destroy(LeftHand.gameObject);
            }
            if (RightHand != null)
            {
                GameObject.Destroy(RightHand.gameObject);
            }
            if (Head != null)
            {
                GameObject.Destroy(Head.gameObject);
            }
            if (Body != null)
            {
                GameObject.Destroy(Body.gameObject);
            }
            if (Cockpit != null)
            {
                GameObject.Destroy(Cockpit.gameObject);
            }

        }
        public async Task Reset()
        {
            isDestroying = true;
            destroyedAt = DateTime.Now;

            IsSiteControlled = false;
            IsSettingsLocked = false;
            IsPhysicsSettingsLocked = false;

            EnableDevTools = true;
            EnableTeleport = true;
            EnableForceGrab = true;
            EnableSpiderMan = false;
            EnableBirdFlight = true;
            AvatarSyncMode = AvatarSyncModes.Social;
            VoiceDistanceMultiplier = 1f;
            MegaphoneDistanceMultiplier = 0f;
            EnableSafetyNet = true;
            SafetyNetHeight = -250f;
            EnableDistanceLimit = true;
            EnableRun = true;
            TeleportMaxRange = 0f;
            EnableBrowserStreaming = true;
            EnableUserUICollider = true;
            EnableMegaphone = false;
            EnableObjectSpawning = true;
            CustomAvatarsAllowed = true;
            CustomAvatarScriptingAllowed = false;
            // Past the latches: the only place they are cleared.
            if (_IsMegaphoneLocked)
            {
                _IsMegaphoneLocked = false;
                scene.events.OnIsMegaphoneLockedChanged.Invoke(false);
            }
            if (_IsObjectSpawningLocked)
            {
                _IsObjectSpawningLocked = false;
                scene.events.OnIsObjectSpawningLockedChanged.Invoke(false);
            }
            if (_IsCustomAvatarsLocked)
            {
                _IsCustomAvatarsLocked = false;
                scene.events.OnIsCustomAvatarsLockedChanged.Invoke(false);
            }
            if (_IsCustomAvatarScriptingLocked)
            {
                _IsCustomAvatarScriptingLocked = false;
                scene.events.OnIsCustomAvatarScriptingLockedChanged.Invoke(false);
            }
            EnableHandHold = true;
            EnableRadar = true;
            EnableNametags = true;
            EnablePortals = true;
            EnableGuests = true;
            EnableAvatars = true;
            MaxOccupancy = 20;
            RefreshRate = 72.0f;
            VisualScriptingAcceleration = global::BS.VisualScriptingAcceleration.Default;
            ClippingPlane = new Vector2(0.02f, 1500.0f);
            SpawnPoint = Vector4.zero;

            PhysicsMoveSpeed = Defaults.PhysicsMoveSpeed;
            PhysicsMoveAcceleration = Defaults.PhysicsMoveAcceleration;
            PhysicsAirControlSpeed = Defaults.PhysicsAirControlSpeed;
            PhysicsAirControlAcceleration = Defaults.PhysicsAirControlAcceleration;
            PhysicsDrag = Defaults.PhysicsDrag;
            PhysicsFreeFallAngularDrag = Defaults.PhysicsFreeFallAngularDrag;
            PhysicsJumpStrength = Defaults.PhysicsJumpStrength;
            PhysicsHandPositionStrength = Defaults.PhysicsHandPositionStrength;
            PhysicsHandRotationStrength = Defaults.PhysicsHandRotationStrength;
            PhysicsHandSpringiness = Defaults.PhysicsHandSpringiness;
            PhysicsGrappleRange = Defaults.PhysicsGrappleRange;
            PhysicsGrappleReelSpeed = Defaults.PhysicsGrappleReelSpeed;
            PhysicsGrappleSpringiness = Defaults.PhysicsGrappleSpringiness;
            PhysicsGorillaMode = false;

            if (SceneAssetBundle != null)
            {
                await SceneAssetBundle.Unload();
                SceneAssetBundle = null;
            }
            foreach (var bundle in KitBundles.ToArray())
            {
                await bundle.Unload();
            }
            KitBundles.Clear();
            KitPaths.Clear();

            isDestroying = false;
        }
        // public void Destroy()
        // {
        // isDestroying = true;
        // destroyedAt = DateTime.Now;
        // LogLine.Do(LogLine.banterColor, LogTag.Banter, "Destroying instance: " + instanceId);
        // if(parentTransform == null) {
        //     return;
        // }
        // parentTransform.gameObject.name = "[Destroying] " + parentTransform.gameObject.name;
        // GameObject.Destroy(parentTransform.gameObject);
        // if(LeftHand != null) {
        //     GameObject.Destroy(LeftHand);
        // }
        // if(RightHand != null) {
        //     GameObject.Destroy(RightHand);
        // }
        // if(Head != null) {
        //     GameObject.Destroy(Head);
        // }
        // if(Body != null) {
        //     GameObject.Destroy(Body);
        // }
        // if(Cockpit != null) {
        //     GameObject.Destroy(Cockpit);
        // }
        // KitPaths.Clear();
        // allMats.Clear();
        // allShaders.Clear();

        // if (createdShaderMaterials.Count > 0)
        // {
        //     try
        //     {
        //         foreach (var mat in createdShaderMaterials)
        //         {
        //             try
        //             {
        //                 GameObject.Destroy(mat.Value);
        //             }
        //             catch (Exception ex)
        //             {
        //                 Debug.LogError("Error destroying created material, may leak!");
        //                 Debug.LogException(ex);
        //             }
        //         }
        //         createdShaderMaterials.Clear();
        //     } catch (Exception ex)
        //     {
        //         Debug.LogError("Error cleaning up created materials!");
        //         Debug.LogException(ex);
        //     }
        // }

        // }

        // public Dictionary<string, Material> allMats { get; } = new Dictionary<string, Material>();
        // public Dictionary<string, Shader> allShaders { get; } = new Dictionary<string, Shader>();

        //this is keyed off of a string which is a combination of the shader name, and (if there was a source material name) a plus, and the source material name
        //this is in case there are multiple source materials using the same shader, we want to keep an instance of each combination
        // public Dictionary<string, Material> createdShaderMaterials { get; } = new Dictionary<string, Material>();
    }
}
