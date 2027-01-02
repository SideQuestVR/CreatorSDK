using System;
using BS;
using UnityEngine;
using UnityEngine.Events;
using Unity.VisualScripting;

[RenamedFrom("Banter.SDK.BanterSceneEvents")]
public class BSSceneEvents
{
    public UnityEvent<string> KeyboardFocus = new UnityEvent<string>();
    public UnityEvent OnLoad = new UnityEvent();
    public UnityEvent OnDomReady = new UnityEvent();
    public UnityEvent OnSceneReady = new UnityEvent();
    public UnityEvent<float> OnLookedAtMirror = new UnityEvent<float>();
    public UnityEvent<string> OnUnitySceneLoad = new UnityEvent<string>();
    public UnityEvent OnSpaceChanged = new UnityEvent();
    public UnityEvent<int> OnAndroidMemoryChanged = new UnityEvent<int>();
    public UnityEvent<Vector3, Vector3, bool, bool> OnTeleport = new UnityEvent<Vector3, Vector3, bool, bool>();
    public UnityEvent<string> OnPortalEnter = new UnityEvent<string>();
    /// <summary>
    /// Walk the local player through a portal: move them as if the first pose (position, rotation) were the second,
    /// keeping their offset, facing and momentum relative to it (BSTeleporter with Walk Through).
    /// </summary>
    public UnityEvent<Vector3, Quaternion, Vector3, Quaternion> OnPortalTravel = new UnityEvent<Vector3, Quaternion, Vector3, Quaternion>();
    public UnityEvent<bool> OnEnableDevToolsChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableTeleportChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableForceGrabChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableSpiderManChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableBirdFlightChanged = new UnityEvent<bool>();
    public UnityEvent<string> OnAvatarSyncModeChanged = new UnityEvent<string>();
    public UnityEvent<float> OnVoiceDistanceMultiplierChanged = new UnityEvent<float>();
    public UnityEvent<float> OnMegaphoneDistanceMultiplierChanged = new UnityEvent<float>();
    public UnityEvent<bool> OnEnableSafetyNetChanged = new UnityEvent<bool>();
    public UnityEvent<float> OnSafetyNetHeightChanged = new UnityEvent<float>();
    public UnityEvent<bool> OnEnableDistanceLimitChanged = new UnityEvent<bool>();
    public UnityEvent<float> OnAvatarSaturationChanged = new UnityEvent<float>();
    public UnityEvent<bool> OnEnableRunChanged = new UnityEvent<bool>();
    public UnityEvent<float> OnTeleportMaxRangeChanged = new UnityEvent<float>();
    public UnityEvent<bool> OnEnableBrowserStreamingChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableUserUIColliderChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableMegaphoneChanged = new UnityEvent<bool>();
    /// <summary>The megaphone lock (BSSceneSettings.IsMegaphoneLocked) came on (true), or was cleared as the space reset (false).</summary>
    public UnityEvent<bool> OnIsMegaphoneLockedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableObjectSpawningChanged = new UnityEvent<bool>();
    /// <summary>The object spawning lock (BSSceneSettings.IsObjectSpawningLocked) came on (true), or was cleared as the space reset (false).</summary>
    public UnityEvent<bool> OnIsObjectSpawningLockedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnCustomAvatarsAllowedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnIsCustomAvatarsLockedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnCustomAvatarScriptingAllowedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnIsCustomAvatarScriptingLockedChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableHandHoldChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableRadarChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableNametagsChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnablePortalsChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableGuestsChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableAvatarsChanged = new UnityEvent<bool>();
    public UnityEvent<int> OnMaxOccupancyChanged = new UnityEvent<int>();
    public UnityEvent<Vector4> OnSpawnPointChanged = new UnityEvent<Vector4>();
    public UnityEvent<float> OnRefreshRateChanged = new UnityEvent<float>();
    public UnityEvent<Vector2> OnClippingPlaneChanged = new UnityEvent<Vector2>();
    /// <summary>BSSceneSettings.VisualScriptingAcceleration was set (by the page, or back to Default on leaving).</summary>
    public UnityEvent<VisualScriptingAcceleration> OnVisualScriptingAccelerationChanged = new UnityEvent<VisualScriptingAcceleration>();
    public UnityEvent<string> OnPageOpened = new UnityEvent<string>();
    public UnityEvent<string, bool> OnOneShot = new UnityEvent<string, bool>();
    public UnityEvent<BSSynced, BSSyncedObject> OnSyncedObject = new UnityEvent<BSSynced, BSSyncedObject>();
    public UnityEvent<BSSynced, BSSyncedObject> OnTakeOwnership = new UnityEvent<BSSynced, BSSyncedObject>();
    public UnityEvent<string, string> OnPublicSpaceStateChanged = new UnityEvent<string, string>();
    public UnityEvent<string, string> OnProtectedSpaceStateChanged = new UnityEvent<string, string>();
    public UnityEvent<string, string> OnDeepLink = new UnityEvent<string, string>();
    public UnityEvent<bool> OnTTsStarted = new UnityEvent<bool>();
    public UnityEvent<string> OnTTsStoped = new UnityEvent<string>();
    public UnityEvent<string, AiImageRatio> OnAiImage = new UnityEvent<string, AiImageRatio>();
    public UnityEvent<string, AiModelSimplify, int> OnAiModel = new UnityEvent<string, AiModelSimplify, int>();
    public UnityEvent<Vector3, ForceMode> OnAddPlayerForce = new UnityEvent<Vector3, ForceMode>();
    public UnityEvent<string, string> OnBase64ToCDN = new UnityEvent<string, string>();
    public UnityEvent<SelectFileType> OnSelectFile = new UnityEvent<SelectFileType>();
    //public UnityEvent<bool> OnPlayerSpeedChanged = new UnityEvent<bool>();
    public UnityEvent<string> OnMenuBrowserMessage = new UnityEvent<string>();
    public UnityEvent OnSceneReset = new UnityEvent();
    public UnityEvent<string> OnLoadUrl = new UnityEvent<string>();
    /// <summary>
    /// The space at the given URL produced nothing (see <see cref="MissingWorldFallback"/>) and the
    /// scene is now loading the missing-world fallback instead. Argument: the URL that was asked for.
    /// </summary>
    public UnityEvent<string> OnMissingWorldFallback = new UnityEvent<string>();
    /// <summary>
    /// The load in progress failed (<see cref="BSScene.Cancel(string, bool, SceneLoadFailureKind, string, int)"/>) and the
    /// loading screen now shows the failure. Raised once per failed load, on the main thread, after the scene's state changed.
    /// </summary>
    public UnityEvent<SceneLoadFailure> OnLoadFailed = new UnityEvent<SceneLoadFailure>();
    public UnityEvent<string, string, bool> OnJsCallbackRecieved = new UnityEvent<string, string, bool>();
    public UnityEvent<string, string> OnAvatarSet = new UnityEvent<string, string>();
    public UnityEvent<string, string> OnGuestAvatarSet = new UnityEvent<string, string>();
    /// <summary>Show a toast. Arguments: message, timeout (ms), delay (ms), accent colour.</summary>
    public UnityEvent<string, int, int, Color> OnToast = new UnityEvent<string, int, int, Color>();
    /// <summary>
    /// The world asked to show the local player the app's page for a group, a world or an event (scene.OpenGroup,
    /// OpenWorld, OpenEvent and the Open ... Page nodes). Arguments: which, the group's or world's id (an event's group
    /// for an event), the event's id or null. The app decides whether it shows.
    /// </summary>
    public UnityEvent<MenuPageKind, long, string> OnMenuPageRequested = new UnityEvent<MenuPageKind, long, string>();
    /// <summary>
    /// The world put the transform handles on an object for the local player (scene.ShowGizmo), or took them away
    /// (null). The app draws them and reports drags to <see cref="BSScene.GizmoDragged"/>.
    /// </summary>
    public UnityEvent<GameObject, GizmoMode, GizmoSpace, GizmoPivot> OnGizmoRequested = new UnityEvent<GameObject, GizmoMode, GizmoSpace, GizmoPivot>();

