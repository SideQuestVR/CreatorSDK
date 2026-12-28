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
        public bool EnableTeleport { get { return InPlay("enable_teleport", _EnableTeleport); } set { _EnableTeleport = value; scene.events.OnEnableTeleportChanged.Invoke(EnableTeleport); } }
        // On unless the space turns it off (it was off unless the space turned it on until Nov 2026). Each player can
        // still switch their own distance grab off in Controls.
        private bool _EnableForceGrab = true;
        public bool EnableForceGrab { get { return InPlay("enable_force_grab", _EnableForceGrab); } set { _EnableForceGrab = value; scene.events.OnEnableForceGrabChanged.Invoke(EnableForceGrab); } }
        private bool _EnableSpiderMan = false;
        public bool EnableSpiderMan { get { return InPlay("enable_spider_man", _EnableSpiderMan); } set { _EnableSpiderMan = value; scene.events.OnEnableSpiderManChanged.Invoke(EnableSpiderMan); } }
        private bool _EnableBirdFlight = true;
        public bool EnableBirdFlight { get { return InPlay("enable_bird_flight", _EnableBirdFlight); } set { _EnableBirdFlight = value; scene.events.OnEnableBirdFlightChanged.Invoke(EnableBirdFlight); } }
        /// <summary>How often distant players' movement is sent: <see cref="AvatarSyncModes.Social"/> (the default) or
        /// <see cref="AvatarSyncModes.Action"/>. A string so more modes can follow; the client treats one it doesn't
        /// know as Social.</summary>
        private string _AvatarSyncMode = AvatarSyncModes.Social;
        public string AvatarSyncMode { get { return _AvatarSyncMode; } set { _AvatarSyncMode = value; scene.events.OnAvatarSyncModeChanged.Invoke(value); } }
        /// <summary>Scales how far voices carry in this space, on top of each player's own Voice Distance (1 = unchanged).
        /// Stored as given; the app clamps it when it applies it.</summary>
        private float _VoiceDistanceMultiplier = 1f;
        public float VoiceDistanceMultiplier { get { return _VoiceDistanceMultiplier; } set { _VoiceDistanceMultiplier = value; scene.events.OnVoiceDistanceMultiplierChanged.Invoke(value); } }
        /// <summary>Scales how far megaphones carry in this space, apart from normal voices (their fade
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
        /// <summary>How much colour players' avatars keep, on this player's screen: 1 full colour (unless the space sets it),
        /// 0 black and white. Every avatar this player sees, custom ones too; nobody else's screen changes. Stored as given; the
        /// app clamps it when it applies it.</summary>
        private float _AvatarSaturation = 1f;
        public float AvatarSaturation { get { return _AvatarSaturation; } set { SetAvatarSaturation(value); } }
        /// <summary>Seconds the last change of <see cref="AvatarSaturation"/> takes on screen; 0 for at once.</summary>
        public float AvatarSaturationSeconds { get; private set; }
        /// <summary>Sets <see cref="AvatarSaturation"/>, fading there from what is on screen over <paramref name="seconds"/>.</summary>
        public void SetAvatarSaturation(float saturation, float seconds = 0f)
        {
            _AvatarSaturation = saturation;
            AvatarSaturationSeconds = seconds > 0f && !float.IsInfinity(seconds) ? seconds : 0f;
            scene.events.OnAvatarSaturationChanged.Invoke(saturation);
        }
        /// <summary>How big this player is in the world: 1 their normal size (unless the space sets it), 0.5 half of it, 2
        /// double. Only the player this client belongs to; everyone sees them at that size. One of the space's settings,
        /// and the one way to size a player: Player Scale on a BS Settings component or in a page's SetSettings, and
        /// Player size on the world's page on altvr.app (<see cref="ApplySite"/>), which nothing in the world changes
        /// unless its owner lets scripts. SetPlayerScale, SetPlayerHeight and their Visual Scripting nodes are switched
        /// off. Setting it ends a <see cref="PlayerHeight"/>. Stored as given; the app keeps it within 0.25 to 4 and
        /// reads it every frame.</summary>
        private float _PlayerScale = 1f;
        public float PlayerScale { get { return _PlayerScale; } set { _PlayerScale = value; _PlayerHeight = 0f; } }
        /// <summary>How tall this player is made, head to sole in metres, whatever their own height; 0 while
        /// <see cref="PlayerScale"/> says their size instead. The last one set counts. Not a height (0 or less): their normal
        /// size. Nothing a world can reach sets it any more: SetPlayerHeight and its node are switched off
        /// (<see cref="WarnPlayerSizeCall"/>), so that a player's size is a setting its owner can keep.</summary>
        private float _PlayerHeight = 0f;
        public float PlayerHeight
        {
            get { return _PlayerHeight; }
            set
            {
                if (!(value > 0f)) { PlayerScale = 1f; return; }
                _PlayerScale = 1f;
                _PlayerHeight = value;
            }
        }
        // How much taller a body is, head to sole, than its eyes are high: the built-in avatars' own, 1.75 m with the eyes at
        // 1.63 m (AvatarPosture.HeightBaseCm, AvatarBodyHeight.StandardEye).
        const float HeightPerEyeHeight = 1.75f / 1.63f;
        /// <summary>The size to give a player whose avatar's eyes are <paramref name="eyeHeight"/> metres up at normal size:
        /// <see cref="PlayerHeight"/> against their own full height while the space asks for a height, or
        /// <see cref="PlayerScale"/>.</summary>
        public float PlayerScaleFor(float eyeHeight) =>
            _PlayerHeight <= 0f ? _PlayerScale : eyeHeight > 0.2f ? _PlayerHeight / (eyeHeight * HeightPerEyeHeight) : 1f;
        /// <summary>
        /// The nearest a near clipping plane goes for a tiny player, in metres. Quest's depth is 24-bit fixed point, whose
        /// steps at a distance grow as the near plane comes in: with 0.005 (0.02 for a player of a quarter size), surfaces
        /// 1 cm apart flicker from about 30 m, with 0.01 from about 40 m, with 0.02 from about 60 m. PC's is 32-bit floating
        /// point and reversed, which a small near plane costs nothing.
        /// </summary>
        public static float LeastNearClip => Application.isMobilePlatform ? 0.01f : 0.005f;
        /// <summary>
        /// The near clipping plane for a player of size <paramref name="playerScale"/>, from the space's own for a normal one:
        /// their eyes, hands and menu are that much closer together, and a camera's planes are in world metres whatever scale
        /// it has. A tiny player's stops at <paramref name="least"/>, or at the space's own when that is nearer still; a giant's
        /// stops well before the far plane. The far plane is not scaled: the space stays its size.
        /// </summary>
        public static float NearClipFor(float near, float far, float playerScale, float least)
        {
            float scaled = near * playerScale;
            return playerScale < 1f ? Mathf.Max(scaled, Mathf.Min(near, least)) : Mathf.Min(scaled, Mathf.Max(near, far * 0.5f));
        }
        /// <summary>Players can run (hold Shift on desktop, click the left stick in VR). On unless the space turns it off;
        /// off, everyone moves at the space's walking speed only.</summary>
        private bool _EnableRun = true;
        public bool EnableRun { get { return InPlay("enable_run", _EnableRun); } set { _EnableRun = value; scene.events.OnEnableRunChanged.Invoke(EnableRun); } }
        /// <summary>The furthest players can teleport in this space, in metres along the ground. 0 = the space sets no
        /// limit and each player's own Teleport Range applies (8 m unless they change it, up to 100 m). Above 0 it
        /// caps every player's range; it never lengthens one. Stored as given; the app ignores negative values.</summary>
        private float _TeleportMaxRange = 0f;
        public float TeleportMaxRange { get { return InPlay("teleport_max_range", _TeleportMaxRange); } set { _TeleportMaxRange = value; scene.events.OnTeleportMaxRangeChanged.Invoke(TeleportMaxRange); } }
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
        // Custom avatars and their scripts, read by the app's avatar services. The locks latch, like IsMegaphoneLocked; while
        // the site controls the world, its allow_custom_avatars and allow_custom_avatar_scripting decide both (ApplySite).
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
        /// <summary>Players can open portals to other worlds from their menu here, and see the ones other players open
        /// (the app's PortalService, a game lobby's portal too). On unless the site turns it off. The world's own portals
        /// (BS Portal, placed or made by its scripts) work regardless.</summary>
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
        public float RefreshRate { get { return _RefreshRate; } set { _RefreshRate = value; RaiseRefreshRate(); } }
        /// <summary>Asks for the rate this headset should run at: the world's, or a <see cref="BSLowEndRefreshRate"/>'s in its place.</summary>
        internal void RaiseRefreshRate() => scene.events.OnRefreshRateChanged.Invoke(BSLowEndRefreshRate.For(_RefreshRate));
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
        public float PhysicsMoveSpeed { get { return InPlay("physics_move_speed", _physicsMoveSpeed); } set { _physicsMoveSpeed = value; scene.events.OnPhysicsMoveSpeedChanged.Invoke(PhysicsMoveSpeed); } }
        private float _physicsMoveAcceleration = Defaults.PhysicsMoveAcceleration;
        public float PhysicsMoveAcceleration { get { return InPlay("physics_move_acceleration", _physicsMoveAcceleration); } set { _physicsMoveAcceleration = value; scene.events.OnPhysicsMoveAccelerationChanged.Invoke(PhysicsMoveAcceleration); } }
        private float _physicsAirControlSpeed = Defaults.PhysicsAirControlSpeed;
        public float PhysicsAirControlSpeed { get { return InPlay("physics_air_control_speed", _physicsAirControlSpeed); } set { _physicsAirControlSpeed = value; scene.events.OnPhysicsAirControlSpeedChanged.Invoke(PhysicsAirControlSpeed); } }
        private float _physicsAirControlAcceleration = Defaults.PhysicsAirControlAcceleration;
        public float PhysicsAirControlAcceleration { get { return InPlay("physics_air_control_acceleration", _physicsAirControlAcceleration); } set { _physicsAirControlAcceleration = value; scene.events.OnPhysicsAirControlAccelerationChanged.Invoke(PhysicsAirControlAcceleration); } }
        private float _physicsDrag = Defaults.PhysicsDrag;
        public float PhysicsDrag { get { return InPlay("physics_drag", _physicsDrag); } set { _physicsDrag = value; scene.events.OnPhysicsDragChanged.Invoke(PhysicsDrag); } }
        // Angular drag while the player's body tumbles freely: the client applies it to the torso (ScenePhysicsApplier),
        // whose rotation is free only for players who turned on Free Fall in their own settings.
        private float _physicsFreeFallAngularDrag = Defaults.PhysicsFreeFallAngularDrag;
        public float PhysicsFreeFallAngularDrag { get { return _physicsFreeFallAngularDrag; } set { _physicsFreeFallAngularDrag = value; scene.events.OnPhysicsFreeFallAngularDragChanged.Invoke(value); } }
        private float _physicsJumpStrength = Defaults.PhysicsJumpStrength;
        public float PhysicsJumpStrength { get { return InPlay("physics_jump_strength", _physicsJumpStrength); } set { _physicsJumpStrength = value; scene.events.OnPhysicsJumpStrengthChanged.Invoke(PhysicsJumpStrength); } }
        private float _physicsHandPositionStrength = Defaults.PhysicsHandPositionStrength;
        public float PhysicsHandPositionStrength { get { return InPlay("physics_hand_position_strength", _physicsHandPositionStrength); } set { _physicsHandPositionStrength = value; scene.events.OnPhysicsHandPositionStrengthChanged.Invoke(PhysicsHandPositionStrength); } }
        private float _physicsHandRotationStrength = Defaults.PhysicsHandRotationStrength;
        public float PhysicsHandRotationStrength { get { return InPlay("physics_hand_rotation_strength", _physicsHandRotationStrength); } set { _physicsHandRotationStrength = value; scene.events.OnPhysicsHandRotationStrengthChanged.Invoke(PhysicsHandRotationStrength); } }
        private float _physicsHandSpringiness = Defaults.PhysicsHandSpringiness;
        public float PhysicsHandSpringiness { get { return InPlay("physics_hand_springiness", _physicsHandSpringiness); } set { _physicsHandSpringiness = value; scene.events.OnPhysicsHandSpringinessChanged.Invoke(PhysicsHandSpringiness); } }
        private float _physicsGrappleRange = Defaults.PhysicsGrappleRange;
        public float PhysicsGrappleRange { get { return InPlay("physics_grapple_range", _physicsGrappleRange); } set { _physicsGrappleRange = value; scene.events.OnPhysicsGrappleRangeChanged.Invoke(PhysicsGrappleRange); } }
        private float _physicsGrappleReelSpeed = Defaults.PhysicsGrappleReelSpeed;
        public float PhysicsGrappleReelSpeed { get { return InPlay("physics_grapple_reel_speed", _physicsGrappleReelSpeed); } set { _physicsGrappleReelSpeed = value; scene.events.OnPhysicsGrappleReelSpeedChanged.Invoke(PhysicsGrappleReelSpeed); } }
        private float _physicsGrappleSpringiness = Defaults.PhysicsGrappleSpringiness;
        public float PhysicsGrappleSpringiness { get { return InPlay("physics_grapple_springiness", _physicsGrappleSpringiness); } set { _physicsGrappleSpringiness = value; scene.events.OnPhysicsGrappleSpringinessChanged.Invoke(PhysicsGrappleSpringiness); } }
        private bool _physicsGorillaMode = false;
        public bool PhysicsGorillaMode { get { return InPlay("physics_gorilla_mode", _physicsGorillaMode); } set { _physicsGorillaMode = value; scene.events.OnPhysicsGorillaModeChanged.Invoke(PhysicsGorillaMode); } }


        // Abilities and gravity that only the site, zones, BS Player Physics and signed changes set (no SetSettings name).
        private bool _EnableJump = true;
        /// <summary>Players can jump. On unless the site, a zone, BS Player Physics or a signed change turns it off. A
        /// page's SetCanJump can't turn on what this turns off.</summary>
        public bool EnableJump { get { return InPlay("enable_jump", _EnableJump); } set { _EnableJump = value; scene.events.OnEnableJumpChanged.Invoke(EnableJump); } }
        private bool _EnableCrouch = true;
        /// <summary>Players can crouch. As <see cref="EnableJump"/>.</summary>
        public bool EnableCrouch { get { return InPlay("enable_crouch", _EnableCrouch); } set { _EnableCrouch = value; scene.events.OnEnableCrouchChanged.Invoke(EnableCrouch); } }
        private bool _EnableGrab = true;
        /// <summary>Players can pick objects up by hand. As <see cref="EnableJump"/>.</summary>
        public bool EnableGrab { get { return InPlay("enable_grab", _EnableGrab); } set { _EnableGrab = value; scene.events.OnEnableGrabChanged.Invoke(EnableGrab); } }
        private float _physicsGravity = float.NaN;
        /// <summary>
        /// Gravity in metres per second squared, straight down (a negative number pulls up). NaN: nothing in force sets
        /// it, and the world's own gravity stands (a script's, or the project's). The site sets it only when the owner
        /// chose a value; zones, BS Player Physics and signed changes over it.
        /// </summary>
        public float PhysicsGravity { get { return InPlay("physics_gravity", _physicsGravity); } set { _physicsGravity = value; scene.events.OnPhysicsGravityChanged.Invoke(PhysicsGravity); } }

        /// <summary>
        /// What is in force over the world's own values of the settings that can change in play
        /// (<see cref="BSPhysicsSetting"/>): zones, then BS Player Physics components, then a signed change. The
        /// properties above read through it, and their events are raised with the value in force when it changes.
        /// </summary>
        public BSPhysicsLayers PhysicsLayers { get; } = new BSPhysicsLayers();

        bool InPlay(string key, bool own) => PhysicsLayers.TryGet(key, out var value) ? value > 0.5f : own;
        float InPlay(string key, float own) => PhysicsLayers.TryGet(key, out var value) ? value : own;

        // A layer began, changed or ended: the settings it touched are told their value in force.
        void RaiseInPlay(IReadOnlyList<string> keys)
        {
            foreach (string key in keys)
            {
                switch (key)
                {
                    case "enable_teleport": scene.events.OnEnableTeleportChanged.Invoke(EnableTeleport); break;
                    case "teleport_max_range": scene.events.OnTeleportMaxRangeChanged.Invoke(TeleportMaxRange); break;
                    case "enable_run": scene.events.OnEnableRunChanged.Invoke(EnableRun); break;
                    case "enable_jump": scene.events.OnEnableJumpChanged.Invoke(EnableJump); break;
                    case "enable_crouch": scene.events.OnEnableCrouchChanged.Invoke(EnableCrouch); break;
                    case "enable_grab": scene.events.OnEnableGrabChanged.Invoke(EnableGrab); break;
                    case "enable_force_grab": scene.events.OnEnableForceGrabChanged.Invoke(EnableForceGrab); break;
                    case "enable_spider_man": scene.events.OnEnableSpiderManChanged.Invoke(EnableSpiderMan); break;
                    case "enable_bird_flight": scene.events.OnEnableBirdFlightChanged.Invoke(EnableBirdFlight); break;
                    case "physics_gravity": scene.events.OnPhysicsGravityChanged.Invoke(PhysicsGravity); break;
                    case "physics_move_speed": scene.events.OnPhysicsMoveSpeedChanged.Invoke(PhysicsMoveSpeed); break;
                    case "physics_move_acceleration": scene.events.OnPhysicsMoveAccelerationChanged.Invoke(PhysicsMoveAcceleration); break;
                    case "physics_air_control_speed": scene.events.OnPhysicsAirControlSpeedChanged.Invoke(PhysicsAirControlSpeed); break;
                    case "physics_air_control_acceleration": scene.events.OnPhysicsAirControlAccelerationChanged.Invoke(PhysicsAirControlAcceleration); break;
                    case "physics_drag": scene.events.OnPhysicsDragChanged.Invoke(PhysicsDrag); break;
                    case "physics_jump_strength": scene.events.OnPhysicsJumpStrengthChanged.Invoke(PhysicsJumpStrength); break;
                    case "physics_hand_position_strength": scene.events.OnPhysicsHandPositionStrengthChanged.Invoke(PhysicsHandPositionStrength); break;
                    case "physics_hand_rotation_strength": scene.events.OnPhysicsHandRotationStrengthChanged.Invoke(PhysicsHandRotationStrength); break;
                    case "physics_hand_springiness": scene.events.OnPhysicsHandSpringinessChanged.Invoke(PhysicsHandSpringiness); break;
                    case "physics_grapple_range": scene.events.OnPhysicsGrappleRangeChanged.Invoke(PhysicsGrappleRange); break;
                    case "physics_grapple_reel_speed": scene.events.OnPhysicsGrappleReelSpeedChanged.Invoke(PhysicsGrappleReelSpeed); break;
                    case "physics_grapple_springiness": scene.events.OnPhysicsGrappleSpringinessChanged.Invoke(PhysicsGrappleSpringiness); break;
                    case "physics_gorilla_mode": scene.events.OnPhysicsGorillaModeChanged.Invoke(PhysicsGorillaMode); break;
                }
            }
        }

        public bool IsSettingsLocked = false;
        public bool IsPhysicsSettingsLocked = false;

        /// <summary>The settings on the world's edit page on altvr.app are in force (<see cref="ApplySite"/>): the page,
        /// a BS Settings component and the locks no longer change those, unless <see cref="ScriptPhysics"/> is "any".
        /// False until the space is joined.</summary>
        public bool IsSiteControlled { get; private set; }

        /// <summary>The site's "Scripts may change physics": <see cref="BSSiteSettings.ScriptPhysicsOff"/>,
        /// <see cref="BSSiteSettings.ScriptPhysicsSigned"/> or <see cref="BSSiteSettings.ScriptPhysicsAny"/>. Only
        /// read while <see cref="IsSiteControlled"/>.</summary>
        public string ScriptPhysics { get; private set; } = BSSiteSettings.ScriptPhysicsAny;

        /// <summary>
        /// Whether the world's scripts may change player physics, gravity, time and abilities in play: BS Player Physics,
        /// SetSettings, BS Settings, gravity and time scale, pushes. A world whose settings never came from the site
        /// keeps every freedom it had.
        /// </summary>
        public bool ScriptsMayChangePhysics => !IsSiteControlled || ScriptPhysics == BSSiteSettings.ScriptPhysicsAny;

        /// <summary>Whether changes signed by the owner's server are taken (signed, or any).</summary>
        public bool SignedChangesAllowed => IsSiteControlled && (ScriptPhysics == BSSiteSettings.ScriptPhysicsSigned || ScriptPhysics == BSSiteSettings.ScriptPhysicsAny);

        private bool _AllowScriptTeleport = true;
        /// <summary>The site's "Scripts may move players": off, a page's or graph's TeleportTo does nothing. Spawns,
        /// teleporters, portals and players' own teleports are not scripts.</summary>
        public bool AllowScriptTeleport => _AllowScriptTeleport;

        // Site keys the world's own scripts (SetSettings, BS Settings) changed since this load, and the values a page last
        // sent, by SetSettings name. With "any", the site's value does not replace one the world chose itself.
        readonly HashSet<string> _scriptSet = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _pageSent = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// A page's SetSettings sends every setting, so only the ones whose value differs from what it sent last time
        /// (or, the first time, from the starting value) are ones it changed. Records the value, and the site key as the
        /// world's own choice. True when this one changed.
        /// </summary>
        /// <param name="named">The page named this one alone (SetSomeSettings, or SetSettings' spawn point): it is meant, whatever its value.</param>
        internal bool PageChanged(string setting, string raw, bool named = false)
        {
            bool changed = named || (_pageSent.TryGetValue(setting, out var before)
                ? before != raw
                : !BSSiteSettings.IsDefault(setting, BSSiteSettings.ReadPageValue(setting, raw)));
            // A size named alone is not what SetSettings sent: a later SetSettings meant for something else, carrying
            // the size its own object still has, does not undo it (as it never undid SetPlayerScale).
            if (!(named && setting == SettingsMap.PlayerScale)) _pageSent[setting] = raw;
            // A latch's "0" does nothing (they only ever lock), so it is no change and no choice of the world's.
            if (IsLatch(setting) && raw != "1") return false;
            // A value a lock kept out never became the world's.
            if (changed && !IsLockedFor(setting)) MarkScriptSet(setting);
            return changed;
        }

        /// <summary>The site-owned latches: they only ever lock, whatever SettingsLocked says.</summary>
        static bool IsLatch(string setting) =>
            setting == SettingsMap.MegaphoneLocked || setting == SettingsMap.CustomAvatarsLocked ||
            setting == SettingsMap.CustomAvatarScriptingLocked;

        /// <summary>Whether the world's own lock keeps a SetSettings value out (the latches are apart from the locks).</summary>
        bool IsLockedFor(string setting) =>
            !IsLatch(setting) && (setting.StartsWith("Physics", StringComparison.Ordinal) ? IsPhysicsSettingsLocked : IsSettingsLocked);

        /// <summary>The world's own script chose this one (by SetSettings name or BS Settings property).</summary>
        internal void MarkScriptSet(string setting)
        {
            var key = BSSiteSettings.SiteKey(setting);
            if (key != null) _scriptSet.Add(key);
        }

        bool _warnedSiteOwned, _warnedSizeCall;

        /// <summary>
        /// Once a load: the world's page used a way of sizing the player that is switched off (SetPlayerHeight; the page
        /// side of SetPlayerScale says so itself). Player Scale in the space's settings is the one way.
        /// </summary>
        internal void WarnPlayerSizeCall(string what)
        {
            if (_warnedSizeCall) return;
            _warnedSizeCall = true;
            Debug.LogWarning($"[SceneSettings] {what} is deprecated and does nothing. Set Player Scale in the world's settings " +
                             "instead: on a BS Settings component, or with SetSettings or SetSomeSettings on the page.");
        }

        /// <summary>Once a load: the world tried to change a setting the site decides, and why it didn't.</summary>
        internal void WarnSiteOwned(string setting, string by)
        {
            if (_warnedSiteOwned) return;
            _warnedSiteOwned = true;
            Debug.LogWarning($"[WorldSettings] {by} can't change {setting}: this world's settings are set on altvr.app " +
                             "(Edit world > Settings). To let scripts change them, choose Scripts may change physics: Any script there.");
        }

        /// <summary>
        /// Puts the owner's settings from altvr.app in force, over anything the world set while it loaded: each one the
        /// website has (<see cref="BSSiteSettings"/>) takes its value in <paramref name="site"/>, or its default. Values
        /// are bool, number or string. Nothing is raised for a setting that is already right. With "Scripts may change
        /// physics: Any script", a setting the world's own page or BS Settings already changed this load keeps the
        /// world's value, as it did before the site had settings.
        /// </summary>
        public void ApplySite(IReadOnlyDictionary<string, object> site)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));
            var from = new BSSiteSettings.Reader(site);
            const float physicsMax = 10000f, distanceMax = 1000000f;
            IsSiteControlled = true;
            _warnedSiteOwned = false;
            // Any script unless the owner chose otherwise (the site's default since 2026-12-05; it was Never).
            ScriptPhysics = from.Choice("script_physics", BSSiteSettings.ScriptPhysicsAny,
                BSSiteSettings.ScriptPhysicsOff, BSSiteSettings.ScriptPhysicsSigned, BSSiteSettings.ScriptPhysicsAny);
            _AllowScriptTeleport = from.On("allow_script_teleport", true);
            bool keepWorlds = ScriptPhysics == BSSiteSettings.ScriptPhysicsAny;
            bool Site(string key) => !(keepWorlds && _scriptSet.Contains(key));

            if (Site("enable_teleport")) Change(_EnableTeleport, from.On("enable_teleport", true), v => EnableTeleport = v);
            if (Site("teleport_max_range")) Change(_TeleportMaxRange, from.Number("teleport_max_range", 0f, 0f, 100f), v => TeleportMaxRange = v);
            if (Site("enable_run")) Change(_EnableRun, from.On("enable_run", true), v => EnableRun = v);
            Change(_EnableJump, from.On("enable_jump", true), v => EnableJump = v);
            Change(_EnableCrouch, from.On("enable_crouch", true), v => EnableCrouch = v);
            Change(_EnableGrab, from.On("enable_grab", true), v => EnableGrab = v);
            if (Site("enable_force_grab")) Change(_EnableForceGrab, from.On("enable_force_grab", true), v => EnableForceGrab = v);
            if (Site("enable_spider_man")) Change(_EnableSpiderMan, from.On("enable_spider_man", false), v => EnableSpiderMan = v);
            if (Site("enable_bird_flight")) Change(_EnableBirdFlight, from.On("enable_bird_flight", true), v => EnableBirdFlight = v);

            if (Site("enable_nametags")) Change(_EnableNametags, from.On("enable_nametags", true), v => EnableNametags = v);
            if (Site("enable_radar")) Change(_EnableRadar, from.On("enable_radar", true), v => EnableRadar = v);
            if (Site("enable_hand_hold")) Change(_EnableHandHold, from.On("enable_hand_hold", true), v => EnableHandHold = v);
            if (Site("enable_avatars")) Change(_EnableAvatars, from.On("enable_avatars", true), v => EnableAvatars = v);
            if (Site("enable_user_ui_collider")) Change(_EnableUserUICollider, from.On("enable_user_ui_collider", true), v => EnableUserUICollider = v);
            if (Site("enable_browser_streaming")) Change(_EnableBrowserStreaming, from.On("enable_browser_streaming", true), v => EnableBrowserStreaming = v);
            if (Site("enable_portals")) Change(_EnablePortals, from.On("enable_portals", true), v => EnablePortals = v);
            // Each switch takes its lock with it, as the megaphone's choice does: the world's latch doesn't hold against
            // its owner's choice.
            if (Site("allow_custom_avatars"))
            {
                Change(_CustomAvatarsAllowed, from.On("allow_custom_avatars", true), v => CustomAvatarsAllowed = v);
                if (_IsCustomAvatarsLocked)
                {
                    _IsCustomAvatarsLocked = false;
                    scene.events.OnIsCustomAvatarsLockedChanged.Invoke(false);
                }
            }
            if (Site("allow_custom_avatar_scripting"))
            {
                Change(_CustomAvatarScriptingAllowed, from.On("allow_custom_avatar_scripting", false), v => CustomAvatarScriptingAllowed = v);
                if (_IsCustomAvatarScriptingLocked)
                {
                    _IsCustomAvatarScriptingLocked = false;
                    scene.events.OnIsCustomAvatarScriptingLockedChanged.Invoke(false);
                }
            }

            if (Site("voice_distance_multiplier")) Change(_VoiceDistanceMultiplier, from.Number("voice_distance_multiplier", 1f, 0.1f, 10f), v => VoiceDistanceMultiplier = v);
            if (Site("megaphone"))
            {
                string megaphone = from.Choice("megaphone", BSSiteSettings.MegaphoneVolumes,
                    BSSiteSettings.MegaphoneModerators, BSSiteSettings.MegaphoneVolumes, BSSiteSettings.MegaphoneEveryone);
                Change(_EnableMegaphone, megaphone == BSSiteSettings.MegaphoneEveryone, v => EnableMegaphone = v);
                // Past the latch: the world's lock doesn't hold against its owner's choice.
                bool megaphoneLocked = megaphone == BSSiteSettings.MegaphoneModerators;
                if (_IsMegaphoneLocked != megaphoneLocked)
                {
                    _IsMegaphoneLocked = megaphoneLocked;
                    scene.events.OnIsMegaphoneLockedChanged.Invoke(megaphoneLocked);
                }
            }
            // 0 (follow voices) is below its range, and what it falls back to.
            if (Site("megaphone_distance_multiplier")) Change(_MegaphoneDistanceMultiplier, from.Number("megaphone_distance_multiplier", 0f, 0.1f, 100f), v => MegaphoneDistanceMultiplier = v);

            if (Site("enable_safety_net")) Change(_EnableSafetyNet, from.On("enable_safety_net", true), v => EnableSafetyNet = v);
            if (Site("safety_net_height")) Change(_SafetyNetHeight, from.Number("safety_net_height", -250f, -distanceMax, distanceMax), v => SafetyNetHeight = v);
            if (Site("enable_distance_limit")) Change(_EnableDistanceLimit, from.On("enable_distance_limit", true), v => EnableDistanceLimit = v);

            if (Site("refresh_rate")) Change(_RefreshRate, from.Number("refresh_rate", 72f, 60f, 144f), v => RefreshRate = v);
            if (Site("clipping_near"))
            {
                var clipping = new Vector2(from.Number("clipping_near", 0.02f, 0.001f, 10f), from.Number("clipping_far", 1500f, 1f, distanceMax));
                Change(_ClippingPlane, clipping.x < clipping.y ? clipping : new Vector2(0.02f, 1500f), v => ClippingPlane = v);
            }
            if (Site("avatar_sync_mode")) Change(_AvatarSyncMode, from.Choice("avatar_sync_mode", AvatarSyncModes.Social, AvatarSyncModes.Social, AvatarSyncModes.Action), v => AvatarSyncMode = v);

            // Gravity only when the owner chose one: a world with none keeps its own (a script's, or the project's).
            if (site.ContainsKey("physics_gravity"))
                Change(_physicsGravity, from.Number("physics_gravity", 9.8f, -100f, 100f), v => PhysicsGravity = v);
            if (Site("physics_move_speed")) Change(_physicsMoveSpeed, from.Number("physics_move_speed", Defaults.PhysicsMoveSpeed, 0f, physicsMax), v => PhysicsMoveSpeed = v);
            if (Site("physics_move_acceleration")) Change(_physicsMoveAcceleration, from.Number("physics_move_acceleration", Defaults.PhysicsMoveAcceleration, 2.2f, physicsMax), v => PhysicsMoveAcceleration = v);
            if (Site("physics_air_control_speed")) Change(_physicsAirControlSpeed, from.Number("physics_air_control_speed", Defaults.PhysicsAirControlSpeed, 0f, physicsMax), v => PhysicsAirControlSpeed = v);
            if (Site("physics_air_control_acceleration")) Change(_physicsAirControlAcceleration, from.Number("physics_air_control_acceleration", Defaults.PhysicsAirControlAcceleration, 0f, physicsMax), v => PhysicsAirControlAcceleration = v);
            if (Site("physics_drag")) Change(_physicsDrag, from.Number("physics_drag", Defaults.PhysicsDrag, 0f, physicsMax), v => PhysicsDrag = v);
            if (Site("physics_free_fall_angular_drag")) Change(_physicsFreeFallAngularDrag, from.Number("physics_free_fall_angular_drag", Defaults.PhysicsFreeFallAngularDrag, 0f, physicsMax), v => PhysicsFreeFallAngularDrag = v);
            if (Site("physics_jump_strength")) Change(_physicsJumpStrength, from.Number("physics_jump_strength", Defaults.PhysicsJumpStrength, 0f, physicsMax), v => PhysicsJumpStrength = v);
            if (Site("physics_hand_position_strength")) Change(_physicsHandPositionStrength, from.Number("physics_hand_position_strength", Defaults.PhysicsHandPositionStrength, 0f, physicsMax), v => PhysicsHandPositionStrength = v);
            if (Site("physics_hand_rotation_strength")) Change(_physicsHandRotationStrength, from.Number("physics_hand_rotation_strength", Defaults.PhysicsHandRotationStrength, 0f, physicsMax), v => PhysicsHandRotationStrength = v);
            if (Site("physics_hand_springiness")) Change(_physicsHandSpringiness, from.Number("physics_hand_springiness", Defaults.PhysicsHandSpringiness, 0.01f, physicsMax), v => PhysicsHandSpringiness = v);
            if (Site("physics_grapple_range")) Change(_physicsGrappleRange, from.Number("physics_grapple_range", Defaults.PhysicsGrappleRange, 0f, distanceMax), v => PhysicsGrappleRange = v);
            if (Site("physics_grapple_reel_speed")) Change(_physicsGrappleReelSpeed, from.Number("physics_grapple_reel_speed", Defaults.PhysicsGrappleReelSpeed, 0f, physicsMax), v => PhysicsGrappleReelSpeed = v);
            if (Site("physics_grapple_springiness")) Change(_physicsGrappleSpringiness, from.Number("physics_grapple_springiness", Defaults.PhysicsGrappleSpringiness, 0.01f, physicsMax), v => PhysicsGrappleSpringiness = v);
            if (Site("physics_gorilla_mode")) Change(_physicsGorillaMode, from.On("physics_gorilla_mode", false), v => PhysicsGorillaMode = v);

            // The site's size ends a height too (nothing a world can reach sets one any more).
            if (Site("player_scale"))
            {
                float size = from.Number("player_scale", 1f, 0.25f, 4f);
                if (_PlayerScale != size || _PlayerHeight > 0f) PlayerScale = size;
            }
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
            PhysicsLayers.Changed += RaiseInPlay;
            LogLine.Do(LogLine.banterColor, LogTag.Banter, "Creating instance: " + instanceId);
        }
        public string instanceId { get; private set; }
        /// <summary>
        /// What only a check for destroyed objects can find, a frame later: Destroy takes effect at the end of this one.
        /// </summary>
        static async void SweepOnceGone()
        {
            try
            {
                await new WaitForSecondsRealtime(0.1f);
                BSGLTF.ReleaseUnheldImports();
                // Visual Scripting does this when a scene unloads, which leaving a world without a bundle never does.
                GraphReference.FreeInvalidInterns();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        public void Destroy()
        {
            LogLine.Do(LogLine.banterColor, LogTag.Banter, "Destroying instance: " + instanceId);
            if (parentTransform == null)
            {
                return;
            }
            // The panels that showed these go with the world. Not in the editor: a panel in the creator's own open scene
            // stays when the page reloads, and its picture with it.
            if (!Application.isEditor)
            {
                BS.UI.Bridge.UIElementBridge.ClearTextureCache();
                BS.UI.Core.UIElementResolver.ClearCache();
            }
            if (Application.isPlaying) SweepOnceGone();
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
            // What zones, components and a signed change had in force goes with the world; then the world's own values.
            PhysicsLayers.Clear();
            ScriptPhysics = BSSiteSettings.ScriptPhysicsAny;
            _AllowScriptTeleport = true;
            _scriptSet.Clear();
            _pageSent.Clear();
            _warnedSiteOwned = false;
            _warnedSizeCall = false;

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
            AvatarSaturation = 1f;
            PlayerScale = 1f;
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
            EnableJump = true;
            EnableCrouch = true;
            EnableGrab = true;
            PhysicsGravity = float.NaN;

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
