#if !GREENFIELD_PROJECT
using SideQuest.FlexaBody;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace BS
{
    /// <summary>
    /// The SDK's Play-mode player: FlexaBody's full player, set up as the app sets up a new player
    /// (<see cref="BSFlexaDefaults"/>, and the app's camera and layer setup in the prefab), wearing the ghost robot.
    /// <para>The space's switches act as they do in the app: distance grab, running, the grapple and the teleport
    /// range follow BSSceneSettings, and Gravity Tilting stands the player against the space's gravity. The settings
    /// assets the rig shares are put back as they were when Play mode ends.</para>
    /// <para>The space's events reach it as they reach the app's player: teleports, spawn points, seats (Seat.cs),
    /// grabs and releases (Grab.cs). Attachments are <see cref="SdkAttachments"/>, page input
    /// <see cref="BSFlexaInputRelay"/>, world clicks in 2D the mouse's (<see cref="BSSceneClickDispatcher"/>) and in a
    /// headset the hands' (<see cref="BSXRClickDispatcher"/>).</para>
    /// <para>A scene that has its own FlexaBody player keeps it, and this one isn't made.</para>
    /// </summary>
    [AddComponentMenu("")]
    public partial class BSFlexaPlayer : MonoBehaviour
    {
        /// <summary>The player prefab. Loaded through the AssetDatabase, so it exists in the editor only.</summary>
        public const string PrefabPath = "Packages/com.sidequest.creator-sdk/Runtime/Objects/Player/BSFlexaPlayer.prefab";

        public static BSFlexaPlayer Instance { get; private set; }

        /// <summary>The FlexaBody player.</summary>
        public FlexabodyPlayer Player { get; private set; }
        /// <summary>The player's eyes.</summary>
        public Camera Camera { get; private set; }
        /// <summary>The rig's settings.</summary>
        public SettingsInstance Settings { get; private set; }
        /// <summary>The ghost robot it wears.</summary>
        public GameObject Avatar { get; private set; }
        /// <summary>The player's movement, and its seat.</summary>
        public FlexaMover Mover { get; private set; }
        /// <summary>The physics hands and the hands that grab with them.</summary>
        public PhysicsHandSystem Hands { get; private set; }
        /// <summary>The loco ball, its shock and the torso.</summary>
        public LocoBallSystem LocoBall { get; private set; }

        BSScene _scene;
        BSFlexaDefaults.Snapshot _saved;
        float _fixedDeltaTime;
        bool _xr;
        GrappleSystem _grapple;
        BirdFlightSystem _birdFlight;
        FlexableSystem _flexable;
        Rigidbody _torso;

        // Gravity Tilting: the physics settings it is steering (null = not steering), and what they held before.
        Settings_Physics _tiltPhysics;
        bool _tiltUseUpBefore;
        Vector3 _tiltUpBefore;

        /// <summary>Makes the player, unless there is one, or the scene has its own FlexaBody player.</summary>
        public static BSFlexaPlayer Spawn(BSScene scene)
        {
            if (Instance != null)
                return Instance;
            var own = FindAnyObjectByType<FlexabodyPlayer>(FindObjectsInactive.Exclude);
            if (own != null)
            {
                LogLine.Do($"[Player] The scene has its own FlexaBody player ('{own.name}'), so the SDK's player isn't made.");
                return null;
            }
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            GameObject prefab = null;
#endif
            if (prefab == null)
            {
                LogLine.Do($"[Player] {PrefabPath} is missing; there is no player in Play mode.");
                return null;
            }

            // Made under an inactive parent, so nothing on the rig wakes before its settings are set.
            var holder = new GameObject("BSFlexaPlayer (making)");
            holder.SetActive(false);
            var root = Instantiate(prefab, holder.transform);
            root.name = "BSFlexaPlayer";
            root.SetActive(false);
            root.transform.SetParent(null, false);
            Destroy(holder);
            DontDestroyOnLoad(root);

            var settings = root.GetComponentInChildren<SettingsInstance>(true);
            var self = root.AddComponent<BSFlexaPlayer>();
            self._scene = scene;
            self.Settings = settings;
            self.Player = root.GetComponentInChildren<FlexabodyPlayer>(true);
            self.Camera = MainCameraIn(root);
            self.Mover = root.GetComponentInChildren<FlexaMover>(true);
            self.Hands = root.GetComponentInChildren<PhysicsHandSystem>(true);
            self.LocoBall = root.GetComponentInChildren<LocoBallSystem>(true);
            self._xr = XRActive;
            // FlexaBody's TimeManager sets the physics step to the display's rate; the project's own comes back after Play.
            self._fixedDeltaTime = Time.fixedDeltaTime;
            if (settings != null)
            {
                self._saved = BSFlexaDefaults.Save(settings);
                BSFlexaDefaults.Apply(settings, self._xr ? PlayerDeviceMode.XR : PlayerDeviceMode.Desktop);
            }

            // The local user, so spaces see one. Its head is the camera, as in the app.
            var user = root.AddComponent<UserData>();
            user.isLocal = true;
            user.Head = self.Camera != null ? self.Camera.transform : root.transform;

            root.AddComponent<SdkAttachments>();
            root.AddComponent<BSFlexaInputRelay>();
            // The hands' world clicks and hover in a headset.
            self._xrClickDispatcher = root.AddComponent<BSXRClickDispatcher>();
            if (self.Camera != null)
            {
                // The mouse's world clicks and hover in 2D. Their raycaster needs the camera's GameObject.
                self._worldRaycaster = self.Camera.gameObject.AddComponent<BSWorldRaycaster>();
                self._clickDispatcher = self.Camera.gameObject.AddComponent<BSSceneClickDispatcher>();
            }
            self.ApplyDeviceMode();

            root.SetActive(true);
            return self;
        }

        static bool XRActive => UnityEngine.XR.XRSettings.isDeviceActive;

        static Camera MainCameraIn(GameObject root)
        {
            Camera first = null;
            foreach (var camera in root.GetComponentsInChildren<Camera>(true))
            {
                if (camera.CompareTag("MainCamera")) return camera;
                if (first == null) first = camera;
            }
            return first;
        }

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            EnsureEventSystem();
            DisableOtherMainCameras();
            SceneManager.sceneLoaded += OnSceneLoaded;
            WearGhostRobot();
            HookScene();
            HookSeat();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UnhookScene();
            UnhookSeat();
            ReleaseHands();
            ReleaseGravityTilt(true);
            BSSeat.ViewUp = Vector3.up;
            ActionsSystem.canRun = true;
            if (Avatar != null)
                Destroy(Avatar);
            // In the editor the rig's settings are the project's FlexaBody assets: leave them as they were.
            _saved?.Restore();
            _saved = null;
            if (_fixedDeltaTime > 0f)
                Time.fixedDeltaTime = _fixedDeltaTime;
        }

        void OnSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            EnsureEventSystem();
            DisableOtherMainCameras();
        }

        /// <summary>Binds the ghost robot to the player, as the app binds a player's avatar.</summary>
        void WearGhostRobot()
        {
            var avatarSystem = GetComponentInChildren<AvatarSystem>(true);
            if (avatarSystem == null)
            {
                LogLine.Do("[Player] The FlexaBody player has no AvatarSystem; it has no avatar.");
                return;
            }
            var robot = GhostRobot.Create(transform, active: false);
            if (robot == null)
                return;
            var loader = GetComponent<HumanoidAvatarLoader>();
            if (loader == null)
            {
                loader = gameObject.AddComponent<HumanoidAvatarLoader>();
                // The app's finger driver.
                JsonUtility.FromJsonOverwrite("{\"_fingerPosing\":1}", loader);
            }
            loader.AvatarSystem = avatarSystem;
            loader.HandsOnly = false;
            if (loader.Load(robot) == null)
            {
                Destroy(robot);
                return;
            }
            Avatar = robot;
        }

        void Update()
        {
            var settings = Settings;
            if (settings == null || settings.PlayerSettings == null)
                return;
            var world = _scene != null ? _scene.settings : null;

            // A headset that starts (or stops) after the player is made.
            bool xr = XRActive;
            if (xr != _xr)
            {
                _xr = xr;
                settings.PlayerSettings.DeviceMode = xr ? PlayerDeviceMode.XR : PlayerDeviceMode.Desktop;
                ApplyDeviceMode();
            }

            FollowSceneState();
            EnsureHandsHooked();
            PlaySeatAnimation();

            // Distance grab and running: on unless the space turns them off. The teleport range: the space's maximum
            // can shorten it.
            if (settings.GrabSettings != null)
            {
                bool grab = (world?.EnableForceGrab ?? true) && BSFlexaDefaults.DistanceGrab;
                if (settings.GrabSettings.UseDistanceGrab != grab) settings.GrabSettings.UseDistanceGrab = grab;
            }
            bool run = world?.EnableRun ?? true;
            if (ActionsSystem.canRun != run) ActionsSystem.canRun = run;
            float range = BSFlexaDefaults.EffectiveTeleportRange(world?.TeleportMaxRange ?? 0f);
            if (!Mathf.Approximately(settings.PlayerSettings.TeleportRange, range)) settings.PlayerSettings.TeleportRange = range;

            // How big the space makes the player, read as the app does.
            PlayerScale.Set(world != null && settings.PlayerProfile != null ? world.PlayerScaleFor(settings.PlayerProfile.Height) : 1f);
            if (_clipScale != PlayerScale.Value && Camera != null) SetClip(_nearClip, Camera.farClipPlane);

            ApplyGrapple(world);
            ApplyBirdFlight();
            ApplyBodyEstimation();
            ApplyGravityTilt();
        }

        // The grapple: only where the space allows it and the player switched it on (off for a new player).
        void ApplyGrapple(BSSceneSettings world)
        {
            if (_grapple == null && Player != null) _grapple = Player.GetComponentInChildren<GrappleSystem>(true);
            if (_grapple == null) return;
            bool allowed = (world?.EnableSpiderMan ?? false) && BSFlexaDefaults.Grapple;
            if (!allowed && (_grapple.gameObject.activeSelf || _grapple.leftGrapple.IsActive || _grapple.rightGrapple.IsActive))
                _grapple.ForceDisconnect();
            if (_grapple.gameObject.activeSelf != allowed) _grapple.gameObject.SetActive(allowed);
        }

        // Bird flight unlocks with a player's level; a new player has none.
        void ApplyBirdFlight()
        {
            if (_birdFlight == null && Player != null) _birdFlight = Player.GetComponentInChildren<BirdFlightSystem>(true);
            if (_birdFlight != null && _birdFlight.FeatureAllowed != BSFlexaDefaults.BirdFlight)
                _birdFlight.FeatureAllowed = BSFlexaDefaults.BirdFlight;
        }

        void ApplyBodyEstimation()
        {
            if (_flexable == null && Player != null) _flexable = Player.GetComponentInChildren<FlexableSystem>(true);
            if (_flexable != null && _flexable.gameObject.activeSelf != BSFlexaDefaults.BodyEstimation)
                _flexable.gameObject.SetActive(BSFlexaDefaults.BodyEstimation);
        }

        /// <summary>
        /// Gravity Tilting (on for a new player): the player stands against the space's gravity instead of world up.
        /// Zero-G keeps the last up. A seat owns the torso's rotation while it lasts but is told the up, so getting off
        /// keeps it. As the app does it.
        /// </summary>
        void ApplyGravityTilt()
        {
            var physics = Settings.PhysicsSettings;
            // Settings swapped for another copy: hand the old one back untouched.
            if (_tiltPhysics != null && _tiltPhysics != physics) ReleaseGravityTilt(true);
            if (physics == null || Mover == null || !BSFlexaDefaults.GravityTilting) return;

            Vector3 g = Physics.gravity;
            bool hasGravity = g.sqrMagnitude > 0.0001f;
            if (hasGravity)
            {
                Mover.SeatUp = -g.normalized;
                BSSeat.ViewUp = -g.normalized;
            }

            if (Mover.SeatJoint != null)
            {
                // Seated: the seat holds UseUpDirection, but keep the up current for the moment the player gets off.
                if (_tiltPhysics != null && hasGravity) physics.UpDirection = -g.normalized;
                return;
            }
            if (_tiltPhysics == null)
            {
                _tiltPhysics = physics;
                _tiltUseUpBefore = physics.UseUpDirection;
                _tiltUpBefore = physics.UpDirection;
            }
            if (hasGravity) physics.UpDirection = -g.normalized;
            physics.UseUpDirection = true;
        }

        void ReleaseGravityTilt(bool restoreUse)
        {
            if (_tiltPhysics == null) return;
            _tiltPhysics.UpDirection = _tiltUpBefore;
            if (restoreUse) _tiltPhysics.UseUpDirection = _tiltUseUpBefore;
            _tiltPhysics = null;
        }

        BSWorldRaycaster _worldRaycaster;
        BSSceneClickDispatcher _clickDispatcher;
        BSXRClickDispatcher _xrClickDispatcher;

        // The mouse clicks the world in 2D, the hands' triggers in a headset: one or the other, never both.
        void ApplyDeviceMode()
        {
            if (_worldRaycaster != null) _worldRaycaster.enabled = !_xr;
            if (_clickDispatcher != null) _clickDispatcher.enabled = !_xr;
            if (_xrClickDispatcher != null) _xrClickDispatcher.enabled = _xr;
        }

        // The click dispatcher reads the stock Input System UI module's raycasts. A scene's own EventSystem is kept, but
        // a module of another kind on it (Standalone, XR Interaction Toolkit's) is switched off for Play mode and the
        // stock one added beside it, as the app ignores a world's input modules. Play mode's changes end with Play.
        static void EnsureEventSystem()
        {
            var eventSystem = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                var go = new GameObject("EventSystem");
                DontDestroyOnLoad(go);
                eventSystem = go.AddComponent<EventSystem>();
                eventSystem.sendNavigationEvents = false;
            }
            var stock = eventSystem.GetComponent<InputSystemUIInputModule>();
            if (stock != null)
            {
                if (!stock.enabled) stock.enabled = true;
                return;
            }
            foreach (var other in eventSystem.GetComponents<BaseInputModule>())
            {
                if (!other.enabled) continue;
                other.enabled = false;
                LogLine.Do($"[Player] Switched off {other.GetType().Name} on '{eventSystem.name}' for Play mode: the player's clicks use the Input System UI module.");
            }
            var module = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            module.rightClick = null;
            module.middleClick = null;
        }

        // The player's camera is the main camera in Play mode, and its listener the only listener.
        void DisableOtherMainCameras()
        {
            foreach (var other in FindObjects.All<Camera>())
            {
                if (other == Camera || !other.enabled || !other.CompareTag("MainCamera") || other.transform.IsChildOf(transform))
                    continue;
                other.enabled = false;
                LogLine.Do($"[Player] Disabled scene camera '{other.name}': the player's camera is the main camera in Play mode.");
            }
            foreach (var listener in FindObjects.All<AudioListener>())
            {
                if (listener.enabled && !listener.transform.IsChildOf(transform))
                    listener.enabled = false;
            }
        }
    }
}
#endif