    #region Physics Settings
    public UnityEvent<float> OnPhysicsMoveSpeedChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsMoveAccelerationChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsAirControlSpeedChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsAirControlAccelerationChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsDragChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsFreeFallAngularDragChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsJumpStrengthChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsHandPositionStrengthChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsHandRotationStrengthChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsHandSpringinessChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsGrappleRangeChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsGrappleReelSpeedChanged = new UnityEvent<float>();
    public UnityEvent<float> OnPhysicsGrappleSpringinessChanged = new UnityEvent<float>();
    public UnityEvent<bool> OnPhysicsGorillaModeChanged = new UnityEvent<bool>();
    // Set only by the site, zones, BS Player Physics and signed changes; raised with the value in force.
    public UnityEvent<bool> OnEnableJumpChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableCrouchChanged = new UnityEvent<bool>();
    public UnityEvent<bool> OnEnableGrabChanged = new UnityEvent<bool>();
    /// <summary>Metres per second squared, straight down; NaN when nothing sets it and the world's own gravity stands.</summary>
    public UnityEvent<float> OnPhysicsGravityChanged = new UnityEvent<float>();
    #endregion

    public UnityEvent<string, float, string, bool> OnLeaderBoardScore = new UnityEvent<string, float, string, bool>();
    public UnityEvent<string> OnLeaderBoardClear = new UnityEvent<string>();
    public UnityEvent OnGetLeaderBoard = new UnityEvent();
    public UnityEvent<string, string> OnGetUserState = new UnityEvent<string, string>();
    public UnityEvent<string, string, string> OnSetUserState = new UnityEvent<string, string, string>();
    public UnityEvent<string, string> OnRemoveUserState = new UnityEvent<string, string>();

