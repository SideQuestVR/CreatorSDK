#if !GREENFIELD_PROJECT || UNITY_EDITOR
// Creator Play mode only: kept in the editor for the app's test that holds these to its own defaults, never in the game.
using System.Collections.Generic;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// A new player's FlexaBody settings in the app: the coded defaults of the app's Controls and Comfort settings, as
    /// the app puts them on FlexaBody. The SDK's Play-mode player (<c>BSFlexaPlayer</c>) starts with these, so a world
    /// handles in the editor as it does for a new player in the app. A test in the app holds these to its defaults.
    /// </summary>
    public static class BSFlexaDefaults
    {
        // Controls
        public const PlayerXRControlMode XRControlMode = PlayerXRControlMode.Controller;
        public const PlayerHandTrackingLocomotionMode HandTrackingLocomotionMode = PlayerHandTrackingLocomotionMode.PinchJoysticks;
        /// <summary>Pinch Hold is on, for half a second.</summary>
        public const float HandPinchHold = 0.5f;
        public const bool HandSignLanguage = false;
        public const PlayerDesktopControlMode DesktopControlMode = PlayerDesktopControlMode.Keyboard_Mouse;
        public const PlayerDesktopArmMode DesktopArmMode = PlayerDesktopArmMode.Relaxed;
        public const bool ScreenGrabToggle = true;
        public const HandID ScreenGrabMainHand = HandID.Right;
        public const PlayerMobileControlMode MobileControlMode = PlayerMobileControlMode.Touchscreen;
        public const LocomotionDirectionMode DirectionMode = LocomotionDirectionMode.HMD;
        /// <summary>Crouch is on.</summary>
        public const CrouchingMode CrouchMode = CrouchingMode.Joystick_Managed;
        public const TurningMode TurnMode = TurningMode.Smooth;
        public const float XRTurnDeadzone = 0.3f;
        public const float XRCrouchDeadzone = 0.6f;
        public const DeadzoneType XRMoveDeadzoneType = DeadzoneType.Magnitude;
        public const float XRMoveDeadzone = 0.125f;
        /// <summary>Both axes of the split move deadzone.</summary>
        public const float XRMoveSplitDeadzone = 0.125f;
        public const float XRTurnSpeed = 250f;
        public const float XRSnapTurnAngle = 45f;
        public const float MouseTurnSpeed = 100f;
        public const bool RightClickMouseMove = true;
        public const bool InvertMouseLookVertical = false;
        public const bool UseAdaptiveFeet = false;
        public const FloorSitStyle FloorSit = FloorSitStyle.CrossLegged;

        // Teleport
        public const TeleportLineStyle TeleportLineVisualStyle = TeleportLineStyle.GhostLine;
        public const TeleportAimMode TeleportAim = TeleportAimMode.Arc;
        /// <summary>Metres. A space's TeleportMaxRange can shorten it, never lengthen it.</summary>
        public const float TeleportRange = 8f;
        /// <summary>Seconds the teleport line takes to cast out (Teleport Cast Speed at its default, halfway).</summary>
        public const float TeleportCastTime = 0.75f;
        public const bool SmoothTeleport = false;
        public const float SmoothTeleportSpeed = 10f;

        // Pointer and grapple lines
        public const TeleportLineStyle PointerLineStyle = TeleportLineStyle.SmoothLine;
        public const bool ShowIdleLine = true;
        public const TeleportLineStyle GrappleLineStyle = TeleportLineStyle.SmoothLine;
        public const bool GrappleAimLine = false;

        // Switches. Distance grab, running and the grapple also need the space to allow them.
        public const bool DistanceGrab = true;
        public const bool Grapple = false;
        public const bool BodyEstimation = true;
        /// <summary>Bird flight unlocks with a player's level, and a new player has none.</summary>
        public const bool BirdFlight = false;

        // Comfort
        public const bool FreeFall = false;
        public const bool GravityTilting = true;
        public const BirdFlightStyle FlightMode = BirdFlightStyle.Advanced;
        /// <summary>The UI pointer's turn speed.</summary>
        public const float CurvyPointerSpeed = 15f;
        public const bool HandCollisions = false;

        /// <summary>
        /// Puts the defaults on the rig's settings assets, for <paramref name="device"/>. Call it before the rig wakes:
        /// the rig shares these objects, and in the editor they are the project's FlexaBody assets, so take a
        /// <see cref="Save"/> first and restore it when Play mode ends.
        /// </summary>
        public static void Apply(SettingsInstance rig, PlayerDeviceMode device)
        {
            var player = rig.PlayerSettingsObject != null ? rig.PlayerSettingsObject.Settings : null;
            if (player != null)
            {
                player.DeviceMode = device;
                player.XRControlMode = XRControlMode;
                player.HandTrackingLocomotionMode = HandTrackingLocomotionMode;
                player.HandPinchHold = HandPinchHold;
                player.HandSignLanguage = HandSignLanguage;
                player.DesktopControlMode = DesktopControlMode;
                player.DesktopArmMode = DesktopArmMode;
                player.ScreenGrabToggle = ScreenGrabToggle;
                player.ScreenGrabMainHand = ScreenGrabMainHand;
                player.MobileControlMode = MobileControlMode;
                player.DirectionMode = DirectionMode;
                player.CrouchMode = CrouchMode;
                player.TurnMode = TurnMode;
                player.XRTurnDeadzone = XRTurnDeadzone;
                player.XRCrouchDeadzone = XRCrouchDeadzone;
                player.XRMoveDeadzoneType = XRMoveDeadzoneType;
                player.XRMoveDeadzone = XRMoveDeadzone;
                player.XRMoveSplitDeadzone = new Vector2(XRMoveSplitDeadzone, XRMoveSplitDeadzone);
                player.XRTurnSpeed = XRTurnSpeed;
                player.XRSnapTurnAngle = XRSnapTurnAngle;
                player.MouseTurnSpeed = MouseTurnSpeed;
                player.RightClickMouseMove = RightClickMouseMove;
                player.InvertMouseLookVertical = InvertMouseLookVertical;
                player.UseAdaptiveFeet = UseAdaptiveFeet;
                player.FloorSit = FloorSit;
                player.TeleportLineVisualStyle = TeleportLineVisualStyle;
                player.TeleportAim = TeleportAim;
                player.TeleportRange = TeleportRange;
                player.TeleportCastTime = TeleportCastTime;
                player.SmoothTeleport = SmoothTeleport;
                player.SmoothTeleportSpeed = SmoothTeleportSpeed;
                player.XRControllerType = PlayerXRControllerType.Standard;
            }

            var ui = rig.UISettingsObject != null ? rig.UISettingsObject.Settings : null;
            if (ui != null)
            {
                ui.PointerLineStyle = PointerLineStyle;
                ui.ShowIdleLine = ShowIdleLine;
                ui.TurnLerpSpeed = CurvyPointerSpeed;
            }

            var grapple = rig.GrappleSettingsObject != null ? rig.GrappleSettingsObject.Settings : null;
            if (grapple != null)
            {
                grapple.GrappleLineStyle = GrappleLineStyle;
                grapple.ShowAimLine = GrappleAimLine;
            }

            var grab = rig.GrabSettingsObject != null ? rig.GrabSettingsObject.Settings : null;
            if (grab != null) grab.UseDistanceGrab = DistanceGrab;
        }

        /// <summary>The teleport range FlexaBody is given: the default, or the space's maximum where that is
        /// shorter. 0 or less (or not a number) is no maximum.</summary>
        public static float EffectiveTeleportRange(float spaceMax) => spaceMax > 0f ? Mathf.Min(TeleportRange, spaceMax) : TeleportRange;

        /// <summary>The settings objects a rig uses, as they are now, to put back with <see cref="Snapshot.Restore"/>.</summary>
        public static Snapshot Save(SettingsInstance rig)
        {
            var saved = new List<(object, string)>();
            void Keep(object settings)
            {
                if (settings != null) saved.Add((settings, JsonUtility.ToJson(settings)));
            }
            Keep(rig.PlayerSettingsObject != null ? rig.PlayerSettingsObject.Settings : null);
            Keep(rig.PlayerProfileObject != null ? rig.PlayerProfileObject.Settings : null);
            Keep(rig.TruePoseSettingsObject != null ? rig.TruePoseSettingsObject.Settings : null);
            Keep(rig.PhysicsSettingsObject != null ? rig.PhysicsSettingsObject.Settings : null);
            Keep(rig.GrabSettingsObject != null ? rig.GrabSettingsObject.Settings : null);
            Keep(rig.GrappleSettingsObject != null ? rig.GrappleSettingsObject.Settings : null);
            Keep(rig.UISettingsObject != null ? rig.UISettingsObject.Settings : null);
            return new Snapshot(saved);
        }

        /// <summary>Settings objects as they were when saved.</summary>
        public sealed class Snapshot
        {
            readonly List<(object settings, string json)> _saved;
            internal Snapshot(List<(object, string)> saved) => _saved = saved;

            /// <summary>Puts every saved object back as it was, in place.</summary>
            public void Restore()
            {
                foreach (var (settings, json) in _saved)
                    JsonUtility.FromJsonOverwrite(json, settings);
            }
        }
    }
}
#endif
