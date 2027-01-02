// <mirror source="Assets/Systems/SceneEvents/BanterSceneEventHandler.cs" sha256="7548b1f2d2d7ea8c636d8951feb4ea0978a99cbb454fb937596ca14329d73b74" mode="port" />
// BanterSceneEventHandler's handling of the local player, on the SDK's FlexaBody player: teleports and the spawn point
// they record, portal travel, the safety net's respawn, the clipping planes, the world's teleport switch, the safety net
// and the distance limit, player forces, the legacy player lock, the scene reset of all of those and of the page's
// input switches, and the hand and head collider tags (TagLocalHandsAndHead). Substitutions:
//   OnCageOpening (the loading cage opens)  -> the page's scene reaching UNITY_READY: the SDK has no loading cage. No
//                                              freeze before it either, as nothing would end one for a page that fails
//   FlexaInputLeases (teleport, lock)       -> ActionsSystem.HeldActions, which this player is the only one to hold
// Left out, as the app's own: users and the loading cage, one-shots, toasts, deep links, the refresh rate, the gravity,
// render settings, layer collision and time scale resets, occlusion culling, collection, guests, world files, groups,
// saved values, pose publishing, the space's player physics (ScenePhysicsApplier) and UIInputLock's hand blocks.
#if !GREENFIELD_PROJECT
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS
{
    public partial class BSFlexaPlayer
    {
        Teleporter _teleporter;
        float _defaultNearClip, _defaultFarClip;
        float _nearClip;       // at the player's normal size, as the space last set it
        float _clipScale = 1f; // the player's size the camera's near plane was last set for
        SceneState _lastState;

        // The world's teleport switch and its legacy player lock, as ActionsSystem.HeldActions bits.
        bool _teleportOff, _legacyLock;

        // The space's fall safety net, as its scene settings last said (NaN height = the Teleporter's own).
        bool _safetyNetOn = true;
        float _safetyNetHeight = float.NaN;
        bool _distanceLimitOn = true;

        void HookScene()
        {
            if (Camera != null)
            {
                _defaultNearClip = _nearClip = Camera.nearClipPlane;
                _defaultFarClip = Camera.farClipPlane;
            }
            _teleporter = GetComponentInChildren<Teleporter>(true);
            // FlexaBody's own fall safety net moves the player without OnTeleport. It's a respawn to the world.
            if (_teleporter != null)
                _teleporter.SafetyNetRespawned += OnSafetyNetRespawned;
            TagLocalHandsAndHead();
            if (_scene == null)
                return;
            _lastState = _scene.state;
            var events = _scene.events;
            events.OnTeleport.AddListener(OnTeleport);
            events.OnPortalTravel.AddListener(OnPortalTravel);
            events.OnAddPlayerForce.AddListener(OnAddPlayerForce);
            events.OnLegacyPlayerLockChanged.AddListener(OnLegacyPlayerLockChanged);
            events.OnClippingPlaneChanged.AddListener(OnClippingPlaneChanged);
            events.OnEnableTeleportChanged.AddListener(OnEnableTeleportChanged);
            events.OnEnableSafetyNetChanged.AddListener(OnEnableSafetyNetChanged);
            events.OnSafetyNetHeightChanged.AddListener(OnSafetyNetHeightChanged);
            events.OnEnableDistanceLimitChanged.AddListener(OnEnableDistanceLimitChanged);
            events.OnSceneReset.AddListener(OnSceneReset);
        }

        // The hands and head as the app tags them, so a world trigger can tell which part touched it and
        // BSScene.GetUserFromCollider (User From Collider, e.detail.user) finds the local user from any of them. The
        // prefab tags the body and feet; FlexaBody's hand, finger and head colliders only get theirs here. Only this
        // player's: the app's scene-wide search would also tag another FlexaBody rig in the scene.
        void TagLocalHandsAndHead()
        {
            int tagged = 0;
            foreach (var hand in GetComponentsInChildren<PhysicsHand>(true))
            {
                string tag = hand.HandId == HandID.Left ? "BSLocalCharacterLeftHand" : "BSLocalCharacterRightHand";
                if (hand.Col != null) { hand.Col.tag = tag; tagged++; }
                if (hand.FingerColliders != null)
                    foreach (var finger in hand.FingerColliders)
                        if (finger != null) { finger.tag = tag; tagged++; }
            }
            var torso = GetComponentInChildren<FlexaTorso>(true);
            if (torso != null && torso.HeadCollider != null) { torso.HeadCollider.tag = "BSLocalCharacterHead"; tagged++; }
            LogLine.Do($"[Player] Tagged {tagged} hand/head collider(s) as BSLocalCharacter* for trigger detection.");
        }

        void UnhookScene()
        {
            if (_teleporter != null)
                _teleporter.SafetyNetRespawned -= OnSafetyNetRespawned;
            // Play is ending: nothing holds the player's actions any more.
            _teleportOff = _legacyLock = false;
            ApplyHeldActions();
            if (_scene == null)
                return;
            var events = _scene.events;
            events.OnTeleport.RemoveListener(OnTeleport);
            events.OnPortalTravel.RemoveListener(OnPortalTravel);
            events.OnAddPlayerForce.RemoveListener(OnAddPlayerForce);
            events.OnLegacyPlayerLockChanged.RemoveListener(OnLegacyPlayerLockChanged);
            events.OnClippingPlaneChanged.RemoveListener(OnClippingPlaneChanged);
            events.OnEnableTeleportChanged.RemoveListener(OnEnableTeleportChanged);
            events.OnEnableSafetyNetChanged.RemoveListener(OnEnableSafetyNetChanged);
            events.OnSafetyNetHeightChanged.RemoveListener(OnSafetyNetHeightChanged);
            events.OnEnableDistanceLimitChanged.RemoveListener(OnEnableDistanceLimitChanged);
            events.OnSceneReset.RemoveListener(OnSceneReset);
        }

        void OnTeleport(Vector3 point, Vector3 rotation, bool stopVelocity, bool isSpawn)
        {
            var settings = _scene.settings;
            var arrival = new Vector4(point.x, point.y, point.z, rotation.y);
            if (settings != null && RecordsAsSpawnPoint(_scene.state, isSpawn, settings.HasSpawnPoint, arrival.Equals(settings.SpawnPoint)))
                settings.SpawnPoint = arrival;
            TeleportPlayer(point, rotation, stopVelocity, isSpawn);
        }

        // A Walk Through teleporter: keep the player's offset, facing and momentum relative to the portal.
        void OnPortalTravel(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation)
        {
            if (_teleporter == null)
                return;
            var landed = _teleporter.TeleportThrough(new Pose(fromPosition, fromRotation), new Pose(toPosition, toRotation));
            _scene.PlayerTeleported(landed.position, new Vector3(0f, landed.rotation.eulerAngles.y, 0f), false);
        }

        void OnSafetyNetRespawned(Vector3 position, Quaternion facing)
        {
            _scene?.PlayerTeleported(position, new Vector3(0f, facing.eulerAngles.y, 0f), true);
        }

        void OnAddPlayerForce(Vector3 force, ForceMode mode)
        {
            if (Mover != null)
                Mover.AddForce(force, mode);
        }

        void OnLegacyPlayerLockChanged(bool locked)
        {
            _legacyLock = locked;
            ApplyHeldActions();
        }

        void OnClippingPlaneChanged(Vector2 clip)
        {
            if (Camera == null)
                return;
            SetClip(clip.x, clip.y);
        }

        // As the app does: the near plane goes by the player's size, the far one stays the space's.
        void SetClip(float near, float far)
        {
            _nearClip = near;
            _clipScale = PlayerScale.Value;
            Camera.farClipPlane = far;
            Camera.nearClipPlane = BSSceneSettings.NearClipFor(near, far, _clipScale, BSSceneSettings.LeastNearClip);
        }

        // Switching the Teleporter object off would also stop its Update, which runs the fall safety net and the distance
        // limit: a "no teleport" world then caught no fall. So the switch holds the teleport action instead.
        void OnEnableTeleportChanged(bool enable)
        {
            _teleportOff = !enable;
            ApplyHeldActions();
            if (_teleporter != null && !_teleporter.gameObject.activeSelf)
                _teleporter.gameObject.SetActive(true);
        }

        // Each page load's new scene settings raise these with their defaults (on, NaN, on), so a world's choice ends
        // with the world. The values come from the events: the settings object can still be the old page's.
        void OnEnableSafetyNetChanged(bool on)
        {
            _safetyNetOn = on;
            ApplySafetyNet();
        }

        void OnSafetyNetHeightChanged(float height)
        {
            _safetyNetHeight = height;
            ApplySafetyNet();
        }

        void OnEnableDistanceLimitChanged(bool on)
        {
            _distanceLimitOn = on;
            ApplySafetyNet();
        }

        void ApplySafetyNet()
        {
            if (_teleporter == null)
                return;
            _teleporter.SetSafetyNet(_safetyNetOn, _safetyNetHeight);
            _teleporter.SetDistanceLimit(_distanceLimitOn);
        }

        void OnSceneReset()
        {
            if (Camera != null)
                SetClip(_defaultNearClip, _defaultFarClip);
            // A world's teleport switch and legacy player lock end with the world. Released before the reset below.
            OnEnableTeleportChanged(true);
            OnLegacyPlayerLockChanged(false);
            ResetPageInputControls();
        }

        const int LocomotionHolds = ActionsSystem.HoldMove | ActionsSystem.HoldRotate | ActionsSystem.HoldCrouch
            | ActionsSystem.HoldTeleport | ActionsSystem.HoldGrapple | ActionsSystem.HoldJump | ActionsSystem.HoldFly;

        void ApplyHeldActions()
        {
            ActionsSystem.HeldActions = (_teleportOff ? ActionsSystem.HoldTeleport : 0)
                | (_legacyLock ? LocomotionHolds | ActionsSystem.HoldGrab : 0);
        }

        // The page's SetCan* and SetBlock* (and the matching Visual Scripting nodes) write FlexaBody's static switches
        // directly, and nothing put them back, so a space that stopped movement left the player stuck in the next one.
        // Back to the defaults, written the same way the page writes them. The holds above stay apart from these.
        static void ResetPageInputControls()
        {
            ActionsSystem.canMove = true;
            ActionsSystem.canRotate = true;
            ActionsSystem.canCrouch = true;
            ActionsSystem.canTeleport = true;
            ActionsSystem.canGrapple = true;
            ActionsSystem.canJump = true;
            ActionsSystem.canGrab = true;

            ActionsSystem.Blocker_LeftThumbstick.All = false;
            ActionsSystem.Blocker_RightThumbstick.All = false;
            ActionsSystem.Blocker_LeftThumbstickClick.All = false;
            ActionsSystem.Blocker_RightThumbstickClick.All = false;
            ActionsSystem.Blocker_LeftPrimary.All = false;
            ActionsSystem.Blocker_RightPrimary.All = false;
            ActionsSystem.Blocker_LeftSecondary.All = false;
            ActionsSystem.Blocker_RightSecondary.All = false;
            ActionsSystem.Blocker_LeftTrigger.All = false;
            ActionsSystem.Blocker_RightTrigger.All = false;
        }

        /// <summary>
        /// Whether a teleport becomes the spawn point of a world that has none: one marked as a spawn, or any made while
        /// the world is still loading (a page placing the player as it starts). Once loaded (UNITY_READY: the state a
        /// load ends in) an ordinary teleport is not a spawn: standing up from a seat teleports the player to its exit.
        /// </summary>
        internal static bool RecordsAsSpawnPoint(SceneState state, bool isSpawn, bool hasSpawnPoint, bool alreadyThere = false)
        {
            // Already there: a respawn to the spawn point as it is.
            if (hasSpawnPoint || alreadyThere)
                return false;
            return isSpawn || state < SceneState.UNITY_READY;
        }

        void TeleportPlayer(Vector3 position, Vector3 rotation, bool stopVelocity, bool isSpawn)
        {
            if (_teleporter == null)
                return;
            _teleporter.TeleportTo(position, Quaternion.Euler(rotation), stopVelocity);
            // On Player Teleported / player-teleported, now the player has moved.
            _scene.PlayerTeleported(position, new Vector3(0f, rotation.y, 0f), isSpawn);
        }

        // The page's scene has loaded: the player goes on the space's spawn point, or the origin when it has none (so a
        // page load doesn't leave them wherever the last page put them), as the app does when its loading cage opens.
        void FollowSceneState()
        {
            if (_scene == null || _scene.state == _lastState)
                return;
            _lastState = _scene.state;
            if (_lastState != SceneState.UNITY_READY)
                return;
            var settings = _scene.settings;
            var spawn = settings != null ? settings.SpawnPoint : Vector4.zero;
            var rotation = settings != null && settings.HasSpawnPoint ? new Vector3(0f, spawn.w, 0f) : Vector3.zero;
            TeleportPlayer(new Vector3(spawn.x, spawn.y, spawn.z), rotation, true, true);
        }
    }
}
#endif