    /// <summary>
    /// A page's SetUserProps, as (targetUserId, "key|value" props). Raised INSTEAD of the local
    /// UserData echo under GREENFIELD_PROJECT so the host app can network the write and enforce
    /// ownership: the local path would otherwise echo a foreign-user write back to the page as if
    /// it had succeeded. Distinct from OnSetUserState above, which is the SideQuest-backend
    /// "saved value" feature.
    /// </summary>
    public UnityEvent<string, string[]> OnSetUserProps = new UnityEvent<string, string[]>();

    /// <summary>
    /// A JSON space/user state operation from a page or a Visual Scripting unit. The host app
    /// handles it, sets <c>Handled</c> synchronously, and calls <c>Respond</c> when the backend
    /// answers. See <see cref="BSStateRequest"/>.
    /// </summary>
    public UnityEvent<BSStateRequest> OnStateRequest = new UnityEvent<BSStateRequest>();
    /// <summary>
    /// A progression op from a page (fire a world-bound XP hook, read my progression). Same
    /// op-object contract as OnStateRequest: the handler sets Handled synchronously and replies.
    /// </summary>
    public UnityEvent<BSHostRequest> OnProgressionRequest = new UnityEvent<BSHostRequest>();

    /// <summary>
    /// A world says the local player earned an XP action, by event key (<see cref="BSGrantXP"/>, a
    /// Visual Scripting unit or a page). Fire-and-forget: the SDK knows nothing about XP amounts or
    /// hooks. The host app sends the key on every hook an admin bound to this world, and the server
    /// rules for that key decide whether it pays, how much and how often. No handler means no XP.
    /// </summary>
    public UnityEvent<string> OnGrantXp = new UnityEvent<string>();

    public UnityEvent OnBanterUiPanelActiveChanged = new UnityEvent();

    /// <summary>A stored lighting payload arrived from the page (space load) for the
    /// app's lighting system to apply.</summary>
    public UnityEvent<string> OnLightingData = new UnityEvent<string>();

    #region Callback Functions
    public Func<string> GetUserLanguage = new Func<string>(() => { return ""; });
    public Func<string> GetPlatform = new Func<string>(() => { return ""; });
    /// <summary>Whether the player is in a headset rather than on a flat screen. The host app sets it to its own
    /// device mode; without one (SDK Play Mode) it is whether an XR device is active. Called on the main thread.</summary>
    public Func<bool> IsVR = new Func<bool>(() => UnityEngine.XR.XRSettings.isDeviceActive);
    /// <summary>Whether this is an Android headset older than the Quest 3 generation (<see cref="BS.BSDeviceClass"/>).
    /// The host app may replace it (for a test, say); without one it reads the device model. Called on the main
    /// thread.</summary>
    public Func<bool> IsLowEndMobile = new Func<bool>(BS.BSDeviceClass.ThisDeviceIsLowEndMobile);
    /// <summary>The app's current baked lighting data as a persistable string, for
    /// the page to store with its saved scene. Empty = nothing baked yet.</summary>
    public Func<string> GetLightingData = new Func<string>(() => { return ""; });

    /// <summary>
    /// Synchronous read of a space-state key from the host app's local mirror, for Visual Scripting
    /// value nodes (which have no control flow to await on). Returns a compact JSON envelope:
    /// <c>{"exists":bool,"value":"string form","json":"json form","isPublic":bool}</c>.
    /// </summary>
    public Func<string, string> GetSpaceStateValue = new Func<string, string>(key => "{\"exists\":false}");
    public Func<string, string> GetWorldStateValue = new Func<string, string>(key => "{\"exists\":false}");

    /// <summary>
    /// Synchronous read of a user prop. Arguments are (userIdOrMe, key); the envelope is
    /// <c>{"exists":bool,"value":"string form","json":"json form"}</c>.
    /// </summary>
    public Func<string, string, string> GetUserStateValue =
        new Func<string, string, string>((userId, key) => "{\"exists\":false}");

    #endregion

    #region Legacy stuff

    public UnityEvent OnLegacyEnabled = new UnityEvent();
    public UnityEvent<bool> OnLegacyPlayerLockChanged = new UnityEvent<bool>();
    public UnityEvent<bool, UnityAndBanterObject> OnLegacyPlayerSitChanged = new UnityEvent<bool, UnityAndBanterObject>();
    public UnityEvent<bool> OnLegacyPlayerGorillaChanged = new UnityEvent<bool>();
    public UnityEvent OnLegacyControllerExtrasChanged = new UnityEvent();
    public UnityEvent OnLegacyQuaternionPoseChanged = new UnityEvent();
    public UnityEvent<string> OnVideoPrepareCompleted = new UnityEvent<string>();
    public UnityEvent<string> OnSendAframeEvent = new UnityEvent<string>();
    public UnityEvent<string> OnPlayAvatar = new UnityEvent<string>();
    public UnityEvent<string> OnLegacyPlayAvatar = new UnityEvent<string>();

    #endregion

    public void RemoveAllListeners()
    {
        // Stop Event Listeners
        OnStateRequest.RemoveAllListeners();
        OnProgressionRequest.RemoveAllListeners();
        OnGrantXp.RemoveAllListeners();
        OnSetUserProps.RemoveAllListeners();
        OnLoad.RemoveAllListeners();
        OnDomReady.RemoveAllListeners();
        OnSceneReady.RemoveAllListeners();
        OnUnitySceneLoad.RemoveAllListeners();
        OnTeleport.RemoveAllListeners();
        OnPortalEnter.RemoveAllListeners();
        OnPortalTravel.RemoveAllListeners();
        OnEnableDevToolsChanged.RemoveAllListeners();
        OnEnableTeleportChanged.RemoveAllListeners();
        OnEnableForceGrabChanged.RemoveAllListeners();
        OnEnableSpiderManChanged.RemoveAllListeners();
        OnEnableBirdFlightChanged.RemoveAllListeners();
        OnAvatarSyncModeChanged.RemoveAllListeners();
        OnVoiceDistanceMultiplierChanged.RemoveAllListeners();
        OnMegaphoneDistanceMultiplierChanged.RemoveAllListeners();
        OnEnableSafetyNetChanged.RemoveAllListeners();
        OnSafetyNetHeightChanged.RemoveAllListeners();
        OnAvatarSaturationChanged.RemoveAllListeners();
        OnEnableDistanceLimitChanged.RemoveAllListeners();
        OnEnableRunChanged.RemoveAllListeners();
        OnTeleportMaxRangeChanged.RemoveAllListeners();
        OnEnableBrowserStreamingChanged.RemoveAllListeners();
        OnEnableUserUIColliderChanged.RemoveAllListeners();
        OnEnableMegaphoneChanged.RemoveAllListeners();
        OnIsMegaphoneLockedChanged.RemoveAllListeners();
        OnEnableObjectSpawningChanged.RemoveAllListeners();
        OnIsObjectSpawningLockedChanged.RemoveAllListeners();
        OnCustomAvatarsAllowedChanged.RemoveAllListeners();
        OnIsCustomAvatarsLockedChanged.RemoveAllListeners();
        OnCustomAvatarScriptingAllowedChanged.RemoveAllListeners();
        OnIsCustomAvatarScriptingLockedChanged.RemoveAllListeners();
        OnEnableHandHoldChanged.RemoveAllListeners();
        OnEnableRadarChanged.RemoveAllListeners();
        OnEnableNametagsChanged.RemoveAllListeners();
        OnEnablePortalsChanged.RemoveAllListeners();
        OnEnableGuestsChanged.RemoveAllListeners();
        OnEnableAvatarsChanged.RemoveAllListeners();
        OnMaxOccupancyChanged.RemoveAllListeners();
        OnSpawnPointChanged.RemoveAllListeners();
        OnRefreshRateChanged.RemoveAllListeners();
        OnClippingPlaneChanged.RemoveAllListeners();
        OnVisualScriptingAccelerationChanged.RemoveAllListeners();
        OnPageOpened.RemoveAllListeners();
        OnMenuPageRequested.RemoveAllListeners();
        OnGizmoRequested.RemoveAllListeners();
        OnOneShot.RemoveAllListeners();
        OnPublicSpaceStateChanged.RemoveAllListeners();
        OnProtectedSpaceStateChanged.RemoveAllListeners();
        OnDeepLink.RemoveAllListeners();
        OnTTsStarted.RemoveAllListeners();
        OnTTsStoped.RemoveAllListeners();
        OnOneShot.RemoveAllListeners();
        OnAiImage.RemoveAllListeners();
        OnAiModel.RemoveAllListeners();
        OnBase64ToCDN.RemoveAllListeners();
        //OnPlayerSpeedChanged.RemoveAllListeners();
        OnMenuBrowserMessage.RemoveAllListeners();
        OnSceneReset.RemoveAllListeners();
        OnLoadUrl.RemoveAllListeners();
        OnMissingWorldFallback.RemoveAllListeners();
        OnJsCallbackRecieved.RemoveAllListeners();
        OnLightingData.RemoveAllListeners();
        OnTakeOwnership.RemoveAllListeners();
        OnPlayAvatar.RemoveAllListeners();
        OnSyncedObject.RemoveAllListeners();
        OnAvatarSet.RemoveAllListeners();

        // Physics
        OnPhysicsMoveSpeedChanged.RemoveAllListeners();
        OnPhysicsMoveAccelerationChanged.RemoveAllListeners();
        OnPhysicsAirControlSpeedChanged.RemoveAllListeners();
        OnPhysicsAirControlAccelerationChanged.RemoveAllListeners();
        OnPhysicsDragChanged.RemoveAllListeners();
        OnPhysicsFreeFallAngularDragChanged.RemoveAllListeners();
        OnPhysicsJumpStrengthChanged.RemoveAllListeners();
        OnPhysicsHandPositionStrengthChanged.RemoveAllListeners();
        OnPhysicsHandRotationStrengthChanged.RemoveAllListeners();
        OnPhysicsHandSpringinessChanged.RemoveAllListeners();
        OnPhysicsGrappleRangeChanged.RemoveAllListeners();
        OnPhysicsGrappleReelSpeedChanged.RemoveAllListeners();
        OnPhysicsGrappleSpringinessChanged.RemoveAllListeners();
        OnPhysicsGorillaModeChanged.RemoveAllListeners();
        OnEnableJumpChanged.RemoveAllListeners();
        OnEnableCrouchChanged.RemoveAllListeners();
        OnEnableGrabChanged.RemoveAllListeners();
        OnPhysicsGravityChanged.RemoveAllListeners();

        // Legacy stuff
        OnLegacyEnabled.RemoveAllListeners();
        OnLegacyPlayerLockChanged.RemoveAllListeners();
        OnLegacyPlayerSitChanged.RemoveAllListeners();
        OnLegacyPlayerGorillaChanged.RemoveAllListeners();
        OnLegacyControllerExtrasChanged.RemoveAllListeners();
        OnLegacyQuaternionPoseChanged.RemoveAllListeners();
        OnVideoPrepareCompleted.RemoveAllListeners();
        OnSendAframeEvent.RemoveAllListeners();
        OnLegacyPlayAvatar.RemoveAllListeners();
    }
}